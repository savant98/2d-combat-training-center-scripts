using System;
using System.Collections.Generic;
using UnityEngine;

// Fencer(펜서)의 전투 조합 하나. 앞 단계가 끝나면 바로 다음 단계가 이어진다(FencerComboRunner).
[Serializable]
public class FencerCombo
{
    [Tooltip("조합 이름(검증·기록용). 같은 조합이 연달아 나오면 무게를 줄입니다.")]
    public string name;
    [Tooltip("이 조합을 고르는 플레이어 수평 거리(칸) 범위입니다.")]
    [Min(0f)] public float minDistanceX;
    [Min(0f)] public float maxDistanceX = 99f;
    [Tooltip("플레이어와의 높이 차(절댓값, 칸) 한계입니다.")]
    [Min(0f)] public float maxDeltaY = 1.4f;
    [Tooltip("같은 거리대 조합 사이에서 고를 무게입니다.")]
    [Min(0f)] public float weight = 1f;
    [Tooltip("차례로 실행할 패턴 abilityKey입니다.")]
    public string[] steps = new string[0];

    public FencerCombo() { }

    public FencerCombo(string name, float minDistanceX, float maxDistanceX, float maxDeltaY, float weight, params string[] steps)
    {
        this.name = name;
        this.minDistanceX = minDistanceX;
        this.maxDistanceX = maxDistanceX;
        this.maxDeltaY = maxDeltaY;
        this.weight = weight;
        this.steps = steps;
    }
}

// Fencer(펜서)의 전투 흐름을 정하는 규칙. 순찰·간 보기 후보만 다룬다(빠르게 근접·2연타·돌진 찌르기·백스텝은 조합의 단계로만 실행된다).
// - 전투 밖(순찰 중·스폰 직후 첫 선택)에서 감지 범위(시야 포함)에 플레이어가 들어오면 간 보기로 전투에 들어간다.
//   전투 중에는 더 넓은 해제 범위를 벗어날 때만 순찰로 돌아간다.
// - 공격은 조합으로 한다: 빠르게 근접 → 2연타 → 뒤로 빠르게 물러나기처럼 단계를 잇는다. 조합은 거리대(가까움·중간·멀리)마다
//   여러 개를 두고 무게로 고르며, 같은 조합이 연달아 나오면 무게를 줄인다. 첫 단계가 쿨타임이면 그 조합은 고르지 않는다
//   (이후 단계는 쿨타임을 무시하고 잇는다).
// - 간 보기 실행 중(자리 넘김 확인)에는 너무 가까울 때와 멀 때(돌진 거리)만 조합으로 넘긴다. 중간 거리 조합은 간 보기를 마친 뒤 고른다.
// - 조합이 끝나면 순찰의 거리 유지로 간다(2026-12-03 사용자 요청 — Drone·Sniper처럼 감지한 플레이어와 일정 거리를 둔다. 그때 너무 가까우면
//   가까운 조합을 바로 고른다). 거리 유지 중인 순찰(IFencerPatrol.HoldingPlayer)은 전투로 본다. 거리 유지 중에는 너무 가까우면 가까운 조합을 바로,
//   유지 시간이 지나면(HoldElapsed) 거리에 맞는 조합을 고르고, 쓸 조합이 없으면 계속 거리를 유지한다. 간 보기를 마쳤는데 쓸 조합이 없을 때도
//   간 보기를 되풀이하지 않고 거리 유지로 간다. 간 보기는 처음 전투에 들어올 때 태세를 잡는 단계다.
//   거리 유지 상태는 개체마다 다르므로 순찰 컴포넌트에 두고 규칙이 켜고 끈다(SetHoldPlayer). 감지가 풀리면 생성 자리 둘레 순찰로 돌린다.
// - 근접 차례(2026-12-03 10차 사용자 요청 — 돌진 찌르기가 자주 나오지 않게): 마지막 2연타 뒤 돌진 찌르기를 meleeTurnAfterLunges번 하면
//   (조합 진행기의 단계 기록) 다음 공격은 2연타가 든 조합만 무게를 갖는다. 빠르게 근접으로 시작하는 조합은 빠르게 근접이 한 번에 플레이어 앞까지
//   닿는 거리(IFencerApproach)에서만 고른다. 그보다 멀면 조합을 고르지 않아 순찰의 거리 유지가 다가가기 속도로 따라가고, 닿는 거리가 되면 붙는다.
//   전투를 벗어나면 기록을 지운다. 비행형은 꺼 둔다(0).
// - 비행형(SkyFencer, 2026-12-02)은 같은 규칙을 패턴 키·거리·조합만 바꿔 쓰고, 두 선택 기능을 켠다(지상 펜서는 기본값 꺼짐이라 동작이 같다).
//   무리 감지(useFlockDetection): Drone처럼 EnemyFlockMember의 감지(생성 자리 기준 거리, 던전 즉시 교전·무리 공유)로 전투에 들어가고 순찰로 돌아가지 않는다.
//   대각선 돌진(diagonalLunge): 돌진 찌르기로 시작할 조건을 플레이어 쪽 직선(거리·각도·지형)으로 본다.
// - 헤비 펜서(HeavyFencer, 2026-12-04)는 같은 규칙에 추가 공격 키(extraAttackKeys — 기 모아 내려찍기·도약 내려꽂기)를 조합 단계로 더하고,
//   공격 뒤 물러나기(retreatAfterAttack)를 켠다: 공격이 끝났을 때 플레이어가 가까우면 조합이 끝났어도 곧바로 백스텝한다(쿨타임 무시).
//   펜서·스카이 펜서는 기본값(추가 공격 없음·0 = 끔)이라 동작이 같다.
[CreateAssetMenu(menuName = "Enemy/Ai Pattern Rules/Fencer Engagement Rule")]
public class FencerEngagementRuleSO : AiPatternRuleSO
{
    [Header("Ability Keys")]
    [SerializeField] private string patrolAbilityKey = "Fencer.Patrol";
    [SerializeField] private string stalkAbilityKey = "Fencer.Stalk";
    [SerializeField] private string dashInAbilityKey = "Fencer.DashIn";
    [SerializeField] private string slashAbilityKey = "Fencer.SlashCombo";
    [SerializeField] private string lungeAbilityKey = "Fencer.Lunge";
    [SerializeField] private string backstepAbilityKey = "Fencer.Backstep";

