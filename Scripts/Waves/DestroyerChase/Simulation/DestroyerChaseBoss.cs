using System;
using System.Collections.Generic;

public enum ChaseBossMode
{
    Intro,
    /// <summary>등장 포효를 마치고 첫 통로로 내려온다.</summary>
    Descend,
    /// <summary>보스 길을 따라 뒤쫓는다.</summary>
    Lane,
    /// <summary>길을 버리고 곧장 달려든다.</summary>
    Hunt,
    /// <summary>달려든 뒤 보스 길로 돌아간다.</summary>
    Return,
    /// <summary>특수 구간이 정한 길을 따른다.</summary>
    Scripted,
}

/// <summary>추격의 네 움직임.</summary>
public enum ChasePace
{
    /// <summary>훑기: Player와 비슷한 빠르기.</summary>
    Cruise,
    /// <summary>멈칫: 바위를 가느라 아주 느려진다.</summary>
    Creep,
    /// <summary>돌진: 갑자기 빨라진다.</summary>
    Lunge,
    /// <summary>물기: 바로 뒤까지 붙으면 더 빨라져 잡는다.</summary>
    Bite,
}

/// <summary>마디가 보이는 층.</summary>
public enum ChaseNodeLayer : byte
{
    Front = 0,
    /// <summary>지형 속을 지나간다(타일 뒤에 그린다, 닿지 않는다).</summary>
    Buried = 1,
    /// <summary>아직 땅속이거나 완전히 사라졌다.</summary>
    Hidden = 2,
}

/// <summary>몸 마디 하나의 크기와 등에 톱날이 달렸는지.</summary>
public readonly struct ChaseBodySegment
{
    public readonly double scale;
    public readonly bool saw;

    public ChaseBodySegment(double scale, bool saw)
    {
        this.scale = scale;
        this.saw = saw;
    }
}

/// <summary>
/// 추격하는 Destroyer의 머리와 몸. 머리가 지나온 자취 위에 딱딱한 마디를 일정한 간격으로 놓아, 몸이 머리가 간 길을 그대로 따라간다.
/// 단위는 칸, 각은 라디안.
/// </summary>
public sealed class DestroyerChaseBoss
{
    public const double SegmentPitch = 2.05, HeadLength = 5.0, HeadJointX = -1.62, TailLength = 2.4;
    /// <summary>머리 관절에서 드릴 끝까지.</summary>
    public const double HeadReach = HeadLength - HeadJointX;
    /// <summary>머리 관절에서 레이저가 나오는 자리까지.</summary>
    public const double BeamReach = 3.2;
    private const double TrailStep = 0.32, Tick = DestroyerChaseSimulation.Tick;
    private const int TrailTrim = 40;

    private struct TrailPoint
    {
        public double x, y, travel;
        public ChaseNodeLayer layer;
    }

    private readonly List<TrailPoint> trail = new List<TrailPoint>();
    private readonly double[] nodeDistances;

    public DestroyerChaseBoss(int bodySegments)
    {
        var segments = new List<ChaseBodySegment> { new ChaseBodySegment(0.88, false), new ChaseBodySegment(0.94, false) };
        for (int i = 0; i < Math.Max(1, bodySegments); i++) segments.Add(new ChaseBodySegment(1.0, i % 2 == 1));
        segments.Add(new ChaseBodySegment(0.86, false));
        segments.Add(new ChaseBodySegment(0.72, false));
        segments.Add(new ChaseBodySegment(0.58, false));
        Segments = segments.ToArray();
        nodeDistances = new double[Segments.Length + 1];
        double d = 0;
        for (int i = 0; i < Segments.Length; i++)
        {
            d += SegmentPitch * Segments[i].scale;
            nodeDistances[i + 1] = d;
        }
        TotalLength = d + TailLength + 0.3;
        NodeX = new double[NodeCount];
        NodeY = new double[NodeCount];
        NodeLayers = new ChaseNodeLayer[NodeCount];
        Reset();
    }

    public ChaseBodySegment[] Segments { get; }
    public int NodeCount => nodeDistances.Length;
    /// <summary>머리 관절에서 꼬리 끝까지의 길이.</summary>
    public double TotalLength { get; }

    public double[] NodeX { get; }
    public double[] NodeY { get; }
    public ChaseNodeLayer[] NodeLayers { get; }

    public ChaseBossMode mode;
    /// <summary>머리 관절 자리, 몸이 향한 쪽, 머리만 더 돌린 각.</summary>
    public double x, y, heading, look;
    public double speed;
    /// <summary>머리가 땅속에 있어 보이지 않는다.</summary>
    public bool hidden;
    /// <summary>입 벌림(0 다문 드릴 ~ 1 활짝)과 목표값.</summary>
    public double open, openTarget;
    /// <summary>0보다 크면 이 반지름으로 굴을 판다(막다른 방·벽 솟구침).</summary>
    public double carveRadius;

    // 완급
    public ChasePace pace;
    /// <summary>지금 움직임의 경과 시간 · 길이 · 빠르기 배수.</summary>
    public double paceTime, paceLength, paceScale;
    /// <summary>돌진이 멈추는 거리를 넘겨 다가가는 정도, 다음 돌진을 부르는 거리, 숨은 보정 거리.</summary>
    public double lungeOver, lungeFrom, room;
    /// <summary>이때까지는 물지 않는다. 이때까지는 새로 덮치지 않는다.</summary>
    public double graceUntil, pounceAfter;

