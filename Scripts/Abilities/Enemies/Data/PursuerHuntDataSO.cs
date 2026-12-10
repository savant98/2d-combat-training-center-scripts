using UnityEngine;

// 추적자(Pursuer) 추격: 감지 거리 없이 처음부터 플레이어를 쫓는다. 몸통은 비행 길찾기(FlyingAbility의 도착·흔들림·장애물 회피 조향)로 움직이고,
// 다리는 거미 리그(SpiderRig)가 표면을 짚는 절차 애니메이션으로 그린다. 목표는 플레이어 근처 표면 위에 두고, 표면에서 멀어지면 붙는 쪽으로 조향을 더한다.
// 최고 속도 = 플레이어 이동 속도 × 비율. 평상은 위의 playerSpeedRatio(0.92 — 달리면 조금씩 벌어진다),
// 광폭(운반 중인 샘플 1~3개)은 berserkSpeedRatio + (단계 - 1) × berserkSpeedPerExtraSample(1.05·1.10·1.15 — 도망쳐도 따라붙는다).
// 검사 간격마다 공격 예약(잡기 돌진 → 톱날 찌르기 → 천장 낙하 순서)을 확인한다.
// 추적자는 파괴되지 않는 대신 짧은 시간에 큰 피해가 쌓이면 경직한다. 경직 수치(PursuerHealth가 읽음)와
// 빠른 돌아서기의 시간·감속(SpiderRig·SpiderTurnBrake가 읽음)도 이 SO에 두어 Enemy Tool에서 함께 편집한다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pursuer Hunt")]
public class PursuerHuntDataSO : FlyingAbilityDataSO
{
    [Header("Berserk Speed")]
    [Tooltip("광폭 1단계(샘플 1개)의 최고 속도 비율(플레이어 이동 속도 × 비율)입니다. 평상 비율은 위의 playerSpeedRatio입니다.")]
    [Min(0f)] public float berserkSpeedRatio = 1.05f;
    [Tooltip("광폭 단계가 1 오를 때마다(샘플 1개 더) 더하는 속도 비율입니다.")]
    [Min(0f)] public float berserkSpeedPerExtraSample = .05f;

    [Header("Chase")]
    [Tooltip("플레이어 위치에 더해 쫓는 높이(칸)입니다. 몸이 바닥에 끌리지 않게 플레이어보다 조금 높이 뜹니다.")]
    public float aimHeight = .6f;
    [Tooltip("플레이어에게서 이 거리(칸)만큼 떨어진 자리를 목표로 삼아 몸으로 플레이어를 덮지 않습니다(잡기는 돌진이 맡는다).")]
    [Min(0f)] public float holdDistance = 2f;
    [Tooltip("공격 예약(잡기 돌진·톱날 찌르기·천장 낙하)의 가능 여부(사거리·쿨타임·길 열림)를 확인하는 간격(초)입니다.")]
    [Min(.02f)] public float lungeCheckInterval = .1f;

    [Header("Surface")]
    [Tooltip("추격 목표를 붙일 표면을 찾는 거리(칸)입니다. 플레이어 조준점에서 이 거리 안의 가장 가까운 표면 위(몸 높이)를 목표로 삼습니다.")]
    [Min(0f)] public float surfaceSearch = 3f;
    [Tooltip("표면 찾기·표면 붙기 질의 간격(초)입니다. 결과는 다음 질의까지 그대로 씁니다.")]
    [Min(.02f)] public float surfaceCheckInterval = .1f;
    [Tooltip("몸 가까이(몸 높이 + 0.5칸 안)에 표면이 없을 때 가장 가까운 표면 쪽으로 더하는 조향 비율(0~1)입니다. 크면 공중을 가로지르지 않고 벽·천장을 탑니다.")]
    [Range(0f, 1f)] public float surfaceAdhesion = .6f;

    [Header("Facing")]
    [Tooltip("플레이어가 이 거리(칸) 안이면 경로 대신 플레이어 쪽을 기준으로 돌아섭니다.")]
    [Min(0f)] public float facePlayerDistance = 3f;
    [Tooltip("가까운 플레이어 쪽으로 돌아서는 문턱(목표 방향이 지금 정면과 반대인 정도, 0~1)입니다. 작을수록 빨리 돌아섭니다.")]
    [Range(0f, 1f)] public float facePlayerThreshold = .3f;
    [Tooltip("경로 다음 점 쪽으로 돌아서는 문턱(0~1)입니다. 크면 잠깐 뒤로 꺾이는 경로에는 돌아서지 않습니다.")]
    [Range(0f, 1f)] public float facePathThreshold = .7f;

