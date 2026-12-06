using UnityEngine;

// 파이오니어 땅속 습격(2페이즈 진입 패턴, 2026-11-29 다시 만듦 — 사용자 요청: "3번 연속, 이펙트·소리·진동, Animation").
// 드릴을 꺾어 앞으로 밀고 들어가며 차체째 파고든다(준비) → [땅속에서 솟구칠 자리까지 이동(모래 물결·울림) → 드릴 끝이 바닥 위로 나오는 예고
// → 기관차처럼 비스듬히 땅을 뚫고 나와 포물선(몸에서 모래가 쏟아짐) → 그 기울기 그대로 다시 파고들며 모래 파도 충격파] × breaches → 그 자리에서 올라온다(실행) → 가라앉힌다(회수).
// 몸통 공격 피해(bodyAttackDamage)는 몸 전체가 바닥 위로 나온 비행 구간에서만, 착지 충격파는 impactDamageInfo로 박힐 때마다 한 번 준다.
// 2026-11-30 사용자 요청: 솟아오를 때 파편이 튀고 그 파편에도 피해가 있다(debris*). 비행 자세는 스프링으로 따라가고(pitchSpring*),
//   드릴이 진행 방향보다 먼저 꺾이며(drillLead), 파고들 때 드릴 반동으로 차체가 흔들린다(digWobble*).
// 2026-11-30 5차 사용자 요청(영상 다시 보기):
//   - "달리는 기관차라 솟아오르더라도 정면 기준 30도 이상 꺾이지 않는다" — 솟구치는 길의 각도(launchAngle)와 몸·드릴 기울기(maxPitch)를 30도 안으로 묶고,
//     그림이 그 기울기를 따라 비스듬히 땅을 뚫고 나온다(옛 방식은 숨은 깊이를 수직으로 풀어 거의 수직으로 튀어 올랐다).
//   - "나타나는 위치는 Player가 아니라 포물선 꼭대기가 Player 위" — 솟구칠 자리 = Player x − 진행 방향 × (꼭대기까지 가로 거리).
//   - "준비·실행 때 땅에 닿는 표면만큼 모래가 잔뜩" — 몸이 바닥선과 닿은 길이만큼 1칸마다 모래가 솟는다(PioneerSandContact, sand*).
// 2026-12-06 11차 사용자 요청: "최소 도약 높이처럼 최소 이동거리도 — 차체가 지나치게 솟구치지 않게".
//   우선순위 ① 차체 각도 < maxBodyAngle(45도) → ② 최소 높이(Player 키 + minApexAbovePlayer) → ③ 최소 이동거리(minLeapDistance) → ④ 꼭대기에 Player.
//   옛 minLaunchDistance(꼭대기까지 가로 거리 하한 4칸)는 솟구친 자리 → 다시 박히는 자리 전체 거리 하한(minLeapDistance)으로 바꿨다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pioneer Breach Dive")]
public class PioneerBreachDiveDataSO : EnemyAbilityDataSO
{
    [Header("Dig In (Windup)")]
    [Tooltip("드릴을 차체 기준으로 더 꺾는 각도(도, 음수 = 아래)와 시간(초)입니다. 차체 기울기와 합쳐 정면 기준 maxPitch 안으로 묶입니다.")]
    public float drillDownAngle = -12f;
    [Min(.05f)] public float swingTime = .22f;
    [Tooltip("파고들 때 앞을 숙이는 각도(도)입니다.")]
    public float sinkPitch = -18f;
    [Tooltip("드릴을 꺾은 뒤 파고들기 시작할 때까지(초)입니다.")]
    [Min(0f)] public float sinkDelay = .22f;
    [Tooltip("다 숨었을 때의 깊이(칸)입니다. 굴뚝까지 숨게 둡니다.")]
    [Min(.1f)] public float hiddenDepth = 5.4f;
    [Tooltip("이 비율만큼 들어가면 피격 판정을 끄고 무적이 됩니다.")]
    [Range(.1f, 1f)] public float hideRatio = .5f;
    [Min(0f)] public float digSpin = 18f;
    [Tooltip("파고드는 동안 앞으로 밀고 들어가는 최고 속도(칸/초)입니다(벽·발판 끝에서는 멈춘다). 0이면 제자리에서 판다.")]
    [Min(0f)] public float digForwardSpeed = 7f;

