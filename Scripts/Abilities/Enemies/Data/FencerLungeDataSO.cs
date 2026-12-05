using UnityEngine;

// Fencer 돌진 찌르기: 큰 검을 정면으로 눕히고 뒤로 당겨(준비, 예고선) → 고속으로 돌진하며 찌르고(실행)
// → 미끄러져 멈춘 뒤 자세를 푼다(회수). 벽이 있으면 칼끝이 벽에 닿는 자리에서 멈추고, 발판 끝에서는 떨어지지 않고 멈춘다.
// 판정은 칼끝 쪽 칼날 띠와 이번 프레임 이동분을 한 상자로 덮어, 한 번 돌진할 때 Player마다 한 번만 맞힌다.
// 물러나기 거리(backOffDistance)가 있으면(헤비 펜서 5차) 겨누기 전에 플레이어를 바라본 채 그 거리까지 뒤로 빠진다.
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

    [Header("Back Off (Windup)")]
    [Tooltip("겨누기 전에 플레이어를 바라본 채 뒤로 물러나 둘 거리(플레이어까지 수평, 칸)입니다(헤비 펜서 5차). 돌진 최대 사거리(maxReach - overshoot)보다 " +
             "멀리 물러나지 않고, 벽·발판 끝 앞에서 멈춥니다. 더 물러날 거리가 backOffMinDistance보다 짧으면(이미 충분히 멀면) 바로 겨눕니다. 0이면 끕니다(펜서·스카이 펜서).")]
    [Min(0f)] public float backOffDistance;
    [Min(0f)] public float backOffMinDistance = 1f;
    [Tooltip("물러나는 평균 속도(칸/초)입니다. 처음 빠르고 끝에서 느려집니다.")]
    [Min(1f)] public float backOffSpeed = 14f;
    [Tooltip("물러나기 시작할 때 코어에서 재생합니다(앞쪽 추진 분사).")]
    public FeedbackDataSO backOffFeedback;
    [Tooltip("겨누기 시작할 때(물러난 뒤) 재생합니다. 물러나기를 쓰는 적은 준비 시작 효과(windupFeedback) 대신 여기에 기 모으는 소리를 둡니다.")]
    public FeedbackDataSO aimFeedback;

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

    [Header("Wind Slash")]
    [Tooltip("돌진하는 동안 큰 검을 중심으로 공격 방향의 바람을 가르는 판정입니다(헤비 펜서 4차 — 칼날보다 조금 아래에 있는 Player도 맞습니다). " +
             "칼날 축에서 아래·위로 덮는 거리(칸)입니다. 둘 다 0이면 끕니다(펜서). 칼날 판정과 합쳐 Player를 한 번만 맞힙니다.")]
    [Min(0f)] public float windBelow;
    [Min(0f)] public float windAbove;
    [Tooltip("바람 판정이 칼끝 앞으로 더 뻗는 거리(칸)와 칼끝에서 뒤로 덮는 길이(칸 — 이번 프레임 이동분이 더해집니다)입니다.")]
    [Min(0f)] public float windAhead;
    [Min(0f)] public float windLength;

    [Header("Slide (Recover)")]
    [Tooltip("돌진 뒤 미끄러져 멈추는 시간(초)입니다.")]
    [Min(.01f)] public float slideTime = .16f;

    [Header("Feedback")]
    [Tooltip("돌진을 시작할 때 코어에서 재생합니다(뒤쪽 추진 분사).")]
    public FeedbackDataSO dashFeedback;
    [Tooltip("칼끝이 벽에 닿았을 때 닿은 자리에서 재생합니다.")]
    public FeedbackDataSO wallHitFeedback;
}
