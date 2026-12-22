using UnityEngine;

/// <summary>
/// 고속 이동으로 공격 거리를 맞추는 패턴 데이터(Supervisor 접근·후퇴, 2026-12-21 적 검수 SV-fight).
/// 이동 연출은 그 적의 순간이동 연출(EnemyTeleporter style — Supervisor는 고속 이동)을 그대로 쓴다.
/// 일반 가중치 선택에는 참가하지 않고 공격 거리 규칙(AttackRangeRuleSO)이 부른다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/Ability Data/Rush Reposition")]
public sealed class RushRepositionDataSO : EnemyAbilityDataSO
{
    public enum Direction { Advance, Retreat }

    [Header("거리")]
    [Tooltip("Advance = 플레이어 쪽으로 다가감, Retreat = 플레이어에게서 물러남")]
    public Direction direction = Direction.Advance;
    [Tooltip("이동 뒤 플레이어와의 수평 거리(칸)")]
    [Min(0f)] public float desiredDistanceX = 3f;
    [Tooltip("이보다 짧게 움직여야 하면 이동하지 않는다(칸)")]
    [Min(0f)] public float minTravelX = 1f;
    [Tooltip("한 번에 움직이는 최대 거리(칸)")]
    [Min(0f)] public float maxTravelX = 12f;
    [Tooltip("벽 앞에서 몸 중심과 벽 사이에 남길 거리(칸) — 칼날 같은 바깥 부품이 벽에 묻히지 않을 만큼")]
    [Min(0f)] public float wallMargin = 2f;
    [Tooltip("벽을 찾는 광선 높이(루트 기준, 칸) — 몸 중심 높이로 둔다(루트가 몸 바닥보다 낮으면 광선이 바닥 안에서 시작한다)")]
    public float probeOffsetY;

    [Header("순간이동 연출에 넘길 멈춤")]
    [Tooltip("출발 전 멈춤(초) — 순간이동 연출의 사라짐 대기")]
    [Min(0f)] public float departPause = .03f;
    [Tooltip("도착 뒤 멈춤(초) — 순간이동 연출의 나타남 대기")]
    [Min(0f)] public float arrivePause = .03f;
    [Tooltip("이동이 끝나지 않을 때 실행 단계를 끊는 시간(초)")]
    [Min(.1f)] public float executeTimeout = 1.5f;
}
