using System.IO;
using UnityEngine;

public sealed partial class CoopSession
{
    CoopArtSO assets;
    CoopArtSO Assets => assets != null ? assets : assets = Resources.Load<CoopArtSO>("Multiplayer/CoopArt");
    bool localSound;
    int budgetFrame, sentEffects;
    bool CanRelay()
    {
        if (!Hosting || Party.Count < 2 || localSound) return false;
        if (budgetFrame != Time.frameCount) { budgetFrame = Time.frameCount; sentEffects = 0; }
        return ++sentEffects <= 32;
    }

    internal void Impact(PlayerController player, FeedbackDataSO feedback, Transform point)
    {
        int slot = Slot(player);
        if (slot < 0 || feedback == null) return;
        var position = point.TransformPoint(feedback.offset);
        if (slot == 0) Personal(feedback,position,point.rotation,false);
        else if (Party[slot] is { Connected:true } seat)
            Send(seat.Account, Kind.Impact, w => WriteEffect(w, feedback, position, point.rotation));
    }

    void Personal(FeedbackDataSO data, Vector3 position, Quaternion rotation, bool burst)
    {
        localSound = true;
        try { FeedbackPlayer.Instance?.PlayNetwork(data, position, rotation, true, burst); }
        finally { localSound = false; }
    }

    void BreakApart(PlayerController player)
    {
        var feedback = GameManager.Instance.Destruction;
        Vector3 pos = player.transform.position;
        Personal(feedback,pos,Quaternion.identity,true);
        Broadcast(Kind.Shatter,w => WriteEffect(w,feedback,pos,Quaternion.identity));
    }

    internal void WorldEffect(FeedbackDataSO data, Vector3 pos, Quaternion rotation)
    {
        if (!CanRelay() || Assets.Index(data) < 0) return;
        Broadcast(Kind.Effect, w => WriteEffect(w,data,pos,rotation),false);
    }

    internal void WorldSound(SoundOptions sound, Vector3 position)
    {
        if (!CanRelay()) return;
        int index = Assets.Index(sound.clip);
        if (index < 0) return;
        Broadcast(Kind.Sound,w =>
        {
            w.Write(index);
            WritePosition(w,position);
            w.Write(sound.volume);
            w.Write(sound.pitch);
            w.Write(sound.spatialBlend);
        },false);
    }

    void WriteEffect(BinaryWriter w, FeedbackDataSO data, Vector3 pos, Quaternion rot)
    {
        w.Write(Assets.Index(data));
        WritePosition(w,pos);
        w.Write(rot.eulerAngles.z);
    }

    static void WritePosition(BinaryWriter w,Vector3 p)
    {
        w.Write(p.x); w.Write(p.y); w.Write(p.z);
    }

    static float Number(BinaryReader r)
    {
        float n = r.ReadSingle();
        if (!float.IsFinite(n) || Mathf.Abs(n) > 100000) throw new InvalidDataException();
        return n;
    }

    void ReadEffect(Kind kind, BinaryReader r)
    {
        int index = r.ReadInt32();
        var pos = new Vector3(Number(r), Number(r), Number(r));
        if (kind == Kind.Sound)
        {
            if (index < 0 || index >= Assets.clips.Length) return;
            var sound = new SoundOptions
            {
                clip = Assets.clips[index], volume = Mathf.Clamp01(Number(r)),
                pitch = Mathf.Clamp(Number(r), .1f, 3f), spatialBlend = Mathf.Clamp01(Number(r))
            };
            SoundManager.Instance?.PlaySound(sound,pos);
            return;
        }
        if (index < 0 || index >= Assets.feedback.Length) return;
        var data = Assets.feedback[index];
        if (kind == Kind.Impact) view.Impact(data);
        var rotation = Quaternion.Euler(0,0,Number(r));
        if (kind == Kind.Effect) FeedbackPlayer.Instance?.PlayNetwork(data,pos,rotation,false,false);
        else Personal(data,pos,rotation,kind == Kind.Shatter);
    }
}
