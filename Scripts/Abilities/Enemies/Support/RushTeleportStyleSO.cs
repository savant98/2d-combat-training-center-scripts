using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 고속 이동 순간이동(Supervisor, 2026-12-21 사용자 검수): 사라졌다 나타나지 않고, 순간 채도가 빠진 채(공격하지 못하는 상태 — 접촉 피해 끔·무적)
/// 목표까지 약 0.2초에 날아간다. 지나간 자리에 Trail을 남기고, 도착하면 색이 돌아온다. Supervisor의 다른 패턴·다른 적도 같은 에셋을 고르면 쓴다.
/// - 채도: 발광 Sprite(GlowMultiply 계열 — Sprite 색을 무시)의 _EmissionColor를 MaterialPropertyBlock으로 회색 쪽으로 옮긴다(Material 사본 없음).
///   계산은 GPU로 가는 선형 값으로 하고(블록 GetVector), 쓰기는 SetColor만 쓴다. 블록에 SetColor로 들어간 칸에 SetVector를 다시 쓰면
///   Unity가 그 값을 한 번 더 선형으로 바꿔 색이 어두워진다(2026-12-21 확인 — 두 번째 순간이동부터 다리 노랑이 빨강으로 틀어짐).
///   가장 밝은 채널이 원래의 minimumGlow 아래로 내려가지 않게 해 외곽 대비 선(EnemyOutlineStroke — 발광이 25% 아래면 옅어짐)이 그대로 보인다.
///   끝나면 시작 때 없던 발광 칸은 블록에서 뺀다(Material 발광을 바꾸는 쉴드 피격 번쩍임 등이 블록 값에 가려지지 않게).
/// - 이동: EnemyController.BeginTravel(물리 단계마다 곡선 위 다음 자리까지의 속도 → RaycastMotor2D.Move).
/// - Trail: 연출 자리(EnemyTeleporter styleAnchors)마다 자식 TrailRenderer를 처음 쓸 때 만들어 두고 다시 쓴다.
/// - 이동 소리(2026-12-22 검수 2차 "빠르게 이동하는 소리 — 기존 텔레포트 소리를 응용"): Clip 하나를 반복 재생 핸들로 틀고
///   채도가 빠질 때 작게 시작 → 이동 진행률을 따라 음높이가 오름 → 도착하면 음높이가 내려가며 사라진다. 소리 파일은 새로 만들지 않는다.
///   끊기면(Cancel) 바로 멈추고, 적이 꺼지면 SoundManager가 따라가던 반복음을 멈춘다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/Teleport Style/Rush", fileName = "RushTeleportStyle")]
public sealed class RushTeleportStyleSO : EnemyTeleportStyleSO
{
    public const string TrailName = "__TeleportRushTrail";
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static MaterialPropertyBlock block, scratch;

    [Header("시간")]
    [Tooltip("채도가 빠지는 시간(초). 그 뒤 출발 전 멈춤은 패턴의 사라짐 대기(DisappearDelay)")]
    [Min(0f)] public float desaturateTime = .05f;
    [Tooltip("목표까지 이동 시간(초)")]
    [Min(.02f)] public float travelTime = .2f;
    [Tooltip("이동 진행률 곡선(가로 시간 0~1, 세로 진행 0~1). 마지막 단계는 곡선과 관계없이 목표에 닿는다")]
    public AnimationCurve travelCurve = new(new Keyframe(0f, 0f, 0f, 2.4f), new Keyframe(1f, 1f, 0f, 0f));
    [Tooltip("도착 뒤 색이 돌아오는 시간(초). 그 전 도착 뒤 멈춤은 패턴의 나타남 대기(AppearDelay)")]
    [Min(0f)] public float restoreTime = .15f;
    [Tooltip("패턴의 사라짐·나타남 대기를 출발 전·도착 뒤 멈춤으로 쓴다")]
    public bool usePatternDelays = true;

    [Header("채도")]
    [Tooltip("남는 채도(0 = 회색)")]
    [Range(0f, 1f)] public float saturation = .1f;
    [Tooltip("채도가 빠진 동안 발광 밝기 배율")]
    [Range(0f, 2f)] public float brightness = .9f;
    [Tooltip("원래 가장 밝은 채널 대비 최소 밝기. 밝기 배율을 곱한 값이 0.25를 넘어야 외곽 대비 선이 그대로 보인다")]
    [Range(0f, 1f)] public float minimumGlow = .3f;

