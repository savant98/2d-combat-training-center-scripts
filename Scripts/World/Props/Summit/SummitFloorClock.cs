using UnityEngine;

// 최종훈련(Summit) 층 경과 시간 기록(읽기 전용 표시용 — 훈련 기록 전광판 PropSummitScoreBoard가 읽는다).
// - DungeonManager에는 층 시작 시각을 공개하는 값이 없어서, 층 시작 때 시작 방에 함께 세워지는 출구 문(SummitExitGate Variant)의 자식에 이 컴포넌트를 두고
//   켜질 때 지금 층(DungeonManager.Floor)을 기록한다. 같은 층이면 처음 기록한 시각을 유지하고, 다른 층(새 층·다시 시작)이면 새로 시작한다.
// - 전광판도 켜질 때·갱신할 때 같은 기록을 부른다(출구 문이 없는 층에서는 전광판을 처음 본 시각부터 센다 — 그때는 '--:--' 대신 그 값).
// - 시간은 Time.time(일시 정지·시간 정지 동안 멈춘다). 게임 상태를 바꾸지 않는다.
[DisallowMultipleComponent]
public sealed class SummitFloorClock : MonoBehaviour
{
    private static object floorKey;
    private static float startedAt;

    // 프로젝트는 Play 진입 때 도메인을 다시 불러오지 않는다 — 지난 Play의 층 참조·시각을 Play 시작마다 비운다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        floorKey = null;
        startedAt = 0f;
    }

    private void OnEnable() => Note();

    /// <summary>지금 진행 중인 층을 기록한다(처음 보는 층이면 지금부터 센다). 층이 없으면 false.</summary>
    public static bool Note()
    {
        var host = DungeonFacilityHost.Current as DungeonManager;
        if (host == null || !host.HasFloor) return false;
        object key = host.Floor;
        if (!ReferenceEquals(key, floorKey))
        {
            floorKey = key;
            startedAt = Time.time;
        }
        return true;
    }

    /// <summary>지금 층의 경과 초(층이 없으면 −1).</summary>
    public static float Elapsed => Note() ? Mathf.Max(0f, Time.time - startedAt) : -1f;

    /// <summary>지금 운반 중인 샘플 수(샘플 목표가 아니거나 층이 없으면 0).</summary>
    public static int CarriedSamples
    {
        get
        {
            var host = DungeonFacilityHost.Current as DungeonManager;
            return host != null && host.HasFloor ? host.CarriedSamples : 0;
        }
    }
}
