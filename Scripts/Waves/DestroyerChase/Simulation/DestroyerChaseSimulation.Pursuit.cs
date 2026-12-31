using System;
using System.Collections.Generic;

// 보스의 등장 · 보스 길을 따라 뒤쫓기 · 달려듦. 빠르기는 완급(.Pace)이 정한다.
public sealed partial class DestroyerChaseSimulation
{
    private const double DescendRoar = 1.1, DescendGrace = 2.8;
    private const double LaneMaxOffset = 6, LaneMaxTurn = 0.95;

    private double introRoarAt, descendAt, descendLanePosition;

    /// <summary>보스와 Player 사이의 거리(보스 길을 따르면 길 위에서 잰다).</summary>
    public double Gap { get; private set; }

    private void StepBoss()
    {
        if (Phase == ChasePhase.Intro) StepIntro();
        else if (Boss.mode == ChaseBossMode.Intro) BeginDescend();
        else if (Boss.mode == ChaseBossMode.Descend) StepDescend();
        else if (Sequence != null)
        {
            Sequence.Elapsed += Tick;
            Sequence.Step();
        }
        else if (Boss.mode == ChaseBossMode.Lane) StepLane();
        else if (Boss.mode == ChaseBossMode.Hunt) StepHunt();
        else if (Boss.mode == ChaseBossMode.Return) StepReturn();
        Boss.open += DestroyerChaseMath.Clamp(Boss.openTarget - Boss.open, -6 * Tick, 8 * Tick);
        Boss.Layout();
    }

    // ------------------------------------------------------------------ 등장

    /// <summary>땅이 울린 뒤 바닥을 뚫고 솟아 Player를 보고 포효한다.</summary>
    private void StepIntro()
    {
        ChaseIntroData intro = Course.intro;
        IntroTime += Tick;
        if (IntroTime < intro.rumble)
        {
            Shake = 0.25 + IntroTime;
            Boss.speed = 0;
        }
        else if (Boss.pathPosition < Boss.path.Length - 0.01)
        {
            if (Boss.hidden) Boss.Emerge(intro.rise[0].x, intro.rise[0].y);
            double left = Boss.PathRemaining;
            Follow(Math.Min(20, 3 + left * 4), false);
            Boss.openTarget = 0;
            if (left < 0.3) Boss.pathPosition = Boss.path.Length;
        }
        else
        {
            if (introRoarAt < 0)
            {
                introRoarAt = IntroTime;
                CueRoar(1.7, big: true);
            }
            double q = IntroTime - introRoarAt;
            Boss.speed = 0;
            Boss.openTarget = q < 1.75 ? 1 : 0;
            Jolt(q < 1.7 ? 0.75 : 0);
            if (q <= intro.release) return;
            Phase = ChasePhase.Run;
            RunTime = 0;
            Cue(new ChaseCue { kind = ChaseCueKind.Released });
        }
    }

    /// <summary>포효를 마치고 추격으로: 시작 홀에서 첫 통로 가운데로 내려온다.</summary>
    private void BeginDescend()
    {
        descendLanePosition = Track.Lane(0).Project(Course.intro.join.x, Course.intro.join.y, 0, 60);
        PathToLane(0, descendLanePosition);
        Boss.mode = ChaseBossMode.Descend;
        descendAt = Time;
        Boss.graceUntil = Time + DescendGrace;
        Boss.SetPace(ChasePace.Creep, 0.2, 0.1);
    }

    private void StepDescend()
    {
        double q = Time - descendAt;
        Boss.openTarget = q < DescendRoar ? 1 : 0;
        if (q < DescendRoar)
        {
            Jolt(0.6);
            Boss.Hold();
            return;
        }
        Stalk(false);
        if (Boss.PathDone) JoinLane(0, descendLanePosition);
    }

    // ------------------------------------------------------------------ 움직임 도구(특수 구간도 쓴다)

    /// <summary>정해 둔 길을 나아가며 지형을 부순다. buried = 부수지 않고 바위 속으로 지나간다.</summary>
    internal void Follow(double velocity, bool buried)
    {
        Boss.Advance(velocity, buried);
        if (!buried) CarveHead();
    }

