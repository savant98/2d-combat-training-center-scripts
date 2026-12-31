using System;
using System.Collections.Generic;

public enum ChasePhase
{
    /// <summary>등장·포효. Player는 움직이지 못한다.</summary>
    Intro,
    Run,
    /// <summary>잡혔다. 되돌아올 자리로 돌아갈 때까지 멈춘다.</summary>
    Caught,
    /// <summary>옥상에 솟아올라 전투로 넘어간다.</summary>
    Finale,
}

/// <summary>
/// 추격전 규칙. 100Hz 고정 틱으로 Player의 실제 자리를 받아 보스·지형·장치·특수 구간을 진행한다.
/// 화면·소리·실제 피해는 다루지 않는다: 일어난 일은 Cues에 쌓고, Player에게 하는 일은 IDestroyerChaseHost에 맡긴다.
/// Unity에 기대지 않는 계산이라 편집기 밖에서도 같은 결과로 검사할 수 있다.
/// 진행도(.Progress)·지형과 장치(.Terrain)·낙석(.Rocks)·보스(.Pursuit)·닿음(.Contact)·되돌아올 자리(.Checkpoint)로 나눠 둔다.
/// </summary>
public sealed partial class DestroyerChaseSimulation
{
    public const double Tick = 0.01;
    private const uint Seed = 20261229;

    private sealed class SequenceSlot
    {
        public ChaseSequenceData data;
        public double start;
        public Func<DestroyerChaseSequence> create;
        /// <summary>시작한 적이 있다(되돌아오면 그 자리 뒤의 구간만 다시 풀린다).</summary>
        public bool used;
    }

    private readonly IDestroyerChaseHost host;
    private readonly SequenceSlot[] sequences;
    private uint random;
    private double heat;

    public DestroyerChaseSimulation(DestroyerChaseCourse course, DestroyerChaseRules rules, IDestroyerChaseHost host)
    {
        Course = course;
        Rules = rules;
        this.host = host;
        Track = new DestroyerChaseTrack(course);
        Grid = new DestroyerChaseGrid(course);
        Grid.Broken += OnCellBroken;
        Boss = new DestroyerChaseBoss(rules.bodySegments);
        crumbleTimers = new float[course.crumbles.Length];
        incidentTimers = new float[course.incidents.Length];
        leverTimers = new float[course.levers.Length];
        padsBroken = new bool[course.pads.Length];
        hooksBroken = new bool[course.hooks.Length];
        sawsBroken = new bool[course.saws.Length];
        checkpointProgress = Array.ConvertAll(course.checkpoints, checkpoint => Track.Progress(checkpoint.at));
        incidentProgress = Array.ConvertAll(course.incidents, incident => Track.Progress(incident.at));
        leverProgress = Array.ConvertAll(course.levers, lever => Track.Progress(lever.at));
        sequences = BuildSequences(course);
        Reset();
    }

    public DestroyerChaseCourse Course { get; }
    public DestroyerChaseRules Rules { get; }
    public DestroyerChaseTrack Track { get; }
    public DestroyerChaseGrid Grid { get; }
    public DestroyerChaseBoss Boss { get; }
    public ChasePlayerState Player { get; } = new ChasePlayerState();

    /// <summary>이번 틱에 일어난 일. 게임 쪽이 처리한 뒤 비운다.</summary>
    public List<ChaseCue> Cues { get; } = new List<ChaseCue>();

    public ChasePhase Phase { get; private set; }
    public double Time { get; private set; }
    public int TickCount { get; private set; }
    /// <summary>움직일 수 있게 된 뒤 지난 시간.</summary>
    public double RunTime { get; private set; }
    /// <summary>등장 연출이 지난 시간.</summary>
    public double IntroTime { get; private set; }

    public DestroyerChaseSequence Sequence { get; internal set; }
    public ChaseBeam Beam { get; internal set; }

    /// <summary>화면 진동 세기(0~1.1). 가까울수록·빠를수록·많이 부술수록 세지고, 느려져도 공회전 진동이 남는다.</summary>
    public double Shake { get; private set; }
    private double shakePulse;

    public double BattleTime { get; internal set; } = -1;
    public ChaseHitCause CatchCause { get; private set; }

    public int SequenceCount => sequences.Length;
    public ChaseSequenceData SequenceData(int index) => sequences[index].data;
    public double SequenceStart(int index) => sequences[index].start;

    private SequenceSlot[] BuildSequences(DestroyerChaseCourse course)
    {
        var list = new List<SequenceSlot>();
        void Add(ChaseSequenceData data, Func<DestroyerChaseSequence> create) =>
            list.Add(new SequenceSlot { data = data, start = Track.Progress(data.at), create = create });
        foreach (var data in course.cutoffs) Add(data, () => new ChaseCutoffSequence(this, data));
        foreach (var data in course.floorBeams) Add(data, () => new ChaseFloorBeamSequence(this, data));
        foreach (var data in course.bridgeBeams) Add(data, () => new ChaseBridgeBeamSequence(this, data));
        foreach (var data in course.wallBeams) Add(data, () => new ChaseWallBeamSequence(this, data));
        foreach (var data in course.threads) Add(data, () => new ChaseThreadSequence(this, data));
        foreach (var data in course.rams) Add(data, () => new ChaseRamSequence(this, data));
        foreach (var data in course.wallBreaches) Add(data, () => new ChaseWallBreachSequence(this, data));
        foreach (var data in course.tailDigs) Add(data, () => new ChaseTailDigSequence(this, data));
        Add(course.rooftop, () => new ChaseRooftopSequence(this, course.rooftop));
        list.Sort((a, b) => a.start.CompareTo(b.start));
        return list.ToArray();
    }