    [Header("Detection")]
    [Tooltip("순찰 중 이 범위(적 중심 기준 수평·수직, 칸) 안에서 플레이어를 보면 전투에 들어갑니다.")]
    [SerializeField, Min(0f)] private float detectDistanceX = 9f;
    [SerializeField, Min(0f)] private float detectDistanceY = 3.5f;
    [Tooltip("전투 중에는 이 범위를 벗어날 때만 순찰로 돌아갑니다(감지 범위보다 넓게 두어 경계에서 오가지 않게 합니다).")]
    [SerializeField, Min(0f)] private float disengageDistanceX = 13f;
    [SerializeField, Min(0f)] private float disengageDistanceY = 5f;
    [Tooltip("켜면 감지할 때 적과 플레이어 사이가 지형으로 막혀 있으면 감지하지 않습니다.")]
    [SerializeField] private bool requireLineOfSight = true;
    [Tooltip("켜면 바닥에 닿아 있을 때만 전환합니다(넉백으로 떠 있는 동안에는 지금 패턴을 유지).")]
    [SerializeField] private bool requireGrounded = true;

    [Header("Distance Bands")]
    [Tooltip("간 보기 중 이 거리(수평·수직, 칸) 안으로 붙으면 바로 가까운 조합을 고릅니다.")]
    [SerializeField, Min(0f)] private float tooCloseDistanceX = 1.8f;
    [SerializeField, Min(0f)] private float tooCloseDistanceY = 1.5f;
    [Tooltip("간 보기 중 이 거리(칸)보다 멀어지면 먼 조합을 고릅니다. 돌진 찌르기로 시작하는 조합은 아래 돌진 경로 조건도 봅니다.")]
    [SerializeField, Min(0f)] private float farDistanceX = 5.6f;
    [Tooltip("돌진 찌르기로 시작할 수 있는 최대 수평 거리(칸)와 높이 차 한계(칸)입니다.")]
    [SerializeField, Min(0f)] private float lungeMaxDistanceX = 9.5f;
    [SerializeField, Min(0f)] private float lungeMaxDeltaY = .9f;
    [Tooltip("돌진 경로를 확인하는 높이(적 중심 기준, 칸)입니다. 이 높이에서 플레이어 쪽 수평 광선이 막히면 돌진으로 시작하지 않습니다.")]
    [SerializeField] private float lungeLineOffsetY;

