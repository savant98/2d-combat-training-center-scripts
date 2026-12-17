using System;
using UnityEngine;

// 간 보기 규칙이 고를 공격 하나(거리대·무게).
[Serializable]
public class ProbeAttack
{
    [Tooltip("공격 패턴의 abilityKey입니다.")]
    public string abilityKey;
    [Tooltip("이 공격을 고르는 플레이어 수평 거리(칸) 범위입니다.")]
    [Min(0f)] public float minDistanceX;
    [Min(0f)] public float maxDistanceX = 99f;
    [Tooltip("플레이어와의 높이 차(절댓값, 칸) 한계입니다.")]
    [Min(0f)] public float maxDeltaY = 1.5f;
    [Tooltip("같은 거리에서 쓸 수 있는 공격 사이의 무게입니다.")]
    [Min(0f)] public float weight = 1f;
}

// 간 보기 순찰 규칙(2026-12-17 광학병기훈련 새 적 — 사용자 요청 "Fencer만큼 강력하지 않아도 patrol로 간을 보는 움직임").
// Fencer 전투 규칙(FencerEngagementRuleSO)의 조합·돌진·백스텝 없이, 순찰의 거리 유지(IFencerPatrol)와 거리별 공격 하나만 쓴다.
// - 감지 범위(시야 포함)에 플레이어가 들어오면 순찰을 거리 유지로 돌려 간을 본다(유지 구간 안에서 다가갔다 물러남 — FencerPatrolDataSO.holdMaxIdleTime).
//   전투 중에는 더 넓은 해제 범위를 벗어날 때만 생성 자리 둘레 순찰로 돌아간다.
// - 간 보기 시간(HoldElapsed)이 지나거나 너무 가까워지면 지금 거리·높이에 맞는 공격을 무게로 하나 고른다(쿨타임인 공격은 고르지 않는다).
//   쓸 공격이 없으면 계속 간을 본다.
// - 공격이 끝나면 언제나 간 보기로 돌아가 유지 시간을 새로 센다(공격이 연달아 나오지 않는다).
// - 공격 패턴은 가중치 자동 선택에서 빼 둔다(순찰만 후보로 들어오고 이 규칙이 바꾼다). 후보로 들어와도 같은 판단을 거친다.
// - 발판 도약(platformJumpAbilityKey, 2026-12-18 사용자 요청): 순찰·간 보기 중 Player가 다른 높이의 발판에 서 있고 건너갈 경로가 비었으면
//   (EnemyPlatformJumpAbility.TryPrepare — 도약 거리·높이 한계 안) 감지와 관계없이 먼저 뛰어 따라잡는다. 빈칸이면 끈다.
[CreateAssetMenu(menuName = "Enemy/Ai Pattern Rules/Probe Engagement Rule")]
public class ProbeEngagementRuleSO : AiPatternRuleSO
{
    [Header("Ability Keys")]
    [Tooltip("간 보기를 맡는 순찰 패턴(IFencerPatrol — FencerPatrolAbility 등)의 abilityKey입니다.")]
    [SerializeField] private string patrolAbilityKey;
    [Tooltip("거리대별 공격입니다. 위에서부터 순서는 상관없고 무게로 고릅니다.")]
    [SerializeField] private ProbeAttack[] attacks = new ProbeAttack[0];
    [Tooltip("Player가 다른 높이의 발판에 있을 때 뛰어 따라잡는 발판 도약 패턴(EnemyPlatformJumpAbility)의 abilityKey입니다. 비워 두면 뛰지 않습니다.")]
    [SerializeField] private string platformJumpAbilityKey;

    [Header("Detection")]
    [Tooltip("순찰 중 이 범위(적 중심 기준 수평·수직, 칸) 안에서 플레이어를 보면 간 보기를 시작합니다.")]
    [SerializeField, Min(0f)] private float detectDistanceX = 8f;
    [SerializeField, Min(0f)] private float detectDistanceY = 3f;
    [Tooltip("간 보기 중에는 이 범위를 벗어날 때만 순찰로 돌아갑니다(감지 범위보다 넓게 두어 경계에서 오가지 않게 합니다).")]
    [SerializeField, Min(0f)] private float disengageDistanceX = 12f;
    [SerializeField, Min(0f)] private float disengageDistanceY = 4.5f;
    [Tooltip("켜면 감지할 때 적과 플레이어 사이가 지형으로 막혀 있으면 감지하지 않습니다.")]
    [SerializeField] private bool requireLineOfSight = true;
    [Tooltip("켜면 바닥에 닿아 있을 때만 판단을 바꿉니다(넉백으로 떠 있는 동안에는 지금 패턴을 유지).")]
    [SerializeField] private bool requireGrounded = true;

    [Header("Attack Timing")]
    [Tooltip("간 보기 중 플레이어가 이 수평 거리(칸)보다 가까우면 간 보기 시간과 관계없이 공격을 고릅니다. 0이면 끕니다.")]
    [SerializeField, Min(0f)] private float closeDistanceX = 2.5f;

