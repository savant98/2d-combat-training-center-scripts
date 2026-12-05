using UnityEngine;
using UnityEngine.Serialization;

// HeavyFencer(헤비 펜서) 도약 내려꽂기(2026-12-04, 2차 — 기 모아 내려찍기와 같이 충격파 범위·효과·진동·소리를 키움).
// 몸을 낮췄다가 플레이어 위로 날아오르고(거짓된 기사 도약처럼 감속하며 정점에서 머뭇거림), 정점에서 큰 검과 작은 검 3자루를 칼끝 아래로
// 한 줄로 세우며 기를 모은 뒤 몸과 큰 검이 먼저 가속하며 내려꽂히고, 떠서 기다리던 작은 검이 차례로 떨어져 꽂힌다(4차, 2026-12-05).
// 몸·큰 검이 지나간 자리와 착지 충격, 작은 검이 떨어진 자리와 꽂힌 둘레로 넓은 범위를 공격한다(바닥을 따라 퍼지던 2차 충격파는 4차에 삭제).
// 높이는 TrackingSlam과 같이 바닥에서 루트까지의 거리다.
// 날아오르는 소리·먼지는 launchFeedback, 정점에서 기 모으는 소리는 chargeFeedback, 꽂힐 때 폭발·진동·소리는 impactFeedback,
// 작은 검이 꽂힐 때마다 sideImpactFeedback이다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Plunge")]
public class HeavyFencerPlungeDataSO : EnemyAbilityDataSO
{
    [Header("Windup")]
    [Tooltip("준비 자세: 몸을 낮추고(몸 오프셋 y) 손을 들어 큰 검을 세웁니다.")]
    public HeavyFencerPose crouchPose = new(40f, 50f, .88f, -10f, 0f, 0f, new Vector2(0f, -.38f), 3f);
    [Min(0f)] public float windupJetBoost = 3f;

    [Header("Rise (Execute)")]
    [Tooltip("날아오르는 자세: 손을 높이 들고 큰 검을 세웁니다.")]
    public HeavyFencerPose risePose = new(30f, 62f, .9f, -15f, 0f, 0f, Vector2.zero, -2f);
    [Tooltip("올라갈 루트 높이: 발밑 바닥에서 riseHeight(칸), 그리고 플레이어보다 abovePlayer(칸) 이상 위입니다. 천장에 닿으면 그 높이에서 멈춥니다.")]
    [Min(0f)] public float riseHeight = 6.6f;
    [Min(0f)] public float abovePlayer = 6f;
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
    [Tooltip("정점에서 높이를 지키며 기를 모으는 시간(초)입니다. 이 동안 코어를 들어 올리고 작은 검을 공전에서 대열로 돌려 바닥 예고선 하나를 그립니다.")]
    [Min(.05f)] public float aimTime = .7f;
    [Tooltip("큰 검이 아래를 향하는 데 걸리는 시간(초)과 플레이어 x를 따라가는 시간(초 — 그 뒤에는 자리를 고정해 피할 틈을 줍니다)입니다.")]
    [Min(.02f)] public float formTime = .25f;
    [Min(0f)] public float trackTime = .42f;
    [Tooltip("내려꽂는 자세: 손을 높이 들고 큰 검을 아래로 겨눕니다. 작은 검은 큰 검을 기준으로 좌우 대칭으로 섭니다.")]
    public HeavyFencerPose plungePose = new(15f, 72f, .99f, 180f, 0f, 0f, Vector2.zero, 0f);
    [Tooltip("낙하 직전 들어 올린 자세입니다. 코어를 위로 들어 뒤로 젖히고 손잡이를 어깨 쪽으로 당깁니다.")]
    public HeavyFencerPose aimRaisedPose = new(48f, 83f, .88f, 145f, 18f, 0f, new Vector2(-.13f, .78f), 12f);
    [Tooltip("겨눔 시간 0~1에 따른 들어 올리는 자세의 비율(0~1)입니다.")]
    public AnimationCurve aimRaiseCurve = new(new Keyframe(0f, 0f), new Keyframe(.24f, .06f), new Keyframe(.72f, .85f), new Keyframe(1f, 1f));
    [Tooltip("낙하 첫 구간에서 든 어깨를 내리며 검을 아래로 휘두르는 시간(초)입니다.")]
    [Min(.02f)] public float releasePoseTime = .13f;
    [Tooltip("공전에서 대열로 옮길 때 작은 검이 안팎으로 도는 최대 각도입니다.")]
    [Range(0f, 90f)] public float formationTurn = 70f;
    [Tooltip("작은 검 대열 간격(칸): 큰 검 반대편(손 x 대칭)에 한 자루, 그 바깥으로 이 간격마다 좌우 번갈아 한 자루씩 섭니다(5차에 2.7 → 4.05, 1.5배).")]
    [Min(.2f)] public float formationSpacing = 4.05f;
    [Tooltip("예고선: 몸 가운데(칼 대열 중심)에서 바닥까지 코어 너비의 예고선 하나를 그립니다.")]
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = 1.62f;
    public Color previewColor = new(1f, .05f, .05f, 1f);
    public LayerMask previewBlockMask = 64;
    [Tooltip("기를 모으는 동안 칼끝이 떨리는 각도(도)와 빠르기(회/초), 끝의 계속 이어지는 화면 떨림 세기입니다.")]
    [Min(0f)] public float trembleDegrees = 1.5f;
    [Min(1f)] public float trembleFrequency = 20f;
    [Min(0f)] public float chargeRumble = .1f;

