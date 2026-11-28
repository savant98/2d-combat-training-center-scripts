using UnityEngine;

// 파이오니어 슬래그 포격: 굴뚝을 달구고(준비) → 플레이어 주변 착지점으로 슬래그 탄을 높은 포물선으로 차례로 쏘고(실행) → 식힌다(회수).
// 탄은 쏘는 순간 착지점을 바닥에 예고하고, 바닥·벽에 닿거나 플레이어에 맞으면 원형으로 폭발한다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Slag Mortar")]
public class PioneerSlagMortarDataSO : EnemyAbilityDataSO
{
    [Header("Volley")]
    public PioneerSlagShell shellPrefab;
    [Tooltip("플레이어 위치 기준 착지점의 가로 간격(칸)입니다. 개수만큼 이 순서로 쏩니다.")]
    public float[] targetOffsets = { 0f, -2.6f, 2.6f };
    [Min(.02f)] public float launchInterval = .24f;
    [Tooltip("탄이 착지점까지 날아가는 시간(초)입니다.")]
    [Min(.3f)] public float flightTime = 1.05f;
    [Min(1f)] public float shellGravity = 26f;
    [Tooltip("보스 몸 위에 떨어지지 않게 루트에서 떼어 둘 최소 가로 거리(칸)입니다.")]
    [Min(0f)] public float minDistanceFromBody = 3.6f;
    [Min(.1f)] public float explosionRadius = 1.4f;
    public WeaponBaseSO.DamageInfo shellDamageInfo = new() { damage = 20f };
    [Tooltip("쏠 때마다 차체 앞이 들리는 반동 각도(도)입니다.")]
    public float recoilDegrees = 2.2f;
    [Tooltip("쏠 때마다 굴뚝에서 한꺼번에 내보내는 연기 입자 수입니다.")]
    [Min(0)] public int smokePuff = 6;

    [Header("Feedback")]
    [Tooltip("탄을 쏠 때 굴뚝 끝에서 재생합니다.")]
    public FeedbackDataSO fireFeedback;
    [Tooltip("탄이 폭발할 때 재생합니다.")]
    public FeedbackDataSO explosionFeedback;
}
