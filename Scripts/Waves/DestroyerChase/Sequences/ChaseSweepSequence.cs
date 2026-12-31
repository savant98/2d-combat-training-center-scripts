using System;

/// <summary>
/// 훑는 레이저의 공통 진행. Player를 조준하지 않고, 정해 둔 시작점에서 끝점까지 정해 둔 빠르기로 머리를 돌리며 한 번에 훑는다.
/// Player가 앞서든 뒤처지든 빠르기는 같다. 길을 막는 상자·들보·다리·발판은 빛이 지나가며 잘려 나가고, 빛은 바깥 바위에 닿아서야 멈춘다.
/// </summary>
public abstract class ChaseSweepSequence : DestroyerChaseSequence
{
    private const double MaxLook = 1.25, LookSpeed = 4, MaxBend = 0.6;
    /// <summary>끝점에 닿은 뒤 머무는 시간.</summary>
    private const double HoldTime = 0.12;
    private const double CastStep = 0.2, CutStep = 0.7, HookReach = 0.7;

    private readonly ChaseSweepData data;
    private readonly ChaseBeam beam = new ChaseBeam();
    private bool seated, charged;
    private ChaseBeamStage stage;
    private double stageTime, swept, held;

    protected ChaseSweepSequence(DestroyerChaseSimulation simulation, ChaseSweepData data) : base(simulation) => this.data = data;

    public override bool CountsStall => true;
    /// <summary>예고선부터 빛이 꺼질 때까지.</summary>
    protected bool BeamOn => charged;

    /// <summary>쏠 자리로 다가간다. 다 왔으면 true.</summary>
    protected bool StepSeat(double x, double y)
    {
        if (!seated || boss.path == null)
        {
            seated = true;
            ScriptCurve(x, y, new ChasePoint(Math.Cos(data.facing), Math.Sin(data.facing)));
            boss.roarTime = -1;
        }
        double left = boss.PathRemaining;
        boss.openTarget = left < 3 ? 1 : 0;
        sim.Glide(Math.Min(20, 2 + left * 5), false);
        return left < 0.2;
    }

    /// <summary>제자리에 버티고 서서 입을 벌리고 있다.</summary>
    protected void Brace()
    {
        boss.Hold();
        boss.openTarget = 1;
    }

    /// <summary>쏘기 전에 시작점 쪽으로 머리를 돌려 둔다.</summary>
    protected void AimAtStart() => LookAt(data.from.x, data.from.y);

    private void LookAt(double x, double y)
    {
        double want = Clamp(DestroyerChaseMath.AngleDelta(Math.Atan2(y - boss.y, x - boss.x), boss.heading), -MaxLook, MaxLook);
        boss.look += Clamp(want - boss.look, -LookSpeed * Tick, LookSpeed * Tick);
    }

    /// <summary>예고선을 켠다.</summary>
    protected void Charge()
    {
        charged = true;
        stage = ChaseBeamStage.Warning;
        stageTime = 0;
        swept = 0;
        sim.Cue(new ChaseCue { kind = ChaseCueKind.BeamCharged, x = boss.MouthX, y = boss.MouthY, duration = sim.Rules.beamWarn });
    }

    protected void CeaseFire()
    {
        if (!charged || stage == ChaseBeamStage.Fading) return;
        stage = ChaseBeamStage.Fading;
        stageTime = 0;
        sim.Cue(new ChaseCue { kind = ChaseCueKind.BeamEnded });
    }

    /// <summary>훑는 점으로 머리를 돌리고 이번 틱의 레이저를 만든다. 끝점까지 다 훑었으면 true.</summary>
    protected bool StepSweep()
    {
        if (!charged) return true;
        DestroyerChaseRules rules = sim.Rules;
        double distance = DestroyerChaseMath.Distance(data.from.x, data.from.y, data.to.x, data.to.y);
        stageTime += Tick;
        if (stage == ChaseBeamStage.Warning && stageTime >= rules.beamWarn)
        {
            stage = ChaseBeamStage.Firing;
            stageTime = 0;
            sim.Jolt(1);
            sim.Cue(new ChaseCue { kind = ChaseCueKind.BeamFired });
        }
        else if (stage == ChaseBeamStage.Firing)
        {
            swept += data.speed * Tick;
            if (swept >= distance)
            {
                swept = distance;
                held += Tick;
            }
        }
        double k = swept / distance, x = DestroyerChaseMath.Lerp(data.from.x, data.to.x, k), y = DestroyerChaseMath.Lerp(data.from.y, data.to.y, k);
        LookAt(x, y);
        double head = boss.HeadAngle;
        beam.x = boss.x + Math.Cos(head) * DestroyerChaseBoss.BeamReach;
        beam.y = boss.y + Math.Sin(head) * DestroyerChaseBoss.BeamReach;
        beam.angle = head + Clamp(DestroyerChaseMath.AngleDelta(Math.Atan2(y - beam.y, x - beam.x), head), -MaxBend, MaxBend);
        beam.length = Cast();
        beam.stage = stage;
        beam.time = stageTime;
        beam.width = stage == ChaseBeamStage.Firing ? FiringWidth(stageTime)
            : stage == ChaseBeamStage.Fading ? rules.beamWidth * Math.Max(0, 1 - stageTime / rules.beamFade) : 0;
        sim.Beam = beam;
        if (beam.Firing)
        {
            sim.Jolt(0.42);
            if (sim.TickCount % 2 == 0) Slice();
            OnBeamHit(beam.EndX, beam.EndY, Math.Cos(beam.angle), Math.Sin(beam.angle));
            BreakHooks();
        }
        if (stage == ChaseBeamStage.Fading && stageTime >= rules.beamFade)
        {
            sim.Beam = null;
            charged = false;
        }
        return held > HoldTime;
    }

