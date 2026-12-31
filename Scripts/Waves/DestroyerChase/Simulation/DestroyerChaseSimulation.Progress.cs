using System;

// Player 진행도: 동선 위에서 얼마나 나아갔는지, 막혀 있는지, 머뭇거리는지, 길에서 벗어났는지.
public sealed partial class DestroyerChaseSimulation
{
    private const int HistorySize = 32, HistoryMask = 31;

    private readonly double[] checkpointProgress;
    private readonly float[] historyProgress = new float[HistorySize];
    private int historyHead;
    private double lostTime, stallProgress, bestStallProgress;

    /// <summary>Player가 동선 위에서 나아간 거리.</summary>
    public double Progress { get; private set; }
    public double BestProgress { get; private set; }
    /// <summary>되돌아 달리기 시작했다.</summary>
    public bool TurnedBack { get; internal set; }
    /// <summary>나아가지 못한 시간(발판 하나를 놓쳐 떨어진 것은 봐준다).</summary>
    public double StallTime { get; internal set; }
    /// <summary>새 자리로 나아가지 못한 시간(제자리에서 뛰어오르내리기만 해도 쌓인다).</summary>
    public double BestStallTime { get; private set; }
    /// <summary>제 빠르기에 한참 못 미치게 머뭇거린 시간.</summary>
    public double IdleTime { get; private set; }
    /// <summary>최근 1.3초 동안 실제로 나아간 빠르기.</summary>
    public double PlayerPace { get; private set; }
    public int Checkpoint { get; private set; }
    public double CheckpointProgress(int index) => checkpointProgress[index];

    /// <summary>최근 0.8초 동안 나아간 빠르기.</summary>
    internal double RecentPace => (Progress - historyProgress[(historyHead - 16) & HistoryMask]) / 0.8;

    internal bool Climbing => Track.SegmentAt(Progress).heading == ChaseHeading.Up;

    /// <summary>보통 Player가 지금 구간을 나아가는 빠르기.</summary>
    internal double PaceHere
    {
        get
        {
            ChaseHeading heading = Track.SegmentAt(Progress).heading;
            return heading == ChaseHeading.Up ? Rules.paceClimb : heading == ChaseHeading.Down ? Rules.paceDrop : Rules.paceRun;
        }
    }

    private void ResetTracking(double progress, double best)
    {
        Progress = progress;
        BestProgress = best;
        for (int i = 0; i < HistorySize; i++) historyProgress[i] = (float)progress;
        PlayerPace = 6;
        lostTime = StallTime = BestStallTime = IdleTime = 0;
        stallProgress = progress;
        bestStallProgress = best;
        MouthDistance = BodyDistance = 99;
        Gap = 20;
    }

    private void UpdateProgress()
    {
        double low = Math.Max(0, Progress - 5), high = Math.Min(Track.Route.Length, Progress + 7);
        if (!TurnedBack) high = Math.Min(high, Track.TurnBack);
        else low = Math.Max(low, Track.TurnBack);
        if (Progress < Track.TurnBack && TurnedBack)
        {
            low = Track.TurnBack;
            high = Track.TurnBack + 20;
        }
        double next = Track.Route.Project(Player.x, Player.y + 1.2, low, high, out double distance);
        // 벽 너머로 가까운 길에 옮겨 붙지 않게: 길이 바위에 가려 보이지 않으면 앞으로 나아간 것으로 치지 않는다.
        if (next > Progress && distance > 4)
        {
            ChasePoint seen = Track.Route.At(next);
            if (!Grid.Sees(Player.x, Player.y, seen.x, seen.y))
            {
                seen = Track.Route.At(Progress);
                next = Progress;
                distance = DestroyerChaseMath.Distance(Player.x, Player.y + 1.2, seen.x, seen.y);
            }
        }
        Progress = next;

        double wide = Track.SegmentAt(Progress).lostDistance;
        double limit = Sequence != null ? Rules.lostDistanceInSequence : wide > 0 ? wide : Rules.lostDistance;
        lostTime = distance > limit ? lostTime + Tick : 0;
        if (lostTime > Rules.lostTime && Phase == ChasePhase.Run) Catch(ChaseHitCause.Fall);
        if (Progress > BestProgress) BestProgress = Progress;
        UpdateStall();

        if (TickCount % 5 == 0)
        {
            historyHead = (historyHead + 1) & HistoryMask;
            historyProgress[historyHead] = (float)Progress;
            double pace = (Progress - historyProgress[(historyHead - 26) & HistoryMask]) / 1.3;
            PlayerPace = Time > 2 ? pace : 6;
        }
        IdleTime = PlayerPace < PaceHere * 0.3 ? IdleTime + Tick : 0;
        while (Checkpoint + 1 < checkpointProgress.Length && Progress >= checkpointProgress[Checkpoint + 1]
            && (Player.grounded || Progress > checkpointProgress[Checkpoint + 1] + 4))
        {
            Checkpoint++;
            checkpointPending = true;
            attempts = 0;
            Cue(new ChaseCue { kind = ChaseCueKind.CheckpointReached, index = Checkpoint });
        }
    }

    private void UpdateStall()
    {
        if (Sequence != null || Progress > stallProgress + 1.5 || Progress < stallProgress - 7)
        {
            stallProgress = Progress;
            StallTime = 0;
        }
        else if (Progress < stallProgress - 2.4)
        {
            stallProgress = Progress;
            StallTime *= 0.4;
        }
        else StallTime += Tick;

        // 기다려야 하는 연출 중에는 세지 않는다.
        if ((Sequence != null && Sequence.Index >= 0 && !Sequence.CountsStall) || BestProgress > bestStallProgress + 1.5)
        {
            bestStallProgress = BestProgress;
            BestStallTime = 0;
        }
        else BestStallTime += Tick;
    }
}
