using System;

/// <summary>
/// 꼬리를 쫓아: 막다른 길 바닥 밑을 앞질러 비스듬히 뚫고 올라간다 → Player가 낙석을 피하며 보스의 꼬리를 쫓아 그 굴로 오른다.
/// 단계: 0 굴을 팜, 1 바위 속으로 사라짐, 2 위 통로에서 다시 나옴.
/// </summary>
public sealed class ChaseTailDigSequence : DestroyerChaseSequence
{
    /// <summary>드릴 끝이 바닥을 뚫고 나왔다고 보는 정도, 굴 끝에서 바위 속으로 사라지는 높이.</summary>
    private const double TipPart = 0.7, VanishHeight = 14;
    private const double Patience = 14, RejoinGap = 15.5, RockInterval = 0.55;
    private static readonly double[] RockOffsets = { -1.5, 2.5, -4 };
    // 멈칫했다가 달아나기를 되풀이한다: 머무는 시간과 꼬리까지 두는 거리.
    private static readonly ChaseRange NearTime = new ChaseRange(0.7, 1.2), AwayTime = new ChaseRange(0.6, 1.0);
    private static readonly ChaseRange NearDistance = new ChaseRange(5, 6.5), AwayDistance = new ChaseRange(10, 13);

    private readonly ChaseTailDigData data;
    private double velocity, playerPosition, surfacePosition, phaseTime, tailDistance, rockTime;
    private int rocks;
    private bool burst, passed, near;

    public ChaseTailDigSequence(DestroyerChaseSimulation simulation, ChaseTailDigData data) : base(simulation) => this.data = data;

    /// <summary>바닥을 뚫고 나오는 자리의 가운데와, 굴이 넓어지는 자리.</summary>
    private double SurfaceX => data.burstX + 4;
    private double WideX => data.burstX + 7;

    private DestroyerChasePath DigPath(double? heading, params ChasePoint[] first) => DestroyerChasePath.Rounded(Prepend(data.dig, first), 5, heading);

    public override void Start()
    {
        Script(DigPath(boss.heading, new ChasePoint(boss.x, boss.y), new ChasePoint(boss.x - 2.5, boss.y - 0.4)));
        velocity = Math.Max(8, boss.speed);
        // 바닥을 뚫고 나올 때까지의 길이로 예고 시간을 셈한다.
        double w = 0;
        for (; w < boss.path.Length; w += 0.5)
        {
            ChasePoint p = boss.path.At(w);
            if (IsSurfacing(p.x, p.y)) break;
        }
        sim.Cue(new ChaseCue { kind = ChaseCueKind.DigWarning, x = data.warnX, y = data.floor, width = data.warnWidth, duration = w / 25 + 0.1 });
        sim.CueMessage(data.warnMessage);
    }

    private bool IsSurfacing(double x, double y) => x < SurfaceX && y + DestroyerChaseBoss.HeadReach * TipPart > data.floor;

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                StepDig();
                break;
            case 1:
                StepHidden();
                break;
            default:
                StepRejoin();
                if (sim.Sequence != this) return;
                break;
        }
        StepRocks();
    }

    private void StepDig()
    {
        velocity = NextVelocity();
        boss.openTarget = 0;
        boss.carveRadius = boss.y < data.floor - 1 || boss.x < WideX ? data.radius : 0;
        sim.Follow(velocity, boss.x < data.vanishX && boss.y > data.floor + VanishHeight);
        sim.Jolt(0.32);
        if (!burst && IsSurfacing(boss.x, boss.y))
        {
            burst = true;
            CueBurst(ChaseAxis.Horizontal, data.burstX, data.floor, data.floor + 5, 1);
        }
        // 꼬리가 바닥 위로 빠져나갔다.
        if (!passed && surfacePosition > 0 && boss.pathPosition - boss.TotalLength > surfacePosition + 1)
        {
            passed = true;
            sim.CueMessage(data.climbMessage);
        }
        if (!boss.PathDone) return;
        Enter(1);
        boss.carveRadius = 0;
    }

    private void StepHidden()
    {
        velocity = NextVelocity();
        boss.Burrow(velocity);
        sim.Jolt(0.25);
        if (boss.pathPosition > boss.path.Length + boss.TotalLength + 2 && sim.Progress > track.Progress(data.climbed))
        {
            EmergeAlong(data.emerge);
            Stage = 2;
        }
        else if (Elapsed > Patience) EmergeBehind(RejoinGap, 2);
    }

    /// <summary>바닥을 뚫을 때까지는 단숨에, 그 뒤로는 멈칫했다가 달아나기를 되풀이한다(꼬리와의 거리가 들쭉날쭉 오간다).</summary>
    private double NextVelocity()
    {
        double tail = boss.pathPosition - boss.TotalLength;
        if (surfacePosition <= 0)
            for (double w = 10; w < boss.path.Length; w += 0.5)
            {
                ChasePoint p = boss.path.At(w);
                if (!(p.y > data.floor + 2 && p.x < WideX)) continue;
                playerPosition = surfacePosition = w;
                break;
            }
        double at = boss.path.Project(player.x, player.y, playerPosition - 4, playerPosition + 6, out double distance);
        if (distance < 5) playerPosition = Math.Max(surfacePosition, at);
        phaseTime -= Tick;
        if (phaseTime <= 0)
        {
            near = !near;
            phaseTime = sim.Pick(near ? NearTime : AwayTime);
            tailDistance = sim.Pick(near ? NearDistance : AwayDistance);
        }
        double target = tail < surfacePosition + 3 || sim.Progress > track.Progress(data.climbed) - 1
            ? 25 : Clamp(5.5 + (tailDistance - (tail - playerPosition)) * 2.6, 1, 24);
        return velocity + Clamp(target - velocity, -40 * Tick, 45 * Tick);
    }

    /// <summary>천장이 높은 홀을 지나는 동안에만 바위가 떨어진다.</summary>
    private void StepRocks()
    {
        if (!(sim.Progress > track.Progress(data.rocksFrom) && sim.Progress < track.Progress(data.rocksTo))) return;
        rockTime += Tick;
        if (!(rockTime > RockInterval) || !sim.TryDropCeiling(player.x - sim.PlayerPace * 1.05 + RockOffsets[rocks % RockOffsets.Length])) return;
        rockTime = 0;
        rocks++;
    }

    public override void ApplyAftermath() =>
        DigAlong(DigPath(null, new ChasePoint(data.dig[0].x + 3, data.floor - 1)), data.radius, p => p.x >= data.vanishX || p.y < data.floor + VanishHeight);
}
