using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>연구소 Prop 부품 공용 도우미(배치 설정 값 읽기·자식 찾기·발광 색 조절).</summary>
public static class LabPropSettings
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static MaterialPropertyBlock block;

    /// <summary>overrides에서 parameter 값을 읽는다(없으면 기본값, 범위 안으로).</summary>
    public static float Read(WaveDeviceSetting[] overrides, in WaveDeviceParameter parameter) => WaveDeviceSettings.Value(overrides, parameter);

    /// <summary>root 아래 경로의 자식(없으면 null).</summary>
    public static Transform Find(Transform root, string path) => root != null ? root.Find(path) : null;

    /// <summary>root 아래 경로의 자식과 그 아래 모든 Renderer(없으면 빈 배열).</summary>
    public static Renderer[] Renderers(Transform root, string path)
    {
        var node = Find(root, path);
        return node != null ? node.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
    }

    /// <summary>
    /// Renderer 하나의 색·발광을 MaterialPropertyBlock으로 바꾼다(재질 공유 유지). 셰이더에 없는 속성은 무시된다:
    /// Wave/EnvironmentTheme(_Color·_EmissionColor·_Intensity), Sprites/Default·GlowAdd 계열(_Color).
    /// </summary>
    public static void Tint(Renderer renderer, Color color, float intensity = -1f)
    {
        if (renderer == null) return;
        block ??= new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        block.SetColor(ColorId, color);
        block.SetColor(EmissionId, color);
        if (intensity >= 0f) block.SetFloat(IntensityId, intensity);
        renderer.SetPropertyBlock(block);
    }

    /// <summary>여러 Renderer에 Tint.</summary>
    public static void Tint(IReadOnlyList<Renderer> renderers, Color color, float intensity = -1f)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Count; i++) Tint(renderers[i], color, intensity);
    }

    /// <summary>Renderer 보이기·숨기기(forceRenderingOff 대신 enabled — 대리 Renderer가 없는 Prop 부품용).</summary>
    public static void Show(IReadOnlyList<Renderer> renderers, bool visible)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Count; i++) if (renderers[i] != null) renderers[i].enabled = visible;
    }

    /// <summary>던전 시설 접점(진행 중 던전이 없으면 null).</summary>
    public static IDungeonFacilityHost Host => DungeonFacilityHost.Current;

    /// <summary>방 클리어·시설 사용 조건(던전 밖이면 true — Lobby 등 Wave 없는 장면 시험).</summary>
    public static bool FacilitiesOpen(FacilityUse use)
    {
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        return player != null && FacilityAccess.CanUse(player, use);
    }
}

/// <summary>
/// 연구소 Prop 소리·진동 도우미(2차 설계 DESIGN_V2 §4). 서버 홀은 던전 내내 원점에 서 있고 다른 방은 +640칸 떨어져 서므로,
/// 2D 소리(spatialBlend 0)·화면 흔들림이 다른 방까지 닿지 않게 Player와의 거리로 거른다. Feedback이 없으면 아무 일도 없다(경고 없음).
/// </summary>
public static class LabFeedback
{
    /// <summary>기본으로 들리는 거리(칸) — 큰 방 한 화면 남짓.</summary>
    public const float DefaultRange = 30f;

    /// <summary>
    /// 원격 조종 중 Player와 함께 소리를 듣는 자리(서버 홀 실시간 시야의 가운데 — 3차 원격 조종 세션이 켜고 끈다, 평소 null).
    /// 원격으로 서버 홀을 보는 동안 홀의 게틀링·폭발·서버 피격 소리가 들리게 한다.
    /// </summary>
    public static Vector3? RemoteListener { get; set; }

    /// <summary>at에서 듣는 자리(Player 몸·원격 시야 가운데 중 가까운 쪽)까지 거리(칸). 듣는 자리가 없으면 무한대.</summary>
    public static float ListenDistance(Vector3 at)
    {
        float best = float.PositiveInfinity;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null && player.isActiveAndEnabled) best = Vector2.Distance(player.transform.position, at);
        if (RemoteListener is Vector3 remote) best = Mathf.Min(best, Vector2.Distance(remote, at));
        return best;
    }

    /// <summary>듣는 자리(Player 몸 또는 원격 시야)가 at에서 range칸 안에 있는지.</summary>
    public static bool Near(Vector3 at, float range = DefaultRange) => ListenDistance(at) <= range;

    /// <summary>Feedback(소리 + 진동)을 at에서 낸다(Player가 가까울 때만).</summary>
    public static void Play(FeedbackDataSO feedback, Vector3 at, float range = DefaultRange)
    {
        if (feedback == null || FeedbackPlayer.Instance == null || !Near(at, range)) return;
        FeedbackPlayer.Instance.Play(feedback, at);
    }

    /// <summary>한 번 나는 소리(Player가 가까울 때만).</summary>
    public static void Sound(SoundOptions sound, Vector3 at, float range = DefaultRange)
    {
        if (sound == null || sound.clip == null || SoundManager.Instance == null || !Near(at, range)) return;
        SoundManager.Instance.PlaySFX(sound, at);
    }
}

