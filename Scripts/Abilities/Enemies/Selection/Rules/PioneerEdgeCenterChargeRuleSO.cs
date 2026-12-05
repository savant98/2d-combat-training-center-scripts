using UnityEngine;

/// <summary>
/// 넓은 보스 결투장에서 파이오니어가 좌·우 벽 끝자락에 몰렸을 때
/// 중앙을 향하는 돌진 패턴(Pioneer.DrillCharge / Pioneer.DrillChargeRelay)을 우선 유도하는 AI 점수 규칙.
/// 물리 질의는 RaycastMotor2D.RaycastEnvironment만 사용한다.
/// </summary>
[CreateAssetMenu(menuName = "Enemy/AI Pattern Rules/Pioneer Edge Center Charge Rule")]
public sealed class PioneerEdgeCenterChargeRuleSO : AiPatternScoreRuleSO
{
    [Header("결투장 끝단 감지(모터 벽 Raycast)")]
    [Tooltip("이 너비 이상의 결투장에서만 동작합니다(좁은 방이나 46칸 시험 방 제외).")]
    [Min(10f)] public float minimumArenaWidth = 50f;
    [Tooltip("좌·우 벽까지 거리가 이 값 미만이면 끝단에 몰린 것으로 판정합니다.")]
    [Min(2f)] public float edgeWallDistance = 24f;
    [Tooltip("반대쪽 벽이 가까운 벽보다 최소 이 값 이상 더 멀어야 중앙 편향을 적용합니다.")]
    [Min(4f)] public float minimumWallAsymmetry = 16f;
    [Tooltip("끝단에서 중앙으로 유도할 돌진 패턴 키 목록입니다.")]
    public string[] chargeAbilityKeys = { "Pioneer.DrillCharge", "Pioneer.DrillChargeRelay" };

    public override bool Matches(AiPatternContext context, AiAbility ability)
    {
        if (!isEnabled || context == null || ability == null || (oncePerSpawn && context.IsConsumed(this)))
            return false;
        if (!MatchesKey(ability.AbilityKey)) return false;

        var controller = context.Controller;
        var health = controller != null ? controller.Health : null;
        float ratio = health != null && health.maxHP > 0f ? health.currentHP / health.maxHP : 1f;
        if (ratio < minimumHealthRatio || ratio > maximumHealthRatio) return false;
        if (!string.IsNullOrEmpty(previousAbilityKey) && context.Brain.LastAbilityKey != previousAbilityKey) return false;

        var motor = controller != null ? controller.Motor : null;
        if (motor == null) return false;
        // 바닥 위 2페이즈 스크랩 플랫폼(높이 2.5칸) 위(+4.2칸, 지상 약 5.9칸)에서 벽을 잰다.
        var origin = (Vector2)controller.transform.position + Vector2.up * 4.2f;
        var left = motor.RaycastEnvironment(origin, Vector2.left, 180f);
        var right = motor.RaycastEnvironment(origin, Vector2.right, 180f);
        if (left.collider == null || right.collider == null) return false;

        float totalWidth = left.distance + right.distance;
        if (totalWidth < minimumArenaWidth) return false;

        float nearWall = Mathf.Min(left.distance, right.distance);
        float farWall = Mathf.Max(left.distance, right.distance);
        return nearWall < edgeWallDistance && farWall - nearWall >= minimumWallAsymmetry;
    }

    private bool MatchesKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        if (!string.IsNullOrEmpty(abilityKey) && key == abilityKey) return true;
        if (chargeAbilityKeys == null) return false;
        for (int i = 0; i < chargeAbilityKeys.Length; i++)
            if (chargeAbilityKeys[i] == key) return true;
        return false;
    }
}