    /// <summary>빛이 바위에 닿은 자리.</summary>
    protected virtual void OnBeamHit(double x, double y, double directionX, double directionY) { }

    /// <summary>켜질 때 두 배로 부풀었다가 제 폭으로 줄어든다.</summary>
    private double FiringWidth(double time)
    {
        DestroyerChaseRules rules = sim.Rules;
        double w = rules.beamWidth;
        if (time < rules.beamGrow) return 2 * w * time / rules.beamGrow;
        return time < rules.beamGrow + rules.beamSettle ? DestroyerChaseMath.Lerp(2 * w, w, (time - rules.beamGrow) / rules.beamSettle) : w;
    }

    private double Cast()
    {
        double c = Math.Cos(beam.angle), s = Math.Sin(beam.angle), range = sim.Rules.beamRange;
        for (double r = CastStep; r < range; r += CastStep)
        {
            byte code = sim.Grid[DestroyerChaseMath.Floor(beam.x + c * r), DestroyerChaseMath.Floor(beam.y + s * r)];
            if (ChaseCell.Blocks(code) && !ChaseCell.IsCuttable(code)) return r;
        }
        return range;
    }

    /// <summary>빛이 지나가는 물건과 발판을 자른다.</summary>
    private void Slice()
    {
        double c = Math.Cos(beam.angle), s = Math.Sin(beam.angle), w = sim.Rules.beamCut;
        for (double r = 0.3; r < beam.length; r += CutStep)
        {
            double x = beam.x + c * r, y = beam.y + s * r;
            for (int j = DestroyerChaseMath.Floor(y - w); j <= DestroyerChaseMath.Floor(y + w); j++)
                for (int i = DestroyerChaseMath.Floor(x - w); i <= DestroyerChaseMath.Floor(x + w); i++)
                    if (ChaseCell.IsCuttable(sim.Grid[i, j]) && Math.Abs(-(i + 0.5 - beam.x) * s + (j + 0.5 - beam.y) * c) < w)
                        sim.Grid.Break(i, j, ChaseBreakCause.Laser);
        }
    }

    private void BreakHooks()
    {
        ChaseAnchor[] hooks = sim.Course.hooks;
        for (int i = 0; i < hooks.Length; i++)
            if (!sim.IsHookBroken(i) && DestroyerChaseMath.SegmentDistance(hooks[i].x, hooks[i].y, beam.x, beam.y, beam.EndX, beam.EndY) < HookReach)
                sim.BreakHook(i);
    }

    /// <summary>다 훑고 나면 빛이 꺼지고, 보스 길로 돌아가 다시 쫓을 준비를 한다. 돌아가기 시작하면 true.</summary>
    protected bool StepLeave()
    {
        if (charged) StepSweep();
        boss.Hold();
        boss.openTarget = Elapsed < 0.25 ? 1 : 0;
        boss.look *= 0.93;
        if (Elapsed < 0.4) return false;
        boss.look = 0;
        double position = track.LanePosition(track.Progress(data.join));
        SetJoin(MainLane, position);
        sim.PathToLane(MainLane, position);
        boss.speed = 4;
        boss.SetPace(ChasePace.Lunge, 2.2, 0);
        boss.lungeOver = 1;
        sim.CueRoar(0.7);
        return true;
    }

    /// <summary>레이저를 멈춘 뒤 Player를 쫓아 길로 돌아간다.</summary>
    protected void StepReturn()
    {
        // 발판이 다 타서 못 올라오면 바로 덮친다.
        if (sim.Phase == ChasePhase.Run && sim.BestStallTime > sim.Rules.huntBestWait && sim.MouthDistance < sim.Rules.huntDistance)
        {
            sim.BeginHunt();
            return;
        }
        if (!sim.IsInFront() && sim.TryPounce()) return;
        sim.Stalk(false);
        if (boss.PathDone) FinishToLane();
    }
}
