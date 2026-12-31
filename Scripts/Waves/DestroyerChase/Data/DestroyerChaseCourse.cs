using System;

/// <summary>추격전 코스의 한 점(칸 단위, y 위가 +). 규칙 계산은 대조 검사를 위해 double로 한다.</summary>
[Serializable]
public struct ChasePoint
{
    public double x, y;

    public ChasePoint(double x, double y)
    {
        this.x = x;
        this.y = y;
    }

    public static ChasePoint operator +(ChasePoint a, ChasePoint b) => new ChasePoint(a.x + b.x, a.y + b.y);
    public static ChasePoint operator -(ChasePoint a, ChasePoint b) => new ChasePoint(a.x - b.x, a.y - b.y);
    public static ChasePoint operator *(ChasePoint a, double k) => new ChasePoint(a.x * k, a.y * k);
    public double Length => Math.Sqrt(x * x + y * y);
}

/// <summary>칸 사각형(왼쪽 아래 칸과 크기).</summary>
[Serializable]
public struct ChaseRect
{
    public int x, y, width, height;

    public ChaseRect(int x, int y, int width, int height)
    {
        this.x = x;
        this.y = y;
        this.width = width;
        this.height = height;
    }

    public int Right => x + width;
    public int Top => y + height;
}

/// <summary>동선(route)의 꼭짓점에서 얼마나 더 간 자리인지. 동선을 고쳐도 자리가 따라간다.</summary>
[Serializable]
public struct ChaseMark
{
    public int vertex;
    public double offset;

    public ChaseMark(int vertex, double offset)
    {
        this.vertex = vertex;
        this.offset = offset;
    }
}

/// <summary>칸의 종류. 칸 코드의 아래 2비트다.</summary>
public enum ChaseCellKind
{
    Empty = 0,
    /// <summary>단단한 지형. 보스가 부순다.</summary>
    Solid = 1,
    /// <summary>아래에서 뚫고 올라가는 발판.</summary>
    Platform = 2,
    /// <summary>보스도 부수지 못하는 바깥 틀.</summary>
    Frame = 3,
}

/// <summary>칸의 겉모습. 칸 코드의 3번째 비트부터다. 지금은 더미 블록의 색만 나누고, 층별 배경을 정한 뒤 실제 그림으로 바꾼다.</summary>
public enum ChaseCellSkin
{
    Wall = 0, Crate = 1, Pillar = 2, Plank = 3, Rubble = 4, Plug = 5, Glass = 6, Rock = 7, Hurdle = 8, Cart = 9, Machine = 10, Door = 11, Ledge = 12,
    /// <summary>레버로 여는 셔터.</summary>
    Shutter = 13,
    /// <summary>벽 속에 박힌 철골. 벽이 무너지면 드러나 딛고 오른다.</summary>
    Steel = 14,
    /// <summary>얇은 다리.</summary>
    Deck = 15,
}

public static class ChaseCell
{
    private const int ObjectSkins =
        1 << (int)ChaseCellSkin.Crate | 1 << (int)ChaseCellSkin.Pillar | 1 << (int)ChaseCellSkin.Plank | 1 << (int)ChaseCellSkin.Glass
        | 1 << (int)ChaseCellSkin.Hurdle | 1 << (int)ChaseCellSkin.Cart | 1 << (int)ChaseCellSkin.Machine | 1 << (int)ChaseCellSkin.Ledge
        | 1 << (int)ChaseCellSkin.Shutter | 1 << (int)ChaseCellSkin.Deck;

    public static byte Code(ChaseCellKind kind, ChaseCellSkin skin) => (byte)((int)kind | ((int)skin << 2));
    public static ChaseCellKind Kind(byte code) => (ChaseCellKind)(code & 3);
    public static ChaseCellSkin Skin(byte code) => (ChaseCellSkin)(code >> 2);
    public static bool Blocks(byte code) => (code & 3) == (int)ChaseCellKind.Solid || (code & 3) == (int)ChaseCellKind.Frame;

    /// <summary>물건과 발판(바위·잔해·철골·돌로 된 턱이 아닌 것). 보스가 부수면 남은 조각과 천장 바위가 차례로 떨어진다.</summary>
    public static bool IsObject(byte code) =>
        ((code & 3) == (int)ChaseCellKind.Platform || ((code & 3) == (int)ChaseCellKind.Solid && Skin(code) != ChaseCellSkin.Ledge))
        && (ObjectSkins >> (code >> 2) & 1) == 1;

