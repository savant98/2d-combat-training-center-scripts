using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 공격 거리 맞추기 규칙(Supervisor, 2026-12-21 적 검수 SV-fight — "Fencer처럼 거리를 잰다").
/// - 최고 점수로 뽑힌 공격이 자기 거리대(플레이어와의 수평 거리) 밖이면 고속 이동 패턴(RushRepositionAbility)을 먼저 실행하고
///   그 공격을 이어서 예약한다: 멀면 접근(advanceAbilityKey), 가까우면 후퇴(retreatAbilityKey).
/// - 거리대 안이거나, 이동 패턴이 없거나 준비되지 않았거나, 움직일 자리가 없으면(벽 앞 등) 공격을 그대로 쓴다.
/// - 거리마다 어떤 공격이 먼저인지는 Profile의 점수 규칙(AiPatternScoreRuleSO usePlayerDistance·Add)이 정한다. 가중치를 많이 쓴 공격도
///   다른 공격보다 점수가 높으면 뽑혀, 이 규칙으로 거리를 맞춘 뒤 쓴다.
/// 규칙 SO는 여러 개체가 공유하므로 이어서 쓸 공격은 이동 패턴 컴포넌트(개체마다)에 맡긴다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/Ai Pattern Rules/Attack Range Rule")]
public class AttackRangeRuleSO : AiPatternRuleSO
{
    [Serializable]
    public class AttackRange
    {
        [Tooltip("공격 패턴의 abilityKey")]
        public string abilityKey;
        [Tooltip("이 공격을 쓰는 플레이어 수평 거리(칸) — 이보다 가까우면 먼저 후퇴")]
        [Min(0f)] public float minDistanceX;
        [Tooltip("이보다 멀면 먼저 접근")]
        [Min(0f)] public float maxDistanceX = 99f;
    }

    [Tooltip("거리대를 맞출 공격 목록")]
    [SerializeField] private List<AttackRange> ranges = new();
    [Tooltip("멀 때 먼저 쓰는 고속 접근 패턴 키(RushRepositionAbility)")]
    [SerializeField] private string advanceAbilityKey;
    [Tooltip("가까울 때 먼저 쓰는 고속 후퇴 패턴 키(RushRepositionAbility)")]
    [SerializeField] private string retreatAbilityKey;

    public IReadOnlyList<AttackRange> Ranges => ranges;
    public string AdvanceAbilityKey => advanceAbilityKey;
    public string RetreatAbilityKey => retreatAbilityKey;

    public override bool CanHandle(AiPatternContext context, AiAbility candidate)
        => candidate != null && Find(candidate.AbilityKey) != null;

    public override AiAbility Resolve(AiPatternContext context, AiAbility candidate)
    {
        if (context == null || context.Brain == null || candidate == null || context.PlayerTransform == null) return candidate;
        var range = Find(candidate.AbilityKey);
        if (range == null) return candidate;
        float distance = context.GetPlayerDistanceX();
        string moverKey = distance > range.maxDistanceX ? advanceAbilityKey
            : distance < range.minDistanceX ? retreatAbilityKey : null;
        if (string.IsNullOrEmpty(moverKey)) return candidate;
        if (context.Brain.GetAbilityByKey(moverKey) is not RushRepositionAbility mover || !mover.IsReady()
            || !mover.TryGetDestination(context.PlayerTransform, out _)) return candidate;
        mover.SetFollowUp(candidate);
        return mover;
    }

    /// <summary>공격 키의 거리대(없으면 null).</summary>
    public AttackRange Find(string abilityKey)
    {
        if (string.IsNullOrEmpty(abilityKey)) return null;
        foreach (var range in ranges)
            if (range != null && range.abilityKey == abilityKey) return range;
        return null;
    }
}
