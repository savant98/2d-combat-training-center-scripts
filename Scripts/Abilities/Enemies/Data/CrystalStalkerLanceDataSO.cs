using UnityEngine;
using UnityEngine.Serialization;

// 결정 잠행기 결정 창 발사(2026-12-18 사용자 변경 — "공중에서 쏘는 게 어색하니 바닥에 누워서 포물선으로", 예고선은 없앰, 사거리는 넓게):
// 몸을 띠 가운데 축으로 90도 눕히며 바닥에 내려앉고 → 바닥에 닿은 뒤쪽을 축으로 앞(창)을 들어 Player에게 닿는 발사 각을 잡고(준비)
// → 창이 몸에서 떨어져 포물선으로 날아가 지형에 꽂힌 뒤 빛을 잃고 사라지고(실행) → 다시 일어선 뒤 새 창이 자라난다(회수).
// 창이 지나간 구간 전체를 모터 질의로 검사하고, 한 번 쏠 때 Player마다 한 번만 맞힌다.
// 2026-12-18 검수 지시 2차: 앞을 들며 발사 장치가 돌고 떨며(spinUp), 탄두는 지형·Player에 닿으면 터진다(폭발 피해 없음). 사거리 1.5배.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Crystal Stalker Lance")]
public class CrystalStalkerLanceDataSO : EnemyAbilityDataSO
{
    [Header("Lie Down (Windup)")]
    [Tooltip("몸이 90도 누우며 바닥에 내려앉는 시간(초)입니다.")]
    [Min(.05f)] public float tiltTime = .3f;
    [Tooltip("다 누운 뒤 몸이 살짝 튀었다 가라앉는 각도(도)와 시간(초)입니다.")]
    [Min(0f)] public float tiltBounceDegrees = 5f;
    [Min(.01f)] public float tiltBounceTime = .14f;

    [Header("Aim (Windup)")]
    [Tooltip("누운 뒤 앞(창)을 들어 발사 각을 잡는 시간(초)입니다. 준비가 끝나기 aimLockTime 전까지 Player를 따라갑니다.")]
    [Min(.05f)] public float raiseTime = .3f;
    [Min(0f)] public float aimLockTime = .12f;
    [Tooltip("기본 발사 각(도, 수평 위)입니다. Player가 높아 이 각으로 닿지 않으면 maxLaunchAngle까지 높입니다.")]
    [Range(5f, 80f)] public float launchAngle = 35f;
    [Range(5f, 85f)] public float maxLaunchAngle = 65f;

    [Header("Launcher Spin (Windup)")]
    [Tooltip("앞을 들기 시작해 발사 장치 회전이 가장 빨라질 때까지 걸리는 시간(초)입니다. 떨림도 함께 커집니다.")]
    [Min(.05f)] public float spinUpTime = .5f;
    [Tooltip("쏜 뒤 회전이 멈출 때까지 걸리는 시간(초)입니다.")]
    [Min(.05f)] public float spinDownTime = .4f;

    [Header("Flight (Execute)")]
    [Tooltip("창에 걸리는 중력(칸/초²)입니다. 발사 속도는 이 값과 발사 각으로 Player 자리에 떨어지게 계산합니다.")]
    [Min(.1f)] public float shotGravity = 22f;
    [Tooltip("발사 속도(칸/초) 범위입니다. 계산한 속도가 벗어나면 이 범위로 자릅니다.")]
    [Min(.1f)] public float minSpeed = 6f;
    [Min(.1f)] public float maxSpeed = 24f;
    [Tooltip("창이 날 수 있는 최대 시간(초)입니다. 지나도 꽂히지 않으면 그 자리에서 사라집니다.")]
    [Min(.1f)] public float maxFlightTime = 2.5f;
    [Tooltip("지형에 꽂힐 때 창 끝이 들어가는 깊이(칸)입니다.")]
    [Min(0f)] public float embedDepth = .15f;
    [Tooltip("탄두가 터진 뒤 남은 Trail이 사라질 때까지 기다리는 시간(초)입니다.")]
    [Min(.01f)] public float fadeTime = .4f;
    [Tooltip("탄두가 Player(서버 코어 포함)에 닿으면 그 자리에서 터집니다. 끄면 지형에 닿을 때만 터집니다.")]
    public bool explodeOnTarget = true;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo lanceDamageInfo = new() { damage = 20f };
    [Tooltip("창 판정 상자의 두께(칸)입니다. 창 밑동 폭에 맞춥니다.")]
    [Min(.05f)] public float lanceHitThickness = .55f;

    [Header("Recover")]
    [Tooltip("다시 일어서는 시간(초)입니다. 그 뒤 regrowTime 동안 새 창이 자랍니다. 둘의 합이 recoverTime보다 길면 그만큼 기다립니다.")]
    [Min(.01f)] public float standUpTime = .4f;
    [Min(.01f)] public float regrowTime = .6f;

    [Header("Feedback")]
    [Tooltip("다 누웠을 때 재생합니다.")]
    public FeedbackDataSO tiltFeedback;
    [Tooltip("앞을 들며 발사 장치가 돌기 시작할 때 창 밑동에서 재생합니다.")]
    public FeedbackDataSO spinUpFeedback;
    [Tooltip("창을 쏠 때 창 밑동에서 재생합니다.")]
    public FeedbackDataSO fireFeedback;
    [Tooltip("탄두가 지형·Player에 닿아 터질 때 그 자리에서 재생합니다(피해 없음).")]
    [FormerlySerializedAs("wallHitFeedback")] public FeedbackDataSO impactFeedback;
    [Tooltip("다시 일어설 때 재생합니다.")]
    public FeedbackDataSO standFeedback;
    [Tooltip("새 창이 자라기 시작할 때 재생합니다.")]
    public FeedbackDataSO regrowFeedback;
}
