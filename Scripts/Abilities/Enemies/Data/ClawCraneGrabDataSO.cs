using UnityEngine;

// 집게 크레인 잡아 돌려 내려찍기 값(2026-12-19 광산 새 적, 2026-12-20 4차 검수 '케이블을 줄이지 않고 2바퀴·Ease 가속·진동·폭발'). 패턴: ClawCraneGrabAbility.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Claw Crane Grab")]
public class ClawCraneGrabDataSO : FlyingAbilityDataSO
{
    [Header("Approach")]
    [Tooltip("Player 머리 위 떠 있는 높이(Player 가운데 기준, 칸). 천장이 낮으면 그만큼 낮춘다.")]
    [Min(2f)] public float hoverHeight = 5.4f;
    [Tooltip("시작할 수 있는 Player와의 가로 거리(칸)")]
    [Min(0f)] public float maxStartDistance = 10f;
    [Tooltip("준비 시간이 지나도 공격할 자리에 가로로 이 거리(칸) 안에 들 때까지 준비를 늘린다 — 멀리서 고른 공격이 Player에게서 떨어진 곳에 나가지 않게. 세로는 이 거리 안이거나 천장·배관에 막혀 더 못 다가가면 된다.")]
    [Min(.05f)] public float arriveDistance = .5f;
    [Tooltip("자리를 따라가며 준비를 늘릴 수 있는 최대 시간(초). 이 안에 못 닿으면 공격을 내지 않고 그만둔다(쿨타임은 적용).")]
    [Min(0f)] public float maxApproachTime = 3f;
    [Tooltip("시작하려면 Player 위로 이만큼은 떠 있을 수 있어야 한다(칸)")]
    [Min(1f)] public float minHoverHeight = 3.8f;
    [Tooltip("돌릴 때 잡은 자리가 천장에 닿지 않게 둘 여유(칸)")]
    [Min(0f)] public float ceilingMargin = .9f;
    [Tooltip("시작하려면 대상 아래 이 깊이(칸) 안에 바닥이 있어야 한다 — 낭떠러지 위에서 패대기친 뒤 길게 떨어지지 않게")]
    [Min(1f)] public float slamFloorSearch = 20f;
    [Tooltip("준비 마지막 이 시간(초)에 매달린 집게의 흔들림을 가라앉힌다(낙하가 바로 아래로 떨어지게)")]
    [Min(0f)] public float settleTime = .3f;

    [Header("Drop")]
    [Min(1f)] public float dropSpeed = 24f;
    [Tooltip("집게 안 잡는 원 반지름(칸)")]
    [Min(.1f)] public float catchRadius = .85f;
    [Tooltip("잡은 자리를 Player 가운데보다 이만큼 더 내린다(칸)")]
    public float dropOvershoot = .3f;
    [Tooltip("준비 동안 케이블 길이(집게가 Player 머리 위에 있게)")]
    [Min(.2f)] public float windupCable = .4f;
    public float jawOpen = 36f;
    public float jawClosed = -3f;
    [Min(0f)] public float missHold = .3f;

