using System;

// 되돌아올 자리: 지날 때의 지형을 기억해 두었다가, 잡히면 그때의 지형으로 되돌리고 보스를 충분히 뒤에 다시 놓는다.
public sealed partial class DestroyerChaseSimulation
{
    private const double BodyCheck = ChasePlayerState.Half - 0.015;
    private const double RestoreTravel = 500, RestoreTrailStep = 0.35, RestoreTrailExtra = 8;
    private const int RestoreExtraSteps = 16;
    private const double RestoreRoarWait = 9;
    /// <summary>드릴 끝에서 이만큼 뒤까지는 머리로 보고 더 멀리 떼어 놓는다.</summary>
    private const double HeadPart = 6;

    private sealed class CheckpointState
    {
        public int index, tickCount;
        public double time, best;
        public byte[] cells;
        public float[] crumbles, incidents, levers;
        public bool[] pads, hooks, saws;
        public uint random;
    }

    private CheckpointState checkpoint;
    private bool checkpointPending;
    /// <summary>같은 자리에서 몇 번째 다시 하는지. 보스의 완급이 매번 달라진다.</summary>
    private int attempts;

    private void SaveCheckpoint()
    {
        checkpointPending = false;
        checkpoint = new CheckpointState
        {
            index = Checkpoint,
            tickCount = TickCount,
            time = Time,
            best = BestProgress,
            cells = Grid.Snapshot(),
            crumbles = (float[])crumbleTimers.Clone(),
            incidents = (float[])incidentTimers.Clone(),
            levers = (float[])leverTimers.Clone(),
            pads = (bool[])padsBroken.Clone(),
            hooks = (bool[])hooksBroken.Clone(),
            saws = (bool[])sawsBroken.Clone(),
            random = random,
        };
    }

    /// <summary>마지막으로 지난 되돌아올 자리로 되돌린다. Player가 설 자리(몸 중심)는 Player.x·y에 적힌다.</summary>
    public void RestoreCheckpoint()
    {
        checkpointPending = false;
        if (checkpoint == null || checkpoint.index == 0)
        {
            Reset();
            return;
        }
        CheckpointState saved = checkpoint;
        Checkpoint = saved.index;
        Grid.ProtectSteel = false;
        Grid.Restore(saved.cells);
        Array.Copy(saved.crumbles, crumbleTimers, crumbleTimers.Length);
        Array.Copy(saved.incidents, incidentTimers, incidentTimers.Length);
        Array.Copy(saved.levers, leverTimers, leverTimers.Length);
        Array.Copy(saved.pads, padsBroken, padsBroken.Length);
        Array.Copy(saved.hooks, hooksBroken, hooksBroken.Length);
        Array.Copy(saved.saws, sawsBroken, sawsBroken.Length);
        Time = saved.time;
        TickCount = saved.tickCount;
        PlaceAtCheckpoint(saved.best, saved.random);
    }

    /// <summary>시험용: 앞에서 부서졌을 문·벽·바닥·굴을 이미 열어 둔 채 index번째 자리에서 시작한다.</summary>
    public void StartAtCheckpoint(int index)
    {
        Reset();
        index = Math.Min(index, checkpointProgress.Length - 1);
        if (index <= 0) return;
        while (Phase == ChasePhase.Intro) Step();
        double start = checkpointProgress[index];
        foreach (var slot in sequences)
            if (slot.start < start) slot.create().ApplyAftermath();
        for (int i = 0; i < incidentTimers.Length; i++)
        {
            if (incidentProgress[i] >= start) continue;
            ChaseIncident incident = Course.incidents[i];
            incidentTimers[i] = -1;
            Grid.SetRect(incident.area, (byte)ChaseCellKind.Empty);
            if (incident.kind == ChaseIncidentKind.Fall)
                Grid.SetRect(new ChaseRect(incident.area.x, incident.landing, incident.area.width, incident.area.height), DestroyerChaseGrid.Rubble);
        }
        for (int i = 0; i < leverTimers.Length; i++)
        {
            if (leverProgress[i] >= start) continue;
            leverTimers[i] = 1;
            Grid.SetRect(Course.levers[i].gate, (byte)ChaseCellKind.Empty);
        }
        Checkpoint = index;
        BestProgress = start;
        SaveCheckpoint();
        PlaceAtCheckpoint(start, random);
    }