    [Header("Flight (Sky Fencer)")]
    [Tooltip("켜면 비행 적처럼 무리 감지(EnemyFlockMember — 생성 자리 기준 감지 거리, 던전 즉시 교전·무리 감지 공유)로 전투에 들어가고, 한 번 감지하면 순찰로 돌아가지 않습니다. 끄면 위 감지·해제 범위(지상 펜서)를 씁니다.")]
    [SerializeField] private bool useFlockDetection;
    [Tooltip("켜면 돌진 찌르기로 시작할 조건을 플레이어 쪽 대각선으로 봅니다: 직선 거리 ≤ lungeMaxDistanceX, 수평 기준 각도 ≤ lungeMaxAngle, 그 직선이 지형에 막히지 않음. 끄면 수평 광선(지상 펜서)입니다.")]
    [SerializeField] private bool diagonalLunge;
    [SerializeField, Range(0f, 89f)] private float lungeMaxAngle = 65f;

    [Header("Combos")]
    [Tooltip("공격 조합 목록입니다. 거리가 맞고 첫 단계가 준비된 조합 중에서 무게로 고릅니다.")]
    [SerializeField] private List<FencerCombo> combos = DefaultCombos();
    [Tooltip("직전에 쓴 조합의 무게 배율입니다(같은 조합이 연달아 나오는 것을 줄입니다).")]
    [SerializeField, Range(0f, 1f)] private float repeatWeightScale = .35f;

    [Header("Melee Turn")]
    [Tooltip("마지막 근접 공격(2연타) 뒤 돌진 찌르기를 이 횟수만큼 하면 다음 공격은 근접 공격 차례입니다. 그때는 2연타가 든 조합만 무게를 갖고, " +
             "빠르게 근접으로 시작하는 조합은 빠르게 근접이 한 번에 플레이어 앞까지 닿는 거리에서만 고릅니다(멀면 순찰의 거리 유지로 따라가다 닿으면 붙습니다). 0이면 끕니다.")]
    [SerializeField, Min(0)] private int meleeTurnAfterLunges = 2;

    [Header("Heavy Fencer")]
    [Tooltip("조합 단계로만 실행하는 추가 공격 패턴 키입니다(헤비 펜서: 기 모아 내려찍기·도약 내려꽂기). 전투 중 패턴으로 보고, 공격 뒤 물러나기 조건에 씁니다.")]
    [SerializeField] private string[] extraAttackKeys = new string[0];
    [Tooltip("공격(근접 공격·돌진 찌르기·추가 공격)이 끝났을 때 플레이어가 이 거리(수평·수직, 칸) 안에 있으면 곧바로 백스텝합니다(쿨타임 무시). " +
             "조합의 다음 단계가 이어지는 중이면 조합을 따릅니다. 0이면 끕니다(펜서·스카이 펜서).")]
    [SerializeField, Min(0f)] private float retreatAfterAttackDistanceX;
    [SerializeField, Min(0f)] private float retreatAfterAttackDistanceY = 2f;

