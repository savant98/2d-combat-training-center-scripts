using UnityEngine;

// 폐광 광차 던전의 화면 접점(2026-12-08 광차 P2 3단계). 게임플레이(DungeonManager.Mine)가 읽기 전용 상태를 내주고,
// UI(DungeonRoomStatus)가 'combatSource is IDungeonMineSource'로 확인해 광차 판(DungeonMinePanel)에 넘긴다. 판은 매 프레임 값을 읽기만 한다
// (연구소 서버 판 IDungeonServerSource와 같은 방식). 기존 던전 인터페이스에는 멤버를 더하지 않는다(회귀의 가짜 구현 보호) — 새 기능은 이 선택 인터페이스로 묻는다.
// 3차 리메이크(2026-12-10 G1): 광차 상태 Blocked·Assembling·Dormant, 화물 노출 플래그(exposed), 지도용 지점·광차 접점(IDungeonMineMapSource)을 더했다.
// 이 단계에서는 형만 두고, 새 값을 내는 쪽(광차 기록·도크·지도 원본)은 뒤 단계에서 붙는다. 열거 번호는 바꾸지 않는다(끝에만 덧붙인다).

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
    /// <summary>잔해로 막힌 출입구 앞에 섰다. 탑승 여부와 무관하다(우선순위: Destroyed > Delivered > Blocked > Riding > Running > Docked·Stopped).</summary>
    Blocked = 7,
    /// <summary>소환 도크에서 조립 중(호출·재조립 공통). 살아 있는 광차가 없을 때만 나온다.</summary>
    Assembling = 8,
    /// <summary>소환 도크 휴면(호출 전·운송 전에 거둔 뒤). 살아 있는 광차가 없을 때만 나온다.</summary>
    Dormant = 9,
}

/// <summary>화물 광차 하나의 표시용 값(기본값 = 미확인·체력 0·다른 방·노출 아님).</summary>
public readonly struct DungeonMineCartInfo
{
    public readonly DungeonMineCartStatus status;
    /// <summary>체력 비율(0~1 — 광차가 없으면 0).</summary>
    public readonly float health01;
    /// <summary>광차가 지금 방에 있는지(다른 방에 보관 중·터널 대기면 false). 파괴면 재조립할 도크가 지금 방에 있는지.</summary>
    public readonly bool here;
    /// <summary>화물을 실어 피해·조준 대상인지(광차의 피해 노출 상태와 같다). 기존 3인자 생성자는 false다.</summary>
    public readonly bool exposed;

    public DungeonMineCartInfo(DungeonMineCartStatus status, float health01, bool here)
        : this(status, health01, here, false)
    {
    }

    public DungeonMineCartInfo(DungeonMineCartStatus status, float health01, bool here, bool exposed)
    {
        this.status = status;
        this.health01 = health01;
        this.here = here;
        this.exposed = exposed;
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

/// <summary>
/// 지도 지점 배지(소환·경유지·하역장)의 상태. 소환 지점 기준: Ready = 휴면(호출 가능), Assembling = 조립 중, Docked = 대기,
/// Out = 출발, Wrecked = 파손, Finished = 완료. 경유지는 남은 운송이 있으면 Ready, 없으면 Finished이고, 하역장은 다 운송하면 Finished다.
/// </summary>
public enum DungeonMineSiteState
{
    Unknown = 0,
    Ready = 1,
    Docked = 2,
    Out = 3,
    Wrecked = 4,
    Finished = 5,
    Assembling = 6,
}

/// <summary>지도 지점 하나의 표시용 값(상태와 지점 종류별 수 — 경유지 = 남은 운송 수, 하역장 = 운송한 수).</summary>
public readonly struct DungeonMineSiteInfo
{
    public readonly DungeonMineSiteState state;
    public readonly int count, total;

    public DungeonMineSiteInfo(DungeonMineSiteState state, int count, int total)
    {
        this.state = state;
        this.count = count;
        this.total = total;
    }
}

/// <summary>지도 광차 표식의 상태(Waiting = 출입구 자리 터널 대기).</summary>
public enum DungeonMineMapCartState
{
    Idle = 0,
    Running = 1,
    Riding = 2,
    Waiting = 3,
}

/// <summary>지도 광차 표식 하나(살아 있는 광차 — 방 로컬 좌표).</summary>
public readonly struct DungeonMineMapCart
{
    /// <summary>광차 번호(= 소환 지점 번호 = HUD 광차 판 줄 번호).</summary>
    public readonly int site;
    /// <summary>광차가 있는 방 id.</summary>
    public readonly int room;
    /// <summary>방 로컬 위치.</summary>
    public readonly Vector2 local;
    public readonly DungeonMineMapCartState state;
    /// <summary>화물을 실었는지.</summary>
    public readonly bool cargo;
    /// <summary>체력 비율(0~1).</summary>
    public readonly float health01;
    /// <summary>진행 방향(+1 오른쪽·-1 왼쪽).</summary>
    public readonly int facing;

    public DungeonMineMapCart(int site, int room, Vector2 local, DungeonMineMapCartState state, bool cargo, float health01, int facing)
    {
        this.site = site;
        this.room = room;
        this.local = local;
        this.state = state;
        this.cargo = cargo;
        this.health01 = health01;
        this.facing = facing;
    }
}

/// <summary>
/// 폐광 지도 접점(선택 인터페이스 — DungeonManager가 구현한다). UI는 'source is IDungeonMineMapSource'로 찾아 MineMapChanged를 구독하고,
/// 값은 할당 없이 읽는다. 지점 배지는 지도 상세 표식 종류(DungeonDetailMarkerKind 폐광 대역)와 지점 번호로 묻는다.
/// </summary>
public interface IDungeonMineMapSource
{
    /// <summary>지금 던전에 폐광 지도 정보가 있는지.</summary>
    bool HasMineMap { get; }
    /// <summary>kind 종류 지점 index번의 배지 상태. 없으면 기본값.</summary>
    DungeonMineSiteInfo SiteInfo(DungeonDetailMarkerKind kind, int index);
    /// <summary>지도에 그릴 광차 수.</summary>
    int MapCartCount { get; }
    /// <summary>index번 광차 표식. 범위 밖이면 false.</summary>
    bool TryGetMapCart(int index, out DungeonMineMapCart cart);
    /// <summary>상태·방·화물이 바뀔 때마다 1씩 는다(방 안 좌표 변화는 세지 않는다).</summary>
    int MineMapVersion { get; }
    /// <summary>MineMapVersion이 바뀔 때.</summary>
    event System.Action MineMapChanged;
}
