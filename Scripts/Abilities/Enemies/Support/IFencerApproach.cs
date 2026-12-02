using UnityEngine;

// Fencer·SkyFencer 빠르게 근접: 지금 자리에서 한 번에 플레이어 앞 목표 자리까지 닿는지 알려 준다(2026-12-03 10차 — 근접 차례).
// 전투 규칙(FencerEngagementRuleSO)이 근접 차례에 빠르게 근접으로 시작하는 조합을 고를 때 본다. 닿지 않으면 그 조합을 고르지 않고,
// 순찰의 거리 유지가 플레이어를 따라가다 닿는 거리가 되면 고른다. 지형(벽·발판 끝)은 보지 않는다(실행 때 패턴이 그 앞에서 멈춘다).
public interface IFencerApproach
{
    /// <summary>delta = 플레이어 위치 − 적 위치. 최대 거리 안에서 목표 자리(플레이어 앞 stopDistance)까지 닿으면 true.</summary>
    bool CanReachFrom(Vector2 delta);
}
