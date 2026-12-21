using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>던전 안에서 방이 맡는 역할.</summary>
public enum DungeonRoomKind
{
    /// <summary>시작 방(적 없음).</summary>
    Start = 0,
    Combat = 1,
    Boss = 2,
    Secret = 3,
}

/// <summary>연결된 출입구 한 쌍의 한쪽.</summary>
public struct DungeonDoorLink
{
    /// <summary>이 방 템플릿의 출입구 번호(TryReadDoors 결과 순서).</summary>
    public int socket;
    public int toRoom;
    public int toSocket;
}

/// <summary>던전 격자에 놓인 방 하나.</summary>
public sealed class DungeonRoomNode
{
    public int id;
    public DungeonRoomTemplateSO template;
    /// <summary>템플릿 모양의 단위 칸 (0,0)이 놓인 던전 격자 좌표.</summary>
    public Vector2Int gridOrigin;
    public DungeonRoomKind kind;
    /// <summary>쓸 적 구성 번호(템플릿 Wave 번호, 1부터). 0이면 적 없음.</summary>
    public int encounter;
    /// <summary>
    /// 동적 적 구성(4차 encounterMode = Dynamic) 던전의 전투 방이라 들어오는 순간 적 구성을 짜는지. 생성기가 PickEncounter에서 채운다(난수를 쓰지 않는다).
    /// 손 배치 구성 번호(encounter)는 Dynamic이어도 지금처럼 고른다(같은 시드 = 같은 배치·텔레포트·목표).
    /// </summary>
    public bool dynamicFight;
    /// <summary>싸우는 방인지: 전투 방은 손 배치 구성이 있거나 동적 구성 방, 보스 방은 손 배치 구성이 있을 때, 시작 방은 아니다.</summary>
    public bool HasFight => kind == DungeonRoomKind.Combat ? encounter > 0 || dynamicFight : kind == DungeonRoomKind.Boss && encounter > 0;
    /// <summary>연결된 출입구만 담는다.</summary>
    public readonly List<DungeonDoorLink> links = new();
    /// <summary>템플릿 출입구(생성 때 읽은 값).</summary>
    public readonly List<DungeonDoorSocket> sockets = new();

    public IEnumerable<Vector2Int> Units => DungeonShapes.Units(template != null ? template.shape : DungeonRoomShape.Single).Select(u => u + gridOrigin);
    public bool IsLinked(int socket) => links.Any(l => l.socket == socket);
}

/// <summary>짝지은 텔레포트 시설 한 쌍(방 id와 템플릿 맵 층 안 텔레포트 항목 번호).</summary>
public struct DungeonTeleportLink
{
    public int roomA;
    public int padA;
    public int roomB;
    public int padB;
}

/// <summary>
/// 서버 홀 방어 장치 하나(연구소 9차 2026-12-03 — 원격 콘솔 연결 대상). 템플릿 맵 층 항목 순번·종류·층을 생성기(<see cref="DungeonGenerator.HallDevices"/>)가 읽고,
/// 실행 데이터 props 번호(prop)는 <see cref="DungeonRunBuilder"/>가 채운다(레이아웃에서는 -1).
/// </summary>
public sealed class DungeonHallDevice
{
    /// <summary>서버 홀 템플릿 맵 층 spawnObjects 순번.</summary>
    public int spawn = -1;
    /// <summary>실행 데이터: 서버 홀 방 props 번호(DungeonRunBuilder가 채운다).</summary>
    public int prop = -1;
    public LabDefenseKind kind;
    /// <summary>층(1부터 — 홀 방어 장치가 선 높이를 아래부터 센 순위).</summary>
    public int level = 1;
    /// <summary>템플릿 좌표(층 매기기·같은 층 안 순서).</summary>
    public Vector2 position;
    /// <summary>장치 이름(층 포함 — "1층 게틀링").</summary>
    public string Label => LabelFor(kind, level);

    /// <summary>장치 이름: 층이 1 이상이면 "n층 게틀링"·"n층 레이저포", 아니면 종류만(일반 방 장치 — 5차).</summary>
    public static string LabelFor(LabDefenseKind kind, int level)
    {
        string name = kind == LabDefenseKind.Gatling ? "게틀링" : kind == LabDefenseKind.LaserCannon ? "레이저포" : PropRemoteConsole.KindName(kind);
        return level > 0 ? $"{level}층 {name}" : name;
    }

    internal DungeonHallDevice Copy() => (DungeonHallDevice)MemberwiseClone();
}

