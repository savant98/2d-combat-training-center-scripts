using UnityEngine;

// 파이오니어(드릴 기관차) 패턴 후보를 플레이어가 몸 앞·뒤 어디에 있는지로 거른다(2026-11-29).
// - 후방 돌진(behindOnlyKeys)은 플레이어가 몸 뒤(꼬리 쪽)에 있을 때만 후보가 된다. 기관차는 돌지 않고 그대로 후진해 들이받는다.
// - 앞에 있을 때만 쓰는 패턴은 frontOnlyKeys에 넣는다(지금은 없음).
// 판단은 루트 x와 플레이어 x, 지금 보는 방향(controller.Facing)만 쓴다. 후보 평가 중 실행 상태는 바꾸지 않는다(5.1절 규칙).
[CreateAssetMenu(menuName = "Enemy/AI Rules/Pioneer Player Side")]
public sealed class PioneerPlayerSideRuleSO : AiPatternRuleSO
{
    [Tooltip("플레이어가 몸 뒤에 있을 때만 고르는 패턴 키입니다.")]
    public string[] behindOnlyKeys = { "Pioneer.BackCharge" };
    [Tooltip("플레이어가 몸 앞에 있을 때만 고르는 패턴 키입니다.")]
    public string[] frontOnlyKeys = new string[0];
    [Tooltip("몸 가운데에서 이 거리(칸) 안쪽이면 앞·뒤를 가리지 않고 둘 다 허용합니다(바로 위·아래).")]
    [Min(0f)] public float deadZone = .5f;

    public override bool IsCandidateAvailable(AiPatternContext context, AiAbility candidate)
    {
        if (candidate == null || context == null || context.Controller == null) return true;
        bool behindOnly = Contains(behindOnlyKeys, candidate.AbilityKey);
        bool frontOnly = Contains(frontOnlyKeys, candidate.AbilityKey);
        if (!behindOnly && !frontOnly) return true;
        var player = context.PlayerTransform;
        if (player == null) return !behindOnly;
        float ahead = (player.position.x - context.Controller.transform.position.x) * (context.Controller.Facing >= 0 ? 1f : -1f);
        if (Mathf.Abs(ahead) <= deadZone) return true;
        return behindOnly ? ahead < 0f : ahead > 0f;
    }

    public override bool CanHandle(AiPatternContext context, AiAbility candidate) => false;

    public override AiAbility Resolve(AiPatternContext context, AiAbility candidate) => null;

    private static bool Contains(string[] keys, string key)
    {
        if (keys == null || string.IsNullOrEmpty(key)) return false;
        foreach (var k in keys)
            if (k == key) return true;
        return false;
    }
}
