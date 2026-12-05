using UnityEngine;

// Fencer(펜서)의 떠 있는 기계 자세를 한곳에서 구동한다.
// - 부유: 몸 전체(Rig 노드)가 바닥 위에 떠서 위아래로 천천히 흔들리고, 이동 속도에 따라 진행 방향으로 기울었다가
//   멈추면 반대로 살짝 출렁인다(2차 스프링). 대기 중에는 진자처럼 작게 흔들린다.
// - 큰 검(실제 무기): 코어 앞쪽 팔 끝의 손(handPosition)에 쥔 칼 모양 광선검(Blade)의 각도. 손잡이 가운데를 축으로 돈다.
//   패턴이 목표 각도를 주면 그대로 쓰거나(휘두르기) 스프링으로 따라간다(겨눔).
//   3D 모드(Blade3D, 2026-12-02 5차 — 평면 게임이지만 입체로 휘두르기): 패턴이 3D 방향(x = 바라보는 앞, y = 위, z = 화면 쪽)을 주면
//   화면에 투영해 각도·보이는 길이(원근 — Blade 노드 세로 배율)·앞뒤(화면 쪽이면 코어 앞에, 안쪽이면 코어 뒤에 그림)를 정한다.
//   보는 방향(왼쪽·오른쪽)을 축으로 휘두르는 베기가 종이 인형처럼 화면 평면에서만 돌지 않게 한다. 칼은 길이 방향으로만 줄고(투영),
//   폭·본체 Scale은 바꾸지 않는다.
// - 팔(어깨 관절): 팔 그림(Arm)을 어깨(shoulderPosition)를 축으로 돌려 손을 옮긴다(ArmTarget, + = 오른쪽을 볼 때 손이 위·뒤로).
//   손이 한 점에 박힌 채 칼만 돌면 핀으로 꽂은 종이 인형처럼 보이므로, 베기는 어깨 → 손목(칼 3D 방향) → 몸(당김·내밂·기울기)을
//   함께 움직인다. 3D 모드에서는 목표 각도를 그대로 쓰고, 끝나면 기본 자리(0)로 부드럽게 돌아온다.
// - 작은 검 3자루: 칼끝을 아래로 둔 채 코어 둘레를 회전목마처럼 돈다(세로축 공전을 옆에서 본 모습 — 좌우로 오가며
//   앞쪽 반바퀴는 코어 앞에, 뒤쪽 반바퀴는 코어 뒤에 그린다). 공격하지 않고, 전투·베기 때 빨리 돈다.
// - 궤적: 베기는 FencerSlashRibbon(칼끝이 실제로 지난 길로 만든 초승달 띠)을 켜고 끄며, 찌르기 직선은 EnemySwingTrail이 그린다.
// - 피격 출렁임: 맞으면 플레이어 반대쪽으로 칼끝이 젖혀졌다 돌아온다(EnemyHealth.DamageApplied 구독, 표시만).
// 패턴은 목표 값만 정하고 실제 Transform은 이 컴포넌트가 쓴다. 이동·충돌은 모터가 그대로 맡고, 여기서는 Model의 부모(Rig)와
// Model 아래 표시 노드만 움직인다. 본체·부품의 Scale은 바꾸지 않는다.
// - 이동 구간 제한: 패턴이 정한 이동 구간(LimitTravel)을 고정 틱마다 넘지 않게 Velocity.x만 줄인다. 실행 순서 -50이라
//   CharacterController2D.FixedUpdate(모터 이동)보다 먼저 돈다(Jumper TumblePatrol과 같은 방식). 위치는 직접 바꾸지 않는다.
//   비행형(SkyFencer)은 LimitTravel2D로 정한 방향의 속도 성분만 같은 방식으로 줄인다.
// - 비행형(SkyFencer, 2026-12-02): 기본 자세의 큰 검 각도(restBladeAngle — 칼끝을 아래로 늘어뜨림)와 월드 방향 겨눔(BladeWorldAim — 기울어진
//   몸에서도 칼이 대각선 돌진 방향을 가리킴)을 쓴다. 지상 펜서는 기본값(0·꺼짐)이라 동작이 같다.
//   바닥 보호(floorGuard, 2026-12-03): 빠르게 근접이 플레이어 높이까지 내려오므로, 큰 검이 아래를 가리킬 때 칼끝이 바닥 아래로 들어가면
//   그만큼 칼을 수평 쪽으로 든다(칼 방향 모터 광선 1회, 표시만 바꾼다). 지상 펜서는 끈다.
// - 전투 상태(InCombat): 순찰이 아닌 패턴, 또는 플레이어와 거리를 유지하는 순찰(IFencerPatrol.HoldingPlayer)을 실행 중이면 전투다.
// - 헤비 펜서(HeavyFencer, 2026-12-04): 패턴이 작은 검 자세를 덮어쓸 수 있다(SetSideOverride·SetSideOverrideWorld — 도약 내려꽂기에서
//   작은 검도 큰 검과 함께 바닥에 꽂는다). 바닥 보호의 박힘 깊이(FloorGuardEmbed)로 칼끝이 바닥에 조금 박힌 모습을 허용한다.
//   쉴드 브레이크(EnemyShieldSystem.IsBreaking) 동안에는 몸이 내려앉고 큰 검이 늘어지며 작은 검·추진기가 잦아든다
//   (breakSink가 0이면 끔 — 펜서·스카이 펜서는 동작이 같다).
// - 두 관절 IK 팔(헤비 펜서 2차, 2026-12-04): 위팔·아래팔 막대(upperArm·foreArm)를 넣으면 한 장짜리 팔 그림 대신
//   어깨(3D, shoulderDepth)에서 손(3D)까지 두 관절 IK로 팔꿈치를 구한다(극 벡터 elbowPole 쪽으로 굽음). 손은 패턴이 3D로 직접 정하거나
//   (HandDirect·HandTarget3D — 어깨를 중심으로 한 원호), 아니면 팔 각도의 기본 손 자리로 부드럽게 돌아온다. 막대는 화면에 투영한
//   각도·길이로 그리고(길이 방향만 원근으로 줄고 굵기·관절 고리 크기는 그대로), 깊이가 armFrontDepth보다 크면 코어 앞에 그린다.
//   작은 검 바닥 보호(sideFloorGuard)는 땅에 있을 때 작은 검 칼끝이 바닥 아래로 들어가지 않게 올려 그린다(표시만).
//   위팔·아래팔이 없으면(펜서·스카이 펜서) 이전과 같다.
// 실행 순서 -50: LateUpdate도 EnemySwingTrail(100)·FixedMotionPresentation(99)·외곽 대비 선(300)보다 먼저 같은 프레임 자세를 쓴다.
[DefaultExecutionOrder(-50)]
public sealed class FencerRig : MonoBehaviour
{
    [Header("Parts")]
    [SerializeField] private EnemyController controller;
    [Tooltip("FacingObject 아래에서 몸 전체(Model)를 띄우고 기울이는 노드입니다. 원점은 코어 중심입니다.")]
    [SerializeField] private Transform rig;
    [Tooltip("Model입니다. 판정 좌표는 이 노드 기준(코어 원점, 오른쪽을 볼 때)으로 계산합니다.")]
    [SerializeField] private Transform model;
    [Tooltip("큰 검 회전 노드입니다. 손(handPosition)에 놓이고 손잡이 가운데를 축으로 돕니다. 칼끝은 +Y 방향입니다.")]
    [SerializeField] private Transform blade;
    [Tooltip("팔 그림(어깨 → 팔꿈치 → 손 고리) 노드입니다. 어깨(shoulderPosition)를 축으로 돌려 손을 옮깁니다.")]
    [SerializeField] private Transform arm;
    [Tooltip("코어 둘레를 도는 작은 검 노드입니다. 공전 위상은 순서대로 360/개수씩 벌어집니다.")]
    [SerializeField] private Transform[] sides = new Transform[0];
    [Tooltip("코어 뒤 톱니 고리입니다. 작은 검 공전과 함께 돈다.")]
    [SerializeField] private Transform gear;
    [Tooltip("찌르기·돌진 직선 궤적(EnemySwingTrail, 호는 쓰지 않음)입니다.")]
    [SerializeField] private EnemySwingTrail swingTrail;
    [Tooltip("베기 궤적(칼끝이 지난 길의 초승달 띠)입니다.")]
    [SerializeField] private FencerSlashRibbon slashRibbon;
    [Tooltip("코어 아래 부유 추진기 입자입니다(반복 방출).")]
    [SerializeField] private ParticleSystem jet;

