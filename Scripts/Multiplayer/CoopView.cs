using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Unity.Cinemachine;
using Object = UnityEngine.Object;

/// <summary>게스트 전용 표시. 훈련 진행·AI·판정·보상은 로컬에서 실행하지 않는다.</summary>
internal sealed partial class CoopView : IDisposable
{
    sealed class Part
    {
        public Renderer renderer;
        public ushort key;
        public int seen;
        public int owner;
        public Vector3 target;
    }
    readonly Dictionary<int, Part> parts = new();
    readonly List<int> expired = new();
    readonly MaterialPropertyBlock block = new();
    readonly CoopArtSO art = Resources.Load<CoopArtSO>("Multiplayer/CoopArt");
    readonly GameObject root = new("CoopWorld");
    readonly PlayerController player;
    readonly TrainingRoomHost host;
    readonly Camera camera;
    readonly CinemachineBrain brain;
    readonly int local;
    readonly float lens;
    readonly Vector3 original;
    readonly bool brainEnabled;
    public readonly Vector2[] positions = new Vector2[4];
    public readonly bool[] active = new bool[4];
    public GameDifficulty Difficulty { get; private set; }
    internal bool InTraining => course >= 0;
    public bool Frozen { get; private set; }
    public Vector2 Position => DisplayPosition(local);
    int course = -1, revision = -1, lastNumber, seed;
    bool snap = true;
    int shownSet = -1;

    public CoopView(int slot)
    {
        local = slot;
        restoredLifts = lastLifts = CoopSession.Instance.LiftMask;
        host = Object.FindFirstObjectByType<TrainingRoomHost>(FindObjectsInactive.Include);
        player = GameManager.Instance.Player;
        player.ResetCombatState();
        player.gameObject.SetActive(false);
        camera = Camera.main;
        brain = camera.GetComponent<CinemachineBrain>();
        brainEnabled = brain.enabled;
        brain.enabled = false;
        original = camera.transform.position;
        lens = camera.orthographicSize;
        UIManager.Instance.PushGameplayBlock();
    }

    public void Terrain(BinaryReader r)
    {
        int next = r.ReadInt32(), entry = r.ReadInt32(), run = r.ReadInt32(), wave = r.ReadInt32();
        int chamber = r.ReadInt32();
        int count = r.ReadInt32();
        if (count < 0 || count > 24000 || entry < -1 || entry >= TrainingCatalogSO.Load().Count) throw new InvalidDataException();
        if (entry >= 0)
        {
            var data = TrainingCatalogSO.Load().GetEntry(entry).waveData;
            if (data == null || wave >= data.waves.Length || wave < -1) throw new InvalidDataException();
            if (course != entry || seed != run)
            {
                GameManager.Instance.LobbyRoom.ContentRoot.SetActive(false);
                host.ReplicaSeed = run;
                try { host.Load(data); }
                finally { host.ReplicaSeed = 0; }
                host.Content.gameObject.SetActive(true);
                host.Content.roomCamera.enabled = false;
            }
            var terrain = host.Content.GetComponent<WaveCellTerrain>();
            if (terrain != null)
            {
                var cells = new WaveMapCell[count];
                for (int i = 0; i < count; i++)
                {
                    var cell = new WaveMapCell
                    {
                        position = new Vector2Int(r.ReadInt16(), r.ReadInt16()), kind = (WaveCellKind)r.ReadByte(),
                        group = r.ReadInt16(), style = r.ReadInt16()
                    };
                    if ((int)cell.kind > 1) throw new InvalidDataException();
                    cells[i] = cell;
                }
                host.Content.waves.currentWaveIndex = Mathf.Max(0,wave);
                terrain.ShowRoom(cells, Position - (Vector2)host.Content.spawnRoot.position);
                terrain.ApplyBackground();
                if (chamber >= 0 && wave >= 0 && host.Dungeon?.FloorFor(wave)?.Room(chamber) is DungeonRoomData target)
                    host.Content.waves.GetComponent<DungeonManager>()?.Stage?.ApplyBackdrop(target);
            }
        }
        else if (course >= 0)
        {
            host.Content.gameObject.SetActive(false);
            GameManager.Instance.LobbyRoom.ContentRoot.SetActive(true);
        }
        Chamber = chamber;
        course = entry;
        seed = run;
        ClearPreview();
        revision = next;
        snap = true;
    }