    public float DetectDistanceX => detectDistanceX;
    public float DisengageDistanceX => disengageDistanceX;
    public float TooCloseDistanceX => tooCloseDistanceX;
    public float FarDistanceX => farDistanceX;
    public float LungeMaxDistanceX => lungeMaxDistanceX;
    public bool UseFlockDetection => useFlockDetection;
    public bool DiagonalLunge => diagonalLunge;
    public float LungeMaxAngle => lungeMaxAngle;
    public int MeleeTurnAfterLunges => meleeTurnAfterLunges;
    public IReadOnlyList<FencerCombo> Combos => combos;
    public IReadOnlyList<string> ExtraAttackKeys => extraAttackKeys;
    public float RetreatAfterAttackDistanceX => retreatAfterAttackDistanceX;
    public float RetreatAfterAttackDistanceY => retreatAfterAttackDistanceY;

    /// <summary>공격 직후 물러나기 조건: 마지막 패턴이 공격이고 플레이어가 retreatAfterAttack 거리 안에 있다(상태를 바꾸지 않는다).</summary>
    public bool ShouldRetreatAfterAttack(string lastKey, Vector2 delta)
        => retreatAfterAttackDistanceX > 0f && IsAttackKey(lastKey)
            && Mathf.Abs(delta.x) <= retreatAfterAttackDistanceX && Mathf.Abs(delta.y) <= retreatAfterAttackDistanceY;

    /// <summary>근접 차례인지: 마지막 2연타 뒤 돌진 찌르기를 meleeTurnAfterLunges번 이상 했다(조합 진행기의 단계 기록, 상태를 바꾸지 않는다).</summary>
    public bool IsMeleeTurn(FencerComboRunner runner)
        => meleeTurnAfterLunges > 0 && runner != null && runner.CountSince(lungeAbilityKey, slashAbilityKey) >= meleeTurnAfterLunges;

    /// <summary>기본 조합(가까움 0~1.8칸, 중간 1.8~5.6칸, 멀리 5.6~9.5칸).</summary>
    public static List<FencerCombo> DefaultCombos()
    {
        const string dash = "Fencer.DashIn", slash = "Fencer.SlashCombo", lunge = "Fencer.Lunge", back = "Fencer.Backstep";
        return new List<FencerCombo>
        {
            new("물러나기", 0f, 1.8f, 1.5f, 1f, back),
            new("베고 물러나기", 0f, 1.8f, 1.4f, 1.2f, slash, back),
            new("물러났다 찌르기", 0f, 1.8f, .9f, .8f, back, lunge),
            new("붙어서 베기", 1.8f, 5.6f, 1.4f, 1.2f, dash, slash),
            new("붙어서 베고 물러나기", 1.8f, 5.6f, 1.4f, 1f, dash, slash, back),
            new("물러났다 찌르기(중거리)", 1.8f, 5.6f, .9f, .5f, back, lunge),
            new("돌진 찌르기", 5.6f, 9.5f, .9f, 1f, lunge),
            new("멀리서 붙어 베기", 5.6f, 9.5f, 1.4f, .9f, dash, slash),
            new("찌르고 물러나기", 5.6f, 9.5f, .9f, .6f, lunge, back),
        };
    }

    /// <summary>조합 목록을 기본값으로 되돌린다(생성 도구가 overwrite일 때 쓴다).</summary>
    public void ResetCombosToDefault() => combos = DefaultCombos();

    /// <summary>조합 목록을 바꾼다(비행형 생성 도구가 overwrite일 때 쓴다).</summary>
    public void SetCombos(List<FencerCombo> list) => combos = list ?? new List<FencerCombo>();

    public override bool CanHandle(AiPatternContext context, AiAbility candidate)
    {
        if (candidate == null) return false;
        string key = candidate.AbilityKey;
        return key == patrolAbilityKey || key == stalkAbilityKey;
    }