    /// <summary>레이저에 잘리는 것(바깥 바위와 철골을 뺀 전부).</summary>
    public static bool IsCuttable(byte code) =>
        (code & 3) == (int)ChaseCellKind.Platform
        || ((code & 3) == (int)ChaseCellKind.Solid && Skin(code) != ChaseCellSkin.Wall && Skin(code) != ChaseCellSkin.Steel);
}

/// <summary>층. 아래 층부터 순서대로 둔다.</summary>
[Serializable]
public sealed class ChaseZone
{
    public string id;
    public string displayName;
    /// <summary>이 층이 시작하는 높이.</summary>
    public int bottom;
}

/// <summary>밟으면 잠시 뒤 무너지는 바닥 한 장.</summary>
[Serializable]
public sealed class ChaseCrumble
{
    public ChaseRect area;
    public double delay = 0.42;
}

/// <summary>막아 두었다가 정해진 때 터지는 벽·천장. 터진 자리는 그대로 빈다.</summary>
[Serializable]
public sealed class ChasePlug
{
    public string id;
    public ChaseRect area;
}

public enum ChaseIncidentKind
{
    /// <summary>매달려 있던 덩어리가 떨어져 길을 막는다.</summary>
    Fall,
    /// <summary>바닥이 꺼진다.</summary>
    Break,
    /// <summary>상호작용으로 여는 문.</summary>
    Door,
}

/// <summary>길이 막히거나 바닥이 꺼지는 작은 사건.</summary>
[Serializable]
public sealed class ChaseIncident
{
    public ChaseIncidentKind kind;
    public ChaseMark at;
    public ChaseRect area;
    /// <summary>예고부터 실제로 일어날 때까지의 시간.</summary>
    public double delay = 0.75;
    /// <summary>떨어진 덩어리가 내려앉는 바닥 높이(중간 자리에서 시작할 때 미리 놓는다).</summary>
    public int landing;
    /// <summary>문을 열 수 있는 자리와 거리.</summary>
    public double nearRadius;
    public ChasePoint near;
}

/// <summary>되돌아올 자리.</summary>
[Serializable]
public sealed class ChaseCheckpoint
{
    public string displayName;
    public ChaseMark at;
    /// <summary>바닥 위 발밑 자리.</summary>
    public ChasePoint feet;
    /// <summary>되돌아오자마자 다시 시작할 특수 구간(비우면 없음).</summary>
    public string sequence;
}

/// <summary>동선 한 구간이 유난히 넓을 때, 길에서 벗어났다고 보는 거리를 늘린다.</summary>
[Serializable]
public struct ChaseWideSegment
{
    public int segment;
    public double lostDistance;
}

/// <summary>붙는 장치(점프대·크레인)나 톱날의 자리와 반경.</summary>
[Serializable]
public struct ChaseAnchor
{
    public double x, y, radius;

    public ChaseAnchor(double x, double y, double radius)
    {
        this.x = x;
        this.y = y;
        this.radius = radius;
    }
}

/// <summary>당기면 셔터를 여는 레버.</summary>
[Serializable]
public sealed class ChaseLever
{
    /// <summary>레버가 선 바닥 자리와 손이 닿는 거리.</summary>
    public double x, y, radius = 2.4;
    public ChaseRect gate;
    public ChaseMark at;
}

/// <summary>몸을 밀어 올리는 견인 광선.</summary>
[Serializable]
public struct ChaseTractorBeam
{
    public double x, y, length, speed;
}

/// <summary>발밑을 미는 컨베이어(speed −는 왼쪽).</summary>
[Serializable]
public struct ChaseConveyor
{
    public double x, y, width, speed;
}

/// <summary>떨어지면 잡힌 것과 같은 자리.</summary>
[Serializable]
public sealed class ChasePit
{
    public double x, y, width, height;
    /// <summary>진행도가 from~to일 때만 구덩이로 본다(같은 자리를 다른 때 지나갈 수 있어서).</summary>
    public bool ranged;
    public ChaseMark from, to;
}

/// <summary>특수 구간이 공통으로 갖는 값.</summary>
[Serializable]
public abstract class ChaseSequenceData
{
    public string id;
    public string displayName;
    public ChaseMark at;
    /// <summary>시작할 때 띄우는 짧은 안내.</summary>
    public string hint;
    /// <summary>꿰뚫고 드나드는 동안 카메라가 통째로 담는 높이. 둘이 같으면 보스 머리를 따라 담는다.</summary>
    public double viewBottom, viewTop;
}