    [Header("Trail")]
    public Material trailMaterial;
    [Tooltip("길이 방향 색(머리에서 꼬리). 알파로 사라진다")]
    public Gradient trailColor = DefaultTrailColor();
    [Min(.01f)] public float trailTime = .18f;
    [Tooltip("연출 자리 순서대로 Trail 폭(칸). 자리가 더 많으면 마지막 값")]
    public float[] trailWidths = { 1.6f };
    [Tooltip("길이 방향 폭 배율(머리에서 꼬리)")]
    public AnimationCurve trailWidthCurve = new(new Keyframe(0f, 1f), new Keyframe(1f, .15f));
    public string trailSortingLayer = "Player";
    public int trailSortingOrder;
    [Min(.01f)] public float trailMinVertexDistance = .1f;

    [Header("피드백")]
    [Tooltip("패턴이 넘긴 시작·끝 피드백(기존 연출의 포털 등)도 재생")]
    public bool usePatternFeedback;
    [Tooltip("출발(채도가 빠질 때)")]
    public FeedbackDataSO departFeedback;
    [Tooltip("도착")]
    public FeedbackDataSO arriveFeedback;

    [Header("이동 소리")]
    [Tooltip("채도가 빠질 때부터 도착 뒤 사라질 때까지 내는 소리. 비우면 소리 없음")]
    public AudioClip travelClip;
    [Range(0f, 1f)] public float travelVolume = .2f;
    [Tooltip("Clip 안에서 재생을 시작할 위치(초)")]
    [Min(0f)] public float travelClipOffset;
    [Tooltip("출발 전(채도가 빠지는 동안) 음높이")]
    [Range(.1f, 3f)] public float travelDepartPitch = 2f;
    [Tooltip("출발 전 음량 배율(이동이 시작되면 1까지 빠르게 오른다)")]
    [Range(0f, 1f)] public float travelDepartVolume = .5f;
    [Tooltip("이동이 끝날 때 음높이 — 이동 진행률을 따라 출발 전 음높이에서 오른다")]
    [Range(.1f, 3f)] public float travelPeakPitch = 3f;
    [Tooltip("도착 뒤 사라지는 동안 내려가는 음높이(감속)")]
    [Range(.1f, 3f)] public float travelArrivePitch = 2.2f;
    [Tooltip("도착 뒤 사라지는 시간(초)")]
    [Min(.01f)] public float travelFadeOut = .16f;

    [Header("판정")]
    [Tooltip("채도가 빠진 동안 무적(도착하면 풀림). 접촉 피해는 항상 끈다")]
    public bool invulnerable = true;

    private struct Glow
    {
        public Renderer renderer;
        public bool hadBlock;  // 시작 때 MaterialPropertyBlock이 있었는지(없었고 끝에 남는 칸도 없으면 블록을 지운다)
        public bool hadEntry;  // 시작 때 블록에 발광색 칸이 있었는지(없었으면 끝에 칸을 뺀다)
        public Color emission; // 원래 발광색(선형)
        public Color faded;    // 채도가 빠진 발광색(선형)
    }

    private sealed class RushState
    {
        public readonly List<Glow> glows = new();
        public readonly List<TrailRenderer> trails = new();
        public IDisposable invulnerability;
        public float amount = -1f;
        public SoundHandle voice;
    }

    [NonSerialized] private SoundOptions travelOptions;

    /// <summary>검증용: 이 연출의 이동 소리가 지금 울리는지와 음량·음높이.</summary>
    public static bool TryGetTravelVoice(EnemyTeleportContext context, out float volume, out float pitch)
    {
        volume = pitch = 0f;
        var source = context?.State is RushState state && state.voice != null && state.voice.IsValid ? state.voice.GetSource() : null;
        if (source == null) return false;
        volume = source.volume;
        pitch = source.pitch;
        return true;
    }

    /// <summary>검증·연출 확인용: 지금 채도가 빠진 정도(0~1). 이 연출이 아니거나 끝났으면 0.</summary>
    public static float Desaturation(EnemyTeleportContext context) => context?.State is RushState state ? Mathf.Max(0f, state.amount) : 0f;