    [Header("Plunge")]
    [Tooltip("낙하 속도(칸/초): 출발 속도에서 가속도(칸/초²)로 최고 속도까지 빨라집니다.")]
    [Min(0f)] public float fallStartSpeed = 15f;
    [Min(0f)] public float fallAcceleration = 195f;
    [Min(1f)] public float fallSpeed = 52f;
    [Tooltip("모터가 착지할 때 칼끝이 바닥면 아래로 박히는 깊이(칸)입니다.")]
    [Min(0f)] public float embedDepth = .225f;
    [Tooltip("착지 순간 바닥부터 코어 중심까지의 높이입니다. 코어 그림의 아래 가장자리가 바닥에 닿는 값으로 맞춥니다.")]
    [Min(0f)] public float coreContactHeight = .52f;
    [Tooltip("착지 자세로 전환하기 시작하는 발밑 높이(칸)입니다.")]
    [Min(.1f)] public float landingBlendHeight = 2.6f;
    [Tooltip("바닥을 찾는 아래 방향 광선 길이(칸)입니다.")]
    [Min(1f)] public float floorSearchDistance = 20f;
    [Tooltip("이 시간(초)까지 바닥에 닿지 않으면 회수 단계로 넘어갑니다.")]
    [Min(.05f)] public float fallTimeout = 1.2f;
    [Header("Landing Recoil")]
    [Tooltip("꽂힌 순간 눌린 자세를 유지하는 시간과, 그 뒤 반동을 재생하는 시간(초)입니다.")]
    [Min(0f)] public float hitStopTime = .05f;
    [Min(0f)] public float holdTime = .62f;
    [Tooltip("칼끝이 박힌 동안 코어가 튀어 오르는 높이(칸)와 뒤로 젖혀지는 각도입니다.")]
    [FormerlySerializedAs("recoilSink"), Min(0f)] public float recoilRise = .82f;
    [Min(0f)] public float recoilLean = 14f;
    [Tooltip("반동 시간과 강도를 0~1로 표시합니다. 빠르게 튀었다가 한 번 더 작게 흔들리고 눌린 자세로 돌아옵니다.")]
    public AnimationCurve recoilCurve = new(
        new Keyframe(0f, 0f), new Keyframe(.23f, 1f), new Keyframe(.52f, .14f),
        new Keyframe(.73f, .32f), new Keyframe(1f, 0f));
    [Tooltip("꽂힌 뒤 계속 이어지는 화면 떨림 세기와 그것이 잦아드는 시간(초)입니다. 한 번에 터지는 떨림(impactFeedback)은 상한에 걸리므로 큰 떨림은 이 값으로 키웁니다.")]
    [Min(0f)] public float impactRumble = .75f;
    [Min(.05f)] public float rumbleDecayTime = 1.2f;
    [Tooltip("회수 때 작은 검을 뽑아 올리는 높이(칸)입니다.")]
    [Min(0f)] public float pullHeight = 1.2f;
    [Tooltip("날아오르고 꽂히는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float executeOrbitSpeed = 720f;

    [Header("Sequential Side Blades")]
    [Tooltip("몸과 큰 검이 꽂힌 뒤 첫 작은 검이 떨어지기 시작할 때까지(초)와 작은 검 사이 간격(초)입니다. 작은 검은 그때까지 정점의 대열 자리에 떠 있습니다. 큰 검에 가까운 칼부터 좌우 번갈아 떨어집니다.")]
    [Min(0f)] public float sideDropDelay = .1f;
    [Min(0f)] public float sideDropInterval = .14f;
    [Tooltip("작은 검 낙하 출발 속도·가속도·최고 속도(칸/초, 칸/초²)입니다.")]
    [Min(0f)] public float sideFallStartSpeed = 14f;
    [Min(0f)] public float sideFallAcceleration = 260f;
    [Min(1f)] public float sideFallSpeed = 62f;
    [Tooltip("떨어지는 작은 검 판정 반폭(칸, 높이는 bladeHitHeight)과 꽂힐 때 충격 판정 반폭(칸, 높이는 impactHeight)입니다.")]
    [Min(.05f)] public float sideHitHalfWidth = .6f;
    [Min(.05f)] public float sideImpactHalfWidth = 1.2f;
    [Tooltip("작은 검이 꽂힐 때마다 다시 거는 화면 떨림 세기와 그것이 잦아드는 시간(초)입니다(큰 떨림과 겹치면 큰 쪽).")]
    [Min(0f)] public float sideImpactRumble = .45f;
    [Min(.05f)] public float sideRumbleDecayTime = .35f;
    [Tooltip("마지막 작은 검이 꽂힌 뒤 칼을 뽑기 전까지 머무는 시간(초)입니다.")]
    [Min(0f)] public float sideSettleTime = .2f;

    [Header("Damage")]
    [Tooltip("몸·큰 검 낙하·착지 충격과 작은 검 낙하·꽂힘 피해입니다. 모두 합쳐 한 번 내려꽂기에서 Player를 한 번만 맞힙니다.")]
    public WeaponBaseSO.DamageInfo plungeDamageInfo = new() { damage = 40f };
    [Tooltip("떨어지는 칼 판정: 칼끝에서 위로 덮는 높이(칸)와 몸·큰 검 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float bladeHitHeight = 1.8f;
    [Min(0f)] public float bladeHitMargin = .45f;
    [Tooltip("착지 충격 판정: 바닥 위 높이(칸)와 몸·큰 검 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float impactHeight = 1.5f;
    [Min(0f)] public float impactMargin = 1.125f;

    [Header("Feedback")]
    [Tooltip("날아오를 때 발밑에서 재생합니다(추진 소리·먼지).")]
    public FeedbackDataSO launchFeedback;
    [Tooltip("정점에서 기를 모으기 시작할 때 큰 검에서 재생합니다.")]
    public FeedbackDataSO chargeFeedback;
    [Tooltip("몸과 큰 검이 바닥에 꽂힐 때 바닥 점에서 재생합니다(폭발·큰 진동·소리).")]
    public FeedbackDataSO impactFeedback;
    [Tooltip("본체가 바닥에 닿을 때 충격 효과음과 함께 재생할 타격음입니다.")]
    public FeedbackDataSO impactAccentFeedback;
    [Tooltip("작은 검이 하나씩 꽂힐 때마다 그 칼 아래 바닥 점에서 재생합니다(작은 폭발·진동·소리).")]
    public FeedbackDataSO sideImpactFeedback;
}
