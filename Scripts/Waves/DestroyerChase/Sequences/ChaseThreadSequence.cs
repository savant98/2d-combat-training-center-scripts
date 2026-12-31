using System;
using System.Collections.Generic;

/// <summary>
/// 통로 가르기: 바느질하듯 통로를 여러 번 꿰뚫는다 — Player 훨씬 뒤 → 바로 뒤 → 바로 앞 → 더 앞. 뚫린 구멍은 그대로 남아 뛰어넘어야 한다.
/// 다음 관통 자리는 드릴 끝이 통로에 들어오는 순간마다 Player의 지금 자리·빠르기를 보고 정하고, 정한 뒤에는 바꾸지 않는다.
/// 길은 (진행 방향 자리, 가운데에서 벗어난 거리) 좌표로 뒤에 이어 붙여, 앞부분을 따라가던 거리가 그대로 이어진다.
/// 단계: 0 꿰뚫음, 1 바위 속으로 사라짐, 2 뒤에서 다시 나옴.
/// </summary>
public sealed class ChaseThreadSequence : DestroyerChaseSequence
{
    /// <summary>첫 관통을 정할 때 인정하는 가장 느린 Player 빠르기.</summary>
    private const double StartPaceMin = 7.6;
    private const double RejoinGap = 16.5, StitchStep = 0.45;
    /// <summary>간격이 한계에 딱 걸릴 때 반올림 오차로 셈이 갈리지 않게 하는 여유.</summary>
    private const double Tie = 1e-6;

    private readonly ChaseThreadData data;
    private readonly List<ChaseBreach> breaches = new List<ChaseBreach>();
    private readonly List<ChasePoint> stitched = new List<ChasePoint>();
    private double position, velocity, plannedVelocity;
    private int side;
    private bool finished;

    public ChaseThreadSequence(DestroyerChaseSimulation simulation, ChaseThreadData data) : base(simulation) => this.data = data;

    public override IReadOnlyList<ChaseBreach> Breaches => breaches;
    /// <summary>통로 가운데에서 바깥 바위까지.</summary>
    private double Depth => data.height / 2 + 0.3;
    private double PlayerPosition => data.direction * player.x;

    public override void Start()
    {
        int dir = data.direction;
        double pace = Clamp(sim.PlayerPace, StartPaceMin, data.speedMax);
        ChasePoint head = boss.Forward;
        var heading = new ChasePoint(dir * head.x, head.y);
        double q0 = dir * boss.x, c0 = boss.y - data.center;
        boss.mode = ChaseBossMode.Scripted;
        boss.pathPosition = 0;
        velocity = boss.speed;
        // 바위로 넘어가 첫 관통 자리로. 지금 머리 방향에서 무리 없이 휘는 길을 고른다.
        ChaseCurve best = null;
        double bestCost = 0, bestLength = 0, bestTime = 0;
        for (double span = 7; span <= 23; span += 1)
        {
            double q = q0 + span;
            ChaseCurve curve = ChaseCurve.Between(q0, c0, heading, new ChasePoint(q, data.side * Depth), new ChasePoint(0, -data.side));
            double time = (q - data.offsets[0] - PlayerPosition) / pace;
            double length = curve.length + Depth - data.height / 2 - DestroyerChaseBoss.HeadReach, speed = length / Math.Max(0.2, time);
            double cost = Math.Max(0, ChaseCurve.ComfortRadius - curve.minRadius) * 6 + Math.Max(0, 13 - speed) + Math.Max(0, speed - 27) * 1.5
                + Math.Max(0, data.lead + 0.05 - time) * 30 + Math.Abs(span - 12) * 0.06;
            if (best != null && cost >= bestCost) continue;
            best = curve;
            bestCost = cost;
            bestLength = length;
            bestTime = time;
            position = q;
        }
        side = -data.side;
        stitched.AddRange(best.points);
        stitched.Add(new ChasePoint(position, side * Depth));
        Stitch();
        plannedVelocity = Clamp(bestLength / Math.Max(0.3, bestTime), 9, 31);
        AddCrossing();
    }

    private void Stitch()
    {
        var world = new ChasePoint[stitched.Count];
        for (int i = 0; i < world.Length; i++)
            world[i] = new ChasePoint(data.direction * stitched[i].x, data.center + stitched[i].y);
        boss.path = new DestroyerChasePath(world);
    }

    private void AddCrossing()
    {
        double enter = boss.path.Length - data.height - 0.3 - DestroyerChaseBoss.HeadReach;
        breaches.Add(new ChaseBreach
        {
            axis = ChaseAxis.Horizontal, position = data.direction * position, near = data.floor, far = data.floor + data.height, direction = side,
            enterAt = enter, leaveAt = enter + DestroyerChaseBoss.HeadReach + data.height + boss.TotalLength - 1.5,
        });
    }

    private void PlanNext()
    {
        int count = breaches.Count;
        double pace = Clamp(sim.RecentPace, data.speedMin, data.speedMax), remaining = boss.PathRemaining;
        double time = data.interval, spacing = 10;
        // 천장 쪽으로 넘어갈 때는 간격을 좁혀 위층 바닥을 덜 부순다.
        double widest = side > 0 && data.spacingAbove > 0 ? data.spacingAbove : data.spacingMax, narrowest = Math.Min(data.spacingMin, widest);
        if (count < data.offsets.Length)
            for (int i = 0; i < 4; i++)
            {
                double wanted = PlayerPosition + pace * (time + 0.12) + data.offsets[count] - position;
                spacing = Clamp(wanted, narrowest, widest);
                double distance = remaining + Math.PI * spacing / 2 + 0.3 - DestroyerChaseBoss.HeadReach;
                double arrival = wanted > widest - Tie
                    ? Math.Max(0.3, (position + spacing - PlayerPosition - data.offsets[count]) / pace - 0.12) : data.interval;
                plannedVelocity = Clamp(distance / arrival, 15, 33);
                time = distance / plannedVelocity;
            }
        if (count >= data.offsets.Length || position + narrowest > data.limit)
        {
            finished = true;
            stitched.Add(new ChasePoint(position, side * (Depth + 10)));
            Stitch();
            return;
        }
        spacing = Math.Min(spacing, data.limit - position);
        int n = (int)Math.Ceiling(Math.PI * spacing / 2 / StitchStep);
        for (int i = 1; i <= n; i++)
        {
            double angle = Math.PI * i / n;
            stitched.Add(new ChasePoint(position + spacing / 2 - Math.Cos(angle) * spacing / 2, side * (Depth + Math.Sin(angle) * spacing / 2)));
        }
        position += spacing;
        side = -side;
        stitched.Add(new ChasePoint(position, side * Depth));
        Stitch();
        AddCrossing();
    }

    public override void Step()
    {
        if (Stage == 2)
        {
            StepRejoin();
            return;
        }
        velocity += Clamp(plannedVelocity - velocity, -60 * Tick, 60 * Tick);
        StepBreaches(data.lead, Math.Max(velocity, plannedVelocity));
        if (Stage == 0)
        {
            ChaseBreach last = breaches[breaches.Count - 1];
            boss.openTarget = 0;
            if (!finished && boss.pathPosition >= last.enterAt && last.enterAt > 0) PlanNext();
            sim.Follow(velocity, false);
            if (boss.PathDone) Enter(1);
            return;
        }
        // 바위 속으로 사라졌다가 Player 뒤에서 다시 나온다.
        boss.Burrow(plannedVelocity);
        if (Elapsed <= boss.TotalLength / plannedVelocity + 0.15) return;
        EmergeBehind(RejoinGap, 2);
        breaches.Clear();
    }
}
