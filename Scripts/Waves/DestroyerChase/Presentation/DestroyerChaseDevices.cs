using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 길에 놓인 장치를 규칙에 맞춰 거두고 다시 놓는다. 점프대와 크레인은 규칙이 부서졌다고 할 때,
/// 견인 광선과 컨베이어는 받치던 칸이 하나라도 부서졌을 때 사라진다. 지형이 되돌아올 자리의 상태로 돌아가면 다시 놓는다.
/// 자리와 설정은 웨이브 데이터의 배치를 그대로 쓴다.
/// </summary>
public sealed class DestroyerChaseDevices
{
    private const int SupportDepth = 3;
    /// <summary>웨이브 배치와 코스의 장치 자리를 짝지을 때 허용하는 거리.</summary>
    private const double MatchDistance = 1;

    private enum Kind { Pad, Hook, Supported }

    private sealed class Device
    {
        public WaveSpawnInfo info;
        public WorldEntityBase prefab;
        public Kind kind;
        /// <summary>코스 쪽 번호(점프대·크레인).</summary>
        public int index;
        public Vector2 center;
        /// <summary>장치 너비만큼 아래에서 받치는 칸(견인 광선·컨베이어).</summary>
        public Vector2Int[] supports = Array.Empty<Vector2Int>();
        public bool broken;
        /// <summary>다시 놓은 개체. 웨이브 쪽 목록에 없으므로 여기서 거둔다.</summary>
        public WorldEntityBase replacement;
    }

    private readonly WaveManager waves;
    private readonly Transform room;
    private readonly DestroyerChaseSimulation sim;
    private readonly DestroyerChaseEffects effects;
    private readonly List<Device> devices = new();

    public DestroyerChaseDevices(WaveManager waves, Transform room, DestroyerChaseSimulation simulation, DestroyerChaseEffects effects)
    {
        this.waves = waves;
        this.room = room;
        sim = simulation;
        this.effects = effects;
    }

    public int Count => devices.Count;
    public int BrokenCount
    {
        get
        {
            int count = 0;
            foreach (var device in devices) if (device.broken) count++;
            return count;
        }
    }

    public void Begin(Wave wave)
    {
        Clear();
        foreach (var info in wave.spawnObjects ?? Array.Empty<WaveSpawnInfo>())
        {
            if (info.prefab == null || !info.prefab.TryGetComponent(out WorldEntityBase prefab)) continue;
            var device = new Device { info = info, prefab = prefab, center = info.spawnPosition };
            if (info.prefab.TryGetComponent(out WaveJumpPad _)) Match(device, Kind.Pad, sim.Course.pads, 0.5);
            else if (info.prefab.TryGetComponent(out PropCraneAnchor _)) Match(device, Kind.Hook, sim.Course.hooks, -PropCraneAnchor.RingCenterY);
            else FindSupports(device);
            devices.Add(device);
        }
    }

    private static void Match(Device device, Kind kind, ChaseAnchor[] anchors, double rise)
    {
        device.kind = kind;
        device.index = -1;
        double best = MatchDistance;
        for (int i = 0; i < anchors.Length; i++)
        {
            double distance = DestroyerChaseMath.Distance(anchors[i].x, anchors[i].y + rise, device.info.spawnPosition.x, device.info.spawnPosition.y);
            if (distance >= best) continue;
            best = distance;
            device.index = i;
        }
        if (device.index < 0) Debug.LogWarning($"추격전 코스에 없는 장치가 배치돼 있습니다: {device.info.prefab.name} {device.info.spawnPosition}");
    }

    private void FindSupports(Device device)
    {
        RectInt cells = Footprint(device.info);
        device.kind = Kind.Supported;
        device.center = cells.center;
        device.supports = new Vector2Int[cells.width];
        for (int i = 0; i < device.supports.Length; i++)
        {
            int x = cells.xMin + i, y = cells.yMin;
            for (int depth = 0; depth < SupportDepth && !ChaseCell.Blocks(sim.Grid.Initial(x, y)); depth++) y--;
            device.supports[i] = new Vector2Int(x, y);
        }
    }

    // 컨베이어는 길이 설정만큼 오른쪽으로 늘어난다.
    private static RectInt Footprint(WaveSpawnInfo info)
    {
        RectInt cells = DungeonSpawnBlockers.FootprintCells(info.spawnPosition, DungeonSpawnBlockers.Footprint(info.prefab, info.rotationSteps, Vector2Int.one));
        if (info.prefab.TryGetComponent(out IWaveDeviceSettings settings))
            foreach (var parameter in settings.Parameters)
                if (parameter.Key == PropConveyor.LengthKey) cells.width = Mathf.RoundToInt(WaveDeviceSettings.Value(info.deviceSettings, parameter));
        return cells;
    }

    private bool IsGone(Device device)
    {
        if (device.kind == Kind.Pad) return device.index >= 0 && sim.IsPadBroken(device.index);
        if (device.kind == Kind.Hook) return device.index >= 0 && sim.IsHookBroken(device.index);
        foreach (var cell in device.supports)
            if (sim.Grid[cell.x, cell.y] != sim.Grid.Initial(cell.x, cell.y)) return true;
        return false;
    }

    /// <summary>부서진 장치를 거둔다.</summary>
    public void Step()
    {
        foreach (var device in devices)
        {
            if (device.broken || !IsGone(device)) continue;
            WorldEntityBase entity = Placed(device);
            if (entity == null) continue;
            device.broken = true;
            device.replacement = null;
            // 부서진 것이므로 환경 장치의 접히는 퇴장 연출 없이 바로 거둔다.
            if (entity is WaveEnvironmentDevice) WorldEntityPool.Instance.Return(entity.poolPrefab, entity);
            else entity.ForceReturnToPool();
            // 점프대와 크레인은 규칙이 보낸 신호로 효과가 이미 나왔다.
            if (device.kind == Kind.Supported) effects.DeviceBroken(device.center);
        }
    }

    /// <summary>지형을 되돌린 뒤: 되돌아올 자리의 상태에서 멀쩡해야 할 장치를 다시 놓는다.</summary>
    public void Restore()
    {
        foreach (var device in devices)
        {
            if (!device.broken || IsGone(device)) continue;
            device.broken = false;
            device.replacement = WorldEntityPool.Instance.Spawn(device.prefab, room.TransformPoint(device.info.spawnPosition), device.info.Rotation);
            WaveDeviceSettings.Apply(device.replacement.gameObject, device.info.deviceSettings);
        }
    }

    /// <summary>웨이브가 끝나거나 다시 시작할 때. 웨이브가 놓은 장치는 웨이브가 거둔다.</summary>
    public void Clear()
    {
        if (WorldEntityPool.Instance != null)
            foreach (var device in devices)
                if (device.replacement != null && device.replacement.gameObject.activeInHierarchy) device.replacement.ForceReturnToPool();
        devices.Clear();
    }

    private WorldEntityBase Placed(Device device)
    {
        if (device.replacement != null) return device.replacement;
        Vector3 at = room.TransformPoint(device.info.spawnPosition);
        foreach (var entity in waves.WorldEntities)
            if (entity != null && entity.gameObject.activeInHierarchy && entity.poolPrefab == device.prefab && (entity.transform.position - at).sqrMagnitude < 0.01f)
                return entity;
        return null;
    }
}