    [Header("Spin")]
    [Tooltip("집게를 닫는 시간(초). 그동안 집게가 잡힌 Player 가운데까지 내려가 감싼다.")]
    [Min(.01f)] public float clampTime = .12f;
    [Tooltip("잡은 뒤 들어 올리는 시간(초) — 케이블을 돌릴 길이로 늘리고, 돌리는 원 아래 끝(잡힌 Player 발)이 바닥에서 뜨게 몸을 올린다(감아올리지 않는다)")]
    [Min(.01f)] public float liftTime = .35f;
    [Tooltip("적정 돌리기 케이블(칸, 잡은 자리 반지름 = 케이블 + 1.40). 잡은 케이블이 이보다 짧으면(너무 가까이에서 잡음) 이 길이까지 늘리고, 길면 줄이지 않고 그대로 돌린다.")]
    [Min(.2f)] public float spinCable = 3f;
    [Tooltip("돌리기 케이블 최대 길이(칸) — 아래 멀리 있는 Player를 잡아 케이블이 아주 길 때만 이 길이로 맞춘다")]
    [Min(.2f)] public float maxSpinCable = 4.6f;
    [Tooltip("바닥과 천장 사이가 좁아 돌리는 원이 들어가지 않을 때만 줄일 수 있는 가장 짧은 케이블(칸)")]
    [Min(.2f)] public float minSpinCable = 1.1f;
    [Tooltip("돌리는 원 아래 끝에서 잡힌 Player 발과 바닥 사이 여유(칸) — 이만큼 뜨게 몸을 올려 공중에서 돌린다")]
    [Min(0f)] public float liftClearance = .3f;
    [Tooltip("들어 올리며 돌릴 쪽으로 젖혀 두는 예비 동작 각(도)")]
    [Min(0f)] public float liftBackAngle = 15f;
    [Tooltip("돌리는 바퀴 수. 휩쓰는 각 = 360·바퀴 − slamAngle")]
    [Min(1)] public int spinTurns = 2;
    [Tooltip("휩쓰는 시간(초). 들어 올릴 때 젖힌 각만큼 휩쓰는 각이 바뀌면 그 비율로 늘고 준다.")]
    [Min(.1f)] public float spinDuration = 2f;
    [Tooltip("돌리기 Ease 그래프(가로 = 시간 0~1, 세로 = 휩쓴 비율 0~1). 처음 기울기가 작고 끝이 가파를수록 천천히 시작해 끝에서 몰아친다. 기본 0.15u + 0.85u³(InCubic 계열)")]
    public AnimationCurve spinEase = DefaultSpinEase();
    [Tooltip("잡은 자리에서 Player가 이만큼 넘게 떨어진 채 오래 막히면 바로 내려찍는다(칸·초)")]
    public Vector2 lagLimit = new(1.6f, .25f);
    [Tooltip("잡힌 Player를 옮기는 최대 속도(칸/초). 돌리는 동안에는 Ease 그래프에서 가장 빠른 잡은 자리 속도의 1.2배까지 저절로 올린다.")]
    [Min(1f)] public float maxCarrySpeed = 45f;

    [Header("Slam")]
    [Tooltip("내려찍는 순간 집게의 각(수직에서 잰 도) — 회전 축 옆에서 옆면으로 패대기친다")]
    [Range(0f, 90f)] public float slamAngle = 60f;
    [Tooltip("돌리는 동안 몸이 내려오는 가장 빠른 속도(칸/초). 충격 순간 잡힌 Player 발이 바닥에 닿는 높이까지 내려온다")]
    [Min(0f)] public float slamDescendSpeed = 14f;
    [Tooltip("충격 높이를 이만큼 더 낮춰 바닥에 확실히 눌러 찍는다(칸)")]
    public float slamPress = .1f;
    [Tooltip("끝 각에 닿았는데 Player가 아직 공중이면(몸이 지형에 막혀 덜 내려옴) 그 각을 유지한 채 케이블을 푸는 속도(칸/초)")]
    [Min(1f)] public float slamSpeed = 26f;
    [Min(.1f)] public float slamMaxTime = .7f;
    [Min(0f)] public float impactHold = .2f;
    [Tooltip("내려찍는 순간 걸고 잦아드는 화면 떨림 세기(EnemyHeldRumble — 충격 Feedback의 짧은 떨림 위에 더한다)")]
    [Min(0f)] public float impactRumble = .3f;
    [Tooltip("내려찍기 화면 떨림이 0으로 잦아드는 시간(초, 제곱으로 줄어듦)")]
    [Min(.05f)] public float rumbleDecayTime = .7f;
    public WeaponBaseSO.DamageInfo damage = new() { damage = 30f };
    public PlayerGrabDataSO playerGrab;

    [Header("Feedback")]
    public FeedbackDataSO dropFeedback;
    public FeedbackDataSO gripFeedback;
    public FeedbackDataSO spinFeedback;
    public FeedbackDataSO impactFeedback;
    public FeedbackDataSO missFeedback;

    /// <summary>기본 돌리기 Ease: f(u) = 0.15u + 0.85u³ (처음 기울기 0.15 → 끝 기울기 2.7).</summary>
    public static AnimationCurve DefaultSpinEase() => new(new Keyframe(0f, 0f, .15f, .15f), new Keyframe(1f, 1f, 2.7f, 2.7f));
}
