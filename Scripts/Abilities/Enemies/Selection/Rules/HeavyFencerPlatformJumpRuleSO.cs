using UnityEngine;

public sealed class HeavyFencerPlatformJumpRuleSO : AiPatternRuleSO
{
    [SerializeField] private string abilityKey = "HeavyFencer.PlatformJump";

    public override bool CanHandle(AiPatternContext context, AiAbility candidate)
        => candidate is FencerPatrolAbility or FencerStalkAbility;

    public override AiAbility Resolve(AiPatternContext context, AiAbility candidate)
        => context.Brain.GetAbilityByKey(abilityKey) is HeavyFencerPlatformJumpAbility jump
            && jump.TryPrepare(context.PlayerTransform) ? jump : candidate;
}
