using UnityEngine;

// SkyFencer 공중 2연타 — 수평으로 다가가며 내려베기와 올려베기.
// 칼 방향은 지상 펜서와 같은 3D 모델(휘두르는 면 각도 swing: 0 = 위, + = 앞, - = 뒤, 90 = 정면 / 면 기울기 tilt)과 어깨 관절(arm)을 쓰고,
// 몸은 수평으로만 난다(2026-12-02 사용자 요청 — 근접 공격 중 y축 이동 없음, 고도를 바꿔 피할 수 있게): 준비 때 그 자리에서 기수를 들고,
// 1타 때 플레이어 앞 stopDistance 자리 쪽으로 나아가며 숙이고, 2타 때 조금 더 나아가며 기수를 든다.
// 판정은 보이는 칼(투영한 길이)이 이번 프레임에 휩쓴 자리를 모터의 OverlapAttackBox로 나눠 덮고, 타마다 Player를 한 번만 맞힌다.
[CreateAssetMenu(menuName = "Enemy/Ability Data/Sky Fencer Slash Combo")]
public class SkyFencerSlashComboDataSO : EnemyAbilityDataSO
{
    [Header("Windup — 그 자리에서 칼을 머리 뒤로")]
    [Tooltip("준비 때 큰 검이 가는 휘두르는 면 각도(도). 0 = 위, - = 뒤입니다.")]
    public float windupSwing = -80f;
    [Tooltip("준비 때 어깨를 돌려 손을 드는 각도(도, + = 위·뒤)입니다.")]
    public float windupArm = 55f;
    [Tooltip("준비 때 몸(Rig)을 뒤로 당기는 거리(칸, x = 뒤, y = 위)입니다.")]
    public Vector2 raiseOffset = new(.2f, .12f);
    [Tooltip("준비 때 기수를 드는 기울기(도, + = 뒤로 젖힘)입니다.")]
    public float windupLean = 14f;
    [Tooltip("베는 동안 몸(Rig)을 플레이어 쪽으로 내미는 거리(칸, x = 앞, y = 위)입니다.")]
    public Vector2 lungeOffset = new(.4f, -.05f);
    [Tooltip("베는 동안 이동 속도 기울기 배율(0~1)입니다. 기울기는 아래 1타·2타 기울기가 정합니다.")]
    [Range(0f, 1f)] public float leanScale = .3f;
    [Tooltip("작은 검 공전 속도(도/초): 준비 동안, 베는 동안.")]
    public float windupOrbitSpeed = 300f;
    public float executeOrbitSpeed = 620f;

    [Header("Cut 1 (Execute) — 수평으로 나아가며 내려베기")]
    [Tooltip("1타가 끝나는 휘두르는 면 각도(도, 90 = 정면, 180 = 바로 아래)입니다. 아래의 플레이어를 지나 앞 아래까지 내려벱니다.")]
    public float cut1EndSwing = 150f;
    [Tooltip("1타 면 기울기(도). + = 머리 위에서는 화면 안쪽(코어 뒤), 앞 아래에서는 화면 쪽(코어 앞)을 지나는 대각선 베기입니다.")]
    [Range(-80f, 80f)] public float cut1Tilt = 40f;
    [Tooltip("1타가 끝날 때 팔 각도(도, - = 손이 앞 아래로)입니다.")]
    public float cut1EndArm = -25f;
    [Min(.03f)] public float cut1Time = .16f;
    [Tooltip("1타 궤적·판정·소리가 시작되는 면 각도(도). 칼이 머리 뒤에서 넘어오는 동안(이 각도 전)은 그리지도 베지도 않습니다.")]
    public float cut1VisibleFrom = -20f;
    [Tooltip("1타가 끝날 때 기수를 숙이는 기울기(도, 음수 = 앞)입니다.")]
    public float cut1Lean = -18f;
    [Tooltip("1타 비행 목표: 플레이어 앞 stopDistance(수평, 칸) 자리입니다. 높이는 바꾸지 않습니다.")]
    [Min(0f)] public float stopDistance = 1.6f;
    [Tooltip("1타 동안 앞으로 나아가는 거리의 최소·최대(칸)입니다.")]
    [Min(0f)] public float minAdvance = .3f;
    // 2026-12-03 사용자 요청: 1타 이동 범위를 줄였다(최대 3.6 → 1.2칸).
    [Min(0f)] public float maxAdvance = 1.2f;

    [Header("Cut 2 (Execute) — 나아가며 올려베기")]
    [Tooltip("2타가 시작하는 시각(실행 시작 기준, 초)과 걸리는 시간(초)입니다.")]
    [Min(.05f)] public float cut2Start = .3f;
    [Min(.03f)] public float cut2Time = .15f;
    [Tooltip("2타가 끝나는 휘두르는 면 각도(도, 0 = 위, - = 뒤)입니다.")]
    public float cut2EndSwing = -30f;
    [Tooltip("2타가 끝날 때 면 기울기(도). - = 칼이 위에서 화면 쪽(코어 앞)으로 올라옵니다.")]
    [Range(-80f, 80f)] public float cut2EndTilt = -35f;
    [Tooltip("2타가 끝날 때 팔 각도(도, + = 손이 위로)와 기수를 드는 기울기(도)입니다.")]
    public float cut2EndArm = 45f;
    public float cut2Lean = 16f;
    [Tooltip("2타 동안 앞으로 나아가는 거리(칸)입니다(높이는 바꾸지 않습니다).")]
    [Min(0f)] public float cut2Advance = .5f;
    [Tooltip("비행 경로가 지형 앞에 남기는 여유(칸)입니다.")]
    [Min(0f)] public float wallMargin = .1f;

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
