using UnityEngine;

// SkyFencer 급강하 돌진 찌르기(대각선): 플레이어 쪽(수평 기준 아래 maxDownAngle·위 maxUpAngle 안)으로 칼끝을 겨누고 몸을 그 방향으로 기울여 당긴 뒤(준비, 예고선)
// → 지상 펜서와 같은 속도(27칸/초, 2026-12-02 사용자 요청)·더 긴 거리로 그 방향으로 날며 찌르고(실행) → 미끄러져 멈춘 뒤 칼을 내린다(회수).
// 겨눔 동안은 플레이어를 따라 방향을 고치고, 겨눔이 끝나면 방향·거리를 고정한다. 몸·칼끝이 지형에 닿기 전까지로 거리를 줄이고, 칼끝이 닿으면 불꽃을 낸다.
// 판정은 칼끝 쪽 칼날 띠와 이번 프레임 전진분을 한 상자로 덮어, 한 번 돌진할 때 Player마다 한 번만 맞힌다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Lunge")]
public class SkyFencerLungeDataSO : EnemyAbilityDataSO
{
    [Header("Aim (Windup)")]
    [Tooltip("겨눔 시간(초)입니다. 이 동안 플레이어를 따라 방향을 고치고, 끝나면 방향·거리를 고정하고 예고선을 그립니다.")]
    [Min(.05f)] public float aimTime = .3f;
    [Tooltip("겨누는 높이각 한계(도, 수평 기준): 아래로 maxDownAngle, 위로 maxUpAngle까지입니다.")]
    [Range(0f, 89f)] public float maxDownAngle = 70f;
    [Range(0f, 89f)] public float maxUpAngle = 45f;
    [Tooltip("플레이어 위치에 더해 겨누는 높이(칸)입니다.")]
    public float aimHeight;
    [Tooltip("돌진 방향으로 몸을 기울이는 비율(높이각 × 비율, 도)과 최대 기울기(도)입니다.")]
    [Range(0f, 1f)] public float pitchScale = .5f;
    [Min(0f)] public float maxPitch = 30f;
    [Tooltip("돌진 전에 몸을 돌진 반대 방향으로 당기는 거리(칸)입니다.")]
    [Min(0f)] public float pullBack = .45f;
    [Tooltip("발사 직전 칼끝이 떨리는 각도(도)와 시작 시각(준비 끝 기준 남은 초)입니다.")]
    [Min(0f)] public float trembleDegrees = 1.5f;
    [Min(0f)] public float trembleLead = .2f;

    [Header("Preview Line")]
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .5f;
    public Color previewColor = new(1f, .05f, .05f, 1f);
    public LayerMask previewBlockMask = 64;

    [Header("Dash (Execute)")]
    [Tooltip("돌진 속도(칸/초, 지상 펜서와 같은 27)와 최고 속도까지 오르는 시간(초)입니다.")]
    [Min(1f)] public float lungeSpeed = 27f;
    [Min(0f)] public float accelTime = .04f;
    [Tooltip("돌진 거리 = 손에서 플레이어까지 거리 + overshoot를 minReach~maxReach(칸, 지상 펜서 9.5보다 김)로 제한합니다.")]
    [Min(0f)] public float overshoot = 1.5f;
    [Min(0f)] public float minReach = 3f;
    [Min(0f)] public float maxReach = 13f;
    [Tooltip("지형 앞에서 칼끝·몸이 남겨 두는 거리(칸)입니다.")]
    [Min(0f)] public float wallTipMargin = .05f;
    [Min(0f)] public float bodyMargin = .1f;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo lungeDamageInfo = new() { damage = 25f };
    [Tooltip("칼끝에서 뒤로 판정할 칼날 길이(칸)와 두께(칸)입니다.")]
    [Min(.1f)] public float hitLength = 1.7f;
    [Min(.05f)] public float hitThickness = .7f;

    [Header("Slide (Recover)")]
    [Tooltip("돌진 뒤 미끄러져 멈추는 시간(초)입니다.")]
    [Min(.01f)] public float slideTime = .2f;

    [Header("Feedback")]
    [Tooltip("돌진을 시작할 때 코어에서 재생합니다(뒤쪽 추진 분사).")]
    public FeedbackDataSO dashFeedback;
    [Tooltip("칼끝이 바닥·벽에 닿았을 때 닿은 자리에서 재생합니다.")]
    public FeedbackDataSO wallHitFeedback;
}