    public override IEnumerator Play(EnemyTeleportContext context)
    {
        var controller = context.Controller;
        var state = new RushState();
        context.State = state;
        controller.Velocity = Vector2.zero;
        controller.CanTouchDamageActive(false);
        if (invulnerable && controller.Health != null)
            state.invulnerability = controller.Health.AcquireInvulnerability(context.Teleporter);
        Capture(context, state);
        PrepareTrails(context, state);
        StartTravelSound(controller.transform, state);

        // 1) 제자리에서 순간 채도가 빠진다. 이동 소리는 작게 시작한다.
        Vector3 start = controller.transform.position;
        context.PlayFeedback(departFeedback, start);
        if (usePatternFeedback) context.PlayFeedback(context.StartFx, start);
        float hold = desaturateTime + (usePatternDelays ? Mathf.Max(0f, context.DisappearDelay) : 0f);
        for (float t = 0f; t < hold; t += Time.deltaTime)
        {
            controller.Velocity = Vector2.zero;
            SetAmount(state, desaturateTime > 0f ? t / desaturateTime : 1f);
            SetTravelSound(state, travelVolume * travelDepartVolume * Mathf.Clamp01(t / Mathf.Max(hold, .01f)), travelDepartPitch);
            yield return null;
        }
        SetAmount(state, 1f);

        // 2) 목표까지 고속 이동 + Trail. 물리가 멈춘 채 끝나지 않는 경우를 대비해 넉넉한 시간 뒤에는 끊는다.
        //    이동 소리는 이동 첫 1/3 동안 최대 음량까지 오르고, 음높이는 진행률을 따라 오른다.
        foreach (var trail in state.trails)
        {
            trail.Clear();
            trail.emitting = true;
        }
        controller.BeginTravel(context.Target, travelTime, travelCurve);
        float departed = Time.time;
        float limit = departed + travelTime + 1f;
        while (controller.IsTravelling && Time.time < limit)
        {
            float progress = Mathf.Clamp01((Time.time - departed) / travelTime);
            SetTravelSound(state, travelVolume * Mathf.Lerp(travelDepartVolume, 1f, Mathf.Clamp01(progress * 3f)),
                Mathf.Lerp(travelDepartPitch, travelPeakPitch, progress));
            yield return null;
        }
        controller.EndTravel();
        foreach (var trail in state.trails)
            if (trail != null) trail.emitting = false;

        // 3) 도착: 잠깐 멈춤 → 공격 가능 → 색이 돌아온다. 이동 소리는 음높이가 내려가며 사라진다.
        float arrived = Time.time;
        if (usePatternDelays)
            for (float t = 0f; t < context.AppearDelay; t += Time.deltaTime)
            {
                controller.Velocity = Vector2.zero;
                FadeTravelSound(state, Time.time - arrived);
                yield return null;
            }
        Vector3 arrive = controller.transform.position;
        context.PlayFeedback(arriveFeedback, arrive);
        if (usePatternFeedback) context.PlayFeedback(context.EndFx, arrive);
        ReleaseInvulnerability(state);
        if (controller.Brain == null || !controller.Brain.IsPaused) controller.CanTouchDamageActive(true);
        context.Complete();
        if (context.Cancelled) yield break;
        for (float t = 0f; t < restoreTime; t += Time.deltaTime)
        {
            SetAmount(state, 1f - t / restoreTime);
            FadeTravelSound(state, Time.time - arrived);
            yield return null;
        }
        Restore(state);
        while (state.voice != null && Time.time - arrived < travelFadeOut)
        {
            FadeTravelSound(state, Time.time - arrived);
            yield return null;
        }
        StopTravelSound(state);
    }

    public override void Cancel(EnemyTeleportContext context)
    {
        if (context.Controller != null) context.Controller.EndTravel();
        if (context.State is not RushState state) return;
        StopTravelSound(state);
        ReleaseInvulnerability(state);
        foreach (var trail in state.trails)
        {
            if (trail == null) continue;
            trail.emitting = false;
            trail.Clear();
        }
        Restore(state);
    }

    private static void ReleaseInvulnerability(RushState state)
    {
        state.invulnerability?.Dispose();
        state.invulnerability = null;
    }