    [Header("Geometry (root local, facing right)")]
    [SerializeField] private float feetY = -1.25f;
    [Tooltip("Rig 노드의 기본 위치(코어 중심, 루트 기준)입니다.")]
    [SerializeField] private Vector2 corePosition = new(0f, .22f);
    [Tooltip("큰 검을 쥔 손(손잡이 가운데, 회전축)의 자리입니다(코어 기준, 오른쪽을 볼 때 — 앞쪽).")]
    [SerializeField] private Vector2 handPosition = new(.85f, -.05f);
    [Tooltip("팔이 몸에 붙은 어깨 관절 자리입니다(코어 기준, 오른쪽을 볼 때). 팔을 돌리면 손이 이 점을 중심으로 움직입니다.")]
    [SerializeField] private Vector2 shoulderPosition = new(.29f, -.245f);
    [Tooltip("손에서 큰 검 칼끝까지의 거리(칸)입니다.")]
    [SerializeField, Min(.1f)] private float bladeReach = 1.89f;
    [Tooltip("손에서 칼날이 시작하는 거리(칸, 코등이 위)입니다.")]
    [SerializeField, Min(0f)] private float bladeInner = .22f;

    [Header("Hover")]
    [SerializeField, Min(0f)] private float bobAmplitude = .07f;
    [SerializeField, Min(.1f)] private float bobPeriod = 1.7f;
    [Tooltip("멈춰 있을 때 진자처럼 흔들리는 각도(도)입니다.")]
    [SerializeField, Min(0f)] private float swayDegrees = 2.5f;
    [SerializeField, Min(.1f)] private float swayPeriod = 2.3f;
    [Tooltip("이동 속도(칸/초)당 진행 방향 기울기(도)입니다.")]
    [SerializeField, Min(0f)] private float leanPerSpeed = 2.4f;
    [SerializeField, Min(0f)] private float maxLean = 16f;
    [SerializeField, Min(1f)] private float leanStiffness = 90f;
    [SerializeField, Min(0f)] private float leanDamping = 11f;
    [Tooltip("피격 때 몸이 출렁이는 세기(기울기 각속도, 도/초). 플레이어 반대쪽으로 칼끝이 젖혀졌다 돌아온다.")]
    [SerializeField, Min(0f)] private float hitKick = 95f;

    [Header("Blade")]
    [SerializeField, Min(1f)] private float bladeStiffness = 260f;
    [SerializeField, Min(0f)] private float bladeDamping = 26f;
    [Tooltip("3D 모드에서 화면 쪽·안쪽을 가리켜 짧아질 때 남기는 최소 길이 비율입니다(칼이 점으로 사라지지 않게).")]
    [SerializeField, Range(.1f, 1f)] private float minBladeLength = .3f;
    [Tooltip("3D 모드에서 칼이 화면 쪽(코어 앞)에 있을 때 큰 검 부품 정렬 순서에 더하는 값입니다(Prefab에 저장된 순서 기준).")]
    [SerializeField] private int bladeFrontOrderOffset = 12;
    [Tooltip("3D 모드가 끝난 뒤 보이는 길이가 1로 돌아오는 빠르기(1/초)입니다.")]
    [SerializeField, Min(.1f)] private float bladeLengthReturn = 6f;
    [Tooltip("3D 모드가 아닐 때 팔 각도가 목표(기본 0)로 돌아오는 빠르기(1/초, 지수 감쇠)입니다.")]
    [SerializeField, Min(.1f)] private float armReturn = 12f;
    [Tooltip("기본 자세(겨눔 없음)의 큰 검 각도(도)입니다. 0 = 칼끝 위(지상 펜서). 비행형은 칼끝을 아래로 늘어뜨립니다(예: -150).")]
    [SerializeField] private float restBladeAngle;
    [Tooltip("켜면 큰 검이 아래를 가리킬 때 칼끝이 바닥 아래로 들어가지 않게 칼끝이 바닥 위 floorGuardMargin에 오도록 칼을 수평 쪽으로 듭니다" +
             "(칼 방향 모터 광선, 표시만 바꿉니다). 비행형(SkyFencer)이 플레이어 높이까지 내려와 벨 때 씁니다. 지상 펜서는 끕니다.")]
    [SerializeField] private bool floorGuard;
    [SerializeField, Min(0f)] private float floorGuardMargin = .08f;

    [Header("Heavy (HeavyFencer)")]
    [Tooltip("작은 검 그림 원점(회전축)에서 칼끝까지의 거리(칸)입니다. 패턴이 작은 검을 바닥에 꽂을 때 칼끝 높이를 맞추는 데 씁니다.")]
    [SerializeField, Min(0f)] private float sideReach = .5f;
    [Tooltip("쉴드 브레이크 동안 몸(Rig)이 내려앉는 거리(칸)입니다. 0이면 브레이크 자세를 쓰지 않습니다(쉴드 없는 펜서·스카이 펜서).")]
    [SerializeField, Min(0f)] private float breakSink;
    [Tooltip("브레이크 동안 몸이 숙는 기울기(도, - = 칼끝이 앞으로)입니다.")]
    [SerializeField] private float breakLean = -12f;
    [Tooltip("브레이크 동안 큰 검이 늘어지는 각도(도, -90 = 정면, -180 = 아래)입니다. 바닥 보호가 켜져 있으면 칼끝이 바닥에 걸칩니다.")]
    [SerializeField] private float breakBladeAngle = -150f;
    [Tooltip("브레이크 자세로 들어가고 돌아오는 시간(초)입니다.")]
    [SerializeField, Min(.05f)] private float breakBlendTime = .4f;

    [Header("Arm IK (HeavyFencer)")]
    [Tooltip("위팔 막대(어깨 → 팔꿈치)입니다. 위팔·아래팔을 넣으면 팔 그림(arm) 대신 두 관절 IK 팔을 씁니다. 그림 원점이 관절이고 +X로 뻗습니다.")]
    [SerializeField] private Transform upperArm;
    [Tooltip("아래팔 막대(팔꿈치 → 손)입니다.")]
    [SerializeField] private Transform foreArm;
    [Tooltip("팔꿈치·손 관절 고리입니다(크기는 그대로, 자리만 옮깁니다).")]
    [SerializeField] private Transform elbowJoint;
    [SerializeField] private Transform handJoint;
    [Tooltip("기본 자세의 팔꿈치 자리(코어 기준, 오른쪽을 볼 때)입니다. 위팔(어깨 → 팔꿈치)·아래팔(팔꿈치 → 손) 길이를 이 그림에서 잽니다.")]
    [SerializeField] private Vector2 elbowPosition = new(.62f, -.32f);
    [Tooltip("어깨 관절의 깊이(z, + = 화면 쪽)입니다. 기본 손 자리도 이 깊이에 둡니다.")]
    [SerializeField] private float shoulderDepth;
    [Tooltip("팔꿈치가 굽는 쪽(극 벡터, Model 좌표 — x = 앞, y = 위, z = 화면 쪽)입니다.")]
    [SerializeField] private Vector3 elbowPole = new(-.2f, -1f, .25f);
    [Tooltip("막대·관절의 깊이(z)가 이 값보다 크면 코어 앞에 그립니다(정렬 순서에 armFrontOrderOffset을 더함).")]
    [SerializeField] private float armFrontDepth = 1f;
    [SerializeField] private int armFrontOrderOffset = 12;
    [Tooltip("막대가 화면 쪽·안쪽을 가리켜 짧아질 때 남기는 최소 길이 비율입니다.")]
    [SerializeField, Range(.05f, 1f)] private float minBoneLength = .2f;
    [Tooltip("이동 속도(칸/초)당 기본 손 자리가 진행 반대쪽으로 끌리는 거리(칸)입니다. 0이면 끕니다.")]
    [SerializeField, Min(0f)] private float handDrag;
    [Tooltip("쉴드 브레이크 동안 팔이 늘어지는 각도(도, - = 손이 아래로)입니다.")]
    [SerializeField] private float breakArmAngle;
    [Tooltip("켜면 땅에 있을 때 작은 검 칼끝이 바닥 위 floorGuardMargin 아래로 들어가지 않게 올려 그립니다(표시만). 덮어쓴 작은 검(비율 0.5 이상)은 제외합니다.")]
    [SerializeField] private bool sideFloorGuard;

