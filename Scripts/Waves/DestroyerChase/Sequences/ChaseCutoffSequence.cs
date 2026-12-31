using System;
using System.Collections.Generic;

/// <summary>
/// 솟아 막음: 발밑으로 앞질러 가 앞 바닥을 뚫고 솟는다 → 되돌아 달린다 → 막혀 있던 천장이 무너져 점프대로 빠져나간다.
/// 단계: 0 바위로 파고듦, 1 땅속에서 기다림, 2 앞 바닥이 갈라짐, 3 솟아오름, 4 길이 막힘, 5 천장이 열림.
/// </summary>
public sealed class ChaseCutoffSequence : DestroyerChaseSequence
{
    private const double RiseSpeed = 24, RiseDepth = 15, WarnTime = 0.6, OpenDelay = 0.35;
    private const double HallHeight = 5;

    private readonly ChaseCutoffData data;
    private readonly List<ChaseBreach> breaches = new List<ChaseBreach>(1);

    public ChaseCutoffSequence(DestroyerChaseSimulation simulation, ChaseCutoffData data) : base(simulation) => this.data = data;

    public override IReadOnlyList<ChaseBreach> Breaches => breaches;

    public override void Start()
    {
        if (boss.hidden) Stage = 1;
        else ScriptDive(-1, 7);
    }

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                boss.openTarget = 0;
                sim.Follow(20, boss.pathPosition > 6);
                sim.Jolt(0.3);
                if (boss.PathDone) Enter(1);
                return;
            case 1:
                StepWaiting();
                return;
            case 2:
                boss.Burrow(RiseSpeed);
                sim.Jolt(0.3 + 0.4 * Elapsed);
                if (Elapsed > WarnTime) Rise();
                return;
            default:
                StepRise();
                return;
        }
    }

    /// <summary>발밑이 울리다가, Player가 통로 안쪽으로 들어서면 앞쪽 바닥이 갈라진다.</summary>
    private void StepWaiting()
    {
        boss.Burrow(RiseSpeed);
        if (sim.TickCount % 6 == 0)
            sim.Cue(new ChaseCue { kind = ChaseCueKind.Rumble, x = player.x - 3 + 6 * sim.NextRandom(), y = data.floor });
        if (!(Elapsed > 0.35 && ((player.x < data.from && player.y > data.floor) || Elapsed > 7))) return;
        double column = Clamp(DestroyerChaseMath.Round(player.x - Clamp(sim.PlayerPace, 5.5, 9.5) * 0.95 - 8.5), data.columnMin, data.columnMax);
        var breach = new ChaseBreach
        {
            axis = ChaseAxis.Horizontal, position = column, near = data.floor, far = data.floor + HallHeight, direction = 1,
            enterAt = double.PositiveInfinity, leaveAt = double.PositiveInfinity,
        };
        breaches.Add(breach);
        Enter(2);
        Warn(breach);
    }

    private void Rise()
    {
        ChaseBreach breach = breaches[0];
        double x = breach.position, bottom = data.floor - RiseDepth;
        // 솟은 뒤 한 바퀴 돌아 왼쪽에서 다시 쫓는 길.
        boss.SetPath(DestroyerChasePath.Rounded(new[]
        {
            new ChasePoint(x, bottom), new ChasePoint(x, data.loopTop), new ChasePoint(x - data.loopWidth, data.loopTop),
            new ChasePoint(x - data.loopWidth, data.returnY), new ChasePoint(x + 1, data.returnY),
        }));
        boss.Emerge(x, bottom);
        breach.enterAt = RiseDepth - DestroyerChaseBoss.HeadReach;
        breach.leaveAt = breach.enterAt + DestroyerChaseBoss.HeadReach + boss.TotalLength - 1.5;
        Enter(3);
    }

    private void StepRise()
    {
        double enterAt = breaches[0].enterAt;
        StepBreaches(data.lead, RiseSpeed);
        if (Stage == 3 && boss.pathPosition >= enterAt)
        {
            Enter(4);
            sim.TurnedBack = true;
            sim.CueMessage(data.turnMessage);
        }
        if (Stage == 4 && Elapsed > OpenDelay)
        {
            Stage = 5;
            sim.OpenPlug(data.plug);
        }
        boss.openTarget = boss.pathPosition < enterAt + 6 && boss.pathPosition > enterAt - 3 ? 1 : 0;
        // Player가 아직 통로에 있으면 앞지르지 않고 뒤에서 문다.
        double velocity = boss.pathPosition < enterAt + 6 ? RiseSpeed : Clamp(9 + boss.PathRemaining * 0.35, 9, 19);
        if (boss.pathPosition > enterAt + 30 && boss.x < player.x) sim.Stalk(false);
        else sim.Follow(velocity, false);
        if (!boss.PathDone) return;
        sim.JoinLane(MainLane, track.Lane(MainLane).Project(boss.x, boss.y, 0, 60));
        sim.EndSequence();
        boss.nextRoar = sim.Time + 0.3;
    }

    public override void ApplyAftermath() => sim.Grid.SetRect(sim.Course.FindPlug(data.plug).area, (byte)ChaseCellKind.Empty);
}
