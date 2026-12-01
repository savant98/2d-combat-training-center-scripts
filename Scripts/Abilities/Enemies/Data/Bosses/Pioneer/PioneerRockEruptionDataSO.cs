using UnityEngine;

// 파이오니어 드릴 분출(2026-11-29 다시 만듦 — 사용자 요청).
// 자리 잡기(준비 앞부분): Stomper가 지뢰 전에 점프로 자리를 잡듯, 플레이어 거리와 드릴 방향을 보고
//   앞·가까우면 후진 대시, 뒤·가까우면 전진 대시로 벌린 뒤 회전대로 돌고, 뒤·멀면 돌기만, 앞·멀면 바로 판다. 대시 제동이 드릴 꺾기로 이어진다.
// 굴착(준비 뒷부분): 드릴을 경첩에서 아래로 꺾어 바닥에 꽂고 램을 뻗어 땅을 뚫는다(바닥 아래는 굴착 Mask).
// 분출(실행): 드릴이 박힌 자리 앞에서부터 보스 드릴 모양 가시가 아래에서 위로 폭발하듯 빠르게 차례로 솟아 벽까지 나아간다.
//   가시마다 세로 예고선·바닥 균열로 짧게 예고하고, 솟는 순간 위로 터지는 폭발(불기둥·모래·돌)이 난다. 솟은 가시는 모터 OverlapAttackBox로 판정한다.
// 2026-11-30 사용자 요청 "드릴 위치가 맵의 크레인 위치까지 오도록": 방에 크레인(ZipCraneBase)이 있으면 가시가 크레인 매달림 높이까지 솟는다
//   (매달린 Player 몸을 덮는 높이, 천장 아래로). 드릴 머리 아래 마디진 유압 램 기둥이 따라 나온다. 크레인이 없는 방은 spikeHeight를 쓴다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Rock Eruption")]
public class PioneerRockEruptionDataSO : EnemyAbilityDataSO
{
    [Header("Reposition (자리 잡기)")]
    [Tooltip("드릴 끝 앞에 이만큼(칸) 여유가 있어야 바로 팝니다. 루트에서 플레이어까지 거리 기준입니다.")]
    [Min(0f)] public float minimumDistance = 12.5f;
    [Tooltip("자리 잡기로 벌리려는 목표 거리(칸)입니다.")]
    [Min(0f)] public float desiredDistance = 15.5f;
    [Tooltip("자리 잡기 대시의 최대 거리(칸)입니다.")]
    [Min(0f)] public float maxRepositionDistance = 11f;
    [Tooltip("이보다 짧게 벌려야 하면 대시하지 않습니다(칸).")]
    [Min(0f)] public float minRepositionDistance = 1.5f;
    [Tooltip("자리 잡기 대시의 기준 시간(초)입니다. 평균 속도 = 거리 / 시간.")]
    [Min(.05f)] public float repositionDuration = .4f;
    public AnimationCurve repositionCurve = new(new Keyframe(0f, 1f), new Keyframe(.55f, .85f), new Keyframe(1f, 0f));
    [Range(0f, 1f)] public float repositionMinimumSpeed = .08f;
    [Tooltip("벽에서 남길 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .8f;
    [Tooltip("자리 잡기에서 회전대로 돌 때의 배속입니다(1 = 기본 1.06초).")]
    [Min(.25f)] public float turnSpeed = 1.45f;
    [Tooltip("대시가 이 진행률을 넘으면 드릴을 꺾기 시작합니다(제동이 굴착으로 이어짐).")]
    [Range(0f, 1f)] public float boreBlendStart = .55f;
    [Min(.02f)] public float skidInterval = .05f;

    [Header("Bore")]
    [Tooltip("드릴을 꺾는 각도(도, 음수 = 아래)입니다.")]
    public float drillDownAngle = -27f;
    [Tooltip("드릴을 꺾는 시간(초)입니다.")]
    [Min(.05f)] public float swingTime = .16f;
    [Tooltip("드릴을 꺾은 뒤 땅을 뚫는 시간(초)입니다.")]
    [Min(.05f)] public float boreTime = .22f;
    [Tooltip("앞을 숙이는 각도(도)입니다.")]
    public float noseDownPitch = -3f;
    [Tooltip("드릴 축이 땅속으로 뻗는 길이(칸)입니다.")]
    [Min(0f)] public float boreExtension = .5f;
    [Min(0f)] public float boreSpin = 16f;
    [Min(.02f)] public float boreDustInterval = .08f;

    [Header("Drill Spikes")]
    public PioneerDrillSpike spikePrefab;
    [Tooltip("첫 가시가 드릴이 박힌 자리에서 앞으로 떨어진 거리(칸)입니다.")]
    [Min(0f)] public float firstSpikeOffset = 1.3f;
    [Min(.3f)] public float spikeSpacing = 1.5f;
    [Tooltip("다음 가시 예고가 시작되는 간격(초)입니다. 간격/시간이 진행 속도입니다(1.5/0.045 ≈ 33칸/초).")]
    [Min(.01f)] public float spikeInterval = .045f;
    [Min(1)] public int maxSpikes = 22;
    [Tooltip("솟을 자리를 예고하는 시간(초)입니다. 바닥 균열이 달아오르고 가시 폭의 빛 기둥이 깜빡이며, 드릴 끝이 바닥 위로 나와 떨며 흙을 튀긴다(2026-11-30 5차 — 솟는 자리를 더 잘 보이게).")]
    [Min(.05f)] public float spikeWarningTime = .55f;
    [Tooltip("땅을 뚫고 솟는 시간(초)입니다. 매우 빠르게 둡니다.")]
    [Min(.01f)] public float spikeRiseTime = .05f;
    [Min(0f)] public float spikeHoldTime = .24f;
    [Min(.01f)] public float spikeSinkTime = .18f;
    [Tooltip("크레인이 없는 방에서 솟은 가시 높이(칸)입니다. 2단 점프로 넘을 수 있게 둡니다.")]
    [Min(.2f)] public float spikeHeight = 2.6f;
    [Tooltip("켜면 가시 줄 근처(craneSearchRange 안)에 크레인이 있을 때 크레인 매달림 높이까지 솟습니다.")]
    public bool reachCraneHeight = true;
    [Tooltip("크레인 매달림 발 위치에서 더 올리는 높이(칸). 매달린 Player 몸(1.5칸)을 덮게 둡니다.")]
    [Min(0f)] public float craneReachMargin = 1.5f;
    [Tooltip("가시 줄(첫 가시 ~ 마지막 가시)에서 가로로 이만큼(칸) 안의 크레인만 봅니다(다른 방 크레인 제외).")]
    [Min(0f)] public float craneSearchRange = 12f;
    [Tooltip("가시 끝과 천장 사이에 남길 여유(칸)입니다.")]
    [Min(0f)] public float ceilingMargin = .3f;
    [Tooltip("가시 판정 폭(칸)입니다.")]
    [Min(.1f)] public float spikeWidth = .95f;
    [Tooltip("판정 상자를 표시보다 안쪽으로 줄이는 양(칸)입니다.")]
    [Min(0f)] public float spikeHitInset = .1f;
    [Tooltip("솟기 시작한 뒤 피해를 주는 시간(초)입니다.")]
    [Min(0f)] public float spikeDamageWindow = .2f;
    public WeaponBaseSO.DamageInfo spikeDamageInfo = new() { damage = 20f };
    [Tooltip("폭발 소리를 이 가시 수마다 한 번 냅니다(나머지는 소리 없는 폭발).")]
    [Min(1)] public int blastSoundEvery = 2;

    [Header("Feedback")]
    [Tooltip("자리 잡기 대시를 시작할 때 재생합니다.")]
    public FeedbackDataSO repositionLaunchFeedback;
    [Tooltip("자리 잡기 대시 동안 바퀴 접지점에서 재생합니다.")]
    public FeedbackDataSO skidFeedback;
    [Tooltip("드릴이 바닥을 뚫는 동안 boreDustInterval마다 박힌 자리에서 재생합니다.")]
    public FeedbackDataSO boreFeedback;
    [Tooltip("가시 자리마다 예고를 시작할 때 바닥에서 재생합니다(드릴 끝이 나오며 흙이 튀는 작은 분출, 2026-11-30 5차).")]
    public FeedbackDataSO spikeWarningFeedback;
    [Tooltip("가시가 솟는 순간 가시 밑에서 재생합니다(소리 포함, blastSoundEvery마다).")]
    public FeedbackDataSO spikeBlastFeedback;
    [Tooltip("소리 없는 가시 폭발입니다.")]
    public FeedbackDataSO spikeBlastQuietFeedback;
    [Tooltip("첫 가시가 솟는 순간 한 번 더 재생하는 큰 분출음·진동입니다(2026-12-01 사용자 \"드릴 소환 소리가 잘 안 들린다\" — 가시마다 나는 짧은 폭발음과 따로 겹쳐 시작을 크게 알린다).")]
    public FeedbackDataSO spikeOnsetFeedback;
    [Tooltip("가시가 바닥 높이보다 크게(크레인 높이까지) 솟을 때 가시를 따라 위로 치솟는 먼지·불꽃 기둥입니다(가시 밑에서 재생).")]
    public FeedbackDataSO spikeColumnFeedback;
    [Tooltip("가시 끝이 꼭대기에 닿는 순간 끝에서 재생합니다(작은 불꽃·파편).")]
    public FeedbackDataSO spikeTipFeedback;
    [Tooltip("드릴을 뽑을 때 재생합니다.")]
    public FeedbackDataSO pullOutFeedback;
}