    // 반복 재생 핸들을 소리 0으로 열고(매 프레임 음량·음높이를 쓴다) 적을 따라가게 한다 — 적이 꺼지면 SoundManager가 멈춘다.
    private void StartTravelSound(Transform follow, RushState state)
    {
        if (travelClip == null || SoundManager.Instance == null) return;
        travelOptions ??= new SoundOptions { bus = SoundBus.SFX, randomizePitch = false, minInterval = 0f, maxSimultaneous = 4, crowdedVolumeMultiplier = 1f };
        travelOptions.clip = travelClip;
        travelOptions.volume = 0f;
        travelOptions.pitch = travelDepartPitch;
        travelOptions.spatialBlend = 0f;
        var handle = SoundManager.Instance.PlayLoop(travelOptions, follow.position, follow);
        var source = handle != null && handle.IsValid ? handle.GetSource() : null;
        if (source == null) return;
        if (travelClipOffset > 0f && travelClipOffset < travelClip.length) source.time = travelClipOffset;
        state.voice = handle;
    }

    private static void SetTravelSound(RushState state, float volume, float pitch)
    {
        if (state.voice == null) return;
        if (!state.voice.IsValid)
        {
            // 다른 곳에서 효과음을 모두 멈춰 이미 반환된 경우
            state.voice = null;
            return;
        }
        var source = state.voice.GetSource();
        source.volume = volume;
        source.pitch = pitch;
    }

    // 다 사라지면 색이 돌아오는 중이어도 바로 핸들을 돌려준다.
    private void FadeTravelSound(RushState state, float sinceArrival)
    {
        if (state.voice == null) return;
        float k = Mathf.Clamp01(sinceArrival / travelFadeOut);
        if (k >= 1f)
        {
            StopTravelSound(state);
            return;
        }
        SetTravelSound(state, travelVolume * (1f - k) * (1f - k), Mathf.Lerp(travelPeakPitch, travelArrivePitch, k));
    }

    private static void StopTravelSound(RushState state)
    {
        if (state.voice != null && state.voice.IsValid) state.voice.Stop();
        state.voice = null;
    }

    private void Capture(EnemyTeleportContext context, RushState state)
    {
        block ??= new MaterialPropertyBlock();
        foreach (var renderer in context.Renderers)
        {
            if (renderer == null) continue;
            var material = renderer.sharedMaterial;
            if (material == null || !material.HasProperty(EmissionColorId)) continue;
            bool hadBlock = renderer.HasPropertyBlock();
            block.Clear();
            if (hadBlock) renderer.GetPropertyBlock(block);
            bool hadEntry = block.HasVector(EmissionColorId);
            // 블록 값은 GPU로 가는 값(선형)이고, Material 값은 작업 색 공간 값이다. 계산은 모두 선형으로 한다.
            Color emission = hadEntry ? (Color)block.GetVector(EmissionColorId) : ToLinear(material.GetColor(EmissionColorId));
            state.glows.Add(new Glow { renderer = renderer, hadBlock = hadBlock, hadEntry = hadEntry, emission = emission, faded = Fade(emission) });
        }
    }

    // 밝기(선형 휘도)만 남긴 회색 쪽으로. 가장 밝은 채널이 원래의 minimumGlow 아래로 내려가지 않게 한다.
    private Color Fade(Color color)
    {
        float peak = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        float gray = Mathf.Max(.2126f * color.r + .7152f * color.g + .0722f * color.b, minimumGlow * peak);
        Color faded = Color.LerpUnclamped(new Color(gray, gray, gray, color.a), color, saturation) * brightness;
        faded.a = color.a;
        return faded;
    }

    private static Color ToLinear(Color color) => QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;

    // SetColor는 작업 색 공간 값을 받아 선형으로 바꿔 넣는다. 선형 값을 넣으려면 먼저 되돌려 준다.
    private static Color ToActive(Color linear) => QualitySettings.activeColorSpace == ColorSpace.Linear ? linear.gamma : linear;

    private static void SetAmount(RushState state, float amount)
    {
        amount = Mathf.Clamp01(amount);
        if (Mathf.Approximately(amount, state.amount)) return;
        state.amount = amount;
        foreach (var glow in state.glows)
        {
            var renderer = glow.renderer;
            if (renderer == null) continue;
            renderer.GetPropertyBlock(block);
            block.SetColor(EmissionColorId, ToActive(Color.LerpUnclamped(glow.emission, glow.faded, amount)));
            renderer.SetPropertyBlock(block);
        }
    }