/// <summary>발밑으로 앞질러 가 앞 바닥을 뚫고 솟는다 → 되돌아 달린다 → 막혀 있던 천장이 무너져 점프대로 빠져나간다.</summary>
[Serializable]
public sealed class ChaseCutoffData : ChaseSequenceData
{
    public string plug;
    /// <summary>뚫고 솟는 통로의 바닥 윗면.</summary>
    public double floor = 16;
    /// <summary>Player가 이 x 안쪽으로 들어서면 앞쪽 바닥이 갈라진다.</summary>
    public double from = 56;
    /// <summary>솟는 자리의 범위.</summary>
    public double columnMin = 33, columnMax = 41;
    /// <summary>솟은 뒤 한 바퀴 돌아 통로로 되돌아오는 길.</summary>
    public double loopTop = 30, loopWidth = 10, returnY = 18.5;
    public double lead = 0.8;
    public string turnMessage = "되돌아 달려!";
}

/// <summary>정해 둔 시작점에서 끝점까지 일정한 빠르기로 훑는 레이저.</summary>
[Serializable]
public abstract class ChaseSweepData : ChaseSequenceData
{
    /// <summary>쏘는 동안 머리가 머무는 자리와 향한 쪽(라디안).</summary>
    public ChasePoint seat;
    public double facing;
    /// <summary>빛이 닿는 자리의 시작과 끝, 훑는 빠르기(칸/초).</summary>
    public ChasePoint from, to;
    public double speed = 6;
    /// <summary>다 훑은 뒤 돌아갈 보스 길의 자리.</summary>
    public ChaseMark join;
    public string message;
}

/// <summary>통로 끝에 버티고 서서 발밑에서 홀 끝까지 바닥을 태우며 훑는다.</summary>
[Serializable]
public sealed class ChaseFloorBeamData : ChaseSweepData
{
    /// <summary>타서 파이는 바닥의 윗면.</summary>
    public int burnFloor = 38;
}

/// <summary>앞질러 아래 벽에서 비스듬히 솟아 다리를 자르며 훑는다.</summary>
[Serializable]
public sealed class ChaseBridgeBeamData : ChaseSweepData
{
    public double floor = 94;
    /// <summary>벽 속에서 나오기 시작하는 자리, 벽 안쪽 x와 벽이 터지는 x.</summary>
    public ChasePoint emerge = new ChasePoint(66, 73.5);
    public double wallInside = 61, wallBurst = 60.5;
    /// <summary>Player가 이 x를 넘거나 이만큼 기다리면 쏜다.</summary>
    public double triggerX = 27.5, maxWait = 3;
}

/// <summary>홀 왼쪽 아래에 버티고 서서 오른쪽 벽을 바닥에서 출구 밑까지 훑어 올린다.</summary>
[Serializable]
public sealed class ChaseWallBeamData : ChaseSweepData
{
    public double floor = 149;
    /// <summary>Player가 이 x를 넘거나 위로 오르거나 이만큼 기다리면 쏜다.</summary>
    public double triggerX = 49, maxWait = 2.5;
}

/// <summary>통로를 바느질하듯 여러 번 꿰뚫는다. 뚫린 구멍은 그대로 남는다.</summary>
[Serializable]
public sealed class ChaseThreadData : ChaseSequenceData
{
    /// <summary>나아가는 방향(−1 왼쪽, +1 오른쪽).</summary>
    public int direction = -1;
    /// <summary>첫 관통이 뚫고 나가는 쪽.</summary>
    public int side = 1;
    /// <summary>통로 바닥 윗면, 통로 높이, 가운데.</summary>
    public double floor, height = 5, center;
    /// <summary>관통 사이의 시간과 예고 시간.</summary>
    public double interval = 0.85, lead = 1.0;
    /// <summary>관통마다 Player 자리에서 얼마나 떨어진 곳을 뚫는지(− 뒤, + 앞).</summary>
    public double[] offsets = Array.Empty<double>();
    /// <summary>Player 빠르기로 인정하는 범위, 관통 간격의 범위.</summary>
    public double speedMin = 5.6, speedMax = 10.5, spacingMin = 9.2, spacingMax = 14;
    /// <summary>0보다 크면 천장 쪽으로 넘어갈 때의 최대 간격(위층 바닥을 덜 부순다).</summary>
    public double spacingAbove;
    /// <summary>진행 방향으로 이보다 더 나아가지 않는다.</summary>
    public double limit = 199;
}

