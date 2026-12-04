using UnityEngine;

// HeavyFencer(헤비 펜서) 도약 내려꽂기(2026-12-04, 2차 — 기 모아 내려찍기와 같이 충격파 범위·효과·진동·소리를 키움).
// 몸을 낮췄다가 플레이어 위로 날아오르고(거짓된 기사 도약처럼 감속하며 정점에서 머뭇거림), 정점에서 큰 검과 작은 검 3자루를 칼끝 아래로
// 한 줄로 세우며 기를 모은 뒤 가속하며 내려꽂는다. 칼 대열이 지나간 자리와 착지 충격(대열 폭 전체), 대열 양 끝에서 바닥을 따라
// 퍼지는 충격파로 넓은 범위를 공격한다. 높이는 TrackingSlam과 같이 바닥에서 루트까지의 거리다.
// 날아오르는 소리·먼지는 launchFeedback, 정점에서 기 모으는 소리는 chargeFeedback, 꽂힐 때 폭발·진동·소리는 impactFeedback이다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Plunge")]
public class HeavyFencerPlungeDataSO : EnemyAbilityDataSO
{
    [Header("Windup")]
    [Tooltip("준비 자세: 몸을 낮추고(몸 오프셋 y) 손을 들어 큰 검을 세웁니다.")]
    public HeavyFencerPose crouchPose = new(40f, 50f, .88f, -10f, 0f, 0f, new Vector2(0f, -.5f), 3f);
    [Min(0f)] public float windupJetBoost = 3f;

    [Header("Rise (Execute)")]
    [Tooltip("날아오르는 자세: 손을 높이 들고 큰 검을 세웁니다.")]
    public HeavyFencerPose risePose = new(30f, 62f, .9f, -15f, 0f, 0f, Vector2.zero, -2f);
    [Tooltip("올라갈 루트 높이: 발밑 바닥에서 riseHeight(칸), 그리고 플레이어보다 abovePlayer(칸) 이상 위입니다. 천장에 닿으면 그 높이에서 멈춥니다.")]
    [Min(0f)] public float riseHeight = 8.3f;
    [Min(0f)] public float abovePlayer = 7.4f;
    [Tooltip("상승 속도(칸/초): 남은 높이 × riseGain을 riseSpeed까지(감속하며 정점에서 머뭇거림), 가장 느릴 때 minRiseSpeed입니다.")]
    [Min(1f)] public float riseSpeed = 30f;
    [Min(.1f)] public float riseGain = 7f;
    [Min(.1f)] public float minRiseSpeed = 4f;
    [Tooltip("올라가며 플레이어 x로 따라가는 최대 속도·겨눔 중 최대 속도(칸/초)와 가속도(칸/초², 남은 거리 안에서 제동)입니다.")]
    [Min(0f)] public float riseTrackSpeed = 22f;
    [Min(0f)] public float aimTrackSpeed = 10f;
    [Min(1f)] public float trackAcceleration = 120f;
    [Tooltip("상승이 이 시간(초) 안에 끝나지 않으면 그 높이에서 겨눕니다.")]
    [Min(.05f)] public float riseTimeout = .9f;

    [Header("Charge (Aim)")]
    [Tooltip("정점에서 높이를 지키며 기를 모으는 시간(초)입니다. 이 동안 칼 대열을 세우고 칼마다 바닥까지 예고선을 그립니다.")]
    [Min(.05f)] public float aimTime = .7f;
    [Tooltip("칼 대열이 서는 데 걸리는 시간(초)과 플레이어 x를 따라가는 시간(초 — 그 뒤에는 자리를 고정해 피할 틈을 줍니다)입니다.")]
    [Min(.02f)] public float formTime = .25f;
    [Min(0f)] public float trackTime = .42f;
    [Tooltip("내려꽂는 자세: 손을 들고 큰 검을 똑바로 아래로 늘어뜨립니다. 작은 검은 이 손 x를 기준으로 좌우 대칭으로 섭니다.")]
    public HeavyFencerPose plungePose = new(15f, 50f, .9f, 180f, 0f, 0f, Vector2.zero, 0f);
    [Tooltip("작은 검 대열 간격(칸): 큰 검 반대편(손 x 대칭)에 한 자루, 그 바깥으로 이 간격마다 좌우 번갈아 한 자루씩 섭니다.")]
    [Min(.2f)] public float formationSpacing = 3.6f;
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .45f;
    public Color previewColor = new(1f, .05f, .05f, 1f);
    public LayerMask previewBlockMask = 64;
    [Tooltip("기를 모으는 동안 칼끝이 떨리는 각도(도)와 빠르기(회/초), 끝의 계속 이어지는 화면 떨림 세기입니다.")]
    [Min(0f)] public float trembleDegrees = 1.5f;
    [Min(1f)] public float trembleFrequency = 20f;
    [Min(0f)] public float chargeRumble = .1f;

