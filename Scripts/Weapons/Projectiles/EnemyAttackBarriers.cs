using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 적 공격을 막는 반구 막 하나(연구소 방어 필드 등 — 바닥면 가운데 중심의 반원).
/// </summary>
public interface IEnemyAttackBarrier
{
    /// <summary>지금 막는 중인지(충분히 펼쳐짐).</summary>
    bool BarrierUp { get; }
    /// <summary>반구 중심(월드 — 바닥면 가운데).</summary>
    Vector2 BarrierCenter { get; }
    /// <summary>지금 반지름(칸).</summary>
    float BarrierRadius { get; }
    /// <summary>막은 자리(경계 위 — 파문·소리).</summary>
    void OnBarrierBlocked(Vector2 point);
}

/// <summary>
/// 적 공격 막 목록(연구소 3차, 2026-12-01 사용자 요청 — 방어막이 Bomber 폭탄·레이저 등 모든 적 공격을 막아야 한다. DESIGN_V3 §3.7).
/// 2차는 막의 EnemyShield 레이어 트리거에 기대어, 충돌 마스크에 그 레이어가 있는 탄만 막혔다. 이제 적 탄(ProjectileBase)·적 레이저(LaserBeam)·
/// 적 폭발(BomberFallingBomb)이 이 목록에 직접 묻는다(물리 질의 없음 — 선분과 반원). 바깥에서 안으로 들어오는 공격만 막는다(막 안에서 시작한 공격은 그대로).
/// </summary>
public static class EnemyAttackBarriers
{
    // 반구 바닥면 아래로 이만큼까지는 막 안으로 본다(바닥 지형 두께·발 높이 오차).
    private const float FloorTolerance = .6f;
    private static readonly List<IEnemyAttackBarrier> barriers = new List<IEnemyAttackBarrier>();

    /// <summary>펼쳐진 막이 하나라도 있는지(없으면 묻는 쪽이 바로 건너뛴다).</summary>
    public static bool Any
    {
        get
        {
            for (int i = 0; i < barriers.Count; i++) if (barriers[i] != null && barriers[i].BarrierUp) return true;
            return false;
        }
    }

    public static void Register(IEnemyAttackBarrier barrier)
    {
        if (barrier != null && !barriers.Contains(barrier)) barriers.Add(barrier);
    }

    public static void Unregister(IEnemyAttackBarrier barrier) => barriers.Remove(barrier);

    /// <summary>점이 펼쳐진 막 안인지.</summary>
    public static bool Inside(Vector2 point) => Containing(point) != null;

    /// <summary>점을 품은 펼쳐진 막(없으면 null).</summary>
    public static IEnemyAttackBarrier Containing(Vector2 point)
    {
        for (int i = 0; i < barriers.Count; i++)
        {
            var b = barriers[i];
            if (b != null && b.BarrierUp && Contains(b, point)) return b;
        }
        return null;
    }

    /// <summary>
    /// from → to 선분이 막 밖에서 안으로 들어가면 가장 먼저 닿는 경계 점과 그 막을 돌려준다(from이 이미 어떤 막 안이면 그 막은 보지 않는다).
    /// </summary>
    public static bool TryBlockSegment(Vector2 from, Vector2 to, out Vector2 point, out IEnemyAttackBarrier barrier)
    {
        point = default;
        barrier = null;
        float best = float.PositiveInfinity;
        var d = to - from;
        float a = d.sqrMagnitude;
        if (a < 1e-8f) return false;
        for (int i = 0; i < barriers.Count; i++)
        {
            var b = barriers[i];
            if (b == null || !b.BarrierUp || Contains(b, from)) continue;
            Vector2 c = b.BarrierCenter;
            float r = b.BarrierRadius;
            if (r <= .01f) continue;
            var f = from - c;
            float bb = 2f * Vector2.Dot(f, d);
            float cc = f.sqrMagnitude - r * r;
            float disc = bb * bb - 4f * a * cc;
            if (disc < 0f) continue;
            float t = (-bb - Mathf.Sqrt(disc)) / (2f * a);
            if (t < 0f || t > 1f || t >= best) continue;
            var hit = from + d * t;
            if (hit.y < c.y - FloorTolerance) continue;
            best = t;
            point = hit;
            barrier = b;
        }
        return barrier != null;
    }

    private static bool Contains(IEnemyAttackBarrier b, Vector2 point)
    {
        Vector2 c = b.BarrierCenter;
        float r = b.BarrierRadius;
        return point.y >= c.y - FloorTolerance && (point - c).sqrMagnitude <= r * r;
    }
}