/// <summary>
/// 연구소 Prop의 반복음 하나(서버 험·터널·방어 필드·견인 광선). 켜 둘 조건과 위치를 매 프레임 넘기면 Player 거리로 음량을 줄이고,
/// 멀어지거나 조건이 꺼지면 멈춘다(소리 관리자의 2D 반복음이 다른 방까지 들리지 않게).
/// </summary>
public sealed class LabLoopSound
{
    private SoundHandle handle;
    private AudioClip clip;

    public bool Playing => handle != null && handle.IsValid;

    /// <param name="range">이 거리(칸) 밖이면 멈춘다. 가까운 40%는 원래 음량.</param>
    /// <param name="volume">원래 음량에 곱하는 값(0~1, 실어 나를 때 크게 등).</param>
    public void Tick(SoundOptions sound, bool wanted, Vector3 at, float range = 18f, float volume = 1f)
    {
        float falloff = 0f;
        if (wanted && sound != null && sound.clip != null && SoundManager.Instance != null)
        {
            float d = LabFeedback.ListenDistance(at);
            if (!float.IsInfinity(d)) falloff = Mathf.Clamp01(1f - (d - range * .4f) / Mathf.Max(.01f, range * .6f));
        }
        if (falloff * volume <= .01f) { Stop(); return; }
        // 소리 관리자가 음원을 돌려받았으면(전체 효과음 정지 등 — 핸들이 무효) 다시 튼다. 다른 소리로 바뀌었으면 옛것을 멈추고 튼다.
        var source = Playing ? handle.GetSource() : null;
        if (source == null || clip != sound.clip)
        {
            Stop();
            handle = SoundManager.Instance.PlayLoop(sound, at);
            clip = sound.clip;
            source = handle != null ? handle.GetSource() : null;
            if (source == null) return;
        }
        handle.SetPosition(at);
        source.volume = sound.volume * falloff * Mathf.Clamp01(volume);
    }

    public void Stop()
    {
        if (handle != null && handle.IsValid) handle.Stop();
        handle = null;
    }
}

/// <summary>연구소 공용 색(설계 §1 팔레트, 선형이 아닌 표시용 sRGB 값 — 발광 재질 세기로 밝기를 정한다).</summary>
public static class LabColors
{
    public static readonly Color ThemeOrange = new Color(1f, .478f, .102f);
    public static readonly Color Amber = new Color(1f, .69f, .13f);
    public static readonly Color Hazard = new Color(1f, .231f, .184f);
    public static readonly Color Function = new Color(.247f, .663f, 1f);
    public static readonly Color Ready = new Color(.2f, .95f, .35f);
    public static readonly Color Off = new Color(.23f, .25f, .27f);
    /// <summary>3차 흰 발광 포인트(회색 몸체 위 기본 발광 — 진행·상태 표시).</summary>
    public static readonly Color Glow = new Color(.92f, .95f, 1f);
}

/// <summary>
/// 겹친 발광 층(연구소 3차 — 사용자 요청 '방어막 장치·서버 방어막·부유 장치에 발광 추가', 이동 크레인 길처럼).
/// 경로 아래 자식 묶음(Band0, Band1, … 또는 Ring0, …)을 앞에서부터 흐려지게 칠한다 — 0번이 가장 진하고 뒤로 갈수록 falloff배씩 옅어져
/// 알파 블렌드 재질로도 바깥으로 번지는 후광·안쪽 결이 된다. 경로가 없으면 아무 일도 하지 않는다(옛 Prefab 호환).
/// </summary>
public sealed class LabGlowBands
{
    private readonly Renderer[][] bands;

    public int Count => bands.Length;

    public LabGlowBands(Transform root, string path)
    {
        var node = LabPropSettings.Find(root, path);
        if (node == null) { bands = Array.Empty<Renderer[]>(); return; }
        var list = new List<Renderer[]>();
        for (int i = 0; i < node.childCount; i++) list.Add(node.GetChild(i).GetComponentsInChildren<Renderer>(true));
        bands = list.ToArray();
    }

    /// <summary>첫 묶음을 alpha·intensity로, 다음 묶음마다 알파 × falloff·세기 × 0.85(1 아래로는 내리지 않음)로 칠한다.</summary>
    public void Tint(Color color, float alpha, float intensity, float falloff = .5f)
    {
        float a = alpha, k = intensity;
        for (int i = 0; i < bands.Length; i++)
        {
            LabPropSettings.Tint(bands[i], new Color(color.r, color.g, color.b, Mathf.Clamp01(a)), k);
            a *= falloff;
            k = Mathf.Max(1f, k * .85f);
        }
    }

    public void Show(bool visible)
    {
        for (int i = 0; i < bands.Length; i++) LabPropSettings.Show(bands[i], visible);
    }
}
