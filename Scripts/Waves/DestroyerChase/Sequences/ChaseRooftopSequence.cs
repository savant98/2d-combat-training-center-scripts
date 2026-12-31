using System;

/// <summary>
/// 옥상: Player가 문으로 빠져나가면 옥탑을 부수고 밤하늘로 솟아올라 포효한다 → 전투 진입.
/// 단계: 0 계단실에서 멈칫거림, 1 솟아오름, 2 포효.
/// </summary>
public sealed class ChaseRooftopSequence : DestroyerChaseSequence
{
    private const double RoarTime = 1.65, BattleDelay = 1.0;
    /// <summary>이 x까지는 벽 속으로 나온다.</summary>
    private const double WallX = 7;

    private readonly ChaseRooftopData data;
    private bool burst;

    public ChaseRooftopSequence(DestroyerChaseSimulation simulation, ChaseRooftopData data) : base(simulation) => this.data = data;

    public override bool Braced => Stage == 2;
    public override void Start() { }

    public override void Step()
    {
        if (Stage == 0) StepWaiting();
        else if (Stage == 1) StepRise();
        else StepRoar();
    }

    private void StepWaiting()
    {
        if (boss.hidden || boss.mode != ChaseBossMode.Lane)
        {
            // 아직 길에 돌아오지 못했다: 왼쪽 벽에서 마저 나온다.
            if (boss.hidden || boss.path == null) EmergeAlong(data.emerge);
            if (boss.x < WallX)
            {
                boss.openTarget = 0;
                sim.Glide(15, true);
            }
            else sim.Stalk(false);
            if (boss.PathDone) sim.JoinLane(boss.joinLane, boss.joinPosition);
            if (player.x < data.triggerX) return;
        }
        else
        {
            DestroyerChasePath lane = track.Lane(MainLane);
            double limit = lane.Project(data.waitPoint.x, data.waitPoint.y, track.LanePosition(track.Progress(data.waitFrom)), lane.Length);
            sim.CreepAlongLane(boss.lanePosition < limit ? 4 : 1);
        }
        boss.openTarget = 0;
        sim.Jolt(0.18);
        if (player.x < data.triggerX) return;

        Enter(1);
        sim.BeginFinale();
        double front = player.x - data.standDistance;
        Script(DestroyerChasePath.Rounded(new[]
        {
            new ChasePoint(boss.x, boss.y), data.rise, new ChasePoint(Math.Max(data.crestMinX, front - 6), data.crestY), new ChasePoint(front + 1.5, data.standY),
        }, 5, boss.heading));
        sim.CueMessage(string.Empty);
    }

    private void StepRise()
    {
        double left = boss.PathRemaining;
        boss.openTarget = left < 3 ? 1 : 0;
        sim.Follow(Math.Min(21, 2.5 + left * 3.2), false);
        if (!burst && boss.y > data.burstY)
        {
            burst = true;
            ChaseRect tower = data.tower;
            CueBurst(ChaseAxis.Horizontal, tower.Right - 1, tower.y, tower.Top - 1, 1);
            sim.Grid.BreakRect(tower, ChaseBreakCause.Boss);
            sim.Cue(new ChaseCue { kind = ChaseCueKind.TowerBroken, area = tower });
        }
        if (left >= 0.25) return;
        Enter(2);
        sim.CueRoar(RoarTime, big: true);
    }

    private void StepRoar()
    {
        boss.speed = 0;
        double want = DestroyerChaseMath.AngleDelta(Math.Atan2(player.y + 1 - boss.y, player.x - boss.x), boss.heading);
        boss.look = Clamp(want, -0.6, 0.6) * DestroyerChaseMath.Smooth(Elapsed / 0.4);
        boss.openTarget = Elapsed < 1.7 ? 1 : 0;
        if (Elapsed < 1.6) sim.Jolt(0.8);
        if (!(Elapsed > BattleDelay) || sim.BattleTime >= 0) return;
        sim.BattleTime = sim.Time;
        sim.Cue(new ChaseCue { kind = ChaseCueKind.BattleReady });
    }
}