    private void PlaceAtCheckpoint(double best, uint savedRandom)
    {
        ChaseCheckpoint place = Course.checkpoints[Checkpoint];
        double start = checkpointProgress[Checkpoint];
        Phase = ChasePhase.Run;
        Sequence = null;
        Beam = null;
        BattleTime = -1;
        TurnedBack = start >= Track.TurnBack;
        ResetRocks();
        // 이 자리 뒤의 구간과, 이 자리에서 다시 시작하기로 정한 구간만 다시 풀린다.
        foreach (var slot in sequences) slot.used = slot.start < start && slot.data.id != place.sequence;
        for (int i = 0; i < incidentTimers.Length; i++)
            if (incidentProgress[i] > start) incidentTimers[i] = 0;

        Player.x = place.feet.x;
        Player.y = place.feet.y + ChasePlayerState.Half;
        Player.velocityY = 0;
        Player.grounded = true;
        Player.attaching = false;
        for (int i = 0; i < 40 && Grid.BlocksBody(Player.x, Player.y, BodyCheck); i++) Player.y += 0.1;
        ResetTracking(start, Math.Max(best, start));
        Shake = 0.1;
        shakePulse = heat = 0;
        attempts++;
        random = unchecked(savedRandom ^ (uint)((ulong)attempts * 2654435761UL));
        if (random == 0) random = 1;
        Cues.Clear();
        PlaceBossBehind(start, string.IsNullOrEmpty(place.sequence));
    }

    /// <summary>보스를 길로 한참 뒤에 놓고 포효부터 시킨다. 특수 구간부터 다시 시작하는 자리면 바위 속에 숨겨 둔다.</summary>
    private void PlaceBossBehind(double start, bool visible)
    {
        int index = Track.LaneIndex(start);
        DestroyerChasePath lane = Track.Lane(index);
        double position = Track.LanePosition(start) - Rules.restoreGap;
        for (int n = 0; n < RestoreExtraSteps && position > 2 && !IsClearOfPlayer(lane, position); n++) position -= 1;
        position = Math.Max(1, position);

        Boss.Reset();
        Boss.room = Rules.room.max;
        Boss.lungeFrom = Rules.farDistance.min;
        Boss.graceUntil = Time + Rules.restoreGrace;
        Boss.nextRoar = Time + RestoreRoarWait;
        Boss.SetPace(ChasePace.Creep, 0, Rules.roarSlow + Rules.roarOpen);
        ChasePoint head = lane.At(position), direction = lane.Direction(position);
        Boss.ClearTrail(RestoreTravel);
        Boss.x = head.x;
        Boss.y = head.y;
        Boss.heading = Math.Atan2(direction.y, direction.x);
        Boss.lane = index;
        Boss.lanePosition = position;
        if (visible)
        {
            Boss.mode = ChaseBossMode.Lane;
            Boss.hidden = false;
            Boss.roarTime = 0;
            for (double d = Boss.TotalLength + RestoreTrailExtra; d >= 0; d -= RestoreTrailStep)
            {
                if (position - d < 0) continue;
                ChasePoint p = lane.At(position - d);
                Boss.AddTrail(p.x, p.y, Boss.Travel - d, Boss.TrailCount == 0 ? ChaseNodeLayer.Hidden : ChaseNodeLayer.Front);
            }
        }
        else
        {
            Boss.mode = ChaseBossMode.Scripted;
            Boss.hidden = true;
            Boss.roarTime = -1;
        }
        Boss.Layout();
    }

    /// <summary>통로가 접혀 있어도 머리와 몸통이 Player와 직선으로 충분히 떨어지는지.</summary>
    private bool IsClearOfPlayer(DestroyerChasePath lane, double position)
    {
        for (double w = -DestroyerChaseBoss.HeadReach; w < Boss.TotalLength; w += 1)
        {
            if (position - w < 0) break;
            ChasePoint p = lane.At(position - w);
            if (DestroyerChaseMath.Distance(p.x, p.y, Player.x, Player.y) < (w < HeadPart ? Rules.restoreClear : Rules.restoreSide)) return false;
        }
        return true;
    }
}