    /// <summary>정해 둔 길을 따라가되 빠르기는 부드럽게 바꾼다.</summary>
    internal void Glide(double target, bool buried) => Follow(Math.Max(0, Boss.speed + Ease(Boss.speed, target)), buried);

    /// <summary>정해 둔 길을 따라가되 빠르기는 추격 완급을 쓴다.</summary>
    internal void Stalk(bool buried)
    {
        double distance = DistanceAhead();
        Gap = distance + DestroyerChaseBoss.HeadReach;
        Glide(NextPace(distance, IsInFront()), buried);
        Boss.openTarget = Boss.pace == ChasePace.Bite ? 1 : 0;
    }

    /// <summary>머리가 지나간 자리를 파낸다. 지나가는 길의 장치도 함께 부서진다.</summary>
    private void CarveHead()
    {
        double radius = (Boss.carveRadius > 0 ? Boss.carveRadius : Rules.carveRadius) + Rules.carveRadiusOpen * DestroyerChaseMath.Clamp01(Boss.open);
        double c = Math.Cos(Boss.heading), s = Math.Sin(Boss.heading);
        Grid.BreakDisc(Boss.x, Boss.y, radius, ChaseBreakCause.Boss);
        Grid.BreakDisc(Boss.x + c * 2.2, Boss.y + s * 2.2, radius, ChaseBreakCause.Boss);
        Grid.BreakDisc(Boss.x + c * 4.2, Boss.y + s * 4.2, radius * 0.86, ChaseBreakCause.Boss);
        Grid.BreakDisc(Boss.x + c * 5.8, Boss.y + s * 5.8, 1.15, ChaseBreakCause.Boss);
        BreakDevices(radius, c, s);
    }

    /// <summary>지금 자리에서 보스 길로 매끈하게 돌아가는 길을 놓는다.</summary>
    internal void PathToLane(int lane, double position)
    {
        DestroyerChasePath target = Track.Lane(lane);
        Boss.SetPath(new DestroyerChasePath(ChaseCurve.Between(Boss.x, Boss.y, Boss.Forward, target.At(position), target.Direction(position)).points));
    }

    /// <summary>보스 길로 갈아탄다. 지금 자리·방향과의 차이는 옆 벗어남과 머리 틂으로 넘겨받아 서서히 없앤다.</summary>
    internal void JoinLane(int lane, double position)
    {
        DestroyerChasePath path = Track.Lane(lane);
        Boss.lanePosition = path.Project(Boss.x, Boss.y, Math.Max(0, position - 5), position + 5);
        ChasePoint p = path.At(Boss.lanePosition), d = path.Direction(Boss.lanePosition);
        Boss.laneOffset = DestroyerChaseMath.Clamp(-(Boss.x - p.x) * d.y + (Boss.y - p.y) * d.x, -4, 4);
        Boss.laneTurn = DestroyerChaseMath.Clamp(DestroyerChaseMath.AngleDelta(Boss.heading, Math.Atan2(d.y, d.x)), -0.9, 0.9);
        Boss.overtakeTime = 0;
        Boss.mode = ChaseBossMode.Lane;
        Boss.lane = lane;
        Boss.path = null;
    }

    /// <summary>완급 없이 보스 길을 천천히 따라간다(옥상 계단실).</summary>
    internal void CreepAlongLane(double velocity)
    {
        DestroyerChasePath lane = Track.Lane(Boss.lane);
        Boss.speed = velocity;
        Boss.lanePosition += velocity * Tick;
        ChasePoint p = lane.At(Boss.lanePosition), d = lane.Direction(Boss.lanePosition);
        Boss.heading = Math.Atan2(d.y, d.x);
        Boss.MoveHead(p.x, p.y, velocity * Tick, false);
        CarveHead();
    }