    [Header("Tunnel")]
    [Tooltip("습격 횟수입니다. 박힌 뒤 땅속에 남아 다음 습격으로 이어 갑니다.")]
    [Min(1)] public int breaches = 3;
    [Min(.1f)] public float travelSpeed = 15f;
    [Min(.1f)] public float travelAcceleration = 80f;
    [Min(.1f)] public float maxTravelTime = 1.6f;
    [Tooltip("두 번째 습격부터는 이 시간(초)만큼 땅속에서 숨을 고른 뒤 이동합니다.")]
    [Min(0f)] public float betweenBreachPause = .3f;
    [Min(.01f)] public float arriveDistance = .3f;
    [Min(.02f)] public float trailInterval = .07f;

    [Header("Breach")]
    [Tooltip("솟구치기 전 바닥 예고 시간(초)입니다.")]
    [Min(.05f)] public float warningTime = .55f;
    [Tooltip("예고 동안 모래를 뿜는 간격(초)입니다.")]
    [Min(.02f)] public float warningSprayInterval = .07f;
    [Tooltip("포물선 꼭대기의 높이(발밑 기준, 칸)입니다. Player가 바닥에 있을 때는 최소 높이(Player 키 + minApexAbovePlayer) 이상으로 솟습니다.")]
    [Min(.5f)] public float apexHeight = 3f;
    [Tooltip("포물선 꼭대기 최소 높이 계산 시 Player 키에 더하는 여유 높이(칸)입니다(최소 꼭대기 = Player 키 + 이 값).")]
    [Min(0f)] public float minApexAbovePlayer = .3f;
    [Tooltip("솟구치는 길의 기본 각도(도, 정면 기준)입니다. 자리가 넉넉하면 이 각도로 솟구칠 자리를 정하고, Player 위치·방 폭에 따라 길 각도 상한까지 조절됩니다.")]
    [Range(5f, 45f)] public float launchAngle = 30f;
    [Tooltip("솟구치는 길 각도의 상한(도)입니다. 실제 상한은 이 값과 maxBodyAngle − 여유 3.5도 중 작은 쪽입니다.")]
    [Range(15f, 45f)] public float maxLaunchAngle = 41.5f;
    [Tooltip("차체(서스펜션 흔들림 포함)와 드릴 축이 정면 기준으로 절대 넘지 않는 각도(도)입니다. 발사 각도·자세는 이 값에서 여유 3.5도를 뺀 안에서만 조절합니다(최우선 규칙).")]
    [Range(10f, 45f)] public float maxBodyAngle = 45f;
    [Tooltip("몸·드릴이 기본 수평 비행에서 정면 기준으로 기울 수 있는 각도(도)입니다(발사 각도가 더 크면 그 각도에 맞추되 maxBodyAngle 안).")]
    [Range(5f, 45f)] public float maxPitch = 30f;
    [Tooltip("솟구친 자리에서 다시 박히는 자리까지 가로로 최소 이만큼 이동합니다(칸). 우선순위: 차체 각도 → 최소 높이 → 이 거리 → 꼭대기 Player 맞춤.")]
    [Min(1f)] public float minLeapDistance = 12f;
    [Tooltip("다시 박힐 자리 앞에 남길 여유(칸, 모터 상자 앞으로 나온 드릴 몫)입니다.")]
    [Min(0f)] public float landingRoom = 2f;
    [Tooltip("땅을 뚫고 나오는 동안 그림이 비스듬한 길을 따라 나오는 빠르기(솟구치는 속력 × 이 값)입니다.")]
    [Min(.2f)] public float emergeSpeedScale = 1.3f;
    [Tooltip("예고 동안 드릴 끝이 바닥 위로 나오는 높이(칸)입니다.")]
    [Min(0f)] public float peekHeight = .45f;
    [Tooltip("솟구칠 때 가로 속도의 상한(칸/초)입니다.")]
    [Min(0f)] public float maxHorizontalSpeed = 30f;
    [Tooltip("자세가 비행 방향을 따라가는 정도입니다(1 = 그대로).")]
    [Range(0f, 1f)] public float pitchFollow = .92f;
    [Min(0f)] public float airSpin = 16f;
    [Tooltip("공중에서 바퀴가 헛도는 회전수(초당)입니다.")]
    public float airWheelSpin = 2.6f;
    [Tooltip("솟구친 뒤 몸에서 모래가 쏟아지는 시간(초)과 간격(초)입니다.")]
    [Min(0f)] public float airborneSandTime = .5f;
    [Min(.02f)] public float airborneSandInterval = .06f;