    public override AiAbility Resolve(AiPatternContext context, AiAbility candidate)
    {
        if (context == null || context.Brain == null || candidate == null) return candidate;
        var brain = context.Brain;
        var controller = context.Controller;
        Transform player = context.PlayerTransform;
        if (controller == null) return candidate;
        if (requireGrounded && !controller.IsGrounded) return candidate;
        var runner = controller.GetComponent<FencerComboRunner>();
        var patrol = brain.GetAbilityByKey(patrolAbilityKey) as IFencerPatrol;

        AiAbility running = brain.current != null && brain.current.IsRunning ? brain.current : null;
        bool patrolling = running != null && running.AbilityKey == patrolAbilityKey;
        bool holding = patrol != null && patrol.HoldingPlayer;
        bool choosesDirection = patrol is FencerPatrolAbility groundPatrol && groundPatrol.ChoosesHoldDirection;
        string lastKey = brain.LastAbilityKey;
        bool choosePatrolAfterPattern = choosesDirection && !string.IsNullOrEmpty(lastKey) && lastKey != patrolAbilityKey;
        // 거리 유지 중인 순찰은 전투다(조합을 마치고 플레이어와 거리를 두는 중). 생성 자리 둘레 순찰만 전투 밖이다.
        bool inCombat = running != null
            ? !patrolling || holding
            : choosePatrolAfterPattern || IsCombatKey(lastKey) || (holding && lastKey == patrolAbilityKey);

        bool hasPlayer = player != null && player.gameObject.activeInHierarchy;
        Vector2 delta = hasPlayer ? (Vector2)(player.position - controller.transform.position) : Vector2.zero;
        bool engaged;
        if (useFlockDetection && hasPlayer && controller.TryGetComponent(out EnemyFlockMember member))
            engaged = member.TryDetectPlayer(player.position);
        else
            engaged = hasPlayer && (inCombat
                ? Mathf.Abs(delta.x) <= disengageDistanceX && Mathf.Abs(delta.y) <= disengageDistanceY
                : IsDetected(controller, delta));
        if (!engaged)
        {
            // 전투를 벗어나면 조합과 단계 기록(근접 차례)을 지운다 — 다음 교전은 처음부터 센다.
            if (runner != null) { runner.Clear(); runner.ResetHistory(); }
            patrol?.SetHoldPlayer(false);
            return Pick(brain, patrolAbilityKey, candidate);
        }

        // 전투 밖에서 발견(순찰 중이든 스폰 직후 첫 선택이든): 먼저 간 보기로 태세를 잡는다(바로 공격·후퇴하지 않는다).
        if (!inCombat) return Pick(brain, stalkAbilityKey, candidate);

        bool tooClose = Mathf.Abs(delta.x) <= tooCloseDistanceX && Mathf.Abs(delta.y) <= tooCloseDistanceY;
        if (running != null)
        {
            if (patrolling)
            {
                // 거리 유지 중: 너무 가까우면 가까운 조합을 바로, 유지 시간이 지나면 거리에 맞는 조합을 고른다(쓸 조합이 없으면 계속 유지).
                if ((tooClose && !choosesDirection) || patrol.HoldElapsed)
                {
                    var first = StartCombo(controller, brain, runner, delta);
                    if (first != null) return first;
                }
                return Pick(brain, patrolAbilityKey, candidate);
            }
            // 간 보기 실행 중: 너무 가까울 때와 멀 때만 조합으로 넘긴다.
            if (tooClose || Mathf.Abs(delta.x) >= farDistanceX)
            {
                var first = StartCombo(controller, brain, runner, delta);
                if (first != null) return first;
            }
            return Pick(brain, stalkAbilityKey, candidate);
        }

        // 조합의 마지막 동작이나 이동 패턴이 끝났으면 순찰에서 접근·후퇴를 한 번 고른다.
        bool betweenPatterns = runner == null || !runner.Active;
        if (choosePatrolAfterPattern && betweenPatterns)
        {
            patrol.SetHoldPlayer(true);
            return Pick(brain, patrolAbilityKey, candidate);
        }

        // 강제 후퇴를 설정한 적은 조합이 끝나고 가까운 경우에 백스텝한다.
        if (betweenPatterns && ShouldRetreatAfterAttack(lastKey, delta))
        {
            var back = brain.GetAbilityByKey(backstepAbilityKey);
            if (back != null && back.isActiveAndEnabled)
            {
                // 쿨타임 중이면 쿨타임 무시 예약으로 다음 선택에서 바로 시작한다(이번 선택은 아무것도 시작하지 않는다).
                if (!back.IsReady()) brain.ForceNextAbility(back, true);
                return back;
            }
        }

        // 다음 패턴을 고를 때: 간 보기를 마쳤거나 너무 가까우면 거리에 맞는 조합.
        if (lastKey == stalkAbilityKey || tooClose)
        {
            var first = StartCombo(controller, brain, runner, delta);
            if (first != null) return first;
        }
        // 조합을 마쳤거나 쓸 조합이 없으면 순찰로 플레이어와 거리를 유지한다(거리 유지가 없는 순찰이면 예전처럼 간 보기).
        if (patrol == null) return Pick(brain, stalkAbilityKey, candidate);
        patrol.SetHoldPlayer(true);
        return Pick(brain, patrolAbilityKey, candidate);
    }