    public string PatrolAbilityKey => patrolAbilityKey;
    public string PlatformJumpAbilityKey => platformJumpAbilityKey;
    public float DetectDistanceX => detectDistanceX;
    public float CloseDistanceX => closeDistanceX;

    public override bool CanHandle(AiPatternContext context, AiAbility candidate)
    {
        if (candidate == null) return false;
        string key = candidate.AbilityKey;
        if (key == patrolAbilityKey) return true;
        if (!string.IsNullOrEmpty(platformJumpAbilityKey) && key == platformJumpAbilityKey) return true;
        foreach (var attack in attacks)
            if (attack != null && attack.abilityKey == key) return true;
        return false;
    }

    public override AiAbility Resolve(AiPatternContext context, AiAbility candidate)
    {
        if (context == null || context.Brain == null || context.Controller == null) return candidate;
        AiAbility patrol = context.Brain.GetAbilityByKey(patrolAbilityKey);
        if (patrol == null || !(patrol is IFencerPatrol probe)) return candidate;
        EnemyController controller = context.Controller;
        // 넉백 등으로 떠 있으면 판단을 미룬다(실행 중 순찰은 그대로, 새 선택은 순찰).
        if (requireGrounded && !controller.IsGrounded) return patrol.IsRunning ? candidate : patrol;

        Transform player = context.PlayerTransform;
        // 다른 높이 발판의 Player는 먼저 뛰어 따라잡는다(순찰이 후보일 때만 — 공격을 고르는 중에는 끼어들지 않는다).
        if (candidate == patrol && player != null && !string.IsNullOrEmpty(platformJumpAbilityKey)
            && context.Brain.GetAbilityByKey(platformJumpAbilityKey) is EnemyPlatformJumpAbility jump && jump.TryPrepare(player))
            return jump;

        bool engaged = player != null && player.gameObject.activeInHierarchy
            && (probe.HoldingPlayer ? InRange(controller, player, disengageDistanceX, disengageDistanceY, false)
                                    : InRange(controller, player, detectDistanceX, detectDistanceY, requireLineOfSight));
        if (!engaged)
        {
            probe.SetHoldPlayer(false);
            return patrol;
        }

        // 감지 직후: 순찰을 간 보기로 돌린다(실행 중이면 그 자리에서, 아니면 다음 순찰 시작 때 유지 시간을 센다).
        if (!probe.HoldingPlayer)
        {
            probe.SetHoldPlayer(true);
            return patrol;
        }

        // 공격이 막 끝났으면 간 보기를 새로 시작한다(지난 유지 시간이 남아 공격이 연달아 나오지 않게).
        if (!patrol.IsRunning) return patrol;

        float distanceX = Mathf.Abs(player.position.x - controller.transform.position.x);
        float deltaY = Mathf.Abs(player.position.y - controller.transform.position.y);
        bool tooClose = closeDistanceX > 0f && distanceX < closeDistanceX;
        if (!probe.HoldElapsed && !tooClose) return patrol;
        AiAbility attackAbility = PickAttack(context.Brain, distanceX, deltaY);
        return attackAbility != null ? attackAbility : patrol;
    }

    private AiAbility PickAttack(AiBrain brain, float distanceX, float deltaY)
    {
        float total = 0f;
        foreach (var attack in attacks)
            if (Usable(brain, attack, distanceX, deltaY, out _)) total += attack.weight;
        if (total <= 0f) return null;
        float pick = UnityEngine.Random.value * total;
        AiAbility last = null;
        foreach (var attack in attacks)
        {
            if (!Usable(brain, attack, distanceX, deltaY, out var ability)) continue;
            last = ability;
            pick -= attack.weight;
            if (pick <= 0f) return ability;
        }
        return last;
    }

    private static bool Usable(AiBrain brain, ProbeAttack attack, float distanceX, float deltaY, out AiAbility ability)
    {
        ability = null;
        if (attack == null || attack.weight <= 0f || string.IsNullOrEmpty(attack.abilityKey)) return false;
        if (distanceX < attack.minDistanceX || distanceX > attack.maxDistanceX || deltaY > attack.maxDeltaY) return false;
        ability = brain.GetAbilityByKey(attack.abilityKey);
        return ability != null && ability.isActiveAndEnabled && ability.IsReady();
    }

    private static bool InRange(EnemyController controller, Transform player, float rangeX, float rangeY, bool lineOfSight)
    {
        Vector2 origin = controller.transform.position;
        Vector2 delta = (Vector2)player.position - origin;
        if (Mathf.Abs(delta.x) > rangeX || Mathf.Abs(delta.y) > rangeY) return false;
        if (!lineOfSight || controller.Motor == null || delta.sqrMagnitude < .0001f) return true;
        float distance = delta.magnitude;
        return controller.Motor.RaycastEnvironment(origin, delta / distance, distance).collider == null;
    }
}
