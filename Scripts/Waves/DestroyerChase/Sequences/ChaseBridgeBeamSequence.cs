using System;

/// <summary>
/// 훑는 레이저 2: 앞질러 다리 홀 아래 벽에서 비스듬히 솟아, 다리 한쪽 끝에서 다른 쪽 끝까지 자르며 훑는다(빛은 다리를 뚫고 천장까지 뻗는다).
/// 단계: 0 바위로 파고듦, 1 벽 속을 지나감, 2 벽을 뚫고 나옴, 3 기다림 → 예고 → 발사, 4 빛이 꺼짐, 5 길로 돌아감.
/// </summary>
public sealed class ChaseBridgeBeamSequence : ChaseSweepSequence
{
    private const double BurstAngle = Math.PI * 0.75, WarnRadius = 2.6;

    private readonly ChaseBridgeBeamData data;
    private bool wallWarned, burst;

    public ChaseBridgeBeamSequence(DestroyerChaseSimulation simulation, ChaseBridgeBeamData data) : base(simulation, data) => this.data = data;

    public override bool Braced => Stage == 3;

    public override void Start()
    {
        if (boss.hidden) Stage = 1;
        else ScriptDive(-1, 9);
    }

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                boss.openTarget = 0;
                sim.Glide(22, boss.pathPosition > 3);
                sim.Jolt(0.3);
                if (boss.PathDone) Enter(1);
                return;
            case 1:
                StepHidden();
                return;
            case 2:
                StepEmerge();
                return;
            case 3:
                Brace();
                AimAtStart();
                if (!BeamOn)
                {
                    // 다리에 올라서면(또는 오래 기다리면) 쏘기 시작한다. 그 뒤로는 Player와 상관없이 끝까지 간다.
                    if (!(player.x > data.triggerX || Elapsed > data.maxWait)) return;
                    Charge();
                    sim.CueMessage(data.message);
                    return;
                }
                if (!StepSweep()) return;
                Enter(4);
                CeaseFire();
                return;
            case 4:
                if (StepLeave()) Enter(5);
                return;
            default:
                StepReturn();
                return;
        }
    }

    private void StepHidden()
    {
        double wallX = data.seat.x + 2, wallY = data.seat.y - 2;
        boss.Burrow(26);
        if (!wallWarned)
        {
            wallWarned = true;
            sim.Cue(new ChaseCue { kind = ChaseCueKind.WallWarning, x = wallX, y = wallY, angle = BurstAngle, radius = WarnRadius });
        }
        if (sim.TickCount % 5 == 0)
            sim.Cue(new ChaseCue { kind = ChaseCueKind.Rumble, x = DestroyerChaseMath.Lerp(player.x, wallX, DestroyerChaseMath.Clamp01(Elapsed / 0.5)), y = data.floor - 12 });
        if (!(Elapsed > 0.45)) return;
        boss.SetPath(new DestroyerChasePath(new[] { data.emerge, data.seat }));
        boss.Emerge(data.emerge.x, data.emerge.y);
        Enter(2);
    }

    private void StepEmerge()
    {
        double left = boss.PathRemaining;
        boss.openTarget = left < 4 ? 1 : 0;
        sim.Follow(Math.Min(24, 2.5 + left * 5), boss.x > data.wallInside);
        if (!burst && boss.x < data.wallBurst)
        {
            burst = true;
            sim.Jolt(1);
            sim.Cue(new ChaseCue { kind = ChaseCueKind.Breach, axis = ChaseAxis.Diagonal, x = data.seat.x + 1.5, y = data.seat.y - 1.5, angle = BurstAngle });
        }
        if (left >= 0.25) return;
        Enter(3);
        sim.CueRoar(0.7, strong: true);
    }
}
