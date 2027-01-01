using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

/// <summary>지형 변경은 신뢰 전송하고, 일시적인 전투 자세는 최신 프레임으로 대체한다.</summary>
internal sealed class CoopSnapshot
{
    readonly CoopArtSO art = Resources.Load<CoopArtSO>("Multiplayer/CoopArt");
    readonly HashSet<WaveMapCell> cells = new();
    readonly List<Renderer> renderers = new();
    readonly HashSet<int> drawn = new();
    int course = -1, wave = -1, chamber = -1, seed;
    public int Revision { get; private set; }

    public void RefreshTerrain(Room room, int index, int id)
    {
        var host = room.GetComponent<TrainingRoomHost>();
        int entry = host == null ? -1 : Array.FindIndex(TrainingCatalogSO.Load().entries, e => e?.waveData == host.Data);
        var terrain = host != null && host.Content != null ? host.Content.GetComponent<WaveCellTerrain>() : null;
        int run = host?.Dungeon?.Seed ?? 0;
        if (course == entry && wave == index && chamber == id && seed == run &&
            (terrain == null ? cells.Count == 0 : cells.SetEquals(terrain.ActiveCells))) return;
        Revision++;
        course = entry;
        wave = index;
        chamber = id;
        seed = run;
        cells.Clear();
        if (terrain != null) cells.UnionWith(terrain.ActiveCells);
    }

    public void WriteTerrain(BinaryWriter w)
    {
        w.Write(Revision); w.Write(course); w.Write(seed); w.Write(wave); w.Write(chamber);
        w.Write(cells.Count);
        foreach (var cell in cells)
        {
            w.Write((short)cell.position.x); w.Write((short)cell.position.y);
            w.Write((byte)cell.kind); w.Write((short)cell.group); w.Write((short)cell.style);
        }
    }

    public void Write(BinaryWriter w, CoopSession session, int number)
    {
        drawn.Clear();
        w.Write(number); w.Write(Revision);
        w.Write((byte)DataManager.Difficulty);
        w.Write(Time.timeScale);
        session.WriteCamera(w);
        for (int i = 0; i < 4; i++)
        {
            var p = session.bodies[i];
            bool active = p != null && p.isActiveAndEnabled;
            w.Write(active);
            if (!active) continue;
            w.Write(session.Ack(i));
            w.Write(p.AbilityManager.MoveAbility.MoveSpeed);
            w.Write(p.CanReceiveInput && !p.Motor.IsConfined && !p.AbilityManager.HitAbility.IsActive);
            w.Write(p.transform.position.x); w.Write(p.transform.position.y);
            w.Write(p.Health.currentHP); w.Write(p.Health.maxHP);
            var weapon = p.AbilityManager.AttackAbility;
            w.Write((byte)weapon.CurrentSetIndex);
            w.Write(weapon.SkillGaugeValue); w.Write(weapon.SkillGaugeMax);
        }
        for (int i = 0; i < 4; i++)
        {
            var p = session.bodies[i];
            if (p != null && p.isActiveAndEnabled) Draw(w, p, i, p.IsPerformingAttack);
        }
        if (EnemyPool.Instance != null)
            foreach (var e in EnemyPool.Instance.ActiveEnemies)
                if (e != null && e.gameObject.activeInHierarchy) Draw(w, e, -1, false);
        // 풀에 속하지 않는 장치도 전송하고, 같은 렌더러를 두 번 보내지 않는다.
        var stage = session.Stage;
        if (stage?.Room?.props != null)
        {
            foreach (var door in stage.Doors)
                if (door != null && door.isActiveAndEnabled) Draw(w, door, -1, false);
            for (int i=0; i<stage.Room.props.Length; i++)
            {
                var prop = stage.PropObject(i);
                if (prop != null && prop.activeInHierarchy && !prop.TryGetComponent<WorldEntityBase>(out _))
                    Draw(w, prop.transform, -1, false);
            }
        }
        if (WorldEntityPool.Instance != null)
            foreach (var entity in WorldEntityPool.Instance.ActiveSnapshot())
                if (entity != null && entity.gameObject.activeInHierarchy)
                    Draw(w, entity, entity.Owner is PlayerController owner ? session.Slot(owner) : -1, true);
    }

    static short Pack(float f) => (short)Mathf.Clamp(Mathf.RoundToInt(f * 100), -32768, 32767);
    static byte Angle(float f) => (byte)Mathf.RoundToInt(Mathf.Repeat(f,360) * (255f/360f));

    public static bool Weapon(Renderer r)
    {
        for (var node = r.transform; node != null; node = node.parent)
            if (node.name.Contains("Weapon") || node.name.Contains("Sword") || node.name.Contains("Hammer")
                || node.name.Contains("Railgun") || node.name.Contains("StarModel")) return true;
        return false;
    }

    void Draw(BinaryWriter w, Component root, int owner, bool attack)
    {
        root.GetComponentsInChildren(false, renderers);
        foreach (var r in renderers)
        {
            if (!r.enabled || r.forceRenderingOff || !drawn.Add(r.GetInstanceID()) || !art.Lookup(r, out ushort key)) continue;
            if (w.BaseStream.Length > 64000) return;
            var t = r.transform;
            var v = t.position;
            var rot = t.eulerAngles;
            var scale = t.lossyScale;
            var sprite = r as SpriteRenderer;
            if (sprite != null && sprite.flipX) scale.x *= -1;
            if (sprite != null && sprite.flipY) scale.y *= -1;
            w.Write(r.GetInstanceID()); w.Write(key);
            w.Write(v.x); w.Write(v.y); w.Write(Pack(v.z));
            w.Write(Angle(rot.x)); w.Write(Angle(rot.y)); w.Write(Angle(rot.z));
            w.Write(Pack(scale.x)); w.Write(Pack(scale.y)); w.Write(Pack(scale.z));
            w.Write((short)r.sortingOrder);
            w.Write(r.sortingLayerID);
            w.Write((byte)(root is PlayerController ? owner+1 : 0));
            w.Write((byte)(owner >= 0 && attack && (root is not PlayerController || Weapon(r)) ? owner + 1 : 0));
            Color32 color = sprite != null ? sprite.color : Color.white;
            w.Write(color.r); w.Write(color.g); w.Write(color.b); w.Write(color.a);
        }
    }
}