    // 보스 길을 따를 때
    public int lane;
    public double lanePosition, laneOffset, laneTurn;
    /// <summary>Player보다 앞서 버린 시간.</summary>
    public double overtakeTime;
    /// <summary>달리며 하는 포효의 경과 시간(−1 = 안 함)과 다음 포효 시각.</summary>
    public double roarTime, nextRoar;
    public double huntTime;

    // 정해진 길을 따를 때
    public DestroyerChasePath path;
    public double pathPosition;
    /// <summary>길을 마치고 합류할 보스 길.</summary>
    public int joinLane;
    public double joinPosition;

    /// <summary>머리가 지금까지 나아간 거리. 몸 마디는 이 값에서 뒤로 잰다.</summary>
    public double Travel { get; private set; }

    public double HeadAngle => heading + look;
    /// <summary>드릴 끝.</summary>
    public double MouthX => x + Math.Cos(HeadAngle) * HeadReach;
    public double MouthY => y + Math.Sin(HeadAngle) * HeadReach;
    public double PathRemaining => path.Length - pathPosition;
    public bool PathDone => pathPosition >= path.Length - 0.1;
    public ChasePoint Forward => new ChasePoint(Math.Cos(heading), Math.Sin(heading));

    public void Reset()
    {
        mode = ChaseBossMode.Intro;
        x = y = look = speed = 0;
        heading = Math.PI / 2;
        hidden = true;
        open = openTarget = carveRadius = 0;
        pace = ChasePace.Cruise;
        paceTime = lungeOver = graceUntil = pounceAfter = 0;
        paceLength = 0.6;
        paceScale = 1;
        lungeFrom = 12;
        room = 0;
        lane = 0;
        lanePosition = laneOffset = laneTurn = overtakeTime = huntTime = 0;
        roarTime = -1;
        nextRoar = 11;
        path = null;
        pathPosition = 0;
        ClearTrail(0);
        for (int i = 0; i < NodeCount; i++) NodeLayers[i] = ChaseNodeLayer.Hidden;
    }

    public void SetPace(ChasePace next, double scale, double length)
    {
        pace = next;
        paceTime = 0;
        paceScale = scale;
        paceLength = length;
    }

    public void ClearTrail(double travel)
    {
        trail.Clear();
        Travel = travel;
    }

    public void SetPath(DestroyerChasePath next)
    {
        path = next;
        pathPosition = 0;
    }

    /// <summary>땅속에서 나오기 시작하는 자리. 이 자리보다 뒤의 몸은 아직 보이지 않는다.</summary>
    public void Emerge(double px, double py)
    {
        trail.Add(new TrailPoint { x = px, y = py, travel = Travel, layer = ChaseNodeLayer.Hidden });
        x = px;
        y = py;
        hidden = false;
    }

    public void AddTrail(double px, double py, double travel, ChaseNodeLayer layer) =>
        trail.Add(new TrailPoint { x = px, y = py, travel = travel, layer = layer });

    public int TrailCount => trail.Count;

    public void MoveHead(double px, double py, double distance, bool buried)
    {
        int n = trail.Count;
        Travel += distance;
        x = px;
        y = py;
        if (n == 0 || Travel - trail[n - 1].travel > TrailStep)
            AddTrail(px, py, Travel, buried ? ChaseNodeLayer.Buried : ChaseNodeLayer.Front);
        if (n > TrailTrim + 20 && trail[TrailTrim].travel < Travel - TotalLength - 6) trail.RemoveRange(0, TrailTrim);
    }

    /// <summary>제자리에 멈춰 선 한 틱.</summary>
    public void Hold()
    {
        speed = 0;
        MoveHead(x, y, 0, false);
    }

    /// <summary>정해진 길을 velocity로 한 틱 나아간다.</summary>
    public void Advance(double velocity, bool buried)
    {
        speed = velocity;
        double distance = velocity * Tick;
        pathPosition += distance;
        ChasePoint p = path.At(pathPosition), d = path.Direction(pathPosition);
        heading = Math.Atan2(d.y, d.x);
        MoveHead(p.x, p.y, distance, buried);
    }

    /// <summary>땅속으로 사라진 채 나아간다(꼬리까지 차례로 사라진다).</summary>
    public void Burrow(double velocity)
    {
        hidden = true;
        Travel += velocity * Tick;
        pathPosition += velocity * Tick;
        speed = velocity;
    }

    /// <summary>자취 위에 마디를 놓는다.</summary>
    public void Layout()
    {
        int k = trail.Count - 1;
        var next = new TrailPoint { x = x, y = y, travel = Travel, layer = ChaseNodeLayer.Front };
        for (int i = 0; i < nodeDistances.Length; i++)
        {
            double at = Travel - nodeDistances[i];
            while (k >= 0 && trail[k].travel > at) next = trail[k--];
            // 자취가 끝났거나, 땅속에서 나오기 전 구간이거나, 머리가 이미 사라진 구간이면 보이지 않는다.
            if (k < 0 || next.layer == ChaseNodeLayer.Hidden || (hidden && next.layer == ChaseNodeLayer.Front && next.travel == Travel))
            {
                NodeLayers[i] = ChaseNodeLayer.Hidden;
                continue;
            }
            TrailPoint before = trail[k];
            double t = next.travel > before.travel ? (at - before.travel) / (next.travel - before.travel) : 0;
            NodeX[i] = before.x + (next.x - before.x) * t;
            NodeY[i] = before.y + (next.y - before.y) * t;
            NodeLayers[i] = next.layer == ChaseNodeLayer.Buried || before.layer == ChaseNodeLayer.Buried ? ChaseNodeLayer.Buried : ChaseNodeLayer.Front;
        }
    }
}