    [Header("Dive & Resurface")]
    [Tooltip("바닥에 닿은 뒤 그 기울기 그대로 파고들어 다 숨을 때까지(초)입니다.")]
    [Min(.05f)] public float diveTime = .32f;
    [Tooltip("다시 박힐 때 내려오던 속력을 몸 방향으로 이어 가는 비율입니다(끝에서 35%로 줄어든다).")]
    [Range(0f, 1f)] public float diveCarry = .65f;
    [Tooltip("다시 박힐 때 바닥을 따라 퍼지는 충격파의 가로 반경(칸)입니다. 몸 양 끝 밖까지 닿게 둡니다.")]
    [Min(.1f)] public float impactRadius = 7.5f;
    [Tooltip("충격파 띠의 높이(바닥 기준, 칸)입니다. 점프로 피할 수 있게 낮게 둡니다.")]
    [Min(.1f)] public float impactHeight = 1.2f;
    public WeaponBaseSO.DamageInfo impactDamageInfo = new() { damage = 25f };
    [Min(0f)] public float resurfaceDelay = .25f;
    [Min(.1f)] public float resurfaceTime = .6f;
    [Tooltip("다시 올라온 뒤 착지 흔들림 각도(도)입니다.")]
    public float settleDegrees = 2.4f;

    [Header("Breach Debris (솟구칠 때 튀는 파편, 2026-11-30)")]
    [Tooltip("파편 Prefab(바위·광석 조각 3종을 차례로 쓴다). 날아오는 파편에 닿거나 떨어진 자리 폭발에 맞으면 피해를 입는다.")]
    public PioneerSlagShell[] debrisPrefabs = new PioneerSlagShell[0];
    [Tooltip("파편 착지점 = 솟구친 자리 x + 진행 방향 × 이 값(칸)들입니다. 개수만큼 튄다(+ = 보스가 날아가는 쪽).")]
    public float[] debrisTargetOffsets = { -3.5f, -1.5f, 2f, 4.5f, 7f };
    [Min(.1f)] public float debrisFlightTime = .85f;
    [Min(.1f)] public float debrisGravity = 30f;
    [Min(.05f)] public float debrisExplosionRadius = 1.1f;
    public WeaponBaseSO.DamageInfo debrisDamageInfo = new() { damage = 15f };
    [Tooltip("파편이 떨어져 터질 때 재생합니다.")]
    public FeedbackDataSO debrisExplosionFeedback;
    // 2026-12-06 13차(사용자 "파편 중 2개는 맵의 Crane 위치까지, 그중 하나는 Player를 향해 — 3단 돌진 파편도 마찬가지"):
    // 땅으로 파고들 때마다 위 파편과 따로 크레인 높이까지 솟는 파편을 더 쏜다(첫 발 Player, 다음 발 가장 가까운 크레인 자리).
    public PioneerCraneVolleySettings craneVolley = new();

