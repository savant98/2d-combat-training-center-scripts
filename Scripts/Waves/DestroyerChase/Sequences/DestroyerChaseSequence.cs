using System;
using System.Collections.Generic;

/// <summary>
/// 추격전 특수 구간 하나의 진행. 시작할 때마다 새로 만들고, 끝나면 보스를 보스 길에 다시 합류시킨다.
/// 관통 예고, 바위로 파고들기, 굴 파기, 벽 속에서 다시 나오기처럼 여러 구간이 함께 쓰는 동작을 여기에 둔다.
/// </summary>
public abstract class DestroyerChaseSequence
{
    protected const double Tick = DestroyerChaseSimulation.Tick;
    /// <summary>되돌아 달린 뒤의 보스 길.</summary>
    protected const int MainLane = 1;
    private const double DiveRadius = 5;
    /// <summary>이만큼은 바위 속으로 나오고, 여기까지는 입을 벌린 채 달려온다.</summary>
    private const double RejoinBuried = 7, RejoinOpen = 14;

    protected readonly DestroyerChaseSimulation sim;
    protected readonly DestroyerChaseBoss boss;
    protected readonly ChasePlayerState player;
    protected readonly DestroyerChaseTrack track;
    private bool rejoinRoared;

    protected DestroyerChaseSequence(DestroyerChaseSimulation simulation)
    {
        sim = simulation;
        boss = simulation.Boss;
        player = simulation.Player;
        track = simulation.Track;
    }

    /// <summary>특수 구간 번호(뒤로 떨어졌을 때의 되돌아오기는 −1).</summary>
    public int Index { get; internal set; } = -1;
    /// <summary>지금 단계가 시작된 뒤 지난 시간.</summary>
    public double Elapsed { get; internal set; }
    /// <summary>진행 단계. 뜻은 구간마다 다르다.</summary>
    public int Stage { get; protected set; }
    /// <summary>끝난 뒤 합류할 보스 길이 정해졌다(Boss.joinLane·joinPosition).</summary>
    public bool HasJoin { get; private set; }
    /// <summary>기다리지 않고 계속 나아가야 하는 구간이라 막혀 있는 시간을 센다.</summary>
    public virtual bool CountsStall => false;
    /// <summary>돌진하기 전에 다문 드릴을 세게 돌리는 정도 0~1(화면).</summary>
    public virtual double DrillRev => 0;
    /// <summary>쏘거나 포효하려고 버티고 서 있다(화면).</summary>
    public virtual bool Braced => false;
    public virtual IReadOnlyList<ChaseBreach> Breaches => Array.Empty<ChaseBreach>();

    public abstract void Start();
    public abstract void Step();

    /// <summary>이미 지나온 것처럼 이 구간이 남기는 지형만 만들어 둔다(중간 자리에서 시작할 때).</summary>
    public virtual void ApplyAftermath() { }

    protected static double Clamp(double v, double min, double max) => DestroyerChaseMath.Clamp(v, min, max);

    protected void Enter(int stage)
    {
        Stage = stage;
        Elapsed = 0;
    }

    // ------------------------------------------------------------------ 길

    protected void Script(DestroyerChasePath path)
    {
        boss.SetPath(path);
        boss.mode = ChaseBossMode.Scripted;
    }

    /// <summary>지금 자세에서 (x, y)까지 매끈하게 잇는 길. direction은 도착할 때의 방향.</summary>
    protected void ScriptCurve(double x, double y, ChasePoint direction) =>
        Script(new DestroyerChasePath(ChaseCurve.Between(boss.x, boss.y, boss.Forward, new ChasePoint(x, y), direction).points));

    /// <summary>first 뒤에 corners를 이은 길.</summary>
    protected static ChasePoint[] Prepend(IReadOnlyList<ChasePoint> corners, params ChasePoint[] first)
    {
        var result = new ChasePoint[first.Length + corners.Count];
        first.CopyTo(result, 0);
        for (int i = 0; i < corners.Count; i++) result[first.Length + i] = corners[i];
        return result;
    }

    /// <summary>진행 방향의 옆(side +1 왼쪽, −1 오른쪽) 바위로 파고든다.</summary>
    protected void ScriptDive(int side, double depth)
    {
        ChasePoint d = boss.Forward;
        var points = new List<ChasePoint> { new ChasePoint(boss.x, boss.y) };
        for (int k = 1; k <= 12; k++)
        {
            double t = k / 12.0 * Math.PI / 2, along = DiveRadius * Math.Sin(t), across = DiveRadius * (1 - Math.Cos(t)) * side;
            points.Add(new ChasePoint(boss.x + d.x * along - d.y * across, boss.y + d.y * along + d.x * across));
        }
        double end = side * (DiveRadius + depth);
        points.Add(new ChasePoint(boss.x + d.x * DiveRadius - d.y * end, boss.y + d.y * DiveRadius + d.x * end));
        Script(new DestroyerChasePath(points));
    }

