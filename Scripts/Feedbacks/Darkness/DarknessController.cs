using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 화면 어둠 전환 관리(2026-12-08). 첫 Scene을 불러온 뒤 스스로 만들어지고(Scene·Prefab에 넣지 않는다) 실행 중에만
// Default 층 Global Volume(priority 10, 처음 weight 0)을 하나 만든다. 켜진 DarknessZone 중 priority가 가장 높은(같으면 나중에 켜진)
// Zone의 프로필을 그 Volume에 걸고 weight를 0 → 1로 올린다. Zone이 없으면 0으로 내리고, 다른 프로필로 바뀌면 0까지 내린 뒤 바꿔 올린다
// (프로필끼리 값을 섞지 않는다 — 시야 반경·ambient가 엉뚱한 중간값을 거치지 않게).
// - 전환 시간은 이긴 Zone의 blendTime(기본 0.4초, 실제 시간 — 일시정지 메뉴에서도 끝난다). 곡선은 smoothstep.
// - 어둠의 세기는 Volume weight가 DarknessVolume.intensity(기본 0)를 프로필 값까지 끌어올리는 것으로 정해진다.
// - Volume을 쓰는 동안 FloatingTextManager의 피해 숫자 Canvas를 어둠 뒤에 다시 그리도록 DarknessRenderer에 알린다.
// 기존 GlobalVolume(priority 0)·FeedbackPlayer가 바꾸는 Vignette·Bloom 등은 그대로 두고, 어둠 프로필에는 DarknessVolume만 넣는다.
[DefaultExecutionOrder(32000)]
public sealed class DarknessController : MonoBehaviour
{
    public const float VolumePriority = 10f;

    private static readonly List<DarknessZone> zones = new();
    private static DarknessController instance;
    private static int enableOrder;

    private Volume volume;
    private VolumeProfile current;
    private float progress;
    private float lastBlendTime = 0.4f;

    /// <summary>지금 어둠 Volume의 weight(0~1).</summary>
    public static float Weight => instance != null && instance.volume != null ? instance.volume.weight : 0f;

    /// <summary>지금 Volume에 걸린 프로필(전환 중이면 내려가는 중인 이전 프로필일 수 있다).</summary>
    public static VolumeProfile ActiveProfile => instance != null ? instance.current : null;

    /// <summary>지금 이긴 Zone(없으면 null).</summary>
    public static DarknessZone ActiveZone => instance != null ? instance.PickZone() : null;

    /// <summary>실행 중 만든 Global Volume(검증·디버그용, 값을 직접 바꾸지 않는다).</summary>
    public static Volume RuntimeVolume => instance != null ? instance.volume : null;

    /// <summary>켜진 Zone 수.</summary>
    public static int ZoneCount => zones.Count;

    /// <summary>어둠 Volume을 쓰는 중인가(켜져 있고 weight > 0). 아니면 화면 어둠 패스를 카메라에 넣지 않는다.</summary>
    public static bool IsApplying => instance != null && instance.volume != null && instance.volume.enabled && instance.volume.weight > 0f;

    // Domain Reload를 끈 Play 설정에서도 이전 Play의 Zone·인스턴스가 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        zones.Clear();
        instance = null;
        enableOrder = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (instance != null)
            return;

        var node = new GameObject("DarknessController");
        DontDestroyOnLoad(node);
        node.AddComponent<DarknessController>();
    }

    internal static void Register(DarknessZone zone)
    {
        if (zone == null)
            return;

        zone.EnableOrder = ++enableOrder;
        if (!zones.Contains(zone))
            zones.Add(zone);
    }

    internal static void Unregister(DarknessZone zone) => zones.Remove(zone);

    /// <summary>전환을 건너뛰고 지금 이긴 Zone 상태로 바로 맞춘다(방 전환 암전 중·검증용).</summary>
    public static void SnapNow()
    {
        if (instance == null)
            return;

        var target = instance.PickZone();
        instance.current = target != null ? target.Profile : null;
        if (target != null)
            instance.lastBlendTime = target.BlendTime;
        instance.progress = instance.current != null ? 1f : 0f;
        instance.Apply();
        DarknessRenderer.UpdateCanvasProtection(Weight > 0f);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        gameObject.layer = 0;
        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = VolumePriority;
        volume.weight = 0f;
        volume.enabled = false;
    }

    private void OnEnable()
    {
        if (instance == this)
            DarknessRenderer.SetActive(true);
    }

    private void OnDisable()
    {
        if (instance != this)
            return;

        DarknessRenderer.SetActive(false);
        DarknessRenderer.RestoreCanvases();
    }

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }

    private void LateUpdate()
    {
        Step(Time.unscaledDeltaTime);
        DarknessRenderer.UpdateCanvasProtection(volume != null && volume.weight > 0f);
    }

    private void Step(float dt)
    {
        if (volume == null)
            return;

        var targetZone = PickZone();
        var target = targetZone != null ? targetZone.Profile : null;
        if (targetZone != null)
            lastBlendTime = targetZone.BlendTime;

        float delta = lastBlendTime > 0f ? dt / lastBlendTime : 1f;
        if (target != current)
        {
            // 다른 프로필(또는 없음)로 바뀐다: 지금 프로필을 0까지 내린 다음 바꾼다.
            progress = current != null ? Mathf.Max(0f, progress - delta) : 0f;
            if (progress <= 0f)
            {
                current = target;
                progress = 0f;
            }
        }
        else if (current != null)
        {
            progress = Mathf.Min(1f, progress + delta);
        }

        Apply();
    }

    private void Apply()
    {
        if (volume == null)
            return;

        if (volume.sharedProfile != current)
            volume.sharedProfile = current;

        float t = Mathf.Clamp01(progress);
        volume.weight = current != null ? t * t * (3f - 2f * t) : 0f;
        volume.enabled = current != null;
    }

    private DarknessZone PickZone()
    {
        DarknessZone best = null;
        for (int i = zones.Count - 1; i >= 0; i--)
        {
            var zone = zones[i];
            if (zone == null)
            {
                zones.RemoveAt(i);
                continue;
            }

            if (!zone.isActiveAndEnabled || zone.Profile == null)
                continue;

            if (best == null || zone.Priority > best.Priority
                || (zone.Priority == best.Priority && zone.EnableOrder > best.EnableOrder))
                best = zone;
        }

        return best;
    }
}