    /// <summary>Player 뒤쪽 통로 옆 바위 속에서 솟아 보스 길에 다시 합류하는 길을 놓는다.</summary>
    internal void BeginRejoin(double gap, int side)
    {
        const double Turn = 5;
        int lane = Track.LaneIndex(Progress);
        DestroyerChasePath target = Track.Lane(lane);
        double u = Math.Max(6, Track.LanePosition(Progress) - gap);
        ChasePoint p = target.At(u), d = target.Direction(u);
        double nx = -d.y * side, ny = d.x * side;
        var points = new List<ChasePoint>();
        for (int k = 9; k > 0; k--)
            points.Add(new ChasePoint(p.x - d.x * Turn + nx * (Turn + k), p.y - d.y * Turn + ny * (Turn + k)));
        for (int k = 0; k <= 12; k++)
        {
            double t = k / 12.0 * Math.PI / 2, c = Turn * Math.Cos(t), s = Turn * Math.Sin(t);
            points.Add(new ChasePoint(p.x + nx * Turn - d.x * c - nx * s, p.y + ny * Turn - d.y * c - ny * s));
        }
        points.Add(target.At(u + 1.5));
        Boss.SetPath(new DestroyerChasePath(points));
        Boss.Emerge(points[0].x, points[0].y);
        Boss.joinLane = lane;
        Boss.joinPosition = u + 1.5;
    }

    // ------------------------------------------------------------------ 달려듦

    internal void BeginHunt()
    {
        if (Sequence != null) EndSequence();
        Boss.mode = ChaseBossMode.Hunt;
        Boss.huntTime = 0;
        Boss.roarTime = -1;
        Boss.laneOffset = 0;
        Boss.look = 0;
        CueRoar(1.0);
    }

    /// <summary>길을 버리고 Player 쪽으로 머리를 틀며 곧장 간다. 빠져나가면 앞쪽 길로 매끈하게 돌아간다.</summary>
    private void StepHunt()
    {
        Boss.huntTime += Tick;
        double want = Math.Atan2(Player.y - Boss.y, Player.x - Boss.x);
        Boss.heading += DestroyerChaseMath.Clamp(DestroyerChaseMath.AngleDelta(want, Boss.heading), -Rules.huntTurn * Tick, Rules.huntTurn * Tick);
        Boss.speed += DestroyerChaseMath.Clamp(Rules.huntSpeed * Rules.speedScale - Boss.speed, -20 * Tick, 24 * Tick);
        double distance = Boss.speed * Tick;
        Boss.MoveHead(Boss.x + Math.Cos(Boss.heading) * distance, Boss.y + Math.Sin(Boss.heading) * distance, distance, false);
        CarveHead();
        Boss.openTarget = 1;
        Jolt(0.45);
        bool stuck = BestStallTime > Rules.huntBestWait;
        if (Boss.huntTime > (stuck ? Rules.huntLastTime : Rules.huntMaxTime) || (StallTime < 0.3 && BestStallTime < Rules.huntBestWait)) BeginReturn();
    }

    private void BeginReturn()
    {
        int lane = Track.LaneIndex(Progress);
        DestroyerChasePath path = Track.Lane(lane);
        double here = Track.LanePosition(Progress);
        double position = Math.Min(path.Length, Math.Max(path.Project(Boss.x, Boss.y, here - 26, here + 2) + 7, here - 10));
        PathToLane(lane, position);
        Boss.mode = ChaseBossMode.Return;
        Boss.joinLane = lane;
        Boss.joinPosition = position;
        StallTime = 0;
        stallProgress = Progress;
    }

    private void StepReturn()
    {
        if (!IsInFront() && TryPounce()) return;
        Stalk(false);
        if (Boss.PathDone) JoinLane(Boss.joinLane, Boss.joinPosition);
    }

    // ------------------------------------------------------------------ 보스 길

