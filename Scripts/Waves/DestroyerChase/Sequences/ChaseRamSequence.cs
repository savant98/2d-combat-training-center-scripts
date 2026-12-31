using System;

/// <summary>
/// 막다른 방: 입구에서 포효한 뒤 방을 가로질러 돌진한다 → Player는 크레인에 매달려 피한다 → 보스가 벽 너머로 뚫고 올라간 굴이 다음 길이 된다.
/// 단계: 0 자리로 다가감, 1 포효하고 드릴을 세게 돌림, 2 돌진해 굴을 뚫음, 3 바위 속으로 사라짐, 4 (Player가 늦으면) 뒤에서 다시 나옴.
/// </summary>
public sealed class ChaseRamSequence : DestroyerChaseSequence
{
    private const double RoarTime = 0.72, ReadyTime = 1.12, RevTime = 0.4, WarnTime = 1.9, WarnHeight = 4.6;
    private const double RamSpeed = 27, HiddenSpeed = 26, Patience = 8.5, RejoinGap = 15.5;

    private readonly ChaseRamData data;
    private double velocity;
    private bool burst, passed;

    public ChaseRamSequence(DestroyerChaseSimulation simulation, ChaseRamData data) : base(simulation) => this.data = data;

    public override double DrillRev => Stage == 1 ? DestroyerChaseMath.Clamp01((Elapsed - RoarTime) / RevTime) : 0;
    public override bool Braced => Stage == 1;

    public override void Start()
    {
        double x = Math.Min(data.stopX, boss.x - 1.2);
        ScriptCurve(x, data.center, new ChasePoint(-1, 0));
        sim.Cue(new ChaseCue
        {
            kind = ChaseCueKind.RamWarning, near = data.wallX, far = x - DestroyerChaseBoss.HeadReach, y = data.center, width = WarnHeight, duration = WarnTime,
        });
        sim.CueMessage(data.warnMessage);
    }

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                double left = boss.PathRemaining;
                boss.openTarget = left < 2 ? 1 : 0;
                sim.Glide(Math.Min(15, 2 + left * 4), false);
                if (left >= 0.2) return;
                Enter(1);
                sim.CueRoar(0.75, strong: true);
                return;
            case 1:
                boss.speed = 0;
                boss.openTarget = Elapsed < RoarTime ? 1 : 0;
                sim.Jolt(0.5);
                if (Elapsed > ReadyTime) Launch();
                return;
            case 2:
                StepRam();
                return;
            case 3:
                boss.Burrow(HiddenSpeed);
                if (sim.TickCount % 40 == 0) sim.Jolt(0.3);
                if (Elapsed > boss.TotalLength / HiddenSpeed && sim.Progress >= sim.SequenceStart(Index + 1))
                {
                    sim.EndSequence();
                    return;
                }
                if (Elapsed > Patience) EmergeBehind(RejoinGap, 4);
                return;
            default:
                StepRejoin();
                return;
        }
    }

    private void Launch()
    {
        boss.SetPath(DestroyerChasePath.Rounded(Prepend(data.dig, new ChasePoint(boss.x, boss.y)), 5, boss.heading));
        velocity = 6;
        boss.carveRadius = data.radius;
        Enter(2);
        sim.Cue(new ChaseCue { kind = ChaseCueKind.Ram });
    }

    private void StepRam()
    {
        velocity = Math.Min(RamSpeed, velocity + 95 * Tick);
        boss.openTarget = 0;
        sim.Follow(velocity, boss.y > data.vanishY);
        sim.Jolt(0.55);
        if (!burst && boss.x - DestroyerChaseBoss.HeadReach < data.wallX)
        {
            burst = true;
            CueBurst(ChaseAxis.Vertical, data.center, data.wallX, data.wallX, -1);
        }
        if (!passed && boss.pathPosition > data.stopX - data.wallX + boss.TotalLength + 1)
        {
            passed = true;
            sim.CueMessage(data.climbMessage);
        }
        if (!boss.PathDone) return;
        Enter(3);
        boss.carveRadius = 0;
    }

    public override void ApplyAftermath() =>
        DigAlong(DestroyerChasePath.Rounded(Prepend(data.dig, new ChasePoint(data.digFromX, data.center))), data.radius, p => p.y <= data.vanishY);
}
