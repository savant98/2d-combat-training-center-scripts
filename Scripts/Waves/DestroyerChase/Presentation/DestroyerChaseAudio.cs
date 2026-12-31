using UnityEngine;

/// <summary>
/// 추격전 소리. 저장소에 이미 있는 기계음을 겹쳐 쓰는 임시 구성이다(보스 전용 소리는 따로 정한다).
/// 갈아 대는 소리와 바위 속 울림은 계속 틀어 두고 거리·빠르기에 따라 크기만 바꾼다.
/// 보스가 느려져 드릴이 헛돌 때는 빠른 회전음이 올라와, 멈춘 것이 아니라 바위에 걸려 버티는 것으로 들린다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DestroyerChaseAudio : MonoBehaviour
{
    [Header("계속 나는 소리(크기는 실행 중에 정한다)")]
    [SerializeField] private SoundOptions grindLoop;
    [SerializeField] private SoundOptions strainLoop;
    [SerializeField] private SoundOptions tunnelLoop;
    [SerializeField] private SoundOptions chargeLoop;
    [SerializeField] private SoundOptions beamLoop;

    [Header("포효(겹쳐서 함께 난다)")]
    [SerializeField] private SoundOptions[] roar;
    [SerializeField] private SoundOptions growl;
    [SerializeField] private SoundOptions lunge;
    [SerializeField] private SoundOptions bite;

    [Header("관통·붕괴")]
    [SerializeField] private SoundOptions warning;
    [SerializeField] private SoundOptions[] breach;
    [SerializeField] private SoundOptions emerge;
    [SerializeField] private SoundOptions rumble;
    [SerializeField] private SoundOptions chew;
    [SerializeField] private SoundOptions crumble;
    [SerializeField] private SoundOptions rubble;
    [SerializeField] private SoundOptions[] opened;
    [SerializeField] private SoundOptions door;
    [SerializeField] private SoundOptions lever;

    [Header("레이저")]
    [SerializeField] private SoundOptions beamFire;
    [SerializeField] private SoundOptions beamEnd;

    [Header("Player")]
    [SerializeField] private SoundOptions hurt;
    [SerializeField] private SoundOptions[] caught;

    private readonly struct Level
    {
        public readonly SoundHandle handle;
        public Level(SoundHandle handle) => this.handle = handle;
    }

    private Level grind, strain, tunnel, charge, beam;
    private float grindLevel, strainLevel, tunnelLevel, chargeLevel, beamLevel, chewWait;
    private int brokenSeen;

    private static void Play(SoundOptions sound, Vector3 at, float volume = 1f)
    {
        if (sound == null || sound.clip == null || SoundManager.Instance == null || volume <= 0.02f) return;
        if (volume >= 0.99f)
        {
            SoundManager.Instance.PlaySound(sound, at);
            return;
        }
        // 멀리서 난 소리는 같은 설정에 크기만 줄여 낸다.
        SoundManager.Instance.PlaySound(new SoundOptions
        {
            bus = sound.bus, clip = sound.clip, volume = sound.volume * volume, pitch = sound.pitch, spatialBlend = sound.spatialBlend,
            randomizePitch = sound.randomizePitch, pitchRange = sound.pitchRange, minInterval = sound.minInterval,
            maxSimultaneous = sound.maxSimultaneous, crowdedVolumeMultiplier = sound.crowdedVolumeMultiplier,
        }, at);
    }

    private static void Play(SoundOptions[] sounds, Vector3 at, float volume = 1f)
    {
        if (sounds == null) return;
        foreach (var sound in sounds) Play(sound, at, volume);
    }

    /// <summary>반복음을 켜고 목표 크기로 부드럽게 옮긴다. 0이면 줄인 뒤 끈다.</summary>
    private static void Drive(ref Level level, ref float current, SoundOptions sound, float target, float pitch, Vector3 at, float dt)
    {
        current = Mathf.MoveTowards(current, target, dt * 2.5f);
        bool playing = level.handle != null && level.handle.IsValid;
        if (current <= 0.001f)
        {
            if (playing) level.handle.Stop();
            level = default;
            return;
        }
        if (!playing)
        {
            if (sound == null || sound.clip == null || SoundManager.Instance == null) return;
            level = new Level(SoundManager.Instance.PlayLoop(sound, at));
            if (level.handle == null || !level.handle.IsValid) return;
        }
        AudioSource source = level.handle.GetSource();
        source.volume = sound.volume * current;
        source.pitch = sound.pitch * pitch;
        level.handle.SetPosition(at);
    }

    /// <summary>진행이 멈추거나 방을 나갈 때 반복음을 모두 끈다.</summary>
    public void Silence()
    {
        Stop(ref grind, ref grindLevel);
        Stop(ref strain, ref strainLevel);
        Stop(ref tunnel, ref tunnelLevel);
        Stop(ref charge, ref chargeLevel);
        Stop(ref beam, ref beamLevel);
        chewWait = 0f;
        brokenSeen = 0;
    }

    private static void Stop(ref Level level, ref float current)
    {
        if (level.handle != null && level.handle.IsValid) level.handle.Stop();
        level = default;
        current = 0f;
    }

    private void OnDisable() => Silence();

    // ------------------------------------------------------------------ 매 프레임

    public void Present(DestroyerChaseSimulation sim, ChaseBossLife life, Vector3 listener, float dt)
    {
        bool present = sim.Phase != ChasePhase.Caught && !sim.Boss.hidden;
        float near = Mathf.Clamp01(1f - ((float)sim.BodyDistance - 2f) / 22f), fast = Mathf.Clamp01((float)sim.Boss.speed / 20f);
        float grindTarget = present ? 0.22f + 0.6f * near * (0.55f + 0.45f * Mathf.Max(fast, 0.7f * life.Strain)) + 0.25f * life.Howl : 0f;
        Drive(ref grind, ref grindLevel, grindLoop, grindTarget, 0.8f + 0.28f * fast + 0.12f * life.Howl, listener, dt);
        Drive(ref strain, ref strainLevel, strainLoop, present ? Mathf.Max(life.Strain, life.Rev) * (0.2f + 0.8f * near) : 0f, 0.92f + 0.3f * life.Strain, listener, dt);
        float buried = sim.Phase == ChasePhase.Run || sim.Phase == ChasePhase.Intro ? sim.Boss.hidden ? 0.75f : 0.16f : 0f;
        Drive(ref tunnel, ref tunnelLevel, tunnelLoop, buried, 1f, listener, dt);
        Drive(ref charge, ref chargeLevel, chargeLoop, sim.Beam is { stage: ChaseBeamStage.Warning } ? 1f : 0f, 1f + 0.35f * life.Charge, listener, dt);
        Drive(ref beam, ref beamLevel, beamLoop, sim.Beam is { Firing: true } ? 1f : 0f, 1f, listener, dt);

        // 지형을 씹는 소리: 부서진 칸이 늘었을 때만, 짧은 간격을 두고 가까운 만큼 크게.
        chewWait -= dt;
        int broken = sim.Grid.BrokenCount;
        if (broken < brokenSeen) brokenSeen = broken;
        if (broken - brokenSeen < 2 || chewWait > 0f) return;
        brokenSeen = broken;
        chewWait = 0.13f;
        Play(chew, listener, 0.25f + 0.75f * near);
    }

    public void Handle(in ChaseCue cue, DestroyerChaseSimulation sim, Vector3 listener)
    {
        float near = Mathf.Clamp01(1.1f - Vector2.Distance(new Vector2((float)cue.x, (float)cue.y), new Vector2((float)sim.Player.x, (float)sim.Player.y)) / 34f);
        switch (cue.kind)
        {
            case ChaseCueKind.Roar: Play(roar, listener, cue.big ? 1f : cue.strong ? 0.85f : Mathf.Lerp(0.35f, 0.65f, near)); break;
            case ChaseCueKind.Lunge: Play(lunge, listener, near); break;
            case ChaseCueKind.Bite: Play(bite, listener); break;
            case ChaseCueKind.BreachWarning: case ChaseCueKind.WallWarning: case ChaseCueKind.RamWarning: case ChaseCueKind.SurgeWarning: case ChaseCueKind.DigWarning:
                Play(warning, listener);
                break;
            case ChaseCueKind.Breach: Play(breach, listener); break;
            case ChaseCueKind.Ram: Play(lunge, listener); break;
            case ChaseCueKind.Emerged: Play(emerge, listener); break;
            case ChaseCueKind.Rumble: case ChaseCueKind.IncidentWarned: Play(rumble, listener); break;
            case ChaseCueKind.BeamFired: Play(beamFire, listener); break;
            case ChaseCueKind.BeamEnded: Play(beamEnd, listener); break;
            case ChaseCueKind.CrumbleStarted: Play(crumble, listener); break;
            case ChaseCueKind.IncidentDone:
                Play(sim.Course.incidents[cue.index].kind == ChaseIncidentKind.Door ? door : rubble, listener);
                break;
            // 순차 낙석: 떨어져 나오는 소리는 작게, 바닥에 닿는 소리는 크기와 거리만큼.
            case ChaseCueKind.RockWarned: Play(crumble, listener, cue.big ? 1f : 0.7f * near); break;
            case ChaseCueKind.PieceLoosened: Play(crumble, listener, 0.45f * near); break;
            case ChaseCueKind.PieceCrumbled: Play(rubble, listener, 0.4f * near); break;
            case ChaseCueKind.RockShattered: Play(rubble, listener, 0.8f * near); break;
            case ChaseCueKind.RockPiled: Play(opened, listener, near); break;
            case ChaseCueKind.DeviceBroken: Play(rubble, listener, near); break;
            case ChaseCueKind.LeverPulled: Play(lever, listener); break;
            case ChaseCueKind.GateOpened: Play(door, listener); break;
            case ChaseCueKind.PlugOpened: case ChaseCueKind.TowerBroken: Play(opened, listener); break;
        }
    }

    /// <summary>멈춰 있는 보스가 낮게 으르렁거린다.</summary>
    public void Growl(float amount, Vector3 listener) => Play(growl, listener, Mathf.Clamp01(0.35f + 0.65f * amount));

    public void PlayerHurt(Vector3 at) => Play(hurt, at);

    public void PlayerCaught(Vector3 at) => Play(caught, at);
}