    [Header("Small Swords (carousel)")]
    [Tooltip("순찰·대기 공전 속도(도/초)입니다. 패턴이 OrbitSpeed를 주면 그 값을 쓴다.")]
    [SerializeField] private float idleOrbitSpeed = 70f;
    [SerializeField, Min(.1f)] private float orbitSpeedResponse = 5f;
    [Tooltip("공전 원의 가로 반지름(칸, 옆에서 본 좌우 폭)입니다.")]
    [SerializeField, Min(.1f)] private float orbitRadius = .72f;
    [Tooltip("공전 원을 살짝 위에서 본 세로 반지름(칸)입니다. 앞쪽 반바퀴가 아래로, 뒤쪽 반바퀴가 위로 지나간다.")]
    [SerializeField, Min(0f)] private float orbitDepth = .12f;
    [Tooltip("공전 원 중심(코어 기준)입니다.")]
    [SerializeField] private Vector2 orbitCenter = Vector2.zero;
    [Tooltip("작은 검이 움직이는 쪽으로 기우는 최대 각도(도)입니다.")]
    [SerializeField, Min(0f)] private float swordTilt = 7f;
    [Tooltip("앞쪽 반바퀴에 있을 때 작은 검 부품 정렬 순서에 더하는 값입니다(Prefab에 저장된 뒤쪽 순서 기준).")]
    [SerializeField] private int frontOrderOffset = 12;

    [Header("Trail")]
    [Tooltip("베기를 멈출 때 궤적이 사라지는 기본 시간(초)입니다(ResetPose로 멈출 때).")]
    [SerializeField, Min(.02f)] private float arcDuration = .2f;
    [Tooltip("부유 추진기 기본 방출량(개/초)입니다.")]
    [SerializeField, Min(0f)] private float jetRate = 14f;

    // ---- 패턴이 정하는 값(ResetPose로 기본 자세가 된다)
    /// <summary>큰 검 목표 각도(도). 0 = 칼끝 위, + = 반시계(오른쪽을 볼 때 뒤로 젖힘), -90 = 칼끝 정면.</summary>
    public float BladeTarget { get; set; }
    /// <summary>true면 목표 각도를 그대로 쓴다(휘두르기). false면 스프링으로 따라간다(겨눔·복귀).</summary>
    public bool BladeDirect { get; set; }
    /// <summary>0 이상이면 작은 검 공전 속도(도/초). 음수면 기본 공전 속도.</summary>
    public float OrbitSpeed { get; set; } = -1f;
    /// <summary>Rig 노드 추가 오프셋(칸, 오른쪽을 볼 때 기준). 찌르기 준비의 뒤로 당김 등.</summary>
    public Vector2 BodyOffset { get; set; }
    /// <summary>패턴이 더하는 기울기(도, + = 칼끝이 뒤로).</summary>
    public float ExtraLean { get; set; }
    /// <summary>추진기 방출 배율(0 = 기본).</summary>
    public float JetBoost { get; set; }
    /// <summary>찌르기 직선 궤적 방출.</summary>
    public bool ThrustEmitting { get; set; }
    /// <summary>true면 큰 검을 3D 방향(BladeDirection3D)으로 둔다 — 투영한 각도·보이는 길이·앞뒤를 쓴다(입체 베기).</summary>
    public bool Blade3D { get; set; }
    /// <summary>큰 검 3D 방향(오른쪽을 볼 때 기준: x = 앞, y = 위, z = 화면 쪽 — +면 코어 앞에 그림).</summary>
    public Vector3 BladeDirection3D { get; set; } = Vector3.up;
    /// <summary>팔(어깨 관절) 목표 각도(도, + = 오른쪽을 볼 때 손이 위·뒤로). 3D 모드에서는 그대로, 아니면 부드럽게 따라간다.</summary>
    public float ArmTarget { get; set; }
    /// <summary>이동 속도에 따른 기울기 배율(0~1). 베는 동안 줄여 긴 칼끝이 기울기로 바닥까지 내려가지 않게 한다.</summary>
    public float LeanScale { get; set; } = 1f;
    /// <summary>
    /// 부유 흔들림(위아래 떠 있음·진자 흔들림) 배율 목표(0~1). 실제 배율은 HoverFadeTime초에 걸쳐 따라간다.
    /// 비행형 대각선 찌르기는 겨눔부터 0으로 두어 기체가 자세를 고정한 채 계획한 경로(HandWorldAtPose)대로 찌른다.
    /// </summary>
    public float HoverScale { get; set; } = 1f;
    /// <summary>true면 큰 검이 월드 방향(BladeWorldDirection)을 가리키도록 바라보는 방향·몸 기울기를 빼서 각도를 정한다(3D 모드가 아닐 때, 비행형 대각선 찌르기).</summary>
    public bool BladeWorldAim { get; set; }
    /// <summary>BladeWorldAim일 때 큰 검이 가리킬 월드 방향.</summary>
    public Vector2 BladeWorldDirection { get; set; } = Vector2.right;
    /// <summary>바닥 보호가 칼끝을 바닥면보다 이만큼(칸) 더 들어가게 허용한다(헤비 펜서 내려찍기·내려꽂기 — 칼끝이 바닥에 박힌 모습).</summary>
    public float FloorGuardEmbed { get; set; }
    /// <summary>true면 손을 HandTarget3D에 둔다(두 관절 IK 팔일 때). false면 팔 각도의 기본 손 자리로 부드럽게 돌아간다.</summary>
    public bool HandDirect { get; set; }
    /// <summary>손 목표(Model 좌표 3D — 코어 원점, 오른쪽을 볼 때 x = 앞, y = 위, z = 화면 쪽). 팔 길이를 넘으면 어깨 쪽으로 당긴다.</summary>
    public Vector3 HandTarget3D { get; set; }

