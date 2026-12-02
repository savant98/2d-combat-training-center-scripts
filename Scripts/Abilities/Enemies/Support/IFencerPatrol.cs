// Fencer(펜서)·SkyFencer(스카이 펜서) 순찰의 '플레이어 거리 유지' 상태(2026-12-03 사용자 요청 — 감지하면 Drone·Sniper처럼 거리를 둔다).
// 전투 규칙(FencerEngagementRuleSO)이 조합을 마친 뒤 순찰을 거리 유지로 돌리고(SetHoldPlayer), 유지 시간이 지나면(HoldElapsed) 다음 조합을 고른다.
// 규칙 SO는 여러 개체가 함께 쓰므로 개체마다의 상태는 순찰 컴포넌트에 둔다. FencerRig는 거리 유지 중인 순찰을 전투 상태로 본다.
public interface IFencerPatrol
{
    /// <summary>감지한 플레이어와 거리를 유지하는 중인지(아니면 생성 자리 둘레 순찰).</summary>
    bool HoldingPlayer { get; }

    /// <summary>이번 거리 유지 시간이 지났는지(거리 유지 중일 때만 true가 될 수 있다).</summary>
    bool HoldElapsed { get; }

    /// <summary>거리 유지를 켜거나 끈다. 꺼져 있다가 켜면 유지 시간을 새로 고른다.</summary>
    void SetHoldPlayer(bool hold);
}