    // 조합을 골라 진행을 맡기고 첫 단계 패턴을 돌려준다. 고를 조합이 없으면 null(근접 차례에 빠르게 근접이 닿지 않는 거리면 거리 유지로 따라간다).
    private AiAbility StartCombo(EnemyController controller, AiBrain brain, FencerComboRunner runner, Vector2 delta)
    {
        var combo = PickCombo(controller, brain, delta, runner != null ? runner.LastCombo : null, UnityEngine.Random.value, IsMeleeTurn(runner));
        if (combo == null) return null;
        var first = brain.GetAbilityByKey(combo.steps[0]);
        if (first == null) return null;
        if (runner != null) runner.Begin(combo.name, combo.steps);
        return first;
    }

    /// <summary>
    /// 지금 거리·높이에서 쓸 수 있는 조합 중 하나를 고른다(roll 0~1로 무게 구간을 고른다 — 검증이 같은 값을 넣어 결과를 확인할 수 있다).
    /// meleeTurn이면 근접 차례 조건(2연타가 든 조합, 빠르게 근접으로 시작하면 한 번에 닿는 거리)을 더한다. 상태를 바꾸지 않는다.
    /// </summary>
    public FencerCombo PickCombo(EnemyController controller, AiBrain brain, Vector2 delta, string lastCombo, float roll, bool meleeTurn = false)
    {
        if (combos == null || brain == null) return null;
        float total = 0f;
        foreach (var combo in combos)
            if (IsUsable(combo, controller, brain, delta, meleeTurn)) total += Weight(combo, lastCombo);
        if (total <= 0f) return null;
        float target = Mathf.Clamp01(roll) * total;
        FencerCombo last = null;
        foreach (var combo in combos)
        {
            if (!IsUsable(combo, controller, brain, delta, meleeTurn)) continue;
            float weight = Weight(combo, lastCombo);
            if (weight <= 0f) continue;
            last = combo;
            if (target < weight) return combo;
            target -= weight;
        }
        return last;
    }

    private float Weight(FencerCombo combo, string lastCombo)
        => combo.weight * (!string.IsNullOrEmpty(lastCombo) && combo.name == lastCombo ? repeatWeightScale : 1f);

    /// <summary>거리·높이·첫 단계 준비·(돌진으로 시작하면) 돌진 경로를 본다. meleeTurn이면 근접 차례 조건도 본다.</summary>
    public bool IsUsable(FencerCombo combo, EnemyController controller, AiBrain brain, Vector2 delta, bool meleeTurn = false)
    {
        if (combo == null || combo.steps == null || combo.steps.Length == 0 || combo.weight <= 0f) return false;
        float distanceX = Mathf.Abs(delta.x);
        if (distanceX < combo.minDistanceX || distanceX > combo.maxDistanceX || Mathf.Abs(delta.y) > combo.maxDeltaY) return false;
        foreach (string step in combo.steps)
            if (brain.GetAbilityByKey(step) == null) return false;
        var first = brain.GetAbilityByKey(combo.steps[0]);
        if (!first.IsReady()) return false;
        if (combo.steps[0] == lungeAbilityKey && controller != null && !IsLungeWindow(controller, delta)) return false;
        if (meleeTurn)
        {
            // 근접 차례: 2연타가 든 조합만. 빠르게 근접으로 시작하면 한 번에 플레이어 앞까지 닿아야 한다(멀면 거리 유지로 따라가다 닿을 때 고른다).
            if (Array.IndexOf(combo.steps, slashAbilityKey) < 0) return false;
            if (combo.steps[0] == dashInAbilityKey && first is IFencerApproach approach && !approach.CanReachFrom(delta)) return false;
        }
        return true;
    }