/// <summary>막다른 방을 가로질러 돌진해 벽 너머로 굴을 뚫고 올라간다. Player는 크레인에 매달려 피한 뒤 그 굴로 오른다.</summary>
[Serializable]
public sealed class ChaseRamData : ChaseSequenceData
{
    public double floor = 70, center = 72.5;
    /// <summary>멈춰 서서 포효하는 x, 부수고 나가는 벽의 x.</summary>
    public double stopX = 46, wallX = 22;
    /// <summary>굴의 반지름과 뚫고 가는 길. 이 높이를 넘으면 바위 속으로 사라진다.</summary>
    public double radius = 2.6;
    public ChasePoint[] dig = Array.Empty<ChasePoint>();
    public double vanishY = 102.5;
    /// <summary>방 안에서 굴이 시작하는 x(중간 자리에서 시작할 때 미리 파 둔다).</summary>
    public double digFromX = 40;
    public string warnMessage = "매달려 피해!", climbMessage = "뚫린 굴로 따라 올라가!";
}

/// <summary>막다른 셔터 뒤 벽 속을 아래에서 꿰뚫고 솟구친다. 드러난 철골을 밟고 그 굴로 오른다.</summary>
[Serializable]
public sealed class ChaseWallBreachData : ChaseSequenceData
{
    public double floor = 113, top = 129;
    /// <summary>뚫고 오르는 벽의 가운데 x, 바닥 밑으로 지나가는 높이, 굴의 반지름.</summary>
    public double columnX = 26, burrowY = 106.5, radius = 3.6;
    /// <summary>낙석이 떨어질 수 있는 막다른 방의 범위.</summary>
    public double hallMin = 34, hallMax = 41;
    /// <summary>Player가 이만큼 나아가면 위 통로 왼쪽 벽에서 다시 나온다. 다시 합류할 자리를 찾는 범위.</summary>
    public ChaseMark passed, joinFrom, joinTo;
    public string warnMessage = "벽이 부풀어 오른다!", climbMessage = "뚫린 굴로 따라 올라가!";
}

/// <summary>막다른 길 바닥 밑을 앞질러 뚫고 올라간다. Player가 보스의 꼬리를 쫓아 그 굴로 오른다.</summary>
[Serializable]
public sealed class ChaseTailDigData : ChaseSequenceData
{
    public double floor = 179, radius = 2.6;
    public ChasePoint[] dig = Array.Empty<ChasePoint>();
    /// <summary>이 x보다 왼쪽이고 바닥보다 한참 위면 바위 속으로 사라진다.</summary>
    public double vanishX = 10;
    /// <summary>바닥을 뚫고 나오는 자리(예고 폭의 왼쪽 끝과 폭).</summary>
    public double burstX = 17, warnX = 17.5, warnWidth = 7;
    /// <summary>천장 바위가 떨어지는 동안의 진행도.</summary>
    public ChaseMark rocksFrom, rocksTo;
    /// <summary>굴을 다 올라간 진행도와, 다시 나타날 자리.</summary>
    public ChaseMark climbed;
    public ChaseEmergeData emerge = new ChaseEmergeData();
    public string warnMessage = "앞을 뚫고 올라온다 — 멈춰!", climbMessage = "뚫린 굴로 따라 올라가!";
}

/// <summary>벽 속을 돌아 정해 둔 길로 다시 나온다.</summary>
[Serializable]
public sealed class ChaseEmergeData
{
    public ChasePoint[] path = Array.Empty<ChasePoint>();
    public double cornerRadius = 5;
    /// <summary>합류할 보스 길의 자리(가까운 점과 찾는 범위).</summary>
    public ChasePoint join;
    public ChaseMark joinFrom, joinTo;
}

/// <summary>옥탑을 부수고 솟아올라 포효한다 → 전투 진입.</summary>
[Serializable]
public sealed class ChaseRooftopData : ChaseSequenceData
{
    /// <summary>Player가 이 x를 넘으면 솟아오른다.</summary>
    public double triggerX = 53;
    /// <summary>계단실에서 멈칫거리는 자리와 그 자리를 찾기 시작하는 곳.</summary>
    public ChasePoint waitPoint = new ChasePoint(30, 208.5);
    public ChaseMark waitFrom;
    /// <summary>아직 길에 돌아오지 못했을 때 나오는 길.</summary>
    public ChaseEmergeData emerge = new ChaseEmergeData();
    /// <summary>솟아오르는 길: 계단실 위 → 옥탑 지붕 → Player 앞(standDistance만큼 뒤).</summary>
    public ChasePoint rise = new ChasePoint(30, 217.6);
    public double crestMinX = 41, crestY = 220.5, standY = 218, standDistance = 9.6;
    /// <summary>벽이 터지는 높이와 부서지는 옥탑.</summary>
    public double burstY = 211.5;
    public ChaseRect tower = new ChaseRect(31, 212, 9, 8);
}