/// <summary>
/// 원격 콘솔 연결 하나(연구소 9차 2026-12-03 사용자 — '생성된 전체 방의 절반에만 원격 방어 시설', '원격 방어 시설도 시설마다 연결된 방어 체계가 달라야').
/// 무기 원격 콘솔(게틀링·레이저포)을 세울 방·콘솔 항목과 그 콘솔이 조종할 서버 홀 방어 장치 한 대. 서버 방어 던전에서만 생성기가 채운다.
/// spawn·hallSpawn은 템플릿 맵 층 spawnObjects 순번, prop·hallProp은 실행 데이터 props 번호(DungeonRunBuilder가 채운다 — 레이아웃에서는 -1).
/// </summary>
public sealed class DungeonRemoteLink
{
    /// <summary>콘솔을 세울 방 id.</summary>
    public int room = -1;
    /// <summary>그 방 템플릿 맵 층의 콘솔 항목 순번.</summary>
    public int spawn = -1;
    /// <summary>서버 홀(시작 방) 템플릿 맵 층의 방어 장치 항목 순번.</summary>
    public int hallSpawn = -1;
    /// <summary>콘솔·장치 종류(게틀링·레이저포 — 둘이 같다).</summary>
    public LabDefenseKind kind;
    /// <summary>장치 층(<see cref="DungeonHallDevice.level"/>).</summary>
    public int level = 1;
    /// <summary>실행 데이터: 콘솔 방 props 번호·서버 홀 방 props 번호(DungeonRunBuilder가 채운다).</summary>
    public int prop = -1, hallProp = -1;
    /// <summary>연결 장치 이름(층 포함 — "1층 게틀링").</summary>
    public string Label => DungeonHallDevice.LabelFor(kind, level);

    internal DungeonRemoteLink Copy() => (DungeonRemoteLink)MemberwiseClone();
}

/// <summary>던전 하나(= Wave 하나)의 방 배치와 연결. 순수 데이터이며 생성기(<see cref="DungeonGenerator"/>)가 만든다.</summary>
public sealed class DungeonLayout
{
    public int seed;
    public readonly List<DungeonRoomNode> rooms = new();
    /// <summary>던전 격자 단위 칸 → 방 id.</summary>
    public readonly Dictionary<Vector2Int, int> occupancy = new();
    public int startRoom;
    /// <summary>보스 방 id(없으면 -1).</summary>
    public int bossRoom = -1;
    /// <summary>짝지은 텔레포트(생성 규칙 v2). padA·padB는 각 방 템플릿 맵 층에서 읽은 텔레포트 항목 순번(0부터).</summary>
    public readonly System.Collections.Generic.List<DungeonTeleportLink> teleports = new();
    /// <summary>필수 목표 수에 포함하지 않는 별도 수행판 슬롯.</summary>
    public readonly Dictionary<int, int> missionSlots = new();

    /// <summary>
    /// 목표 배치(생성 규칙 v3-12). 목표 SO(<see cref="DungeonObjectiveSO.TryPlace"/>)가 텔레포트 뒤 별도 난수로 고른 방·슬롯·진행 번호.
    /// 목표가 없는 던전이면 비어 있다.
    /// </summary>
    public readonly List<DungeonObjectiveAssignment> objectives = new();
    /// <summary>
    /// 연구소 9차: 원격 콘솔 계획을 세웠는지(서버 방어 던전 — <see cref="DungeonGenerator.PlanRemoteConsoles"/>). true면 실행 데이터는
    /// <see cref="remoteLinks"/>에 든 무기 원격 콘솔만 세운다(지원 콘솔 — 방어막 재생성·서버 회복은 계획과 무관하게 늘 세운다).
    /// </summary>
    public bool remotePlanned;
    /// <summary>9차: 무기 원격 콘솔 계획의 바탕 — 서버 홀(시작 방)을 뺀 방 수(N)와 무기 콘솔을 세울 방 수 목표(⌊N/2⌋).</summary>
    public int remoteRoomCount, remoteConsoleTarget;
    /// <summary>9차: 무기 원격 콘솔을 세울 방·콘솔과 연결할 서버 홀 장치(방 id 순, 별도 난수 seed ^ <see cref="DungeonGenerator.RemoteConsoleSeedSalt"/>).</summary>
    public readonly List<DungeonRemoteLink> remoteLinks = new();
    /// <summary>9차: 서버 홀 방어 장치(층·x 순).</summary>
    public readonly List<DungeonHallDevice> hallDevices = new();

    public DungeonRoomNode Room(int id) => id >= 0 && id < rooms.Count ? rooms[id] : null;
}
