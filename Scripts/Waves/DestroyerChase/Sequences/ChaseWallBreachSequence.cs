/// <summary>
/// 벽을 뚫고 솟구침: 막다른 셔터 뒤 벽 속을 아래에서 꿰뚫고 오른다 → Player는 드러난 철골을 밟고 그 굴로 오른다.
/// 단계: 0 바닥 밑으로 지나감, 1 땅속에서 기다림, 2 벽이 부풀어 오름, 3 벽을 꿰뚫고 오름, 4 바위 속으로 사라짐, 5 위 통로에서 다시 나옴.
/// </summary>
public sealed class ChaseWallBreachSequence : DestroyerChaseSequence
{
    private const double HiddenSpeed = 24, RiseSpeed = 22, WarnTime = 0.85, RiseDepth = 11, VisibleDepth = 7;
    /// <summary>벽 너머로 이만큼 지나가면 바위 속으로 들어간 것으로 본다.</summary>
    private const double ExitWidth = 6, ExitLength = 20;
    private const double Patience = 6.5, RejoinGap = 15;

    private readonly ChaseWallBreachData data;
    private double velocity;
    private int rocks;
    private bool burst, passed;

    public ChaseWallBreachSequence(DestroyerChaseSimulation simulation, ChaseWallBreachData data) : base(simulation) => this.data = data;

    private DestroyerChasePath RisePath => DestroyerChasePath.Rounded(new[]
    {
        new ChasePoint(data.columnX, data.floor - RiseDepth), new ChasePoint(data.columnX, data.top), new ChasePoint(data.columnX - ExitLength, data.top),
    });

    public override void Start()
    {
        Script(DestroyerChasePath.Rounded(new[]
        {
            new ChasePoint(boss.x, boss.y), new ChasePoint(boss.x - 3.5, data.floor + 2.2), new ChasePoint(boss.x - 13, data.burrowY),
            new ChasePoint(data.columnX + 12, data.burrowY),
        }, 5, boss.heading));
        velocity = boss.speed;
    }

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                velocity = System.Math.Min(25, velocity + 45 * Tick);
                boss.openTarget = 0;
                sim.Follow(velocity, false);
                sim.Jolt(0.3);
                if (boss.PathDone) Enter(1);
                return;
            case 1:
                boss.Burrow(HiddenSpeed);
                if (!(Elapsed > 0.25 && (player.x < data.columnX + 13.5 || Elapsed > 5))) return;
                Enter(2);
                sim.Cue(new ChaseCue
                {
                    kind = ChaseCueKind.SurgeWarning, x = data.columnX - data.radius, y = data.floor - 4, width = data.radius * 2, height = 16, duration = WarnTime,
                });
                sim.CueMessage(data.warnMessage);
                return;
            case 2:
                boss.Burrow(HiddenSpeed);
                sim.Jolt(0.25 + 0.5 * Elapsed);
                if (Elapsed > WarnTime) Rise();
                return;
            case 3:
                StepRise();
                return;
            case 4:
                StepHidden();
                return;
            default:
                StepRejoin();
                return;
        }
    }

    private void Rise()
    {
        boss.SetPath(RisePath);
        boss.Emerge(data.columnX, data.floor - RiseDepth);
        boss.carveRadius = data.radius;
        // 벽 속의 철골은 부서지지 않고 드러나 다음 발판이 된다.
        sim.Grid.ProtectSteel = true;
        Enter(3);
    }

    private void StepRise()
    {
        boss.openTarget = boss.y < data.floor + 2 ? 1 : 0;
        sim.Follow(RiseSpeed, boss.y < data.floor - VisibleDepth || boss.x < data.columnX - ExitWidth);
        if (!burst && boss.y + DestroyerChaseBoss.HeadReach > data.floor)
        {
            burst = true;
            CueBurst(ChaseAxis.Horizontal, data.columnX, data.floor, data.floor + 5, 1);
        }
        // 몸이 지나가는 동안 막다른 방의 높은 천장 쪽에서만 바위가 떨어진다.
        if (Elapsed > 0.45 + 0.75 * rocks && rocks < 2)
        {
            rocks++;
            sim.TryDropCeiling(Clamp(player.x + (rocks == 1 ? 0.4 : 2.4), data.hallMin, data.hallMax));
        }
        if (!boss.PathDone) return;
        Enter(4);
        boss.carveRadius = 0;
    }

    private void StepHidden()
    {
        boss.Burrow(RiseSpeed);
        if (!passed && Elapsed > 0.35)
        {
            passed = true;
            sim.CueMessage(data.climbMessage);
        }
        if (Elapsed > boss.TotalLength / RiseSpeed && sim.Progress > track.Progress(data.passed))
        {
            // 사라진 쪽인 위 통로 왼쪽 벽에서 다시 나온다.
            sim.Grid.ProtectSteel = false;
            double y = data.top + 0.3;
            EmergeAlong(new[] { new ChasePoint(4, y), new ChasePoint(20, y), new ChasePoint(27, data.top + 0.4) },
                FindJoin(new ChasePoint(33, data.top + 0.5), data.joinFrom, data.joinTo, 3), 5);
            Stage = 5;
        }
        else if (Elapsed > Patience)
        {
            sim.Grid.ProtectSteel = false;
            EmergeBehind(RejoinGap, 5);
        }
    }

    public override void ApplyAftermath()
    {
        sim.Grid.ProtectSteel = true;
        DigAlong(RisePath, data.radius, p => p.y >= data.floor - VisibleDepth && p.x >= data.columnX - ExitWidth);
        sim.Grid.ProtectSteel = false;
    }
}
