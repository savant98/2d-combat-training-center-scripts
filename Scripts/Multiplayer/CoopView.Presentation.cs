using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

internal sealed partial class CoopView
{
    struct Sample
    {
        internal int command;
        internal Vector2 offset;
        internal float time;
    }

    readonly Queue<Sample> ahead = new();
    Vector2 lead, correction;
    Vector3 sharedCamera;
    float zoom;
    float moveSpeed, deathAt;
    int restoredLifts, lastLifts;
    bool canMove, warning, defeated, deathShown;
    DungeonPassageOverlay tunnel;
    CinematicLetterbox.Lease bars;
    string bossLabel;
    float hpSeen, shieldSeen, shakeStart, shakeDuration, shakeSize;
    int secondsSeen = -1, hitsSeen, waveSeen;
    internal string Progress { get; private set; }
    internal int Chamber { get; private set; } = -1;

    internal void Impact(FeedbackDataSO data)
    {
        if (data == null || data.shakeDuration <= 0 || data.shakeIntensity <= 0) return;
        shakeStart = Time.unscaledTime;
        shakeDuration = data.shakeDuration;
        shakeSize = Mathf.Min(.3f,data.shakeIntensity * .1f);
    }

    Vector3 Shake()
    {
        float t = Time.unscaledTime-shakeStart;
        if (t >= shakeDuration) return Vector3.zero;
        return new Vector3(Mathf.Sin(t*111), Mathf.Cos(t*83)) * (shakeSize*(1-t/shakeDuration));
    }

    void ReadHud(BinaryReader r)
    {
        var ui = UIManager.Instance;
        if (r.ReadBoolean())
        {
            if (bars == null && DungeonRulesSO.Default?.letterboxPrefab != null)
                bars = CinematicLetterbox.Acquire(DungeonRulesSO.Default.letterboxPrefab,CoopSession.Instance);
        }
        else { bars?.Dispose(); bars = null; }
        if (r.ReadBoolean())
        {
            string label = r.ReadString();
            if (label.Length > 128) throw new InvalidDataException();
            float health = Value(r), shield = Value(r);
            if (bossLabel != label)
            {
                bossLabel = label;
                ui.ShowBossHP(true);
                ui.SetRemoteBossLabel(label,shield >= 0);
                hpSeen = shieldSeen = -2;
            }
            if (hpSeen != health) ui.UpdateBossHP(hpSeen = health);
            if (shield >= 0 && shieldSeen != shield) ui.UpdateBossShield(shieldSeen = shield);
        }
        else if (bossLabel != null) { ui.ShowBossHP(false); bossLabel = null; }
        int seconds = Mathf.FloorToInt(Value(r)), hits = r.ReadInt32(), wave = r.ReadInt32();
        if (seconds == secondsSeen && hits == hitsSeen && wave == waveSeen) return;
        secondsSeen = seconds; hitsSeen = hits; waveSeen = wave;
        Progress = seconds < 0 ? null : $"WAVE {wave+1}   /   {seconds/60:00}:{seconds%60:00}   /   피격 {hits}회";
    }

    public bool InScene { get; private set; }
    public bool Defeated => defeated;
    public bool Warning => warning;
    public Vector2 DisplayPosition(int i) => positions[i] + (i == local ? lead + correction : Vector2.zero);

    // 입력 확인 전에는 표시 위치만 보간한다. 물리·공격·피격의 판정은 원격 몸체가 처리한다.
    public void Preview(CoopInput input, int command)
    {
        if (InScene || Frozen || !canMove || !active[local]) { ClearPreview(); return; }
        float dt = Mathf.Min(.033f, Time.unscaledDeltaTime);
        Vector2 offset = Vector2.right * (input.Move.x * moveSpeed * dt);
        if (input.Began(Button.Jump)) offset.y = .22f;
        if (input.Began(Button.Dash)) offset.x += input.Move.x * .36f;
        var sample = new Sample {command = command, offset = offset, time = Time.unscaledTime};
        ahead.Enqueue(sample);
        lead += offset;
        while (ahead.Count > 0 && Time.unscaledTime - ahead.Peek().time > .13f)
            lead -= ahead.Dequeue().offset;
        correction *= Mathf.Exp(-32 * dt);
    }

    void Reconcile(int ack, Vector2 point)
    {
        var previous = DisplayPosition(local);
        while (ahead.Count > 0 && ahead.Peek().command <= ack) lead -= ahead.Dequeue().offset;
        var delta = previous - (point + lead);
        correction = !snap && delta.sqrMagnitude < .25f && canMove && !InScene ? delta : Vector2.zero;
    }

    void ClearPreview()
    {
        ahead.Clear();
        lead = correction = Vector2.zero;
    }

    static float Value(BinaryReader r)
    {
        float n = r.ReadSingle();
        if (!float.IsFinite(n) || Mathf.Abs(n) > 100000) throw new InvalidDataException();
        return n;
    }

    internal void Defeat()
    {
        if (defeated) return;
        deathAt = Time.realtimeSinceStartup;
        defeated = true;
        deathShown = false;
        ClearPreview();
    }

    void ReadCamera(BinaryReader r)
    {
        int shot = r.ReadInt32();
        InScene = shot != 0;
        var session = CoopSession.Instance;
        session.ApplyShot(shot);
        bool boss = r.ReadBoolean();
        if (warning != boss)
        {
            warning = boss;
            if (boss) UIManager.Instance.ShowWarningLine(); else UIManager.Instance.HideWarningLine();
        }
        if (r.ReadBoolean()) Defeat();
        else defeated = false;
        int mask = r.ReadInt32();
        if (lastLifts != mask)
        {
            lastLifts = mask;
            session.ApplyLiftMask(mask);
        }
        ReadHud(r);
        sharedCamera = new Vector3(Value(r),Value(r),Value(r));
        zoom = Mathf.Clamp(Value(r),1f,80f);
        if (!r.ReadBoolean()) { if (tunnel != null) tunnel.Hide(); return; }
        var direction = new Vector2(Value(r),Value(r));
        float head = Value(r), tail = Value(r);
        if (tunnel == null && DungeonRulesSO.Default?.passageOverlayPrefab != null)
            tunnel = Object.Instantiate(DungeonRulesSO.Default.passageOverlayPrefab,session.OverlayParent,false)
                .GetComponent<DungeonPassageOverlay>();
        if (tunnel != null)
        {
            if (!tunnel.IsShowing || tunnel.Tunnel == null || tunnel.Tunnel.Heading != direction) tunnel.Begin(direction);
            tunnel.SetCoverage(Mathf.Clamp01(head),Mathf.Clamp01(tail));
        }
    }

    void RestorePresentation()
    {
        bars?.Dispose();
        if (bossLabel != null) UIManager.Instance.ShowBossHP(false);
        if (tunnel != null) Object.Destroy(tunnel.gameObject);
        if (warning) UIManager.Instance.HideWarningLine();
        CoopSession.Instance.ApplyLiftMask(restoredLifts);
    }
}