    [Header("Lively Motion (생동감, 2026-11-30)")]
    [Tooltip("비행 자세가 비행 방향을 따라가는 스프링(진동수 Hz·감쇠비). 목표 각도를 살짝 지나쳤다 돌아와 무게가 느껴진다(maxPitch 안).")]
    [Min(.1f)] public float pitchSpringFrequency = 1.7f;
    [Range(.05f, 1.5f)] public float pitchSpringDamping = .42f;
    [Tooltip("비행 중 드릴이 진행 방향보다 먼저 꺾이는 최대 각도(도). 오를 때 위로, 내려갈 때 아래로 겨눈다(드릴 축도 maxPitch 안).")]
    public float drillLeadDegrees = 16f;
    [Tooltip("파고드는 동안 드릴 반동으로 차체가 흔들리는 각도(도)와 빠르기(Hz).")]
    public float digWobbleDegrees = 2.2f;
    [Min(.1f)] public float digWobbleFrequency = 5.5f;
    [Tooltip("드릴 끝이 바닥을 뚫고 나오기 직전 드릴이 떨리는 각도(도).")]
    public float warningDrillShake = 3f;

    [Header("Contact Sand (몸이 땅에 닿은 길이만큼 솟는 모래, 2026-11-30 5차)")]
    [Tooltip("단계별 모래 세기(입자 수 배율): 파고들기·예고(드릴 끝)·뚫고 나옴·다시 박힘·다시 올라옴.")]
    [Min(0f)] public float sandDig = 1f;
    [Min(0f)] public float sandWarning = .6f;
    [Min(0f)] public float sandEmerge = 1.35f;
    [Min(0f)] public float sandDive = 1.45f;
    [Min(0f)] public float sandResurface = 1.1f;

    [Header("Rumble (지속 진동)")]
    [Tooltip("파고드는 동안·예고 동안·땅속 이동 중 화면 떨림 세기입니다(플레이어와 멀면 줄어든다).")]
    [Min(0f)] public float digRumble = .22f;
    [Min(0f)] public float warningRumble = .3f;
    [Min(0f)] public float travelRumble = .12f;

    [Header("Feedback")]
    [Tooltip("파고들기 시작할 때 한 번 재생합니다(소리·진동 — 모래는 닿은 길이만큼 따로 솟는다).")]
    public FeedbackDataSO digFeedback;
    [Tooltip("땅속 이동 중 trailInterval마다 바닥에서 재생합니다(모래 물결).")]
    public FeedbackDataSO trailFeedback;
    [Tooltip("솟구치기 전 예고를 시작할 때 재생합니다.")]
    public FeedbackDataSO warningFeedback;
    [Tooltip("예고 동안 warningSprayInterval마다 재생합니다(바닥이 부풀며 뿜는 모래).")]
    public FeedbackDataSO warningSprayFeedback;
    [Tooltip("땅을 뚫고 나오기 시작할 때 재생합니다(소리·진동).")]
    public FeedbackDataSO breachFeedback;
    [Tooltip("솟구친 뒤 몸 아래에서 재생합니다(쏟아지는 모래).")]
    public FeedbackDataSO airborneSandFeedback;
    [Tooltip("다시 박힐 때 재생합니다(모래 파도 충격파).")]
    public FeedbackDataSO impactFeedback;
    [Tooltip("다시 올라올 때 재생합니다.")]
    public FeedbackDataSO resurfaceFeedback;
    [Tooltip("드릴 끝이 바닥을 뚫고 나오는 순간 드릴 끝에서 재생합니다(흙덩이 분출·불붙은 돌).")]
    public FeedbackDataSO breachBurstFeedback;
    [Tooltip("땅을 뚫고 올라올 때(솟구침·마지막 재부상) 모래 폭발 소리(breachFeedback·resurfaceFeedback)와 따로 겹쳐 내는 묵직한 분쇄음입니다. " +
        "2026-12-01 사용자 요청 \"분쇄기의 소리를 사용해서 묵직함을 올려줘 — 모래 폭발 소리는 별도로\".")]
    public FeedbackDataSO breachGrindFeedback;
    [Tooltip("다시 박혀 땅속으로 들어갈 때 모래 파도 충격(impactFeedback)과 따로 겹쳐 내는 묵직한 분쇄음입니다(2026-12-01).")]
    public FeedbackDataSO diveGrindFeedback;
    [Tooltip("땅속 이동 중 반복음입니다.")]
    public SoundOptions tunnelLoop;
    [Min(0f)] public float tunnelLoopFade = .15f;
}
