using UnityEngine;

// 추적자(Pursuer) 톱날 팔 찌르기 연타: 플레이어가 가까우면(range 안) 멈춰 플레이어 쪽으로 돌아선 뒤 톱날 팔을 들어 올리고(준비 — 톱날 가속·슬릿 밝아짐),
// 가까운 팔 → 먼 팔 → 가까운 팔 순서로 hitInterval마다 빠르게 내지른다(실행). 끝점 = Lerp(쉬는 끝점, 팔 길이로 자른 조준점, 펼침).
// 끝점에서 hitRadius 원 판정(모터 OverlapAttackCircle)으로 맞으면 Player 최대 체력 × hitMaxHealthRatio 피해와 밀어내기, 톱날 적중 효과를 낸다.
// Player는 피격 뒤 0.5초 무적이므로 한 연타의 실제 피해는 첫 적중 1회(6%)다. 2·3타는 판정·궤적·소리만 남는다.
// 이 SO의 공통 시간 필드: windupTime = 준비(0.4초), executeTime = 연타 전체(hitCount × hitInterval), recoverTime = 회복(0.6초), cooldown = 평상 쿨타임(3초).
[CreateAssetMenu(menuName = "Enemy/Ability Data/Pursuer Saw Stab")]
public class PursuerSawStabDataSO : EnemyAbilityDataSO
{
    [Header("Trigger")]
    [Tooltip("찌르기를 시작하는 최대 거리(칸, 몸 중심 ~ 조준점)입니다. 잡기 돌진의 최소 거리보다 가까운 플레이어를 맡습니다.")]
    [Min(0f)] public float range = 2.6f;
    [Tooltip("광폭일 때의 준비 시간(초)과 쿨타임(초)입니다. 평상 값은 위의 windupTime·cooldown입니다. 쿨타임은 회복이 끝난 때부터 셉니다.")]
    [Min(.05f)] public float berserkWindupTime = .3f;
    [Min(0f)] public float berserkCooldown = 2f;
    [Tooltip("플레이어 위치에 더해 겨누는 높이(칸)입니다(조준점 = 플레이어 위치 + 이 높이).")]
    public float aimHeight = .45f;

    [Header("Thrust (Execute)")]
    [Tooltip("한 번에 내지르는 횟수입니다(가까운 팔 → 먼 팔 → 가까운 팔 …).")]
    [Min(1)] public int hitCount = 3;
    [Tooltip("한 타의 시간(초)입니다. 앞 35%에 빠르게 뻗고 나머지에 거둡니다. 실행 시간 = hitCount × hitInterval.")]
    [Min(.02f)] public float hitInterval = .12f;
    [Tooltip("끝점(톱날 중심)의 적중 원 반지름(칸)입니다.")]
    [Min(.05f)] public float hitRadius = .75f;
    [Tooltip("가까운 팔·먼 팔의 쉬는 끝점(칸, 몸 기준 — x = 머리 쪽, y = 등 쪽)입니다. 내지를 때 이 점에서 조준점 쪽으로 뻗습니다.")]
    public Vector2 tipRestNear = new(2.62f, -.3f);
    public Vector2 tipRestFar = new(2.4f, .02f);
    [Tooltip("조준점이 없을 때 쉬는 끝점에서 머리 쪽으로 뻗는 거리(칸)입니다.")]
    [Min(0f)] public float extendDistance = .9f;

    [Header("Damage")]
    [Tooltip("한 타 피해 = Player 최대 체력 × 이 비율입니다. Player 피격 무적(0.5초) 때문에 한 연타의 실제 피해는 첫 적중 1회입니다. 0이면 아래 고정 피해를 씁니다.")]
    [Range(0f, 1f)] public float hitMaxHealthRatio = .06f;
    [Tooltip("켜면 난이도 피해 배율을 상쇄해 어느 난이도에서도 정확히 위 비율만큼 잃습니다.")]
    public bool hitIgnoresDifficulty = true;
    [Tooltip("톱날 찌르기 고정 피해입니다. 위 비율이 0일 때만 씁니다(출처 등 나머지 값은 항상 씁니다).")]
    public WeaponBaseSO.DamageInfo sawDamageInfo = new() { damage = 6f };
    [Tooltip("피해가 들어간 Player를 추적자 반대쪽으로 미는 힘(가로, 칸/초)과 띄우는 힘(세로, 칸/초)입니다.")]
    [Min(0f)] public float pushForce = 8f;
    [Min(0f)] public float pushLift = 0f;

    [Header("Feedback")]
    [Tooltip("끝점이 Player에 닿을 때마다(피해가 무적에 막혀도) 끝점에서 재생합니다(톱날 불꽃·적중음).")]
    public FeedbackDataSO hitFeedback;
}