    /// <summary>순찰 중 감지 조건(범위·시야). 검증·Tool 미리보기용으로도 쓴다(상태를 바꾸지 않는다).</summary>
    public bool IsDetected(EnemyController controller, Vector2 delta)
    {
        if (Mathf.Abs(delta.x) > detectDistanceX || Mathf.Abs(delta.y) > detectDistanceY) return false;
        if (!requireLineOfSight || controller.Motor == null || delta.sqrMagnitude < .0001f) return true;
        float distance = delta.magnitude;
        return controller.Motor.RaycastEnvironment(controller.transform.position, delta / distance, distance).collider == null;
    }

    /// <summary>돌진 찌르기로 시작할 수 있는 거리·높이·경로인지.</summary>
    public bool IsLungeWindow(EnemyController controller, Vector2 delta)
    {
        if (diagonalLunge) return IsDiagonalLungeWindow(controller, delta);
        float distanceX = Mathf.Abs(delta.x);
        if (distanceX > lungeMaxDistanceX || Mathf.Abs(delta.y) > lungeMaxDeltaY) return false;
        if (controller.Motor == null || distanceX < .0001f) return true;
        Vector2 line = (Vector2)controller.transform.position + Vector2.up * lungeLineOffsetY;
        return controller.Motor.RaycastEnvironment(line, delta.x > 0f ? Vector2.right : Vector2.left, distanceX).collider == null;
    }

    // 비행형: 플레이어까지 직선 거리·수평 기준 각도·그 직선의 지형을 본다(모터 광선 1회).
    private bool IsDiagonalLungeWindow(EnemyController controller, Vector2 delta)
    {
        float distance = delta.magnitude;
        if (distance > lungeMaxDistanceX) return false;
        if (distance < .0001f) return true;
        if (Mathf.Atan2(Mathf.Abs(delta.y), Mathf.Abs(delta.x)) * Mathf.Rad2Deg > lungeMaxAngle) return false;
        if (controller.Motor == null) return true;
        Vector2 line = (Vector2)controller.transform.position + Vector2.up * lungeLineOffsetY;
        Vector2 toPlayer = (Vector2)controller.transform.position + delta - line;
        float length = toPlayer.magnitude;
        return length < .0001f || controller.Motor.RaycastEnvironment(line, toPlayer / length, length).collider == null;
    }

    private bool IsCombatKey(string key)
        => !string.IsNullOrEmpty(key) && (key == stalkAbilityKey || key == dashInAbilityKey || key == slashAbilityKey
            || key == lungeAbilityKey || key == backstepAbilityKey || IsExtraAttackKey(key));

    private bool IsAttackKey(string key)
        => !string.IsNullOrEmpty(key) && (key == slashAbilityKey || key == lungeAbilityKey || IsExtraAttackKey(key));

    private bool IsExtraAttackKey(string key)
        => extraAttackKeys != null && !string.IsNullOrEmpty(key) && Array.IndexOf(extraAttackKeys, key) >= 0;

    // 원하는 패턴이 없거나 준비되지 않았으면 원래 후보를 그대로 둔다(지금 실행 중인 패턴이면 그대로 이어진다).
    private static AiAbility Pick(AiBrain brain, string key, AiAbility fallback)
    {
        var ability = brain.GetAbilityByKey(key);
        if (ability == null) return fallback;
        return ability == brain.current || ability.IsReady() ? ability : fallback;
    }
}