    [Header("Turn")]
    [Tooltip("빠른 돌아서기의 버팀 단계 시간(초)입니다. 발을 고정하고 몸을 조금 낮춥니다. 버팀 + 회전 + 정리 = 돌아서기 전체 시간(기본 0.2초)입니다.")]
    [Min(0f)] public float turnBrace = .04f;
    [Tooltip("몸을 돌리는 단계 시간(초)입니다. 90°에서 좌우를 뒤집고 가까운 다리·먼 다리를 바꿉니다.")]
    [Min(.01f)] public float turnYaw = .12f;
    [Tooltip("정리 단계 시간(초)입니다. 정상 판으로 돌아가 발을 다시 디딥니다.")]
    [Min(0f)] public float turnSettle = .04f;
    [Tooltip("90°를 지난 뒤의 이동 속도 한도 비율(돌아서기를 시작한 순간의 속도 × 비율)입니다. 돌아서기가 끝나면 한도가 풀립니다.")]
    [Range(0f, 1f)] public float turnSlowTo = .3f;
    [Tooltip("한 번 돌아선 뒤 다시 돌아서기까지 기다리는 시간(초)입니다(좌우로 떨지 않게).")]
    [Min(0f)] public float turnCooldown = .25f;
    [Tooltip("90° 전 감속 한도(칸/초²)입니다. 물리 스텝마다 속도 한도를 이 값 × 시간만큼 줄여 사실상 멈춘 뒤 방향을 뒤집습니다.")]
    [Min(0f)] public float turnBrakeLimit = 60f;

    [Header("Emerge")]
    [Tooltip("출입구에서 나온 직후 방 안쪽으로 곧게 나오는 시간(초)과 최저 속도(칸/초)입니다(문틀에 걸리지 않게).")]
    [Min(0f)] public float emergeSeconds = .6f;
    [Min(0f)] public float emergeSpeed = 7f;
    [Tooltip("등장한 뒤 공격(잡기 돌진·톱날 찌르기·천장 낙하)을 예약하지 않는 시간(초)입니다. 문에서 나오자마자 덮치지 않게 합니다.")]
    [Min(0f)] public float emergeAttackLockSeconds = 1f;

    [Header("Stagger")]
    [Tooltip("첫 경직 게이지 문턱입니다. 받은 피해(체력은 줄지 않음)가 쌓여 이 값에 닿으면 경직합니다.")]
    [Min(1f)] public float staggerThreshold = 220f;
    [Tooltip("이번 생성에서 한 번 이상 경직한 뒤의 경직 게이지 문턱입니다(두 번째 경직부터 더 쉽게 경직한다).")]
    [Min(1f)] public float staggerThresholdAfterStagger = 120f;
    [Tooltip("경직 게이지가 초당 줄어드는 양입니다(천천히 때리면 쌓이지 않는다).")]
    [Min(0f)] public float staggerDecayPerSecond = 15f;
    [Tooltip("주저앉는(Down) 시간(초)입니다. 이 동안 AI가 멈추고 표면에 붙은 채 몸을 낮춥니다.")]
    [Min(.1f)] public float staggerSeconds = 3f;
    [Tooltip("주저앉은 뒤 재기동(Reboot) 시간(초)입니다. 다리 → 몸 → 코어 → 슬릿 순서로 다시 켜지고, 끝나면 AI가 재개합니다.")]
    [Min(0f)] public float staggerRebootSeconds = .7f;
    [Tooltip("경직(주저앉음 + 재기동)이 끝난 뒤 다시 경직하지 않는 시간(초)입니다(이 동안은 게이지도 쌓이지 않는다).")]
    [Min(0f)] public float staggerImmunitySeconds = 4f;
    [Tooltip("표면에 붙어 있지 않을 때(아래 거리 안의 4방향이 모두 빈 공간)만 허용하는 최대 낙하 시간(초)입니다. 붙어 있으면 떨어지지 않고 그 자리에 주저앉습니다.")]
    [Min(0f)] public float staggerFallSeconds = 1.2f;
    [Tooltip("경직 때 표면에 붙어 있는지 보는 모터 4방향 광선 거리(칸, 몸 높이 1.25 + 0.8)입니다. 하나라도 표면이 있으면 떨어지지 않습니다.")]
    [Min(0f)] public float staggerAttachReach = 2.05f;
    [Tooltip("경직 시작(주저앉음)과 재기동이 끝날 때 재생합니다.")]
    public FeedbackDataSO staggerFeedback;
    public FeedbackDataSO staggerEndFeedback;
}