    // ---- 상태(읽기 전용)
    public float BladeAngle { get; private set; }
    /// <summary>화면에 보이는 큰 검 길이 비율(1 = 전체, 3D 모드에서 화면 쪽·안쪽을 가리키면 줄어든다).</summary>
    public float BladeLength { get; private set; } = 1f;
    /// <summary>3D 모드에서 큰 검이 화면 쪽(코어 앞)에 있는지.</summary>
    public bool BladeInFront { get; private set; }
    /// <summary>지금 팔(어깨 관절) 각도(도).</summary>
    public float ArmAngle { get; private set; }
    public float Lean { get; private set; }
    /// <summary>마지막으로 적용한 몸(Rig 노드) 기울기(도): 속도 기울기 + 진자 흔들림 + ExtraLean.</summary>
    public float Tilt { get; private set; }
    /// <summary>기본 자세의 큰 검 각도(도).</summary>
    public float RestBladeAngle => restBladeAngle;
    public bool FloorGuard => floorGuard;
    /// <summary>검증용: 마지막 자세 적용에서 바닥 보호가 큰 검을 든 각도(도, 0이면 들지 않음).</summary>
    public float FloorGuardLift { get; private set; }
    public float OrbitAngle { get; private set; }
    public float CurrentOrbitSpeed => currentOrbitSpeed;
    public bool InCombat { get; private set; }
    public bool SwingEmitting => swingEmitting;
    public float BladeReach => bladeReach;
    public float BladeInner => bladeInner;
    /// <summary>지금 손 자리(Model 좌표, 팔 각도 반영 — IK 팔이면 마지막 자세 적용의 손을 화면에 투영한 자리).</summary>
    public Vector2 HandLocal => HasArmIK ? new Vector2(hand3D.x, hand3D.y) : HandLocalAt(ArmAngle);
    public Vector2 ShoulderLocal => shoulderPosition;
    /// <summary>두 관절 IK 팔(위팔·아래팔 막대)이 있는지.</summary>
    public bool HasArmIK => upperArm != null && foreArm != null;
    /// <summary>마지막 자세 적용의 손·팔꿈치 자리(Model 좌표 3D, IK 팔일 때).</summary>
    public Vector3 HandLocal3D => hand3D;
    public Vector3 ElbowLocal3D => elbow3D;
    public Vector3 ShoulderLocal3D => new(shoulderPosition.x, shoulderPosition.y, shoulderDepth);
    /// <summary>위팔 + 아래팔 길이(칸). 손이 닿는 가장 먼 거리입니다.</summary>
    public float ArmLength => upperLength + foreLength;
    public float UpperArmLength => upperLength;
    public float ForeArmLength => foreLength;
    // 막대 길이는 기본 자세 그림(어깨 → 팔꿈치 → 손)에서 잰다(Editor 검증에서도 Awake 없이 쓴다).
    private float upperLength => Mathf.Max(.01f, Vector2.Distance(shoulderPosition, elbowPosition));
    private float foreLength => Mathf.Max(.01f, Vector2.Distance(elbowPosition, handPosition));
    /// <summary>검증용: 마지막 자세 적용에서 작은 검 바닥 보호가 올려 그린 가장 큰 높이(칸).</summary>
    public float SideFloorLift { get; private set; }
    public float OrbitRadius => orbitRadius;
    public float OrbitDepth => orbitDepth;
    public Vector2 OrbitCenter => orbitCenter;
    public float FeetY => feetY;
    /// <summary>작은 검 그림 원점(회전축)에서 칼끝까지의 거리(칸).</summary>
    public float SideReach => sideReach;
    /// <summary>쉴드 브레이크 자세 비율(0~1). breakSink가 0이면 늘 0이다.</summary>
    public float BreakWeight => breakWeight;
    /// <summary>작은 검 index의 자세 덮어쓰기 비율(0 = 공전).</summary>
    public float SideOverrideWeight(int index) => sideOverrideWeight != null && index >= 0 && index < sideOverrideWeight.Length ? sideOverrideWeight[index] : 0f;
    public int SideCount => sides != null ? sides.Length : 0;
    public Transform Model => model;
    public Transform Blade => blade;
    public Transform Side(int index) => sides[index];
    /// <summary>작은 검이 지금 앞쪽 반바퀴(코어 앞에 그림)에 있는지.</summary>
    public bool SideInFront(int index) => sideFront != null && index < sideFront.Length && sideFront[index];
    public EnemySwingTrail SwingTrail => swingTrail;
    public FencerSlashRibbon SlashRibbon => slashRibbon;
    /// <summary>코어 중심(월드).</summary>
    public Vector2 CoreWorld => model != null ? (Vector2)model.position : (Vector2)transform.position;
    /// <summary>당김·부유·기울기를 뺀 기본 코어 자리(월드, 루트 기준 corePosition — x는 0).</summary>
    public Vector2 CoreRestWorld => (Vector2)transform.position + Vector2.up * corePosition.y;
    /// <summary>큰 검을 쥔 손(월드).</summary>
    public Vector2 HandWorld => ModelPoint(HandLocal);
    /// <summary>당김·부유·기울기를 뺀 기본 손 자리(월드). 돌진 거리 계획·예고선의 기준(칼끝은 여기서 BladeReach 앞).</summary>
    public Vector2 HandRestWorld => (Vector2)transform.position + new Vector2((corePosition.x + handPosition.x) * Facing, corePosition.y + handPosition.y);
    /// <summary>큰 검 칼끝(월드, 보이는 길이 반영).</summary>
    public Vector2 BladeTipWorld => ModelPoint(HandLocal + BladeLocalDirection(BladeAngle) * (bladeReach * BladeLength));
    /// <summary>지금 큰 검 방향(월드, 단위 벡터).</summary>
    public Vector2 BladeDirectionWorld => ModelDirection(BladeLocalDirection(BladeAngle));

    private int Facing => controller != null && controller.Facing < 0 ? -1 : 1;

    private float leanVelocity, bladeVelocity, currentOrbitSpeed;
    private float bobPhase, swayPhase;
    // 부유 흔들림의 실제 배율(HoverScale을 따라간다)
    private float hoverScale = 1f;
    private const float HoverFadeTime = .25f;
    private AiBrain brain;
    private EnemyHealth health;
    private bool swingEmitting;
    // 작은 검 앞뒤 정렬: 부품 Renderer와 Prefab에 저장된(뒤쪽) 순서
    private SpriteRenderer[][] sideRenderers;
    private int[][] sideBaseOrders;
    private bool[] sideFront;
    // 작은 검 자세 덮어쓰기(자리·각도·비율·앞뒤, 자리가 월드 점인지)
    private Vector2[] sideOverridePosition = new Vector2[0];
    private float[] sideOverrideAngle = new float[0];
    private float[] sideOverrideWeight = new float[0];
    private bool[] sideOverrideFront = new bool[0];
    private bool[] sideOverrideWorld = new bool[0];
    // 쉴드 브레이크 자세(0~1)와 쉴드(런타임에 붙을 수 있어 비어 있으면 다시 찾는다)
    private float breakWeight;
    private EnemyShieldSystem shield;
    private const float BreakOrbitSpeed = 12f;
    // 큰 검 앞뒤 정렬: 부품 Renderer와 Prefab에 저장된 순서
    private SpriteRenderer[] bladeRenderers = new SpriteRenderer[0];
    private int[] bladeBaseOrders = new int[0];
    private bool bladeFrontApplied;
    // 이동 구간 제한(travel2D면 travelFrom2D에서 travelAxis2D 방향 성분만 제한)
    private bool travelLimited, travel2D;
    private float travelFromX, travelDistance;
    private int travelDirection = 1;
    private Vector2 travelFrom2D, travelAxis2D = Vector2.right;
    // 두 관절 IK 팔: 막대 길이, 지금 손·팔꿈치(3D), 기본 자세로 돌아갈 때 따라가는 손, 이동 끌림,
    // 막대·관절(위팔·아래팔·팔꿈치·손 순서) Renderer와 Prefab에 저장된 정렬 순서, 적용한 앞뒤(-1 = 아직)
    private float handDragOffset;
    private Vector3 hand3D, elbow3D, handFollow;
    private SpriteRenderer[][] armRenderers = new SpriteRenderer[0][];
    private int[][] armBaseOrders = new int[0][];
    private int[] armFrontApplied = new int[0];

    public bool TravelLimited => travelLimited;
    /// <summary>검증용: 피격 출렁임을 받은 횟수.</summary>
    public int HitKicks { get; private set; }

    private void Awake()
    {
        if (controller == null) controller = GetComponent<EnemyController>();
        brain = GetComponent<AiBrain>();
        health = controller != null ? controller.Health : GetComponentInChildren<EnemyHealth>(true);
        // 개체마다 흔들림 위상이 달라 여러 마리가 같은 박자로 움직이지 않는다(표시용이라 전역 난수를 쓰지 않는다).
        var random = new System.Random(GetInstanceID());
        bobPhase = (float)random.NextDouble() * Mathf.PI * 2f;
        swayPhase = (float)random.NextDouble() * Mathf.PI * 2f;
        OrbitAngle = (float)random.NextDouble() * 360f;
        CacheSideRenderers();
        if (blade != null)
        {
            var list = new System.Collections.Generic.List<SpriteRenderer>();
            foreach (var renderer in blade.GetComponentsInChildren<SpriteRenderer>(true))
                if (renderer.name != "HitFlash") list.Add(renderer);
            bladeRenderers = list.ToArray();
            bladeBaseOrders = new int[bladeRenderers.Length];
            for (int i = 0; i < bladeRenderers.Length; i++) bladeBaseOrders[i] = bladeRenderers[i].sortingOrder;
        }
        CacheArmRenderers();
    }

