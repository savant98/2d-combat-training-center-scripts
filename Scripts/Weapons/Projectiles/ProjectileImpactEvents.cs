using System;
using UnityEngine;

/// <summary>
/// 적 탄이 벽·방어 필드(충돌 마스크의 고체)에 막혀 사라지는 순간을 알린다(2026-12-01, 연구소 방어 필드의 막은 자리 파문용 — DESIGN_V2 §3.3).
/// 탄의 이동 충돌(RaycastMotor2D.Move)은 어떤 충돌체에 막혔는지 넘기지 않으므로, 구독자가 막은 자리 근처인지 스스로 판단한다. 구독자가 없으면 아무 일도 없다.
/// </summary>
public static class ProjectileImpactEvents
{
    /// <summary>적 탄이 막혀 사라진 자리(월드).</summary>
    public static event Action<Vector3> EnemyShotStopped;

    /// <summary>적 탄이 막혀 사라질 때 탄 쪽에서 부른다.</summary>
    public static void ReportEnemyStop(Vector3 at)
    {
        var handler = EnemyShotStopped;
        if (handler == null) return;
        try { handler(at); }
        catch (Exception e) { Debug.LogException(e); }
    }
}
