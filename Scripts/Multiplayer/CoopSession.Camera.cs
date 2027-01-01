using System.IO;
using UnityEngine;

public sealed partial class CoopSession
{
    internal int Shot { get; private set; }
    internal bool PartyDefeat => wipe;
    internal int Ack(int i) => sequence[i];
    internal bool ShowingScene => cinema?.Visible == true;
    internal bool SharedFocus => Shot != 0 || view != null && view.InScene;
    internal bool BossFocus => room != null && room.CoopBossFocus;
    int shotSerial;
    float tail;
    FieldElevator[] lifts;
    CoopCinema cinema;
    internal int LiftMask
    {
        get
        {
            int mask = 0;
            for (int i=0;i<lifts.Length && i<32;i++)
                if (lifts[i]!=null && lifts[i].IsRevealed) mask |= 1<<i;
            return mask;
        }
    }

    void BeginCamera()
    {
        cinema = new CoopCinema(panel.cinema);
        lifts = FindObjectsByType<FieldElevator>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        System.Array.Sort(lifts,(a,b) => a.transform.position.x.CompareTo(b.transform.position.x));
    }

    void UpdateCamera()
    {
        bool scene = wipe || BossFocus || RoomTransitionManager.Instance.IsTransitioning ||
            CinematicLetterbox.Requested || CinematicSkip.Current != null ||
            (GameEventManager.Instance != null && GameEventManager.Instance.IsEventRunning) ||
            (FieldElevatorRide.Instance != null && FieldElevatorRide.Instance.IsRiding) ||
            (dungeon != null && (dungeon.IsPassing || (dungeon.Cutscenes != null && dungeon.Cutscenes.IsPlaying))) ||
            (room != null && room.WaveManager != null && room.WaveManager.IsPreparingWave);
        foreach (var lift in lifts) if (lift != null && lift.IsPlaying) scene = true;
        if (scene) tail = Now + .22f;
        if (scene || Now < tail)
        {
            if (Shot == 0) Shot = ++shotSerial;
            cinema.Render(Camera.main, Shot, serial, PublishScene);
        }
        else Shot = 0;
    }

    void PublishScene(int id,int number,byte[] bytes)
    {
        if (Hosting && Shot == id)
            Broadcast(Kind.Cinema, w => { w.Write(id); w.Write(number); w.Write(bytes); },false);
    }

    internal void WriteCamera(BinaryWriter w)
    {
        var cam = Camera.main;
        w.Write(Shot);
        w.Write(BossFocus);
        w.Write(wipe);
        w.Write(LiftMask);
        w.Write(CinematicLetterbox.Requested);
        var boss = UIManager.Instance.DisplayedBoss;
        bool show = boss != null && boss.isActiveAndEnabled && boss.Health != null && boss.Health.maxHP > 0f;
        w.Write(show);
        if (show)
        {
            w.Write(boss.DisplayName ?? "");
            w.Write(Mathf.Clamp01(boss.Health.currentHP / boss.Health.maxHP));
            var shield = boss.Health.enemyShieldSystem;
            w.Write(shield != null && shield.InitialMaximumShield > 0f ?
                Mathf.Clamp01(shield.CurrentShield / shield.InitialMaximumShield) : -1f);
        }
        var tracker = TrainingRunTracker.Instance;
        w.Write(tracker != null && tracker.IsRunActive ? tracker.CurrentTimeSeconds : -1f);
        w.Write(tracker != null ? tracker.CurrentHItCount : 0);
        w.Write(wave);
        var pos = cam != null ? cam.transform.position : Vector3.zero;
        w.Write(pos.x); w.Write(pos.y); w.Write(pos.z);
        w.Write(cam != null ? cam.orthographicSize : 6f);
        var tunnel = DungeonPassageOverlay.Current?.Tunnel;
        w.Write(tunnel != null && tunnel.isActiveAndEnabled);
        if (tunnel != null && tunnel.isActiveAndEnabled)
        {
            w.Write(tunnel.Heading.x); w.Write(tunnel.Heading.y);
            w.Write(tunnel.Head); w.Write(tunnel.Tail);
        }
    }

    internal void ApplyShot(int id) => cinema?.SetShot(id);

    internal void ApplyLiftMask(int mask)
    {
        for (int i=0;i<lifts.Length && i<32;i++)
        {
            bool shown = (mask & 1<<i) != 0;
            if (lifts[i] != null && lifts[i].IsRevealed != shown) lifts[i].ApplyRevealed(shown);
        }
    }

    internal Transform OverlayParent => panel.transform;
}