    // IK 팔 막대·관절의 앞뒤 정렬 기준(피격 실루엣·외곽 대비 선 자식은 뺀다).
    private void CacheArmRenderers()
    {
        var parts = new[] { upperArm, foreArm, elbowJoint, handJoint };
        armRenderers = new SpriteRenderer[parts.Length][];
        armBaseOrders = new int[parts.Length][];
        armFrontApplied = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            var list = new System.Collections.Generic.List<SpriteRenderer>();
            if (parts[i] != null)
                foreach (var renderer in parts[i].GetComponentsInChildren<SpriteRenderer>(true))
                    if (renderer.name != "HitFlash" && !renderer.name.StartsWith("__")) list.Add(renderer);
            armRenderers[i] = list.ToArray();
            armBaseOrders[i] = new int[list.Count];
            for (int r = 0; r < list.Count; r++) armBaseOrders[i][r] = list[r].sortingOrder;
            armFrontApplied[i] = -1;
        }
    }

    // 피격 깜빡임 실루엣(HitFlash)은 TouchDamageBox와 같은 순서를 유지하므로 앞뒤 정렬에서 뺀다.
    private void CacheSideRenderers()
    {
        int count = SideCount;
        sideRenderers = new SpriteRenderer[count][];
        sideBaseOrders = new int[count][];
        sideFront = new bool[count];
        for (int i = 0; i < count; i++)
        {
            if (sides[i] == null) { sideRenderers[i] = new SpriteRenderer[0]; sideBaseOrders[i] = new int[0]; continue; }
            var list = new System.Collections.Generic.List<SpriteRenderer>();
            foreach (var renderer in sides[i].GetComponentsInChildren<SpriteRenderer>(true))
                if (renderer.name != "HitFlash") list.Add(renderer);
            sideRenderers[i] = list.ToArray();
            sideBaseOrders[i] = new int[list.Count];
            for (int r = 0; r < list.Count; r++) sideBaseOrders[i][r] = list[r].sortingOrder;
        }
        sideOverridePosition = new Vector2[count];
        sideOverrideAngle = new float[count];
        sideOverrideWeight = new float[count];
        sideOverrideFront = new bool[count];
        sideOverrideWorld = new bool[count];
    }

    private void OnEnable()
    {
        ResetPose();
        hoverScale = 1f;
        swingEmitting = false;
        BladeAngle = restBladeAngle;
        BladeLength = 1f;
        BladeInFront = false;
        ArmAngle = 0f;
        bladeVelocity = leanVelocity = 0f;
        Lean = 0f;
        currentOrbitSpeed = idleOrbitSpeed;
        InCombat = false;
        breakWeight = 0f;
        handDragOffset = 0f;
        handFollow = DefaultHandTarget();
        for (int i = 0; i < armFrontApplied.Length; i++) armFrontApplied[i] = -1;
        ApplyPose();
        EnemyHealth.DamageApplied += HandleDamage;
    }

    private void OnDisable()
    {
        EnemyHealth.DamageApplied -= HandleDamage;
        ResetPose();
        swingEmitting = false;
        if (swingTrail != null) { swingTrail.arcAlpha = 0f; swingTrail.thrust = 0f; }
    }

    // 맞으면 플레이어 반대쪽으로 칼끝이 젖혀졌다 스프링으로 돌아온다(떠 있는 검이 타격에 밀리는 느낌). 자세 표시만 바꾸고 이동·판정은 그대로다.
    private void HandleDamage(EnemyHealth target, WeaponBaseSO.DamageInfo info, float amount)
    {
        if (target == null || target != health || amount <= 0f || hitKick <= 0f) return;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        float side = player != null ? Mathf.Sign(player.transform.position.x - transform.position.x) * Facing : 1f;
        // 앞에서 맞으면(side > 0) 칼끝이 뒤로(+), 뒤에서 맞으면 앞으로(-) 젖혀진다.
        leanVelocity += hitKick * (side >= 0f ? 1f : -1f);
        HitKicks++;
    }

    /// <summary>기본 자세(겨눔 없음·공전·부유)로 목표를 되돌린다. 현재 각도는 스프링으로 따라온다.</summary>
    public void ResetPose()
    {
        BladeTarget = restBladeAngle;
        BladeDirect = false;
        BladeWorldAim = false;
        OrbitSpeed = -1f;
        BodyOffset = Vector2.zero;
        ExtraLean = 0f;
        JetBoost = 0f;
        ThrustEmitting = false;
        LeanScale = 1f;
        HoverScale = 1f;
        Blade3D = false;
        ArmTarget = 0f;
        FloorGuardEmbed = 0f;
        HandDirect = false;
        ClearSideOverrides();
        travelLimited = false;
        if (swingEmitting) EndSwing(arcDuration);
    }

    /// <summary>fromX에서 direction 쪽으로 distance칸까지만 움직이게 한다. 고정 틱마다 남은 거리를 넘는 속도를 줄인다.</summary>
    public void LimitTravel(float fromX, int direction, float distance)
    {
        travelLimited = true;
        travel2D = false;
        travelFromX = fromX;
        travelDirection = direction >= 0 ? 1 : -1;
        travelDistance = Mathf.Max(0f, distance);
    }

    /// <summary>비행형: from에서 direction 쪽으로 distance칸까지만 움직이게 한다. 고정 틱마다 그 방향 속도 성분이 남은 거리를 넘지 않게 줄인다.</summary>
    public void LimitTravel2D(Vector2 from, Vector2 direction, float distance)
    {
        travelLimited = true;
        travel2D = true;
        travelFrom2D = from;
        travelAxis2D = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.right;
        travelDistance = Mathf.Max(0f, distance);
    }

    public void ClearTravelLimit() => travelLimited = false;

    /// <summary>
    /// 작은 검 index를 공전 대신 정한 자리(Model 좌표 — 코어 원점, 오른쪽을 볼 때)·각도(도)에 둔다. weight(0~1)로 공전 자세와 섞고,
    /// 0.5 이상이면 앞뒤(front, true = 코어 앞)도 따른다. ResetPose가 모두 풀어 준다(헤비 펜서 도약 내려꽂기).
    /// </summary>
    public void SetSideOverride(int index, Vector2 localPosition, float angle, float weight, bool front)
    {
        if (sideOverrideWeight == null || index < 0 || index >= sideOverrideWeight.Length) return;
        sideOverridePosition[index] = localPosition;
        sideOverrideAngle[index] = angle;
        sideOverrideWeight[index] = Mathf.Clamp01(weight);
        sideOverrideFront[index] = front;
        sideOverrideWorld[index] = false;
    }

    /// <summary>
    /// 작은 검 index의 그림 원점(회전축)을 월드 점 world에 두고 칼끝을 화면에서 똑바로 아래로 향하게 한다(몸 기울기를 뺀다).
    /// 바닥에 꽂힌 칼처럼 몸이 움직여도 제자리에 남는다. 자세를 적용할 때마다 부모 기준으로 바꾼다.
    /// </summary>
    public void SetSideOverrideWorld(int index, Vector2 world, float weight, bool front)
    {
        SetSideOverrideWorld(index, world, 180f, weight, front);
    }

    /// <summary>월드 위치에 몸 기울기를 제외한 검 각도(0 = 위, 180 = 아래)를 적용한다.</summary>
    public void SetSideOverrideWorld(int index, Vector2 world, float angle, float weight, bool front)
    {
        SetSideOverride(index, world, angle, weight, front);
        if (sideOverrideWorld != null && index >= 0 && index < sideOverrideWorld.Length) sideOverrideWorld[index] = true;
    }

    /// <summary>작은 검 자세 덮어쓰기를 모두 푼다(공전으로 돌아간다).</summary>
    public void ClearSideOverrides()
    {
        if (sideOverrideWeight == null) return;
        for (int i = 0; i < sideOverrideWeight.Length; i++) sideOverrideWeight[i] = 0f;
    }

    // 모터 이동(CharacterController2D.FixedUpdate) 직전에 이번 고정 틱 이동이 남은 거리를 넘지 않게 한다.
    private void FixedUpdate()
    {
        if (!travelLimited || controller == null) return;
        if (travel2D)
        {
            float progress = Vector2.Dot((Vector2)transform.position - travelFrom2D, travelAxis2D);
            float allowed2D = Mathf.Max(0f, travelDistance - progress) / Time.fixedDeltaTime;
            float along2D = Vector2.Dot(controller.Velocity, travelAxis2D);
            if (along2D > allowed2D) controller.Velocity -= travelAxis2D * (along2D - allowed2D);
            return;
        }
        float done = (transform.position.x - travelFromX) * travelDirection;
        float allowed = Mathf.Max(0f, travelDistance - done) / Time.fixedDeltaTime;
        float along = controller.Velocity.x * travelDirection;
        if (along > allowed) controller.Velocity.x = allowed * travelDirection;
    }

    /// <summary>베기 궤적(초승달 띠) 방출을 시작한다. 꼬리는 이 순간부터 따라온다.</summary>
    public void BeginSwing()
    {
        if (swingEmitting) return;
        swingEmitting = true;
        if (slashRibbon != null) slashRibbon.Begin();
    }

    /// <summary>베기 궤적 방출을 시작하되, age초 전 칼 자리(손·칼끝 월드)를 첫 기록으로 남긴다(긴 프레임에서 시작 자리를 놓치지 않게).</summary>
    public void BeginSwing(Vector2 seedHandWorld, Vector2 seedTipWorld, float age)
    {
        if (swingEmitting) return;
        swingEmitting = true;
        if (slashRibbon != null) slashRibbon.Begin(seedHandWorld, seedTipWorld, age);
    }

    /// <summary>베기 궤적 방출을 끝낸다. 남은 띠는 그 자리에서 afterglowTime초 안에 꼬리가 머리를 따라잡아 사라진다.</summary>
    public void EndSwing(float afterglowTime)
    {
        if (!swingEmitting) return;
        swingEmitting = false;
        if (slashRibbon != null) slashRibbon.End(Mathf.Max(.02f, Mathf.Min(arcDuration, afterglowTime)));
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        // 전투 상태는 패턴이 실행 중일 때만 갱신한다. 패턴이 끝나고 다음 패턴을 고르기 전 프레임에는 직전 상태를 유지해,
        // 간 보기가 '순찰에서 막 들어왔는지'를 바르게 판단한다(전투 중 다시 시작한 간 보기는 태세 소리를 내지 않는다).
        var current = brain != null ? brain.current : null;
        if (current != null && current.IsRunning)
            InCombat = current is IFencerPatrol patrol ? patrol.HoldingPlayer : !(current is GroundPatrolAbility) && !(current is SkyFencerPatrolAbility);
        Step(dt);
        ApplyPose();
        UpdateTrail();
        UpdateJet();
    }

    // 스프링은 큰 프레임에서도 안정하도록 0.016초 이하로 나눠 적분한다.
    private void Step(float dt)
    {
        if (dt <= 0f) return;
        float speed = controller != null ? controller.Velocity.x * Facing : 0f;
        float leanGoal = Mathf.Clamp(-speed * leanPerSpeed, -maxLean, maxLean) * Mathf.Clamp01(LeanScale);
        UpdateBreak(dt);
        // 브레이크 동안 작은 검이 거의 멈춘다.
        float orbitGoal = Mathf.Lerp(OrbitSpeed >= 0f ? OrbitSpeed : idleOrbitSpeed, BreakOrbitSpeed, breakWeight);
        currentOrbitSpeed = Mathf.Lerp(currentOrbitSpeed, orbitGoal, 1f - Mathf.Exp(-orbitSpeedResponse * dt));
        OrbitAngle = Mathf.Repeat(OrbitAngle + currentOrbitSpeed * dt, 360f);
        hoverScale = Mathf.MoveTowards(hoverScale, Mathf.Clamp01(HoverScale), dt / HoverFadeTime);

        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / .016f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            leanVelocity += ((leanGoal - Lean) * leanStiffness - leanVelocity * leanDamping) * h;
            Lean += leanVelocity * h;
            if (!BladeDirect)
            {
                // 브레이크 동안에는 큰 검이 늘어진 각도로 간다(패턴이 모두 멈춰 BladeDirect가 꺼져 있다).
                float goal = breakWeight > 0f ? Mathf.LerpAngle(BladeTarget, breakBladeAngle, breakWeight) : BladeTarget;
                float error = Mathf.DeltaAngle(BladeAngle, goal);
                bladeVelocity += (error * bladeStiffness - bladeVelocity * bladeDamping) * h;
                BladeAngle += bladeVelocity * h;
            }
        }
        if (BladeDirect) { BladeAngle = BladeTarget; bladeVelocity = 0f; }
        // 3D 모드가 끝나면 보이는 길이를 1로 되돌린다(3D 모드 중에는 ApplyPose가 투영으로 정한다).
        if (!Blade3D)
        {
            BladeLength = Mathf.MoveTowards(BladeLength, 1f, bladeLengthReturn * dt);
            ArmAngle = Mathf.Lerp(ArmAngle, ArmTarget, 1f - Mathf.Exp(-armReturn * dt));
        }
        // IK 팔: 패턴이 손을 정하지 않으면 기본 손 자리(이동 반대쪽으로 조금 끌림)로 부드럽게 돌아간다.
        if (HasArmIK && !HandDirect)
        {
            handDragOffset = Mathf.Lerp(handDragOffset, -speed * handDrag, 1f - Mathf.Exp(-8f * dt));
            handFollow = Vector3.Lerp(handFollow, DefaultHandTarget(), 1f - Mathf.Exp(-armReturn * dt));
        }
    }

    // 패턴이 손을 정하지 않을 때의 손 목표: 팔 각도(브레이크 늘어짐 포함)의 기본 손 자리를 어깨 깊이에 두고 이동 끌림을 더한다.
    private Vector3 DefaultHandTarget()
    {
        Vector2 hand = HandLocalAt(ArmAngle + breakArmAngle * breakWeight);
        return new Vector3(hand.x + handDragOffset, hand.y, shoulderDepth);
    }

    // 쉴드 브레이크 자세 비율을 갱신한다(breakSink가 0이면 쓰지 않는다).
    private void UpdateBreak(float dt)
    {
        if (breakSink <= 0f) { breakWeight = 0f; return; }
        if (shield == null && health != null) shield = health.enemyShieldSystem;
        bool breaking = shield != null && shield.IsBreaking;
        breakWeight = Mathf.MoveTowards(breakWeight, breaking ? 1f : 0f, dt / breakBlendTime);
    }

    /// <summary>지금 목표 값으로 Transform을 바로 맞춘다. 패턴이 같은 프레임에 칼끝 위치를 읽거나 판정하기 전에 부른다.</summary>
    public void ApplyPose()
    {
        if (BladeDirect) BladeAngle = BladeTarget;
        if (Blade3D)
        {
            ArmAngle = ArmTarget;
            Project3D();
        }
        if (rig != null)
        {
            float time = Time.time;
            float bob = bobAmplitude * hoverScale * (1f - .7f * breakWeight) * Mathf.Sin(time * Mathf.PI * 2f / bobPeriod + bobPhase);
            // 이동·공격 중에는 진자 흔들림을 줄인다(기울기 스프링이 움직임을 맡는다).
            float calm = Mathf.Clamp01(1f - Mathf.Abs(Lean) / 6f) * (InCombat ? .5f : 1f) * hoverScale;
            float sway = swayDegrees * calm * Mathf.Sin(time * Mathf.PI * 2f / swayPeriod + swayPhase);
            rig.localPosition = new Vector3(corePosition.x + BodyOffset.x, corePosition.y + bob + BodyOffset.y - breakSink * breakWeight, 0f);
            Tilt = Lean + sway + ExtraLean + breakLean * breakWeight;
            rig.localRotation = Quaternion.Euler(0f, 0f, Tilt);
        }
        // 월드 방향 겨눔: 화면에 그 방향이 되도록 좌우 반전·몸 기울기를 뺀 각도로 둔다(BladeLocalDirection(A + Tilt)가 반전 전 방향).
        if (BladeWorldAim && !Blade3D)
        {
            Vector2 aim = BladeWorldDirection.sqrMagnitude > 1e-8f ? BladeWorldDirection.normalized : Vector2.right;
            BladeAngle = BladeTarget = Mathf.Atan2(-aim.x * Facing, aim.y) * Mathf.Rad2Deg - Tilt;
            bladeVelocity = 0f;
        }
        if (HasArmIK) PlaceArm();
        else if (arm != null)
        {
            // 어깨 점이 제자리에 남도록 돌린다: p' = R(p - S) + S
            Quaternion turn = Quaternion.Euler(0f, 0f, ArmAngle);
            Vector3 shoulder = shoulderPosition;
            arm.localRotation = turn;
            arm.localPosition = shoulder - turn * shoulder;
        }
        GuardFloor();
        if (blade != null)
        {
            Vector2 hand = HandLocal;
            blade.localPosition = new Vector3(hand.x, hand.y, 0f);
            blade.localRotation = Quaternion.Euler(0f, 0f, BladeAngle);
            blade.localScale = new Vector3(1f, BladeLength, 1f);
        }
        bool front = Blade3D && BladeInFront;
        if (front != bladeFrontApplied)
        {
            bladeFrontApplied = front;
            for (int i = 0; i < bladeRenderers.Length; i++)
                if (bladeRenderers[i] != null) bladeRenderers[i].sortingOrder = bladeBaseOrders[i] + (front ? bladeFrontOrderOffset : 0);
        }
        int count = SideCount;
        for (int i = 0; i < count; i++) PlaceSide(i, count);
        SideFloorLift = 0f;
        if (sideFloorGuard) GuardSides(count);
        if (gear != null) gear.localRotation = Quaternion.Euler(0f, 0f, OrbitAngle * .5f);
    }

    // 두 관절 IK 팔: 손 목표(직접 지정 또는 기본 자리)에서 팔꿈치를 구해 막대·관절을 놓고 깊이로 앞뒤를 정한다.
    private void PlaceArm()
    {
        SolveArm(HandDirect ? HandTarget3D : handFollow, out hand3D, out elbow3D);
        // 직접 지정을 풀면 마지막 손 자리에서 기본 자리로 돌아간다.
        if (HandDirect) handFollow = hand3D;
        Vector3 shoulder = ShoulderLocal3D;
        PlaceBone(upperArm, shoulder, elbow3D, upperLength);
        PlaceBone(foreArm, elbow3D, hand3D, foreLength);
        if (elbowJoint != null) elbowJoint.localPosition = new Vector3(elbow3D.x, elbow3D.y, 0f);
        if (handJoint != null) handJoint.localPosition = new Vector3(hand3D.x, hand3D.y, 0f);
        SortArm(0, (shoulder.z + elbow3D.z) * .5f);
        SortArm(1, (elbow3D.z + hand3D.z) * .5f);
        SortArm(2, elbow3D.z);
        SortArm(3, hand3D.z);
    }

    /// <summary>
    /// 손 목표 target(Model 좌표 3D)에 대한 두 관절 IK: 팔 길이 안으로 당긴 손과, 극 벡터(elbowPole) 쪽으로 굽은 팔꿈치를 돌려준다.
    /// 패턴이 판정 자리를 계산할 때도 같은 식을 써서 보이는 손과 맞춘다.
    /// </summary>
    public void SolveArm(Vector3 target, out Vector3 hand, out Vector3 elbow)
    {
        Vector3 shoulder = ShoulderLocal3D;
        Vector3 delta = target - shoulder;
        float distance = delta.magnitude;
        Vector3 n = distance > 1e-5f ? delta / distance : Vector3.right;
        float reach = Mathf.Clamp(distance, Mathf.Abs(upperLength - foreLength) + .01f, (upperLength + foreLength) * .999f);
        hand = shoulder + n * reach;
        float a = (upperLength * upperLength - foreLength * foreLength + reach * reach) / (2f * reach);
        float h = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - a * a));
        Vector3 pole = elbowPole - Vector3.Dot(elbowPole, n) * n;
        if (pole.sqrMagnitude < 1e-6f)
        {
            // 극 벡터와 팔이 나란하면 뒤쪽(없으면 아래쪽)으로 굽힌다.
            pole = Vector3.left - Vector3.Dot(Vector3.left, n) * n;
            if (pole.sqrMagnitude < 1e-6f) pole = Vector3.down - Vector3.Dot(Vector3.down, n) * n;
        }
        elbow = shoulder + n * a + pole.normalized * h;
    }

    /// <summary>어깨를 중심으로 한 손 자리(Model 좌표 3D): 수평 각 yaw(도, 0 = 앞, 90 = 화면 쪽, 180 = 뒤), 높이 각 pitch(도, + = 위), 팔 길이 비율 reach.</summary>
    public Vector3 HandAround(float yaw, float pitch, float reach)
    {
        float y = yaw * Mathf.Deg2Rad, p = pitch * Mathf.Deg2Rad, cos = Mathf.Cos(p);
        return ShoulderLocal3D + new Vector3(cos * Mathf.Cos(y), Mathf.Sin(p), cos * Mathf.Sin(y)) * (ArmLength * reach);
    }

    /// <summary>기본 손 자리(handPosition, 어깨 깊이)의 어깨 기준 수평 각·높이 각(도)과 팔 길이 비율.</summary>
    public Vector3 RestHandAngles()
    {
        Vector3 delta = new Vector3(handPosition.x, handPosition.y, shoulderDepth) - ShoulderLocal3D;
        float length = delta.magnitude;
        if (length < 1e-5f || ArmLength <= 0f) return new Vector3(0f, 0f, 0f);
        float yaw = Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg;
        float pitch = Mathf.Asin(Mathf.Clamp(delta.y / length, -1f, 1f)) * Mathf.Rad2Deg;
        return new Vector3(yaw, pitch, length / ArmLength);
    }

    // 막대: 관절 from에 두고 to를 향해 화면에 투영한 각도로 돌린 뒤, 투영한 길이 비율만큼 길이 방향(X)으로만 줄인다(원근).
    private void PlaceBone(Transform bone, Vector3 from, Vector3 to, float length)
    {
        if (bone == null) return;
        Vector2 flat = new(to.x - from.x, to.y - from.y);
        float visible = flat.magnitude;
        bone.localPosition = new Vector3(from.x, from.y, 0f);
        if (visible > 1e-4f) bone.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(flat.y, flat.x) * Mathf.Rad2Deg);
        bone.localScale = new Vector3(Mathf.Max(minBoneLength, visible / Mathf.Max(.01f, length)), 1f, 1f);
    }

    private void SortArm(int part, float depth)
    {
        if (part >= armRenderers.Length) return;
        int front = depth > armFrontDepth ? 1 : 0;
        if (armFrontApplied[part] == front) return;
        armFrontApplied[part] = front;
        for (int r = 0; r < armRenderers[part].Length; r++)
            if (armRenderers[part][r] != null) armRenderers[part][r].sortingOrder = armBaseOrders[part][r] + front * armFrontOrderOffset;
    }

    // 작은 검 바닥 보호: 땅에 있을 때 칼끝(그림 원점에서 칼 방향 sideReach)이 바닥 + 여유보다 낮으면 그만큼 올려 그린다(표시만).
    private void GuardSides(int count)
    {
        if (controller == null || !controller.IsGrounded) return;
        float floor = transform.position.y + feetY + floorGuardMargin;
        for (int i = 0; i < count; i++)
        {
            var side = sides[i];
            if (side == null || SideOverrideWeight(i) >= .5f) continue;
            float lift = floor - side.TransformPoint(Vector3.up * sideReach).y;
            if (lift <= 0f) continue;
            side.position += Vector3.up * lift;
            SideFloorLift = Mathf.Max(SideFloorLift, lift);
        }
    }

    // 바닥 보호(비행형): 큰 검이 아래를 가리키는데 칼끝이 바닥 아래로 들어가면, 칼끝이 바닥 위 floorGuardMargin에 오도록 칼을 수평 쪽으로 든다.
    // 칼 방향으로 모터 광선 1회(아래를 가리킬 때만)이고, 바닥(위를 향한 면)에 닿을 때만 든다. 돌진 겨눔(BladeWorldAim)은 패턴이 경로를
    // 직접 재므로(칼끝이 지형 앞에서 멈춤) 건드리지 않는다. 스프링으로 따라가는 중이면 속도를 지워 바닥을 미는 진동이 없게 한다.
    private void GuardFloor()
    {
        FloorGuardLift = 0f;
        if (!floorGuard || BladeWorldAim || model == null || controller == null || controller.Motor == null) return;
        float reach = bladeReach * BladeLength;
        Vector2 dir = ModelDirection(BladeLocalDirection(BladeAngle));
        if (dir.y > -.05f || reach <= 0f) return;
        Vector2 hand = ModelPoint(HandLocal);
        // 패턴이 박힘 깊이(FloorGuardEmbed)를 주면 그만큼 바닥면 아래까지 허용한다(칼끝이 바닥에 박힌 모습).
        float margin = floorGuardMargin - FloorGuardEmbed;
        var hit = controller.Motor.RaycastEnvironment(hand, dir, Mathf.Max(.01f, reach + margin));
        if (hit.collider == null || hit.normal.y < .5f) return;
        // 칼끝 높이 = 손 높이 + 길이 × 방향 y ≥ 바닥 + 여유 → 방향 y의 하한
        float room = hand.y - (hit.point.y + margin);
        float minY = room <= 0f ? 0f : -Mathf.Min(1f, room / reach);
        if (dir.y >= minY) return;
        float side = Mathf.Abs(dir.x) > .01f ? Mathf.Sign(dir.x) : Facing;
        Vector2 lifted = new(side * Mathf.Sqrt(Mathf.Max(0f, 1f - minY * minY)), minY);
        // BladeWorldAim과 같은 식: 화면 방향 → Model 각도(좌우 반전·몸 기울기를 뺌)
        float angle = Mathf.Atan2(-lifted.x * Facing, lifted.y) * Mathf.Rad2Deg - Tilt;
        FloorGuardLift = Mathf.Abs(Mathf.DeltaAngle(BladeAngle, angle));
        BladeAngle = angle;
        bladeVelocity = 0f;
    }

    // 3D 방향을 화면(오른쪽을 볼 때 x·y)에 투영해 각도·보이는 길이·앞뒤를 정한다.
    private void Project3D()
    {
        BladeAngle = ProjectBlade(BladeDirection3D, BladeAngle, out float length, out bool front);
        BladeLength = length;
        BladeInFront = front;
        bladeVelocity = 0f;
    }

    /// <summary>
    /// 3D 칼 방향 d(오른쪽을 볼 때 x = 앞, y = 위, z = 화면 쪽)를 화면에 투영한 각도(도, 0 = 위)를 돌려준다.
    /// length는 보이는 길이 비율(최소 minBladeLength), front는 화면 쪽(코어 앞에 그림)인지. 화면 쪽을 똑바로 가리키면 fallbackAngle을 쓴다.
    /// 판정도 같은 투영을 써서 보이는 칼과 맞춘다.
    /// </summary>
    public float ProjectBlade(Vector3 d, float fallbackAngle, out float length, out bool front)
    {
        if (d.sqrMagnitude < 1e-8f) d = Vector3.up;
        d.Normalize();
        float flat = Mathf.Sqrt(d.x * d.x + d.y * d.y);
        length = Mathf.Max(minBladeLength, flat);
        front = d.z > .05f;
        // 날 방향 (-sin A, cos A) = (x, y) / flat → A = atan2(-x, y)
        return flat > 1e-3f ? Mathf.Atan2(-d.x, d.y) * Mathf.Rad2Deg : fallbackAngle;
    }

    /// <summary>팔 각도 armAngle(도)일 때 손 자리(Model 좌표): 어깨를 축으로 기본 손 자리를 돌린다.</summary>
    public Vector2 HandLocalAt(float armAngle)
    {
        Vector2 offset = handPosition - shoulderPosition;
        float rad = armAngle * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        return shoulderPosition + new Vector2(offset.x * cos - offset.y * sin, offset.x * sin + offset.y * cos);
    }

    /// <summary>오른쪽을 볼 때 기준 화면 각도(0 = 위)를 3D 방향(화면 평면, z = 0)으로 바꾼다.</summary>
    public static Vector3 Direction3D(float angle)
    {
        Vector2 d = BladeLocalDirection(angle);
        return new Vector3(d.x, d.y, 0f);
    }

    /// <summary>
    /// 공전 각 orbit(도)의 작은 검 자리·기울기·앞뒤(코어 기준, 오른쪽을 볼 때). 세로축을 도는 원을 살짝 위에서 본 타원이고,
    /// sin < 0인 반바퀴가 앞쪽(아래로 지나가며 코어 앞에 그림)이다. 칼끝은 아래(180도)이고 움직이는 쪽으로 조금 기운다.
    /// </summary>
    public static void CarouselPose(float orbit, Vector2 center, float radius, float depth, float tilt, float orbitSpeed,
        out Vector2 position, out float angle, out bool front)
    {
        float rad = orbit * Mathf.Deg2Rad;
        float sin = Mathf.Sin(rad), cos = Mathf.Cos(rad);
        position = center + new Vector2(cos * radius, sin * depth);
        front = sin < 0f;
        // 화면에서 좌우로 움직이는 빠르기(-sin)에 비례해 진행 쪽으로 칼끝이 뒤처지게 기운다(오른쪽으로 갈 때 칼끝이 왼쪽 뒤로).
        float travel = -sin * Mathf.Sign(orbitSpeed == 0f ? 1f : orbitSpeed);
        angle = 180f - tilt * travel;
    }

    private void PlaceSide(int index, int count)
    {
        var side = sides[index];
        if (side == null) return;
        CarouselPose(OrbitAngle + index * 360f / count, orbitCenter, orbitRadius, orbitDepth, swordTilt, currentOrbitSpeed,
            out Vector2 position, out float angle, out bool front);
        float weight = sideOverrideWeight != null && index < sideOverrideWeight.Length ? sideOverrideWeight[index] : 0f;
        if (weight > 0f)
        {
            // 패턴이 정한 자세와 섞는다. 월드 자리는 지금(이번 자세 적용 뒤) 부모 기준으로 바꾸고, 각도에서 몸 기울기를 뺀다.
            Vector2 target = sideOverridePosition[index];
            float targetAngle = sideOverrideAngle[index];
            if (sideOverrideWorld[index])
            {
                if (side.parent != null) target = side.parent.InverseTransformPoint(target);
                targetAngle -= Tilt;
            }
            position = Vector2.LerpUnclamped(position, target, weight);
            angle = Mathf.LerpAngle(angle, targetAngle, weight);
            if (weight >= .5f) front = sideOverrideFront[index];
        }
        side.localPosition = new Vector3(position.x, position.y, 0f);
        side.localRotation = Quaternion.Euler(0f, 0f, angle);
        if (sideFront == null || index >= sideFront.Length) return;
        if (sideFront[index] == front && sideRenderers[index].Length > 0 && sideRenderers[index][0].sortingOrder == Order(index, 0, front)) return;
        sideFront[index] = front;
        for (int r = 0; r < sideRenderers[index].Length; r++)
            if (sideRenderers[index][r] != null) sideRenderers[index][r].sortingOrder = Order(index, r, front);
    }

    private int Order(int index, int renderer, bool front) => sideBaseOrders[index][renderer] + (front ? frontOrderOffset : 0);

    // 찌르기 직선만 EnemySwingTrail로 그린다(베기는 FencerSlashRibbon이 스스로 기록·표시한다).
    private void UpdateTrail()
    {
        if (swingTrail == null) return;
        swingTrail.arcAlpha = 0f;
        swingTrail.thrust = ThrustEmitting ? 1f : 0f;
    }

    private void UpdateJet()
    {
        if (jet == null) return;
        var emission = jet.emission;
        emission.rateOverTime = jetRate * (1f + Mathf.Max(0f, JetBoost)) * (1f - .85f * breakWeight);
    }

    /// <summary>Model 좌표의 검 방향(0 = 위, + = 반시계).</summary>
    public static Vector2 BladeLocalDirection(float angle)
    {
        float rad = angle * Mathf.Deg2Rad;
        return new Vector2(-Mathf.Sin(rad), Mathf.Cos(rad));
    }

    /// <summary>Model 좌표(코어 원점, 오른쪽을 볼 때)의 점을 월드로 바꾼다. 좌우 반전·기울기·부유를 포함한다.</summary>
    public Vector2 ModelPoint(Vector2 local) => model != null ? (Vector2)model.TransformPoint(local) : (Vector2)transform.position + local;

    /// <summary>
    /// 몸 기울기 tilt(도)·몸 오프셋 bodyOffset일 때 기본 팔 자세 손의 월드 위치(위아래 떠 있음·흔들림 제외).
    /// 비행형 대각선 찌르기가 실행 자세(기수를 숙인 몸)로 경로를 미리 잴 때 쓴다.
    /// </summary>
    public Vector2 HandWorldAtPose(float tilt, Vector2 bodyOffset)
    {
        float rad = tilt * Mathf.Deg2Rad, cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
        Vector2 local = corePosition + bodyOffset + new Vector2(handPosition.x * cos - handPosition.y * sin, handPosition.x * sin + handPosition.y * cos);
        return (Vector2)transform.position + new Vector2(local.x * Facing, local.y);
    }

    /// <summary>큰 검 위의 점(손에서 칼끝 쪽으로 distance칸, Model 좌표 기준 방향 angle)을 월드로 바꾼다.</summary>
    public Vector2 BladePoint(float angle, float distance) => ModelPoint(HandLocal + BladeLocalDirection(angle) * distance);

    /// <summary>Model 좌표의 방향을 월드 단위 벡터로 바꾼다(좌우 반전 포함).</summary>
    public Vector2 ModelDirection(Vector2 local)
    {
        if (model == null) return local.normalized;
        Vector2 world = model.TransformVector(local);
        return world.sqrMagnitude > 1e-8f ? world.normalized : Vector2.right;
    }

    /// <summary>바닥에서 코어까지의 기본 높이(칸). 외형이 바닥에 붙지 않고 떠 있는 거리를 검증할 때 쓴다.</summary>
    public float HoverHeight => corePosition.y - feetY;
}
