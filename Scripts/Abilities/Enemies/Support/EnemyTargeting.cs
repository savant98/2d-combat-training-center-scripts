using UnityEngine;

/// <summary>
/// 적이 노리는 대상(2026-11-30 연구소 서버 방어). 기본은 Player이고, 서버 방어 습격 적처럼 EnemyController.TargetOverride가 있으면 그 Transform(서버 조준점)이다.
/// 패턴은 이동·조준·방향 결정에 이 대상을 쓰고, 이동 속도 기준(Player MoveAbility)은 그대로 Player를 쓴다.
/// 재정의가 없으면 예전과 완전히 같다(GameManager.Instance.Player.transform).
/// </summary>
public static class EnemyTargeting
{
    /// <summary>특수 목표를 쓰지 않는 패턴이 준비를 시작할 때의 생존자.</summary>
    public static Transform PlayerTarget(EnemyController enemy)
    {
        var player = enemy != null && CoopSession.Instance != null && CoopSession.Instance.Hosting
            ? CoopSession.Instance.Nearest(enemy.transform.position) : Player;
        return player != null ? player.transform : null;
    }

    /// <summary>지금 Player(없으면 null).</summary>
    public static PlayerController Player => GameManager.Instance != null ? GameManager.Instance.Player : null;

    /// <summary>enemy가 노리는 대상 Transform. 재정의가 꺼져 있거나 비활성이면 Player, Player도 없으면 null.</summary>
    public static Transform TargetOf(EnemyController enemy)
    {
        var overridden = enemy != null ? enemy.TargetOverride : null;
        if (overridden != null && overridden.gameObject.activeInHierarchy) return overridden;
        return PlayerTarget(enemy);
    }

    /// <summary>대상이 재정의돼 있는지(서버 방어 습격 적 등).</summary>
    public static bool HasOverride(EnemyController enemy)
        => enemy != null && enemy.TargetOverride != null && enemy.TargetOverride.gameObject.activeInHierarchy;
}
