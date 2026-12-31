using System;

// Player와 보스·레이저가 닿았는지. 보스 몸이나 레이저에 닿으면 피해가 아니라 '잡힘'이라 가까운 자리로 되돌아간다.
public sealed partial class DestroyerChaseSimulation
{
    private const double Far = 99;
    /// <summary>머리의 이 앞부분부터 끝으로 갈수록 좁아진다(0 목 ~ 1 끝).</summary>
    private const double HeadTaperStart = 0.24;
    /// <summary>이 폭보다 가늘 때는 레이저에 닿은 것으로 치지 않는다.</summary>
    private const double BeamThinWidth = 0.2;
    private const double FallLimit = -3;

    /// <summary>드릴 끝에서 Player까지.</summary>
    public double MouthDistance { get; private set; }
    /// <summary>몸 어디든 가장 가까운 곳에서 Player까지.</summary>
    public double BodyDistance { get; private set; }

    private void StepContact()
    {
        MouthDistance = BodyDistance = Far;
        if (!Boss.hidden) StepHeadContact();
        StepBodyContact();
        ChaseBeam beam = Beam;
        if (beam != null && beam.Firing && beam.width > BeamThinWidth
            && DestroyerChaseMath.SegmentDistance(Player.x, Player.y, beam.x, beam.y, beam.EndX, beam.EndY) < beam.width / 2 + Rules.playerRadius)
            Seize(ChaseHitCause.Beam);
        if (Player.y < FallLimit) Catch(ChaseHitCause.Fall);
    }

    /// <summary>드릴 모양 판정: 목 둘레에서 끝으로 좁아지고, 벌린 만큼 끝 쪽이 넓어진다.</summary>
    private void StepHeadContact()
    {
        double tipX = Boss.MouthX, tipY = Boss.MouthY, dx = tipX - Boss.x, dy = tipY - Boss.y;
        MouthDistance = DestroyerChaseMath.Distance(tipX, tipY, Player.x, Player.y);
        BodyDistance = DestroyerChaseMath.SegmentDistance(Player.x, Player.y, Boss.x, Boss.y, tipX, tipY);
        double q = DestroyerChaseMath.Clamp01(((Player.x - Boss.x) * dx + (Player.y - Boss.y) * dy) / (DestroyerChaseBoss.HeadReach * DestroyerChaseBoss.HeadReach));
        double radius = DestroyerChaseMath.Lerp(Rules.headNeckRadius, Rules.headTipRadius, DestroyerChaseMath.Clamp01((q - HeadTaperStart) / (1 - HeadTaperStart)))
            + Rules.headOpenRadius * DestroyerChaseMath.Clamp01(Boss.open) * q;
        if (DestroyerChaseMath.Distance(Boss.x + dx * q, Boss.y + dy * q, Player.x, Player.y) - radius < Rules.playerRadius) Seize(ChaseHitCause.Bite);
    }

    private void StepBodyContact()
    {
        for (int i = 0; i + 1 < Boss.NodeCount; i++)
        {
            if (Boss.NodeLayers[i] != ChaseNodeLayer.Front || Boss.NodeLayers[i + 1] != ChaseNodeLayer.Front) continue;
            double ax = Boss.NodeX[i], ay = Boss.NodeY[i];
            if (Math.Abs(ax - Player.x) > 12 || Math.Abs(ay - Player.y) > 8) continue;
            double distance = DestroyerChaseMath.SegmentDistance(Player.x, Player.y, ax, ay, Boss.NodeX[i + 1], Boss.NodeY[i + 1]);
            if (distance < BodyDistance) BodyDistance = distance;
            if (distance < Rules.bodyRadius * Boss.Segments[i].scale + Rules.playerRadius) Seize(ChaseHitCause.Body);
        }
    }

    /// <summary>체력만 주는 피해(낙석·톱날).</summary>
    private void Hurt(double damage, ChaseHitCause cause)
    {
        if (Player.attaching || Phase != ChasePhase.Run) return;
        if (host.TryHurt(damage, cause)) Jolt(0.5);
    }

    /// <summary>보스 몸이나 레이저에 닿았다. 점프대·크레인으로 날아가는 중이면 봐준다.</summary>
    private void Seize(ChaseHitCause cause)
    {
        if (!Player.attaching) Catch(cause);
    }

    /// <summary>잡혔거나 구멍에 빠졌다. 게임 쪽이 되돌아올 자리로 보낼 때까지 추격을 멈춘다.</summary>
    public void Catch(ChaseHitCause cause)
    {
        if (Phase != ChasePhase.Run || !host.TryCatch(cause)) return;
        Phase = ChasePhase.Caught;
        CatchCause = cause;
        shakePulse = 1;
    }
}
