/// <summary>도크가 광차를 스스로 낼지 물었을 때의 답(던전 광차 기록 — MineCartFleet). 숫자는 바꾸지 않는다(끝에만 덧붙인다).</summary>
public enum MineDockClaim
{
    /// <summary>기록이 없다(처음 세움) — 도크가 광차를 내고 DockSpawnedCart로 알린다.</summary>
    Spawn,
    /// <summary>이 도크의 광차가 다른 곳(다른 방·터널·이 방의 다른 자리)에 있다 — 내지 않는다.</summary>
    Away,
    /// <summary>이 도크의 광차가 부서졌다 — 재조립(상호작용)을 기다린다.</summary>
    Wrecked,
    /// <summary>
    /// 폐광 3차(6차 D14·D73): 루프 소환 도크가 휴면이다 — 광차를 내지 않고 '광차 호출' 상호작용(PropMineCartDock.TryCall)을 기다린다.
    /// 층 시작(기록 없음)과 운송 전에 하역 단말기가 거둔 빈 광차의 소환 지점이 여기에 든다. 값만 덧붙였다(앞 값 번호 불변).
    /// </summary>
    Dormant = 3,
}

/// <summary>
/// 던전이 광차를 방 사이에 보관할 때(2026-12-08 광차 P2 2단계) 도크가 묻는 접점. DungeonManager가 구현하고 DungeonFacilityHost.Current로 찾는다.
/// 던전 밖(일반 Wave)이면 접점이 없어 도크가 예전처럼 혼자 광차를 내고 거둔다.
/// </summary>
public interface IMineCartDockHost
{
    /// <summary>방이 세워진 뒤 도크가 처음 광차를 내기 전에 묻는다.</summary>
    MineDockClaim ClaimDock(PropMineCartDock dock);
    /// <summary>도크가 광차를 냈다(처음 세움·재조립). 이후 광차의 폭발·보관은 기록이 맡는다.</summary>
    void DockSpawnedCart(PropMineCartDock dock, MineCart cart, bool rebuilt);
}

/// <summary>
/// 2차 재설계(사용자 결정 2026-12-09 '빈 광차로 왕복') 접점 — 적재 호퍼와 자동 재출고 차고가 묻는다. DungeonManager가 구현한다.
/// 기존 IMineCartDockHost에 멤버를 더하지 않고 선택 인터페이스로 둔다(던전 밖이면 접점이 없어 호퍼는 늘 화물이 있고 차고는 늘 다시 낸다).
/// </summary>
public interface IMineHopperHost
{
    /// <summary>방이 세워진 뒤 적재 호퍼가 처음 묻는다: 이 호퍼의 화물이 이미 광차에 실려 나갔는지(실은 광차가 살아 있거나 다른 방에 보관 중). HUD 표시용으로 호퍼를 본 것도 적는다.</summary>
    bool ClaimHopper(PropMineCartDock hopper);
    /// <summary>자동 재출고 차고가 새 빈 광차를 낼 때인지(던전 진행 중이고 화물 목표가 남음).</summary>
    bool WantsEmptyCarts { get; }
}

/// <summary>
/// 폐광 3차 소환 도크 접점(6차 D14·D69·D70 — X21). 루프 소환 도크가 조립을 시작·완료·취소했을 때 알린다(호출·재조립 공통).
/// DungeonManager가 구현해 광차 기록(MineCartFleet)에 넘기고, 기록은 진행 번호(소환 index)별 '조립 중' 표시를 HUD·지도에 낸다.
/// 기존 IMineCartDockHost에 멤버를 더하지 않고 선택 인터페이스로 둔다(IMineHopperHost와 같은 방식). 광차 생성 자체는 기존 DockSpawnedCart로 알린다.
/// </summary>
public interface IMineSummonHost
{
    /// <summary>소환 도크 dock의 단계가 바뀌었다(조립 시작·완료·취소). 지금 단계는 dock.Stage·dock.Rebuilding으로 읽는다.</summary>
    void SummonStageChanged(PropMineCartDock dock);
}
