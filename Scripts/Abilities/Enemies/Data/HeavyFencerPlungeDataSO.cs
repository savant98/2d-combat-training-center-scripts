using UnityEngine;

// HeavyFencer(헤비 펜서) 도약 내려꽂기(2026-12-04): 플레이어 위로 빠르게 날아올라 큰 검과 작은 검 3자루를 칼끝 아래로 한 줄로 세우고
// 그대로 내려꽂는다. 칼 대열이 지나간 자리와 착지 충격(대열 폭 전체)을 판정해 넓은 범위를 공격한다.
// 높이는 TrackingSlam과 같이 바닥에서 루트까지의 거리다. 날아오르는 소리·먼지는 launchFeedback, 꽂힐 때 폭발·진동·소리는 impactFeedback이다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Heavy Fencer Plunge")]
public class HeavyFencerPlungeDataSO : EnemyAbilityDataSO
{
    [Header("Windup")]
    [Tooltip("준비 때 몸(Rig)을 낮추는 깊이(칸)와 추진기 방출 배율입니다.")]
    [Min(0f)] public float crouchDepth = .25f;
    [Min(0f)] public float windupJetBoost = 3f;
    [Tooltip("준비·상승 때 큰 검을 드는 휘두르는 면 각도(도, 0 = 칼끝 위, - = 뒤)와 팔 각도(도, + = 손이 위·뒤)입니다.")]
    public float raiseSwing = -10f;
    public float raiseArm = 40f;

    [Header("Rise (Execute)")]
    [Tooltip("올라갈 루트 높이: 발밑 바닥에서 riseHeight(칸), 그리고 플레이어보다 abovePlayer(칸) 이상 위입니다. 천장에 닿으면 그 높이에서 멈춥니다.")]
    [Min(0f)] public float riseHeight = 5.6f;
    [Min(0f)] public float abovePlayer = 4.8f;
    [Min(1f)] public float riseSpeed = 24f;
    [Tooltip("올라가며 플레이어 x로 따라가는 최대 속도·겨눔 중 최대 속도(칸/초)와 가속도(칸/초², 남은 거리 안에서 제동)입니다.")]
    [Min(0f)] public float riseTrackSpeed = 22f;
    [Min(0f)] public float aimTrackSpeed = 12f;
    [Min(1f)] public float trackAcceleration = 120f;
    [Tooltip("상승이 이 시간(초) 안에 끝나지 않으면 그 높이에서 겨눕니다.")]
    [Min(.05f)] public float riseTimeout = .7f;

    [Header("Aim")]
    [Tooltip("높이를 지키며 플레이어 위를 따라가는 시간(초)입니다. 이 동안 칼 대열을 세우고 칼마다 바닥까지 예고선을 그립니다.")]
    [Min(.05f)] public float aimTime = .32f;
    [Tooltip("칼 대열이 서는 데 걸리는 시간(초)입니다.")]
    [Min(.02f)] public float formTime = .16f;
    [Tooltip("내려꽂을 때 큰 검을 쥔 팔 각도(도, - = 손이 앞 아래로)입니다. 작은 검은 이 손 x를 기준으로 좌우 대칭으로 섭니다.")]
    public float plungeArm = -40f;
    [Tooltip("작은 검 대열 간격(칸): 큰 검 반대편(손 x 대칭)에 한 자루, 그 바깥으로 이 간격마다 좌우 번갈아 한 자루씩 섭니다.")]
    [Min(.2f)] public float formationSpacing = 1.9f;
    public LaserPreviewLine previewLinePrefab;
    [Min(.01f)] public float previewWidth = .32f;
    public Color previewColor = new(1f, .05f, .05f, 1f);
    public LayerMask previewBlockMask = 64;

    [Header("Plunge")]
    [Min(1f)] public float fallSpeed = 34f;
    [Tooltip("칼끝이 바닥면 아래로 박히는 깊이(칸)입니다. 큰 검 칼끝이 이 깊이에 닿으면 멈추고(몸은 꽂은 칼에 받쳐 떠 있음), 회수 때 내려옵니다.")]
    [Min(0f)] public float embedDepth = .2f;
    [Tooltip("바닥을 찾는 아래 방향 광선 길이(칸)입니다.")]
    [Min(1f)] public float floorSearchDistance = 16f;
    [Tooltip("떨어지기 시작해 이 시간(초)이 지나도 닿지 않으면 그 자리에서 꽂습니다(바닥 없는 곳에서 멈추지 않게).")]
    [Min(.05f)] public float fallTimeout = 1.2f;
    [Tooltip("꽂힌 채 머무는 시간(초)입니다.")]
    [Min(0f)] public float holdTime = .3f;
    [Tooltip("회수 때 작은 검을 뽑아 올리는 높이(칸)입니다.")]
    [Min(0f)] public float pullHeight = .7f;
    [Tooltip("날아오르고 꽂히는 동안 작은 검 공전 속도(도/초)입니다.")]
    public float executeOrbitSpeed = 720f;

    [Header("Damage")]
    [Tooltip("칼 대열·착지 충격 피해입니다. 한 번 내려꽂기에서 Player를 한 번만 맞힙니다.")]
    public WeaponBaseSO.DamageInfo plungeDamageInfo = new() { damage = 34f };
    [Tooltip("떨어지는 칼 대열 판정: 칼끝에서 위로 덮는 높이(칸)와 대열 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float bladeHitHeight = 1.4f;
    [Min(0f)] public float bladeHitMargin = .35f;
    [Tooltip("착지 충격 판정: 바닥 위 높이(칸)와 대열 양옆 여유(칸)입니다.")]
    [Min(.1f)] public float impactHeight = 1.6f;
    [Min(0f)] public float impactMargin = .9f;

    [Header("Feedback")]
    [Tooltip("날아오를 때 발밑에서 재생합니다(추진 소리·먼지).")]
    public FeedbackDataSO launchFeedback;
    [Tooltip("칼이 바닥에 꽂힐 때 바닥 점에서 재생합니다(폭발·큰 진동·소리).")]
    public FeedbackDataSO impactFeedback;
}