/// <summary>등장: 바닥을 뚫고 솟아 포효한 뒤 첫 통로로 내려온다.</summary>
[Serializable]
public sealed class ChaseIntroData
{
    public ChasePoint[] rise = { new ChasePoint(9.6, -14), new ChasePoint(9.6, 9.8), new ChasePoint(15, 9.8) };
    /// <summary>땅이 울리는 시간, 포효를 시작한 뒤 Player가 움직일 수 있게 되는 시간.</summary>
    public double rumble = 0.5, release = 0.95;
    /// <summary>첫 통로에 합류할 자리.</summary>
    public ChasePoint join = new ChasePoint(25, 6.5);
}

/// <summary>추격전 코스 한 벌: 지형·동선·보스 길·장치·특수 구간·되돌아올 자리.</summary>
[Serializable]
public sealed class DestroyerChaseCourse
{
    public int width = 84, height = 256;
    /// <summary>칸 코드(ChaseCell.Code), 아래 줄부터.</summary>
    public byte[] cells = Array.Empty<byte>();
    /// <summary>옥상 바닥의 높이(이 위는 밤하늘).</summary>
    public int roof = 216;
    public ChaseZone[] zones = Array.Empty<ChaseZone>();
    /// <summary>Player 동선. 진행도는 이 선 위에서 잰다.</summary>
    public ChasePoint[] route = Array.Empty<ChasePoint>();
    /// <summary>되돌아 달리기 시작하는 꼭짓점.</summary>
    public int turnBackVertex = 3;
    public ChaseWideSegment[] wideSegments = Array.Empty<ChaseWideSegment>();
    /// <summary>보스 길. 되돌아 달리기 전과 뒤로 나뉜다.</summary>
    public ChasePoint[] laneBefore = Array.Empty<ChasePoint>();
    public ChasePoint[] laneAfter = Array.Empty<ChasePoint>();
    /// <summary>되돌아 달린 뒤의 보스 길에서 처음 자리를 찾는 범위.</summary>
    public double laneAfterSearch = 40;

    /// <summary>Player가 서는 처음 자리(몸 중심).</summary>
    public ChasePoint spawn = new ChasePoint(29, 4.75);
    public ChaseCrumble[] crumbles = Array.Empty<ChaseCrumble>();
    public ChasePlug[] plugs = Array.Empty<ChasePlug>();
    public ChaseIncident[] incidents = Array.Empty<ChaseIncident>();
    public ChaseCheckpoint[] checkpoints = Array.Empty<ChaseCheckpoint>();

    /// <summary>점프대(판의 바닥 자리)와 크레인 고리(매달린 몸의 중심).</summary>
    public ChaseAnchor[] pads = Array.Empty<ChaseAnchor>();
    public ChaseAnchor[] hooks = Array.Empty<ChaseAnchor>();
    public ChaseAnchor[] saws = Array.Empty<ChaseAnchor>();
    public ChaseLever[] levers = Array.Empty<ChaseLever>();
    public ChaseTractorBeam[] tractorBeams = Array.Empty<ChaseTractorBeam>();
    public ChaseConveyor[] conveyors = Array.Empty<ChaseConveyor>();
    public ChasePit[] pits = Array.Empty<ChasePit>();

    public ChaseIntroData intro = new ChaseIntroData();
    public ChaseCutoffData[] cutoffs = Array.Empty<ChaseCutoffData>();
    public ChaseFloorBeamData[] floorBeams = Array.Empty<ChaseFloorBeamData>();
    public ChaseBridgeBeamData[] bridgeBeams = Array.Empty<ChaseBridgeBeamData>();
    public ChaseWallBeamData[] wallBeams = Array.Empty<ChaseWallBeamData>();
    public ChaseThreadData[] threads = Array.Empty<ChaseThreadData>();
    public ChaseRamData[] rams = Array.Empty<ChaseRamData>();
    public ChaseWallBreachData[] wallBreaches = Array.Empty<ChaseWallBreachData>();
    public ChaseTailDigData[] tailDigs = Array.Empty<ChaseTailDigData>();
    public ChaseRooftopData rooftop = new ChaseRooftopData();

    public ChasePlug FindPlug(string id)
    {
        foreach (var plug in plugs)
            if (plug.id == id) return plug;
        return null;
    }
}
