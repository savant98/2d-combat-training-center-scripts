using UnityEngine;

// 파이오니어 슬래그 포격: 굴뚝을 달구고(준비) → 슬래그 탄을 굴뚝에서 거의 수직 위로 차례로 쏘아 올려(실행) → 식힌다(회수).
// 탄은 높이 솟았다가 중력을 받아 플레이어 둘레로 흩뿌려지듯 떨어진다. 쏘는 순간 착지점을 바닥에 예고하고, 지형에 닿으면 원형으로 폭발한다.
// 2026-11-30 5차 사용자 요청: "영상의 튕기는 대포는 필요 없고, 지금처럼 대포를 쏘되 수직 위로 쏘아 흩뿌려지게. 기본적으로 Player 쪽으로 오지만
//   유도탄이 아니라 자연스럽게 중력을 받고 파편이 날아가는 느낌" — 착지점까지 걸리는 시간을 정해 두던 방식 대신, 꼭대기 높이(apexHeight)를 정해
//   쏘는 순간의 초기 속도(대부분 위쪽)만 계산하고 나머지는 중력이 맡는다. 탄마다 꼭대기·착지점을 조금씩 다르게 해 흩뿌려진다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Slag Mortar")]
public class PioneerSlagMortarDataSO : EnemyAbilityDataSO
{
    [Header("Volley")]
    public PioneerSlagShell shellPrefab;
    [Tooltip("플레이어 위치 기준 착지점의 가로 간격(칸)입니다. 개수만큼 이 순서로 쏩니다.")]
    public float[] targetOffsets = { 0f, -2.6f, 2.6f };
    [Min(.02f)] public float launchInterval = .24f;
    [Tooltip("탄이 솟는 꼭대기 높이(굴뚝 출구 기준, 칸)입니다. 천장이 낮으면 천장 아래로 줄인다.")]
    [Min(1f)] public float apexHeight = 9f;
    [Tooltip("탄마다 꼭대기 높이를 이만큼(칸) 안에서 다르게 해 떨어지는 때가 흩어진다.")]
    [Min(0f)] public float apexVariation = 1.4f;
    [Tooltip("착지점을 탄마다 이만큼(칸) 안에서 흩뜨린다(정해진 순서 — 전역 난수 없음).")]
    [Min(0f)] public float landingScatter = .7f;
    [Tooltip("꼭대기와 천장 사이에 남길 여유(칸)입니다.")]
    [Min(0f)] public float ceilingMargin = 1f;
    [Min(1f)] public float shellGravity = 34f;
    [Tooltip("수직 발사(2026-12-01): 꼭대기까지 오르는 시간 중 이 비율 동안은 가로로 움직이지 않고 곧게 솟는다. 그 뒤 착지점으로 부드럽게 휘어 내려온다. 0이면 예전처럼 비스듬히 한 번에 쏜다.")]
    [Range(0f, 1f)] public float verticalPortion;
    [Tooltip("보스 몸 위에 떨어지지 않게 루트에서 떼어 둘 최소 가로 거리(칸)입니다.")]
    [Min(0f)] public float minDistanceFromBody = 3.6f;
    [Min(.1f)] public float explosionRadius = 1.4f;
    public WeaponBaseSO.DamageInfo shellDamageInfo = new() { damage = 20f };
    [Tooltip("쏠 때마다 차체 앞이 들리는 반동 각도(도)입니다.")]
    public float recoilDegrees = 1.2f;
    [Tooltip("쏠 때마다 굴뚝에서 한꺼번에 내보내는 연기 입자 수입니다.")]
    [Min(0)] public int smokePuff = 6;

    [Header("Feedback")]
    [Tooltip("탄을 쏠 때 굴뚝 끝에서 재생합니다.")]
    public FeedbackDataSO fireFeedback;
    [Tooltip("탄이 폭발할 때 재생합니다.")]
    public FeedbackDataSO explosionFeedback;
}
