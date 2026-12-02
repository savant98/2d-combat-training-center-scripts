using UnityEngine;

// Fencer 근접 2연타(2026-12-02 5차 — 입체 베기): 큰 검을 머리 뒤로 젖혀 들고(준비) → 앞으로 미끄러지며 머리 위를 넘겨 앞 아래로
// 내려베기 → 짧은 틈 → 앞 아래에서 몸 앞(화면 쪽)으로 올려베기(실행) → 검을 세운다(회수).
// 칼 방향은 휘두르는 면 안의 각도(swing: 0 = 위, + = 앞, - = 뒤, 90 = 정면)와 면 기울기(tilt: + = 위쪽이 화면 안쪽·아래쪽이 화면 쪽)로 정하고,
// FencerRig가 화면에 투영해 각도·보이는 길이·앞뒤를 정한다. 손은 어깨 관절 각도(arm: + = 손이 위·뒤로)로 움직인다.
// 판정은 보이는 칼(투영한 길이)이 이번 프레임에 휩쓴 자리를 모터의 OverlapAttackBox로 나눠 덮고, 타마다 Player를 한 번만 맞힌다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Fencer Slash Combo")]
public class FencerSlashComboDataSO : EnemyAbilityDataSO
{
    [Header("Windup")]
    [Tooltip("준비 때 큰 검이 가는 휘두르는 면 각도(도). 0 = 위, - = 뒤. 머리 뒤로 젖혀 코어 뒤에 그립니다.")]
    public float windupSwing = -70f;
    [Tooltip("준비 때 어깨를 돌려 손을 드는 각도(도, + = 위·뒤)입니다.")]
    public float windupArm = 50f;
    [Tooltip("준비 때 몸을 뒤로 당기는 거리(칸, x = 뒤, y = 위)입니다.")]
    public Vector2 raiseOffset = new(.2f, .1f);
    [Tooltip("준비 때 몸을 뒤로 젖히는 기울기(도)입니다. 1타 동안 0으로 돌아옵니다.")]
    public float windupLean = 8f;
    [Tooltip("베는 동안 몸(Rig)을 플레이어 쪽으로 내미는 거리(칸, x = 앞, y = 위)입니다.")]
    public Vector2 lungeOffset = new(.45f, -.08f);
    [Tooltip("베는 동안 이동 속도 기울기 배율(0~1). 긴 칼끝이 기울기로 바닥까지 내려가지 않게 줄입니다.")]
    [Range(0f, 1f)] public float leanScale = .3f;
    [Tooltip("작은 검 공전 속도(도/초): 준비 동안, 베는 동안.")]
    public float windupOrbitSpeed = 300f;
    public float executeOrbitSpeed = 620f;

    [Header("Cut 1 (Execute) — 머리 위를 넘겨 앞 아래로")]
    [Tooltip("1타가 끝나는 휘두르는 면 각도(도, 90 = 정면, 90보다 크면 앞 아래)입니다.")]
    public float cut1EndSwing = 120f;
    [Tooltip("1타 면 기울기(도). + = 머리 위에서는 화면 안쪽(코어 뒤), 앞 아래에서는 화면 쪽(코어 앞)을 지나는 대각선 베기입니다.")]
    [Range(-80f, 80f)] public float cut1Tilt = 45f;
    [Tooltip("1타가 끝날 때 팔 각도(도, - = 손이 앞 아래로)입니다.")]
    public float cut1EndArm = -15f;
    [Min(.03f)] public float cut1Time = .15f;
    [Tooltip("1타 궤적·판정·소리가 시작되는 면 각도(도). 칼이 머리 뒤에서 넘어오는 동안(이 각도 전)은 그리지도 베지도 않습니다.")]
    public float cut1VisibleFrom = -20f;

    [Header("Cut 2 (Execute) — 앞 아래에서 몸 앞으로 올려베기")]
    [Tooltip("2타가 시작하는 시각(실행 시작 기준, 초)과 걸리는 시간(초)입니다.")]
    [Min(.05f)] public float cut2Start = .29f;
    [Min(.03f)] public float cut2Time = .14f;
    [Tooltip("2타가 끝나는 휘두르는 면 각도(도, 0 = 위, - = 뒤)입니다.")]
    public float cut2EndSwing = -25f;
    [Tooltip("2타가 끝날 때 면 기울기(도). 1타 기울기에서 이 값으로 바뀌며, - = 칼이 위에서 화면 쪽(코어 앞)으로 올라옵니다.")]
    [Range(-80f, 80f)] public float cut2EndTilt = -35f;
    [Tooltip("2타가 끝날 때 팔 각도(도, + = 손이 위로)와 몸을 젖히는 기울기(도)입니다.")]
    public float cut2EndArm = 35f;
    public float cut2Lean = 5f;

    [Header("Advance")]
    [Tooltip("1타 동안 플레이어 앞 이 거리(칸)까지 미끄러져 다가갑니다.")]
    [Min(0f)] public float stopDistance = 2f;
    [Tooltip("1타 전진 거리의 최소·최대(칸)입니다.")]
    [Min(0f)] public float minAdvance = .2f;
    // 2026-12-03 사용자 요청: 1타 이동 범위를 줄였다(최대 3.4 → 1.2칸).
    [Min(0f)] public float maxAdvance = 1.2f;
    [Tooltip("2타 동안 더 나아가는 거리(칸)입니다.")]
    [Min(0f)] public float cut2Advance = .35f;
    [Min(0f)] public float ledgeLookAhead = .1f;
    [Min(.05f)] public float ledgeCheckDepth = .5f;

    [Header("Damage")]
    public WeaponBaseSO.DamageInfo slash1DamageInfo = new() { damage = 15f };
    public WeaponBaseSO.DamageInfo slash2DamageInfo = new() { damage = 20f };
    [Tooltip("칼날 판정 구간(손 기준 거리, 칸 — 보이는 길이 비율을 곱합니다)과 두께(칸)입니다.")]
    [Min(0f)] public float hitInner = .22f;
    [Min(.1f)] public float hitReach = 1.95f;
    [Min(.05f)] public float hitThickness = .36f;
    [Tooltip("휩쓴 자세를 나눠 검사하는 간격(도)입니다.")]
    [Range(2f, 30f)] public float hitStepDegrees = 10f;

    [Header("Feedback")]
    [Tooltip("1타(칼이 머리 위를 넘을 때)·2타를 휘두를 때 칼날 가운데에서 재생합니다.")]
    public FeedbackDataSO slash1Feedback;
    public FeedbackDataSO slash2Feedback;
}