    // 지금 블록에서 발광색 칸만 빼고(시작 때 있던 칸이면 원래 값으로) 되돌린다. 다른 칸(Sprite 그림·Animator가 쓰는 값)은 그대로 둔다.
    private static void Restore(RushState state)
    {
        scratch ??= new MaterialPropertyBlock();
        foreach (var glow in state.glows)
        {
            var renderer = glow.renderer;
            if (renderer == null) continue;
            renderer.GetPropertyBlock(block);
            CopyWithoutEmission(renderer.sharedMaterial, block, scratch);
            // 새 블록의 벡터 칸은 값 그대로 GPU로 간다(색 칸 변환 없음).
            if (glow.hadEntry) scratch.SetVector(EmissionColorId, glow.emission);
            renderer.SetPropertyBlock(!glow.hadBlock && scratch.isEmpty ? null : scratch);
        }
        state.glows.Clear();
        state.amount = 0f;
    }

    // 블록은 칸 하나만 지우는 기능이 없어, 셰이더 속성 중 발광색이 아닌 칸만 새 블록으로 옮긴다.
    private static void CopyWithoutEmission(Material material, MaterialPropertyBlock from, MaterialPropertyBlock to)
    {
        to.Clear();
        var shader = material != null ? material.shader : null;
        if (shader != null)
            for (int i = 0, count = shader.GetPropertyCount(); i < count; i++)
            {
                int id = shader.GetPropertyNameId(i);
                if (id == EmissionColorId) continue;
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color:
                    case ShaderPropertyType.Vector:
                        if (from.HasVector(id)) to.SetVector(id, from.GetVector(id));
                        break;
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        if (from.HasFloat(id)) to.SetFloat(id, from.GetFloat(id));
                        break;
                    case ShaderPropertyType.Texture:
                        if (from.HasTexture(id)) to.SetTexture(id, from.GetTexture(id));
                        break;
                    case ShaderPropertyType.Int:
                        if (from.HasInt(id)) to.SetInteger(id, from.GetInteger(id));
                        break;
                }
            }
        // Sprite 그림은 셰이더 속성 목록에 없어도 SpriteRenderer가 블록에 넣는다.
        if (from.HasTexture(MainTexId) && !to.HasTexture(MainTexId)) to.SetTexture(MainTexId, from.GetTexture(MainTexId));
    }

    private void PrepareTrails(EnemyTeleportContext context, RushState state)
    {
        if (trailMaterial == null || context.Anchors == null) return;
        bool created = false;
        for (int i = 0; i < context.Anchors.Count; i++)
        {
            var anchor = context.Anchors[i];
            if (anchor == null) continue;
            var child = anchor.Find(TrailName);
            var trail = child != null ? child.GetComponent<TrailRenderer>() : null;
            if (trail == null)
            {
                var go = new GameObject(TrailName) { layer = anchor.gameObject.layer };
                go.transform.SetParent(anchor, false);
                trail = go.AddComponent<TrailRenderer>();
                trail.emitting = false;
                trail.autodestruct = false;
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.alignment = LineAlignment.View;
                trail.textureMode = LineTextureMode.Stretch;
                trail.numCapVertices = 2;
                created = true;
            }
            float width = trailWidths != null && trailWidths.Length > 0 ? trailWidths[Mathf.Min(i, trailWidths.Length - 1)] : 1f;
            trail.sharedMaterial = trailMaterial;
            trail.time = trailTime;
            trail.minVertexDistance = trailMinVertexDistance;
            trail.widthCurve = trailWidthCurve;
            trail.widthMultiplier = width;
            trail.colorGradient = trailColor;
            trail.sortingLayerName = trailSortingLayer;
            trail.sortingOrder = trailSortingOrder;
            state.trails.Add(trail);
        }
        // 고정 단계 표시 보간(FixedMotionBody)이 새 Trail도 화면 자세로 그리게 다시 모은다.
        if (created && context.Controller.TryGetComponent<FixedMotionBody>(out var body)) body.RefreshGraphics();
    }

    private static Gradient DefaultTrailColor()
    {
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(new Color(.92f, .94f, .96f), 0f), new GradientColorKey(new Color(.62f, .64f, .68f), 1f) },
            new[] { new GradientAlphaKey(.6f, 0f), new GradientAlphaKey(.25f, .55f), new GradientAlphaKey(0f, 1f) });
        return gradient;
    }
}
