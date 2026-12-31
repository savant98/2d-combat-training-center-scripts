/// <summary>
/// 훑는 레이저 3: 홀 왼쪽 아래에 버티고 서서, 오른쪽 벽을 바닥에서 출구 밑까지 훑어 올린다. 빛이 지나간 발판은 타 없어진다.
/// 단계: 0 자리로 다가감, 1 기다림 → 예고 → 발사, 2 빛이 꺼짐, 3 길로 돌아감.
/// </summary>
public sealed class ChaseWallBeamSequence : ChaseSweepSequence
{
    /// <summary>들어온 자리에서 멀지 않게, 정해 둔 자리에서 이만큼 앞까지 서도 된다.</summary>
    private const double SeatSlack = 5, SeatAdvance = 1.5;
    /// <summary>바닥에서 이만큼 오르면 이미 오르기 시작한 것으로 본다.</summary>
    private const double ClimbHeight = 3;

    private readonly ChaseWallBeamData data;
    private double seatX;

    public ChaseWallBeamSequence(DestroyerChaseSimulation simulation, ChaseWallBeamData data) : base(simulation, data) => this.data = data;

    public override bool Braced => Stage == 1;
    public override void Start() => seatX = Clamp(boss.x + SeatAdvance, data.seat.x, data.seat.x + SeatSlack);

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                if (!StepSeat(seatX, data.seat.y)) return;
                Enter(1);
                sim.CueRoar(0.7, strong: true);
                return;
            case 1:
                Brace();
                if (!BeamOn)
                {
                    // 보스가 뒤에 있어서 바닥을 달리는 중에 쏘면 피할 길이 없다. 홀 안쪽까지 들어서면(또는 오래 기다리면) 쏜다.
                    AimAtStart();
                    if (!(player.x > data.triggerX || player.y > data.floor + ClimbHeight || Elapsed > data.maxWait)) return;
                    Charge();
                    sim.CueMessage(data.message);
                    return;
                }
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
}
