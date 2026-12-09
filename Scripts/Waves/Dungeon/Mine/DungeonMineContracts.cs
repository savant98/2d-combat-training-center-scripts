// 폐광 광차 던전의 화면 접점(2026-12-08 광차 P2 3단계). 게임플레이(DungeonManager.Mine)가 읽기 전용 상태를 내주고,
// UI(DungeonRoomStatus)가 'combatSource is IDungeonMineSource'로 확인해 광차 판(DungeonMinePanel)에 넘긴다. 판은 매 프레임 값을 읽기만 한다
// (연구소 서버 판 IDungeonServerSource와 같은 방식). 기존 던전 인터페이스에는 멤버를 더하지 않는다(회귀의 가짜 구현 보호) — 새 기능은 이 선택 인터페이스로 묻는다.

/// <summary>화물 광차 하나의 표시 상태(HUD 광차 줄 — 숫자 없이 아이콘·칸 막대·짧은 한국어).</summary>
public enum DungeonMineCartStatus
{
    /// <summary>도크 방에 아직 가 보지 않아 광차가 서지 않았다.</summary>
    Unknown = 0,
    /// <summary>도크에서 대기(화물 실음).</summary>
    Docked = 1,
    /// <summary>무인으로 레일 위를 달린다(공중·터널 진입 포함).</summary>
    Running = 2,
    /// <summary>Player가 타고 있다(달리거나 서 있거나).</summary>
    Riding = 3,
    /// <summary>정차(하역 단말기·막다른 끝)·터널 대기·다른 방에 보관.</summary>
    Stopped = 4,
    /// <summary>부서짐 — 도크에서 재조립을 기다린다.</summary>
    Destroyed = 5,
    /// <summary>화물을 하역했다(목표 완료).</summary>
    Delivered = 6,
}

/// <summary>화물 광차 하나의 표시용 값(기본값 = 미확인·체력 0·다른 방).</summary>
public readonly struct DungeonMineCartInfo
{
    public readonly DungeonMineCartStatus status;
    /// <summary>체력 비율(0~1 — 광차가 없으면 0).</summary>
    public readonly float health01;
    /// <summary>광차가 지금 방에 있는지(다른 방에 보관 중·터널 대기면 false). 파괴면 재조립할 도크가 지금 방에 있는지.</summary>
    public readonly bool here;

    public DungeonMineCartInfo(DungeonMineCartStatus status, float health01, bool here)
    {
        this.status = status;
        this.health01 = health01;
        this.here = here;
    }
}

/// <summary>
/// 폐광 화물 운송 상태(선택 인터페이스 — DungeonManager가 구현). 화물 목표(MineCargoObjectiveSO)가 없는 던전이면 HasMine = false, CartCount = 0이다.
/// </summary>
public interface IDungeonMineSource
{
    /// <summary>지금 던전에 화물 운송 목표가 있는지.</summary>
    bool HasMine { get; }
    /// <summary>화물 광차 수(= 화물 도크 수 — 목표 배치 수).</summary>
    int CartCount { get; }
    /// <summary>진행 번호 index(0부터 — 시작 방에서 가까운 도크부터)의 화물 광차 상태. 범위 밖이면 기본값.</summary>
    DungeonMineCartInfo CartAt(int index);
}