    /// <summary>처음 상태(등장 연출부터)로 되돌린다.</summary>
    public void Reset()
    {
        Phase = ChasePhase.Intro;
        Time = RunTime = IntroTime = 0;
        TickCount = 0;
        Grid.ResetToInitial();
        ResetTerrain();
        foreach (var slot in sequences) slot.used = false;
        Sequence = null;
        Beam = null;
        TurnedBack = false;
        Checkpoint = 0;
        Player.x = Course.spawn.x;
        Player.y = Course.spawn.y;
        Player.velocityY = 0;
        Player.grounded = true;
        Player.attaching = false;
        ResetTracking(0, 0);
        BestProgress = bestStallProgress = 0;
        Shake = shakePulse = heat = 0;
        BattleTime = introRoarAt = -1;
        random = Seed;
        Cues.Clear();
        Boss.Reset();
        Boss.room = Rules.room.max;
        Boss.ClearTrail(60);
        Boss.x = Course.intro.rise[0].x;
        Boss.y = Course.intro.rise[0].y;
        Boss.SetPath(DestroyerChasePath.Rounded(Course.intro.rise));
        checkpoint = null;
        checkpointPending = false;
        attempts = 0;
    }

    internal void Cue(ChaseCue cue) => Cues.Add(cue);
    internal void CueRoar(double duration, bool big = false, bool strong = false) =>
        Cues.Add(new ChaseCue { kind = ChaseCueKind.Roar, x = Boss.MouthX, y = Boss.MouthY, duration = duration, big = big, strong = strong });
    internal void CueMouth(ChaseCueKind kind) =>
        Cues.Add(new ChaseCue { kind = kind, x = Boss.MouthX, y = Boss.MouthY, angle = Boss.HeadAngle });
    internal void CueMessage(string text)
    {
        if (text != null) Cues.Add(new ChaseCue { kind = ChaseCueKind.Message, text = text });
    }
    internal void Jolt(double amount) => shakePulse = Math.Max(shakePulse, amount);

    /// <summary>0 이상 1 미만의 난수. 같은 진행은 늘 같은 결과가 되도록 따로 둔다.</summary>
    internal double NextRandom()
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return random / 4294967296.0;
    }

    internal double Pick(ChaseRange range) => DestroyerChaseMath.Lerp(range.min, range.max, NextRandom());

    /// <summary>한 틱 진행한다. 부르기 전에 Player를 채운다.</summary>
    public void Step()
    {
        Time += Tick;
        TickCount++;
        if (Phase == ChasePhase.Run) RunTime += Tick;
        if (Phase == ChasePhase.Caught)
        {
            shakePulse *= 0.97;
            Shake = shakePulse * 0.5;
            return;
        }
        UpdateProgress();
        StepTerrain();
        StepRocks();
        if (Phase == ChasePhase.Run) TryStartSequence();
        int broken = Grid.BrokenCount;
        StepBoss();
        StepContact();
        UpdateShake(Grid.BrokenCount - broken);
        if (checkpointPending) SaveCheckpoint();
    }

    private void UpdateShake(int broken)
    {
        double near = DestroyerChaseMath.Clamp01(1 - (BodyDistance - 2) / 16), fast = DestroyerChaseMath.Clamp01(Boss.speed / 22);
        heat = heat * 0.965 + Math.Min(1, broken * 0.09) * 0.12;
        double idling = 0.09 * near * DestroyerChaseMath.Clamp01(1 - Boss.speed / 3.5);
        double steady = Boss.hidden ? 0.05 : 0.07 + 0.26 * near * (0.45 + 0.55 * fast) + 0.10 * fast + idling;
        Shake = DestroyerChaseMath.Lerp(Shake, Math.Min(1.1, steady + Math.Min(0.35, heat) + shakePulse * 0.62), 0.12);
        shakePulse *= 0.955;
    }

    // ------------------------------------------------------------------ 특수 구간

    private void TryStartSequence()
    {
        if (Boss.mode == ChaseBossMode.Descend) return;
        if (Sequence != null)
        {
            // 옥상 연출만은 앞 구간이 덜 끝났어도 시작한다.
            SequenceSlot last = sequences[sequences.Length - 1];
            if (Sequence.Index == sequences.Length - 1 || Progress < last.start || last.used) return;
            bool joining = Sequence.HasJoin;
            Beam = null;
            EndSequence();
            if (!joining) Boss.path = null;
        }
        for (int i = 0; i < sequences.Length; i++)
        {
            SequenceSlot slot = sequences[i];
            if (slot.used || Progress < slot.start || Progress >= slot.start + 26) continue;
            slot.used = true;
            Sequence = slot.create();
            Sequence.Index = i;
            Boss.roarTime = -1;
            Boss.openTarget = 0;
            Cue(new ChaseCue { kind = ChaseCueKind.SequenceStarted, index = i });
            Sequence.Start();
            return;
        }
    }

    internal void EndSequence()
    {
        if (Sequence != null && Sequence.Index >= 0) Cue(new ChaseCue { kind = ChaseCueKind.SequenceEnded, index = Sequence.Index });
        Sequence = null;
        Beam = null;
        Grid.ProtectSteel = false;
        Boss.carveRadius = 0;
        Boss.look = 0;
        Boss.openTarget = 0;
        Boss.nextRoar = Math.Max(Boss.nextRoar, Time + 3.5);
    }

    internal void BeginFinale() => Phase = ChasePhase.Finale;
}