    [Header("Plunge")]
    [Tooltip("낙하 속도(칸/초): 출발 속도에서 가속도(칸/초²)로 최고 속도까지 빨라집니다.")]
    [Min(0f)] public float fallStartSpeed = 12f;
    [Min(0f)] public float fallAcceleration = 160f;
    [Min(1f)] public float fallSpeed = 48f;
    [Tooltip("칼끝이 바닥면 아래로 박히는 깊이(칸)입니다. 큰 검 칼끝이 이 깊이에 닿으면 멈추고(몸은 꽂은 칼에 받쳐 떠 있음), 회수 때 내려옵니다.")]
    [Min(0f)] public float embedDepth = .3f;
    [Tooltip("바닥을 찾는 아래 방향 광선 길이(칸)입니다.")]
    [Min(1f)] public float floorSearchDistance = 20f;
    [Tooltip("떨어지기 시작해 이 시간(초)이 지나도 닿지 않으면 그 자리에서 꽂습니다(바닥 없는 곳에서 멈추지 않게).")]
    [Min(.05f)] public float fallTimeout = 1.2f;
    [Tooltip("꽂힌 채 머무는 시간(초)입니다.")]
    [Min(0f)] public float holdTime = .55f;
    [Tooltip("꽂힌 순간 자세를 멈추는 시간(초)과, 이어서 몸이 반동으로 내려앉았다 돌아오는 깊이(칸)입니다.")]
    [Min(0f)] public float hitStopTime = .083f;
    [Min(0f)] public float recoilSink = .25f;
    [Tooltip("꽂힌 뒤 계속 이어지는 화면 떨림 세기와 그것이 잦아드는 시간(초)입니다.")]
    [Min(0f)] public float impactRumble = .4f;
    [Min(.05f)] public float rumbleDecayTime = .9f;
    [Tooltip("회수 때 작은 검을 뽑아 올리는 높이(칸)입니다.")]
    [Min(0f)] public float pullHeight = 1.6f;
    [Tooltip("날아오르고 꽂히는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float executeOrbitSpeed = 720f;

    [Header("Shockwave")]
    [Tooltip("칼 대열 양 끝에서 바닥을 따라 바깥으로 퍼지는 충격파의 최대 거리(칸)입니다. 벽·발판 끝에서 멈춥니다.")]
    [Min(0f)] public float waveDistance = 10f;
    [Tooltip("충격파 출발 속도·가속도·최고 속도(칸/초, 칸/초²)입니다.")]
    [Min(.1f)] public float waveStartSpeed = 6f;
    [Min(0f)] public float waveAcceleration = 40f;
    [Min(.1f)] public float waveMaxSpeed = 22f;
    [Tooltip("충격파 판정 높이(칸, 바닥 위)와 벽·발판 끝을 재는 간격(칸)입니다.")]
    [Min(.1f)] public float waveHeight = 1.3f;
    [Min(.2f)] public float waveProbeStep = .4f;
    public HeavyFencerShockwaveVisual shockwaveVisualPrefab;

    [Header("Damage")]
    [Tooltip("칼 대열·착지 충격 피해입니다. 충격파와 합쳐 한 번 내려꽂기에서 Player를 한 번만 맞힙니다.")]
    public WeaponBaseSO.DamageInfo plungeDamageInfo = new() { damage = 40f };
    [Tooltip("바닥 충격파 피해입니다.")]
    public WeaponBaseSO.DamageInfo waveDamage = new() { damage = 26f };
    [Tooltip("떨어지는 칼 대열 판정: 칼끝에서 위로 덮는 높이(칸)와 대열 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float bladeHitHeight = 2.4f;
    [Min(0f)] public float bladeHitMargin = .6f;
    [Tooltip("착지 충격 판정: 바닥 위 높이(칸)와 대열 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float impactHeight = 2f;
    [Min(0f)] public float impactMargin = 1.5f;

    [Header("Feedback")]
    [Tooltip("날아오를 때 발밑에서 재생합니다(추진 소리·먼지).")]
    public FeedbackDataSO launchFeedback;
    [Tooltip("정점에서 기를 모으기 시작할 때 큰 검에서 재생합니다.")]
    public FeedbackDataSO chargeFeedback;
    [Tooltip("칼이 바닥에 꽂힐 때 바닥 점에서 재생합니다(폭발·큰 진동·소리).")]
    public FeedbackDataSO impactFeedback;
}
