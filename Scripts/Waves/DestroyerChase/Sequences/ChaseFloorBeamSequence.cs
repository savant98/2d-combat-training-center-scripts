using System;

/// <summary>
/// 훑는 레이저 1: 통로 끝에 버티고 서서, 발밑에서 홀 끝까지 바닥을 태우며 한 번에 훑는다.
/// 단계: 0 자리로 다가감, 1 예고 → 발사, 2 빛이 꺼짐, 3 길로 돌아감.
/// </summary>
public sealed class ChaseFloorBeamSequence : ChaseSweepSequence
{
    private const double BurnRadius = 1.15, BurnDepth = 0.3;

    private readonly ChaseFloorBeamData data;

    public ChaseFloorBeamSequence(DestroyerChaseSimulation simulation, ChaseFloorBeamData data) : base(simulation, data) => this.data = data;

    public override bool Braced => Stage == 1;
    public override void Start() => sim.CueMessage(data.message);

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                if (!StepSeat(data.seat.x, data.seat.y)) return;
                Enter(1);
                Charge();
                sim.CueRoar(0.7, strong: true);
                return;
            case 1:
                Brace();
                if (!StepSweep()) return;
                Enter(2);
                CeaseFire();
                return;
            case 2:
                if (StepLeave()) Enter(3);
                return;
            default:
                StepReturn();
                return;
        }
    }

    /// <summary>닿은 바닥이 한 칸씩 타서 파인다.</summary>
    protected override void OnBeamHit(double x, double y, double directionX, double directionY)
    {
        double cx = x + directionX * BurnDepth, cy = y + directionY * BurnDepth;
        for (int j = DestroyerChaseMath.Floor(cy - BurnRadius); j <= DestroyerChaseMath.Floor(cy + BurnRadius); j++)
            for (int i = DestroyerChaseMath.Floor(cx - BurnRadius); i <= DestroyerChaseMath.Floor(cx + BurnRadius); i++)
                if (j >= data.burnFloor - 1 && DestroyerChaseMath.Distance(i + 0.5, j + 0.5, cx, cy) <= BurnRadius)
                    sim.Grid.Break(i, j, ChaseBreakCause.Laser);
    }
}