    private void StepLane()
    {
        DestroyerChasePath lane = Track.Lane(Boss.lane);
        bool wide = Track.SegmentAt(Progress).IsWide;
        double playerPosition = Track.LaneIndex(Progress) == Boss.lane ? Track.LanePosition(Progress) : lane.Length;
        Gap = playerPosition - Boss.lanePosition;
        double reach = Gap - DestroyerChaseBoss.HeadReach;
        if (Phase == ChasePhase.Run && Time > Boss.graceUntil && MouthDistance < Rules.huntDistance
            && (BestStallTime > Rules.huntBestWait || (Sequence == null && StallTime > Rules.huntWait)))
        {
            BeginHunt();
            StepHunt();
            return;
        }
        bool near = MouthDistance < Rules.biteDistance && reach < Rules.biteDistance + Rules.biteLaneSlack;
        if (!near && TryPounce()) return;
        double target = NextPace(Math.Min(reach, DistanceAhead()), near);
        if (Overtaken()) return;

        Boss.speed += Ease(Boss.speed, target);
        double speed = Math.Max(0, Boss.speed);
        Boss.lanePosition += speed * Tick;
        ChasePoint p = lane.At(Boss.lanePosition), d = lane.Direction(Boss.lanePosition);
        SteerLane(lane.At(Boss.lanePosition + DestroyerChaseBoss.HeadReach * 0.75), d, speed, wide);
        Boss.heading = Math.Atan2(d.y, d.x) + Boss.laneTurn;
        double nx = p.x - d.y * Boss.laneOffset, ny = p.y + d.x * Boss.laneOffset;
        Boss.MoveHead(nx, ny, DestroyerChaseMath.Distance(nx, ny, Boss.x, Boss.y), false);
        CarveHead();
        StepRoar();
    }

    /// <summary>Player를 앞질러 버렸으면 옆 바위로 파고들었다가 뒤에서 다시 나온다.</summary>
    private bool Overtaken()
    {
        if (!(Gap < 1.5 && Phase == ChasePhase.Run))
        {
            Boss.overtakeTime = 0;
            return false;
        }
        Boss.overtakeTime += Tick;
        if (Boss.overtakeTime <= 0.5) return false;
        Boss.overtakeTime = 0;
        Beam = null;
        Boss.look = 0;
        Boss.laneOffset = 0;
        Sequence = new ChaseCircleBackSequence(this);
        return true;
    }

    /// <summary>Player가 길 가운데에서 벗어나 있으면(넓은 굴·홀) 가까워질수록 그쪽으로 머리를 튼다.</summary>
    private void SteerLane(ChasePoint ahead, ChasePoint direction, double speed, bool wide)
    {
        double side = -(Player.x - ahead.x) * direction.y + (Player.y - ahead.y) * direction.x;
        double near = DestroyerChaseMath.Smooth(((wide ? 9.5 : 6.0) - MouthDistance) / (wide ? 5 : 3.5));
        double offset = DestroyerChaseMath.Clamp(side, -LaneMaxOffset, LaneMaxOffset) * near, step = (0.10 + 0.21 * speed) * Tick;
        Boss.laneOffset += DestroyerChaseMath.Clamp(offset - Boss.laneOffset, -step, step);
        double turnStep = (Boss.pace == ChasePace.Bite ? 3.4 : 2.6) * Tick;
        double turn = DestroyerChaseMath.Clamp(Math.Atan2(side - Boss.laneOffset, DestroyerChaseBoss.HeadReach * 0.8) * near, -LaneMaxTurn, LaneMaxTurn);
        Boss.laneTurn += DestroyerChaseMath.Clamp(turn - Boss.laneTurn, -turnStep, turnStep);
    }

    /// <summary>입: 평소에는 다문 드릴이고, 멈칫하며 포효할 때와 물 때만 벌린다.</summary>
    private void StepRoar()
    {
        if (Boss.roarTime < 0)
        {
            Boss.openTarget = Boss.pace == ChasePace.Bite ? 1 : 0;
            return;
        }
        double before = Boss.roarTime, end = Rules.roarSlow + Rules.roarOpen;
        Boss.roarTime += Tick;
        if (before < Rules.roarSlow && Boss.roarTime >= Rules.roarSlow) CueRoar(Rules.roarOpen);
        bool roaring = Boss.roarTime > Rules.roarSlow && Boss.roarTime < end;
        Boss.openTarget = roaring ? 0.85 : 0;
        if (roaring) Jolt(0.42);
        if (!(Boss.roarTime > end)) return;
        Boss.roarTime = -1;
        Boss.nextRoar = Time + Pick(Rules.roarInterval);
    }
}