    /// <summary>길을 따라 굴을 파 둔다.</summary>
    protected void DigAlong(DestroyerChasePath path, double radius, Func<ChasePoint, bool> visible)
    {
        for (double w = 0; w <= path.Length; w += 0.5)
        {
            ChasePoint p = path.At(w);
            if (visible(p)) sim.Grid.BreakDisc(p.x, p.y, radius, ChaseBreakCause.Boss);
        }
    }

    // ------------------------------------------------------------------ 바위 속에서 다시 나와 합류

    protected void SetJoin(int lane, double position)
    {
        HasJoin = true;
        boss.joinLane = lane;
        boss.joinPosition = position;
    }

    /// <summary>Player 뒤쪽 바위 속에서 다시 나온다.</summary>
    protected void EmergeBehind(double gap, int stage)
    {
        sim.BeginRejoin(gap, 1);
        SetJoin(boss.joinLane, boss.joinPosition);
        Enter(stage);
        sim.Cue(new ChaseCue { kind = ChaseCueKind.Emerged, x = boss.x, y = boss.y });
    }

    /// <summary>벽 속을 돌아 정해 둔 길로 다시 나온다(앞서 사라진 쪽에서 나오게 할 때).</summary>
    protected void EmergeAlong(IReadOnlyList<ChasePoint> corners, double joinPosition, double cornerRadius)
    {
        var points = new List<ChasePoint>(corners) { track.Lane(MainLane).At(joinPosition) };
        boss.SetPath(DestroyerChasePath.Rounded(points, cornerRadius));
        boss.Emerge(corners[0].x, corners[0].y);
        SetJoin(MainLane, joinPosition);
        Elapsed = 0;
        rejoinRoared = false;
        sim.Cue(new ChaseCue { kind = ChaseCueKind.Emerged, x = boss.x, y = boss.y });
    }

    protected void EmergeAlong(ChaseEmergeData data) => EmergeAlong(data.path, FindJoin(data.join, data.joinFrom, data.joinTo, 0), data.cornerRadius);

    /// <summary>보스 길에서 join에 가장 가까운 자리. 찾는 범위의 시작은 slack만큼 더 뒤까지 본다.</summary>
    protected double FindJoin(ChasePoint join, ChaseMark from, ChaseMark to, double slack) =>
        track.Lane(MainLane).Project(join.x, join.y, track.LanePosition(track.Progress(from)) - slack, track.LanePosition(track.Progress(to)));

    /// <summary>다시 나온 길을 따라 달려와 보스 길에 합류하면 구간을 끝낸다.</summary>
    protected void StepRejoin()
    {
        if (boss.pathPosition < RejoinBuried)
        {
            boss.openTarget = 0;
            sim.Glide(15, true);
        }
        else
        {
            if (!rejoinRoared)
            {
                rejoinRoared = true;
                boss.SetPace(ChasePace.Creep, 0.3, 0.7);
                sim.CueRoar(0.7);
                sim.Jolt(0.7);
            }
            if (!sim.IsInFront() && sim.TryPounce()) return;
            sim.Stalk(false);
            if (boss.pathPosition < RejoinOpen && boss.pace != ChasePace.Bite) boss.openTarget = 1;
        }
        if (boss.PathDone) FinishToLane();
    }

    protected void FinishToLane()
    {
        sim.JoinLane(boss.joinLane, boss.joinPosition);
        sim.EndSequence();
    }

    // ------------------------------------------------------------------ 관통

    /// <summary>드릴 끝이 닿기 lead초 전에 예고하고, 닿는 순간 터뜨린다. 뚫린 구멍은 그대로 남는다.</summary>
    protected void StepBreaches(double lead, double velocity)
    {
        foreach (var breach in Breaches)
        {
            if (breach.state == ChaseBreach.State.Waiting && boss.pathPosition >= breach.enterAt - lead * velocity) Warn(breach);
            if (breach.state == ChaseBreach.State.Warned && boss.pathPosition >= breach.enterAt)
            {
                breach.state = ChaseBreach.State.Passing;
                sim.Jolt(0.85);
                CueBreach(ChaseCueKind.Breach, breach);
            }
            if (breach.state == ChaseBreach.State.Passing && boss.pathPosition >= breach.leaveAt) breach.state = ChaseBreach.State.Done;
        }
    }

    protected void Warn(ChaseBreach breach)
    {
        breach.state = ChaseBreach.State.Warned;
        breach.warnedAt = sim.Time;
        CueBreach(ChaseCueKind.BreachWarning, breach);
    }

    private void CueBreach(ChaseCueKind kind, ChaseBreach breach) => sim.Cue(new ChaseCue
    {
        kind = kind, axis = breach.axis, position = breach.position, near = breach.near, far = breach.far, direction = breach.direction,
    });

    protected void CueBurst(ChaseAxis axis, double position, double near, double far, int direction)
    {
        sim.Jolt(1);
        sim.Cue(new ChaseCue { kind = ChaseCueKind.Breach, axis = axis, position = position, near = near, far = far, direction = direction });
    }
}