    public void Read(BinaryReader r)
    {
        int number = r.ReadInt32();
        if (number <= lastNumber || r.ReadInt32() != revision) return;
        lastNumber = number;
        Difficulty = DifficultyRules.Normalize((GameDifficulty)r.ReadByte());
        Frozen = Value(r) <= 0;
        ReadCamera(r);
        for (int i = 0; i < 4; i++)
        {
            active[i] = r.ReadBoolean();
            if (!active[i]) continue;
            int ack = r.ReadInt32();
            float speed = Value(r);
            bool control = r.ReadBoolean();
            Vector2 point = new Vector2(Value(r),Value(r));
            if (i == local)
            {
                canMove = control;
                moveSpeed = Mathf.Clamp(speed,0,14);
                Reconcile(ack,point);
            }
            positions[i] = point;
            if (!float.IsFinite(positions[i].x) || !float.IsFinite(positions[i].y)) throw new InvalidDataException();
            float hp = r.ReadSingle(), max = r.ReadSingle();
            int index = r.ReadByte();
            float gauge = r.ReadSingle(), capacity = r.ReadSingle();
            if (i == local)
            {
                UIManager.Instance.UpdateHP(hp, max);
                var set = player.AbilityManager.AttackAbility.GetWeaponSet(index);
                if (set != null && capacity > 0f)
                {
                    if (shownSet != index) UIManager.Instance.StartWeaponSwap(set, gauge);
                    shownSet = index;
                    UIManager.Instance.UpdateSkillGauge(gauge, capacity, set);
                }
            }
        }
        while (r.BaseStream.Position < r.BaseStream.Length)
        {
            int id = r.ReadInt32();
            ushort key = r.ReadUInt16();
            if (key >= art.sources.Length) throw new InvalidDataException();
            var target = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadInt16() * .01f);
            if (!float.IsFinite(target.x) || !float.IsFinite(target.y)) throw new InvalidDataException();
            var rotation = Quaternion.Euler(r.ReadByte()*360f/255, r.ReadByte()*360f/255, r.ReadByte()*360f/255);
            var scale = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * .01f;
            int order = r.ReadInt16(), layer = r.ReadInt32(), body = r.ReadByte()-1, owner = r.ReadByte()-1;
            var tint = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
            if (!parts.TryGetValue(id, out var part) || part.key != key)
            {
                if (part != null) Object.Destroy(part.renderer.gameObject);
                var source = art.sources[key];
                if (source == null) continue;
                var go = new GameObject(source.name);
                go.transform.SetParent(root.transform);
                Renderer copy;
                if (source is SpriteRenderer s)
                {
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = s.sprite;
                    copy = sr;
                }
                else
                {
                    go.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
                    copy = go.AddComponent<MeshRenderer>();
                }
                copy.sharedMaterial = source.sharedMaterial;
                copy.sortingLayerID = source.sortingLayerID;
                copy.renderingLayerMask = source.renderingLayerMask;
                go.transform.position = target;
                parts[id] = part = new Part { renderer = copy, key = key };
            }
            part.seen = number;
            part.owner = body;
            part.target = target;
            var display = part.renderer;
            display.transform.rotation = rotation;
            display.transform.localScale = scale;
            display.sortingLayerID = layer;
            display.sortingOrder = order;
            if (display is SpriteRenderer sprite) sprite.color = tint;
            float alpha = owner >= 0 && owner != local ? CoopPanel.Opacity : 1f;
            display.enabled = alpha > 0;
            block.SetFloat("_Alpha", alpha);
            display.SetPropertyBlock(block);
        }
        expired.Clear();
        foreach (var pair in parts)
            if (pair.Value.seen != number) { Object.Destroy(pair.Value.renderer.gameObject); expired.Add(pair.Key); }
        foreach (int id in expired) parts.Remove(id);
    }

    public void Present()
    {
        if (GameTimeController.Instance != null && GameTimeController.Instance.IsHitStopActive) return;
        float t = snap ? 1 : 1 - Mathf.Exp(-55*Time.unscaledDeltaTime);
        foreach (var part in parts.Values)
        {
            var tr = part.renderer.transform;
            var goal = part.owner == local ? part.target + (Vector3)(lead + correction) : part.target;
            tr.position = part.owner == local || (tr.position-goal).sqrMagnitude > 36 ? goal : Vector3.Lerp(tr.position,goal,t);
        }
        int subject = active[local] ? local : Array.IndexOf(active,true);
        if (defeated && !deathShown && Time.realtimeSinceStartup - deathAt >= 2.3f)
        {
            deathShown = true;
            UIManager.Instance.StartWireframeEffect(3f, Color.red, 2f);
        }
        if (subject < 0 && !InScene) return;
        var position = subject < 0 ? Vector2.zero : DisplayPosition(subject);
        camera.orthographicSize = Mathf.Lerp(camera.orthographicSize,zoom,t);
        var goalCamera = InScene || !active[local] ? sharedCamera : new Vector3(position.x,position.y+1,original.z);
        camera.transform.position = Vector3.Lerp(camera.transform.position, goalCamera,t) + (InScene ? Vector3.zero : Shake());
        snap = false;
    }

    public void Dispose()
    {
        RestorePresentation();
        Object.Destroy(root);
        if (host != null && host.Content != null) host.Content.gameObject.SetActive(false);
        GameManager.Instance.LobbyRoom.ContentRoot.SetActive(true);
        player.gameObject.SetActive(true);
        UIManager.Instance.UpdateHP(player.Health.currentHP, player.Health.maxHP);
        var attack = player.AbilityManager.AttackAbility;
        UIManager.Instance.StartWeaponSwap(attack.GetWeaponSet(attack.CurrentSetIndex),attack.SkillGaugeValue);
        UIManager.Instance.PopGameplayBlock();
        camera.transform.position = original;
        camera.orthographicSize = lens;
        brain.enabled = brainEnabled;
    }
}
