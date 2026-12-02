using UnityEngine;

// Fencer 돌진 찌르기: 큰 검을 정면으로 눕히고 뒤로 당겨(준비, 예고선) → 고속으로 돌진하며 찌르고(실행)
// → 미끄러져 멈춘 뒤 자세를 푼다(회수). 벽이 있으면 칼끝이 벽에 닿는 자리에서 멈추고, 발판 끝에서는 떨어지지 않고 멈춘다.
// 판정은 칼끝 쪽 칼날 띠와 이번 프레임 이동분을 한 상자로 덮어, 한 번 돌진할 때 Player마다 한 번만 맞힌다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Lunge")]
public class FencerLungeDataSO : EnemyAbilityDataSO
{
    [Header("Aim (Windup)")]
    [Tooltip("칼끝을 겨누는 각도(도). -90 = 정면입니다.")]
    public float aimAngle = -90f;
    [Tooltip("겨눔·정렬을 마치는 시간(초)입니다. 이때 예고선이 나타납니다.")]
    [Min(.05f)] public float aimTime = .28f;
    [Tooltip("돌진 전에 몸을 뒤로 당기는 거리(칸)입니다.")]
    [Min(0f)] public float pullBack = .4f;
    [Tooltip("발사 직전 칼끝이 떨리는 각도(도)와 시작 시각(준비 끝 기준 남은 초)입니다.")]
    [Min(0f)] public float trembleDegrees = 1.5f;
    [Min(0f)] public float trembleLead = .2f;

    [Header("Preview Line")]
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .5f;
    public Color previewColor = new(1f, .05f, .05f, 1f);
    public LayerMask previewBlockMask = 64;

    [Header("Dash (Execute)")]
    [Tooltip("돌진 속도(칸/초)와 최고 속도까지 오르는 시간(초)입니다.")]
    [Min(1f)] public float lungeSpeed = 27f;
    [Min(0f)] public float accelTime = .04f;
    [Tooltip("돌진 거리 = 플레이어까지 거리 + overshoot를 minReach~maxReach(칸)로 제한합니다.")]
    [Min(0f)] public float overshoot = 1.5f;
    [Min(0f)] public float minReach = 3f;
    [Min(0f)] public float maxReach = 9.5f;
    [Tooltip("벽 앞에서 칼끝이 남겨 두는 거리(칸)입니다.")]
    [Min(0f)] public float wallTipMargin = .05f;
    [Tooltip("경로의 바닥을 확인하는 간격(칸)입니다. 바닥이 끊기는 자리 앞에서 멈춥니다.")]
    [Min(.1f)] public float floorProbeStep = .4f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo lungeDamageInfo = new() { damage = 25f };
    [Tooltip("칼끝에서 뒤로 판정할 칼날 길이(칸)와 두께(칸)입니다.")]
    [Min(.1f)] public float hitLength = 1.7f;
    [Min(.05f)] public float hitThickness = .7f;

    [Header("Slide (Recover)")]
    [Tooltip("돌진 뒤 미끄러져 멈추는 시간(초)입니다.")]
    [Min(.01f)] public float slideTime = .16f;

    [Header("Feedback")]
    [Tooltip("돌진을 시작할 때 코어에서 재생합니다(뒤쪽 추진 분사).")]
    public FeedbackDataSO dashFeedback;
    [Tooltip("칼끝이 벽에 닿았을 때 닿은 자리에서 재생합니다.")]
    public FeedbackDataSO wallHitFeedback;
}
