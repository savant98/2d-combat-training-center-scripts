using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// 광차 방 넘기기 연출(2026-12-08 광차 P2 2단계). 탑승한 광차가 열린 출입구 포트(터널)로 들어가는 동안 화면을 덮고 → 방을 바꾼 뒤 광차와 탑승자를
/// 도착 출입구 포트 안쪽으로 옮기고 → 터널 속을 지나 → 화면을 걷으며 광차가 다음 방으로 달려 나온다.
/// 진행 로직은 MineCartFleet.RideThrough에 있고, 이 에셋은 시간·화면 요소·소리만 갖는다.
/// 던전 설정(DungeonWaveSettings.cartPassage — 예: Assets/Data/Dungeon/Passages/MineCartPassage, 폐광 갱도 화면)을 던전 관리자가 실행 중 사본으로 만들어 쓰고,
/// 설정이 비면 기본값(관 속 화면)으로 하나 만들어 쓴다(2026-12-09 폐광 2차 R4c).
/// </summary>
/// <remarks>
/// 위치는 기존 순간이동 경로(MineCart.WarpTo — 방 교체 순간 한 번, FacilityRide.RelocateFeet → WavePlayerStart.Relocate)로만 바꾼다.
/// 바깥에서 끊기면(패배·던전 정리) DungeonManager가 남은 순서를 Dispose해 finally(탑승 잠금 해제·보호 구속 해제·화면 걷기)를 실행한다.
/// 실행 중에는 사본에 fleet(광차 관리자)·화면 요소를 붙이므로 원본 에셋은 바뀌지 않는다.
/// </remarks>
[CreateAssetMenu(menuName = "Training/Dungeon Passage/Mine Cart", fileName = "MineCartPassage")]
public sealed class MineCartPassageEffectSO : DungeonPassageEffectSO
{
    [Header("화면")]
    [Tooltip("터널 화면 요소(DungeonPassageOverlay). 비면 DungeonRulesSO.passageOverlayPrefab.")]
    public GameObject overlayPrefab;
    [Tooltip("광차가 터널로 들어가는 동안 화면을 다 덮는 시간(초). 광차 기록은 포트까지 이 시간만큼 남았을 때 시작한다.")]
    [Min(.02f)] public float coverDuration = .15f;
    [Tooltip("다 덮은 뒤 광차가 터널 진입 자리에 서기를 기다리는 최대 시간(초). 넘기면(다른 갈래·공중) 넘기기를 거둔다.")]
    [Min(.1f)] public float transitLimit = 1.2f;
    [Tooltip("다 덮인 채 터널 속을 지나는 시간(초).")]
    [Min(0f)] public float travelDuration = .35f;
    [Tooltip("화면을 걷는 시간(초). 걷기 시작할 때 광차가 도착 출입구에서 출발한다.")]
    [Min(.02f)] public float revealDuration = .18f;

    [Header("도착")]
    [Tooltip("도착 출입구에서 이어 달리는 최저 속도(칸/초).")]
    [Min(0f)] public float minArrivalSpeed = 6f;

    [Header("소리(비면 DungeonRulesSO 관 통과 소리)")]
    public FeedbackDataSO enterFeedback;
    public FeedbackDataSO exitFeedback;

    [NonSerialized] internal MineCartFleet fleet;
    [NonSerialized] private DungeonPassageOverlay overlay;

    public override IEnumerator Play(DungeonPassageContext context)
        => fleet != null ? fleet.RideThrough(context, this) : Cancel(context);

    private static IEnumerator Cancel(DungeonPassageContext context)
    {
        if (context != null) context.Cancelled = true;
        yield break;
    }

    /// <summary>화면 요소(한 번 만들어 재사용). 없으면 null.</summary>
    internal DungeonPassageOverlay Overlay(DungeonRulesSO rules)
    {
        if (overlay != null) return overlay;
        var prefab = overlayPrefab != null ? overlayPrefab : rules != null ? rules.passageOverlayPrefab : null;
        var instance = DungeonUiPlacement.Instantiate(prefab, DungeonUiPlacement.Slot.BeforeFade);
        if (instance == null) return null;
        if (!instance.TryGetComponent(out overlay))
        {
            Destroy(instance);
            overlay = null;
            return null;
        }
        overlay.Hide();
        return overlay;
    }

    private void OnDestroy()
    {
        if (overlay != null) Destroy(overlay.gameObject);
        overlay = null;
        fleet = null;
    }
}
