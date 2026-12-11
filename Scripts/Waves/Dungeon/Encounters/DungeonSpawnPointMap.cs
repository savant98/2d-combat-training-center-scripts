using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>생성 후보 지점 하나(발 위치 = 몸 아래 가운데, 맵 좌표).</summary>
public readonly struct DungeonSpawnCandidate
{
    /// <summary>발 위치(지상 = 서는 면 윗면 가운데, 공중 = 몸 아래 가운데).</summary>
    public readonly Vector2 feet;
    public readonly bool air;
    /// <summary>고르는 가중치(기본 1, 생성 구역 안이면 ×(1 + 구역 가중치)).</summary>
    public readonly float weight;
    /// <summary>지상 후보면 그 발 아래 연속 바닥 길이(칸). 공중이면 0.</summary>
    public readonly int floorRun;
    /// <summary>발 위로 비어 있는 높이(칸).</summary>
    public readonly float headroom;

    public DungeonSpawnCandidate(Vector2 feet, bool air, float weight, int floorRun = 0, float headroom = 0f)
    {
        this.feet = feet;
        this.air = air;
        this.weight = weight;
        this.floorRun = floorRun;
        this.headroom = headroom;
    }
}

/// <summary>생성할 몸 하나(묶음이면 묶음 전체)의 자리 조건.</summary>
public readonly struct DungeonSpawnBody
{
    /// <summary>비어 있어야 하는 몸 크기(칸, 발 위치 기준 가로 가운데·위로).</summary>
    public readonly Vector2 size;
    public readonly bool air;
    /// <summary>연속 바닥·머리 위 여유가 필요한지(Bulwark).</summary>
    public readonly bool needsFloorRun;
    /// <summary>needsFloorRun일 때 필요한 연속 바닥(칸).</summary>
    public readonly int floorRun;
    /// <summary>needsFloorRun일 때 필요한 머리 위 여유(칸).</summary>
    public readonly float headroom;
    /// <summary>
    /// 지상 몸의 폭 전체 아래가 받침이어야 하는지(지상 묶음 — 묶음 몸 폭 안에 개체를 나란히 두므로 가장자리 개체도 바닥 위에 서게).
    /// 끄면 발 가운데 칸만 받침이면 된다(단일 지상 적·Bulwark — 3차·4차 기본 동작).
    /// </summary>
    public readonly bool fullSupport;

    public DungeonSpawnBody(Vector2 size, bool air, bool needsFloorRun = false, int floorRun = 0, float headroom = 0f, bool fullSupport = false)
    {
        this.size = size;
        this.air = air;
        this.needsFloorRun = needsFloorRun;
        this.floorRun = floorRun;
        this.headroom = headroom;
        this.fullSupport = fullSupport;
    }

    /// <summary>발 위치에 이 몸을 두었을 때의 사각형(맵 좌표).</summary>
    public Rect RectAt(Vector2 feet) => new Rect(feet.x - size.x * .5f, feet.y, size.x, size.y);
}

/// <summary>
/// 후보 지점 계산 입력(4차). 좌표는 셀·사각형·Player 발이 모두 같은 기준이면 된다 — 실행 중에는 방 데이터 좌표(템플릿 좌표 = 방 로컬,
/// DungeonManager.Origin()을 더하기 전)를 권한다. 그러면 Compose 결과의 spawnPosition을 그대로 DungeonEncounter(origin = Origin())에 넘길 수 있다.
/// 물리 질의 없이 셀 데이터와 방에 세운 Prop의 Collider2D.bounds(읽기)만 쓴다.
/// </summary>
public sealed class DungeonSpawnMapInput
{
    /// <summary>이 방에서 켠 지형 칸(칸 (x, y)는 [x, x+1]×[y, y+1]).</summary>
    public WaveMapCell[] cells = Array.Empty<WaveMapCell>();
    /// <summary>실내 외접 범위(칸). 비어 있으면 셀 외접에서 벽 두께(3)를 뺀 범위를 쓴다.</summary>
    public RectInt interior;
    /// <summary>고체 Prop 경계(받침·막힘으로 본다 — 고체·OneWay 발판 Prop).</summary>
    public List<Rect> solidProps = new List<Rect>();
    /// <summary>생성 구역(사각형, kind = (int)DungeonSpawnZoneKind, weight = 구역 가중치 — DungeonSpawnZone.TryRead).</summary>
    public List<(Rect rect, int kind, float weight)> zones = new List<(Rect rect, int kind, float weight)>();
    /// <summary>생성 금지 사각형: 출입구 앞 공간·텔레포트 패드·목표/출구 자리·함정 칸 + 1칸·크레인 경로·시작 좌표·파괴 Prop.</summary>
    public List<Rect> exclusions = new List<Rect>();
    /// <summary>만들 때의 Player 발 위치. 실행 중 바뀌면 SetPlayer로 갱신한다.</summary>
    public Vector2 playerFeet;
    /// <summary>Player 몸에서 이 거리(칸) 안에는 고르지 않는다(첫 파도 8 · 이후 6 — 규칙 SO의 값).</summary>
    public float playerClearance = 8f;
    /// <summary>
    /// 폐광 3차 G5c(X24·D62): 레일 걷는 면. 걷는 구간(≤ 50°·x 단조 — MineRailPath.WalkableRuns)마다 레일 윗면 점(x 증가 순, 맵 좌표).
    /// 칸 격자에는 표시하지 않는다(빈 칸 수·밀도·기존 후보 불변). 가중 TryPick의 지상 몸에서만 받침 후보로 쓴다. 비어 있으면 기존 동작과 같다.
    /// </summary>
    public List<Vector2[]> railSurfaces = new List<Vector2[]>();

    /// <summary>레일 받침 후보의 발 높이(레일 윗면 위, 칸 — OneWay 윗면보다 아래에서 시작하면 빠지므로 조금 띄운다, D62).</summary>
    public const float RailFootLift = .05f;

    // ── 채우기 도우미(DungeonManager·Tool 미리보기·회귀가 같은 제외 규칙을 쓰게) ──

    /// <summary>출입구 앞 공간: 실내 벽면에서 안쪽 3칸 × 바닥부터 4칸(빌더 DoorZone 2×3에 한 칸씩 여유).</summary>
    public const int DoorFrontDepth = 3, DoorFrontHeight = 4;
    /// <summary>텔레포트 패드 중심에서 이 거리(칸) 안의 상자는 제외(빌더 TeleportSpawnGap 4와 같다).</summary>
    public const float TeleportGap = 4f;
    /// <summary>함정·시설·목표 자리 둘레 여유(칸).</summary>
    public const float HazardMargin = 1f;

    /// <summary>
    /// 실행 데이터 방 하나로 입력을 만든다(좌표 = 방 데이터 좌표). liveSolidProps·liveBlockers를 주면(방에 세운 Prop의 Collider2D.bounds를
    /// 방 데이터 좌표로 옮긴 값) Prefab 추정 대신 그 값을 쓴다 — 중력 상자처럼 움직인 Prop의 현재 자리를 반영할 때.
    /// </summary>
    public static DungeonSpawnMapInput ForRoom(DungeonRoomData room, Vector2 playerFeet, IReadOnlyList<Rect> liveSolidProps = null, IReadOnlyList<Rect> liveBlockers = null)
    {
        var input = new DungeonSpawnMapInput { playerFeet = playerFeet };
        if (room == null) return input;
        input.cells = room.cells ?? Array.Empty<WaveMapCell>();
        if (room.interior.width > 0f && room.interior.height > 0f)
            input.interior = new RectInt(Mathf.FloorToInt(room.interior.xMin + .01f), Mathf.FloorToInt(room.interior.yMin + .01f),
                Mathf.RoundToInt(room.interior.width), Mathf.RoundToInt(room.interior.height));
        bool estimate = liveSolidProps == null;
        if (room.props != null)
            foreach (var info in room.props) input.AddSpawn(info, estimate);
        if (liveSolidProps != null) input.solidProps.AddRange(liveSolidProps);
        if (liveBlockers != null) input.exclusions.AddRange(liveBlockers);
        if (room.doors != null)
            foreach (var door in room.doors) if (door != null) input.AddDoorFront(door.info.side, door.info.wallFaceX, door.info.floorY);
        if (room.teleports != null)
            foreach (var pad in room.teleports) if (pad?.info?.prefab != null) input.AddTeleport(pad.info);
        if (room.objectives != null)
            foreach (var slot in room.objectives) if (slot?.info?.prefab != null) input.AddFootprint(slot.info, HazardMargin);
        if (room.exit?.prefab != null) input.AddFootprint(room.exit, HazardMargin);
        if (room.spawnZones != null)
            foreach (var zone in room.spawnZones) input.AddZone(zone);
        input.AddStart(room.entry);
        return input;
    }

    /// <summary>
    /// 템플릿 맵 층으로 입력을 만든다(Tool 미리보기·회귀·정적 검사용, 좌표 = 템플릿 좌표). Player는 없는 것으로 본다(거리 제한 0).
    /// 고체 Prop은 Prefab으로 추정한다(DungeonProp 종류 Platform + 충돌체).
    /// </summary>
    public static DungeonSpawnMapInput ForTemplate(DungeonRoomTemplateSO template)
    {
        var input = new DungeonSpawnMapInput { playerClearance = 0f, playerFeet = new Vector2(-100000f, -100000f) };
        if (template == null) return input;
        input.cells = template.MapCells ?? Array.Empty<WaveMapCell>();
        if (template.TryGetCellBounds(out var box))
        {
            int wall = DungeonRoomTemplateSO.WallThickness;
            input.interior = new RectInt(box.xMin + wall, box.yMin + wall, Mathf.Max(0, box.width - wall * 2), Mathf.Max(0, box.height - wall * 2));
        }
        var map = template.MapLayer;
        if (map?.spawnObjects != null)
            foreach (var info in map.spawnObjects)
            {
                if (info?.prefab == null) continue;
                if (info.prefab.GetComponent<DungeonDoor>() != null) continue;   // 출입구는 아래 TryReadDoors로
                if (info.prefab.GetComponent<DungeonTeleporter>() != null) { input.AddTeleport(info); continue; }
                input.AddSpawn(info, true);
            }
        var doors = new List<DungeonDoorSocket>();
        if (template.TryReadDoors(doors, out _))
            foreach (var door in doors) input.AddDoorFront(door.side, door.wallFaceX, door.floorY);
        input.AddStart(WaveRoomState.PlayerStartAt(template, 0));
        return input;
    }

    /// <summary>
    /// 맵 층 항목 하나를 규칙대로 넣는다: 생성 구역 → zones, 목표·출구 자리·시설·함정 → 제외(+1칸, 함정은 작동 범위도),
    /// 크레인 → 경로 쓸기 상자 제외, 파괴 Prop → 제외, 고체 발판 Prop → solidProps(estimateSolid일 때). 적·출입구는 건너뛴다.
    /// </summary>
    public void AddSpawn(WaveSpawnInfo info, bool estimateSolid)
    {
        if (info?.prefab == null) return;
        var prefab = info.prefab;
        if (prefab.GetComponent<EnemyController>() != null || prefab.GetComponent<DungeonDoor>() != null) return;
        if (prefab.GetComponent<DungeonSpawnZone>() != null) { AddZone(info); return; }
        if (prefab.GetComponent<DungeonTeleporter>() != null) { AddTeleport(info); return; }
        // 6차: 도착 자리 표식(DungeonArrivalSlot, 5×6)도 출구 자리처럼 문 자리를 비운다(템플릿 단계 생성 후보 미리보기).
        if (prefab.GetComponent<DungeonObjectiveSlot>() != null || prefab.GetComponent<DungeonExitSlot>() != null || prefab.GetComponent<DungeonArrivalSlot>() != null) { AddFootprint(info, HazardMargin); return; }
        var settings = prefab.GetComponent<IWaveDeviceSettings>();
        if (TryAddCrane(info, settings)) return;
        var prop = prefab.GetComponent<DungeonProp>();
        if (prop != null)
        {
            switch (prop.Kind)
            {
                case DungeonPropKind.Platform:
                    if (estimateSolid && HasSolidCollider(prefab) && TryFootprint(info, 0f, out var rect)) solidProps.Add(rect);
                    return;
                case DungeonPropKind.Destructible:
                    AddFootprint(info, 0f);
                    return;
                case DungeonPropKind.Hazard:
                    AddFootprint(info, HazardMargin);
                    AddRange(info, settings);
                    return;
                default:
                    // 장식은 막지 않는다. 상호작용 시설(수리대·레버 등)은 그 앞에서 적이 나오지 않게 둘레까지 뺀다.
                    if (prefab.GetComponentInChildren<FacilityInteractPoint>(true) != null) AddFootprint(info, HazardMargin);
                    return;
            }
        }
        // DungeonProp이 아닌 Wave 장치(톱날·레이저·피스톤·가시·분쇄기 등)는 함정으로 본다(차지 칸 + 1칸, 작동 범위 상자).
        if (prefab.GetComponent<WaveEnvironmentTool>() != null)
        {
            AddFootprint(info, HazardMargin);
            AddRange(info, settings);
        }
    }

    /// <summary>출입구 앞 공간(관에서 나온 Player가 서는 자리)을 뺀다.</summary>
    public void AddDoorFront(DungeonDoorSide side, int wallFaceX, int floorY)
    {
        float x = side == DungeonDoorSide.Right ? wallFaceX - DoorFrontDepth : wallFaceX;
        exclusions.Add(new Rect(x, floorY, DoorFrontDepth, DoorFrontHeight));
    }

    /// <summary>
    /// 폐광 3차 G5c(X24·D62): 레일 Prop(PropMineRail) 항목이면 걷는 구간들을 railSurfaces에 넣고 true(레일이 아니면 false).
    /// 레일 점 = 배치 설정의 실제 레일 모양(PropMineRail.TryGetPath — 레일 윗면, 루트 로컬) + 배치 자리(회전 없음 — MineRailRoutes와 같은 식).
    /// 물리 질의 없이 배치 데이터만 읽는다. 레일 Prefab·MineRailPath는 바꾸지 않는다.
    /// </summary>
    public bool AddRailSurface(WaveSpawnInfo info)
    {
        if (info?.prefab == null || !info.prefab.TryGetComponent(out PropMineRail rail)) return false;
        if (!rail.TryGetPath(info.deviceSettings, out var local) || local == null || local.Length < MineRailPath.MinPoints) return true;
        var points = new Vector2[local.Length];
        for (int p = 0; p < local.Length; p++) points[p] = info.spawnPosition + local[p];
        var runs = new List<Vector2Int>();
        MineRailPath.WalkableRuns(points, runs);
        foreach (var run in runs)
        {
            int count = run.y - run.x + 1;
            if (count < 2) continue;
            var surface = new Vector2[count];
            Array.Copy(points, run.x, surface, 0, count);
            if (surface[0].x > surface[count - 1].x) Array.Reverse(surface);
            railSurfaces.Add(surface);
        }
        return true;
    }

    /// <summary>텔레포트 패드 둘레(중심에서 TeleportGap, 차지 칸 + 1칸 중 큰 쪽)를 뺀다.</summary>
    public void AddTeleport(WaveSpawnInfo info)
    {
        if (info?.prefab == null) return;
        var size = FootprintSize(info);
        float hx = Mathf.Max(size.x * .5f + HazardMargin, TeleportGap), hy = Mathf.Max(size.y * .5f + HazardMargin, TeleportGap);
        exclusions.Add(new Rect(info.spawnPosition.x - hx, info.spawnPosition.y - hy, hx * 2f, hy * 2f));
    }

    /// <summary>장치 차지 칸(회전 반영) + margin을 뺀다.</summary>
    public void AddFootprint(WaveSpawnInfo info, float margin)
    {
        if (TryFootprint(info, margin, out var rect)) exclusions.Add(rect);
    }

    /// <summary>생성 구역 표식 항목을 zones에 넣는다.</summary>
    public void AddZone(WaveSpawnInfo info)
    {
        if (DungeonSpawnZone.TryRead(info, Vector2.zero, out var rect, out int kind, out float weight)) zones.Add((rect, kind, weight));
    }

    /// <summary>시작 좌표(발 가운데) 둘레 3×3칸을 뺀다.</summary>
    public void AddStart(Vector2 feet)
    {
        if (!float.IsFinite(feet.x) || !float.IsFinite(feet.y)) return;
        exclusions.Add(new Rect(feet.x - 1.5f, feet.y, 3f, 3f));
    }

    // 경로 크레인(cranePathCount·cranePath{i}X/Y)·고정 크레인(zipRadius): 매달린 몸이 지나는 '발 ~ 발 + 4칸, 폭 2칸' 쓸기 상자와 차지 칸을 뺀다.
    private bool TryAddCrane(WaveSpawnInfo info, IWaveDeviceSettings settings)
    {
        if (settings == null) return false;
        WaveDeviceParameter[] parameters;
        try { parameters = settings.Parameters; }
        catch (Exception) { return false; }
        if (parameters == null) return false;
        bool path = TryParameter(parameters, "cranePathCount", out var countParameter);
        bool anchor = TryParameter(parameters, "zipRadius", out _);
        if (!path && !anchor) return false;
        AddFootprint(info, HazardMargin);
        if (!path || !TryFootprint(info, 0f, out var foot)) return true;
        var overrides = info.deviceSettings ?? WaveDeviceSettings.None;
        int count = Mathf.Clamp(Mathf.RoundToInt(WaveDeviceSettings.Value(overrides, countParameter)), 2, 8);
        // 집(점 0)의 매달린 발 = 차지 칸 (x + 1, y) — 2×4 크레인의 왼쪽 아래 칸 기준(DESIGN_V4 §2.3).
        Vector2 home = new Vector2(foot.xMin + 1f, foot.yMin), previous = home;
        for (int i = 1; i < count; i++)
        {
            float dx = TryParameter(parameters, $"cranePath{i}X", out var px) ? WaveDeviceSettings.Value(overrides, px) : 0f;
            float dy = TryParameter(parameters, $"cranePath{i}Y", out var py) ? WaveDeviceSettings.Value(overrides, py) : 0f;
            var next = home + new Vector2(dx, dy);
            AddSweep(previous, next);
            previous = next;
        }
        return true;
    }

    // 구간 하나의 쓸기 상자(실행 쪽 DungeonSpawnBlockers.Collect와 같은 도우미).
    private void AddSweep(Vector2 a, Vector2 b) => AddCraneSweep(exclusions, a, b);

    /// <summary>경로 크레인 쓸기 상자 표본 간격(칸). 템플릿 검사(0.25칸 표본)보다 성기되 칸 단위 제외에는 충분히 촘촘하다.</summary>
    public const float CraneSweepStep = .5f;
    /// <summary>경로 크레인 쓸기 상자 높이·반폭(칸): 매달린 발 ~ 발 + 4칸, 폭 2칸(DESIGN_V4 §2.3 — 템플릿 규칙 v4-3과 같은 뜻).</summary>
    public const float CraneSweepHeight = 4f, CraneSweepHalfWidth = 1f;

    /// <summary>
    /// 경로 크레인 구간 a → b(매달린 발, 같은 좌표계)의 쓸기 상자를 into에 넣는다. 축 정렬 구간이면 상자 하나(외접 = 쓸기 영역과 같다),
    /// 비스듬한 구간이면 CraneSweepStep 간격 표본마다 '발 ~ 발 + 4칸, 폭 2칸' 상자를 넣는다 — 외접 사각형 하나로 막으면 대각선 구간에서
    /// 쓸기 영역 밖 칸까지 막는다(4차 검토). 실행 중 생성 제외(DungeonSpawnBlockers)와 템플릿 미리보기(TryAddCrane)가 함께 쓴다.
    /// </summary>
    public static void AddCraneSweep(List<Rect> into, Vector2 a, Vector2 b)
    {
        if (into == null) return;
        const float half = CraneSweepHalfWidth, height = CraneSweepHeight;
        if (Mathf.Abs(a.x - b.x) < .01f || Mathf.Abs(a.y - b.y) < .01f)
        {
            into.Add(Rect.MinMaxRect(Mathf.Min(a.x, b.x) - half, Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x) + half, Mathf.Max(a.y, b.y) + height));
            return;
        }
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(a, b) / CraneSweepStep), 1, 512);
        for (int s = 0; s <= steps; s++)
        {
            var p = Vector2.Lerp(a, b, s / (float)steps);
            into.Add(new Rect(p.x - half, p.y, half * 2f, height));
        }
    }

    // 함정 작동 범위(IWaveDeviceSettings.TryGetRange — 장치 원점 기준, 회전 함께)의 외접 상자를 뺀다.
    private void AddRange(WaveSpawnInfo info, IWaveDeviceSettings settings)
    {
        if (settings == null) return;
        WaveDeviceRange range;
        try { if (!settings.TryGetRange(info.deviceSettings ?? WaveDeviceSettings.None, out range)) return; }
        catch (Exception) { return; }
        if (range.Shape == WaveEnvironmentTool.RangeShape.None) return;
        Vector2 size = range.Shape == WaveEnvironmentTool.RangeShape.Circle ? Vector2.one * (range.Size.x * 2f) : range.Size;
        int steps = ((info.rotationSteps % 4) + 4) % 4;
        Vector2 center = Rotate(range.Center, steps);
        if (steps % 2 == 1) size = new Vector2(size.y, size.x);
        var c = info.spawnPosition + center;
        exclusions.Add(new Rect(c.x - size.x * .5f - HazardMargin, c.y - size.y * .5f - HazardMargin, size.x + HazardMargin * 2f, size.y + HazardMargin * 2f));
    }

    private static Vector2 Rotate(Vector2 v, int steps) => steps switch
    {
        1 => new Vector2(-v.y, v.x),
        2 => new Vector2(-v.x, -v.y),
        3 => new Vector2(v.y, -v.x),
        _ => v,
    };

    private static bool TryParameter(WaveDeviceParameter[] parameters, string key, out WaveDeviceParameter parameter)
    {
        foreach (var item in parameters)
            if (item.Key == key) { parameter = item; return true; }
        parameter = default;
        return false;
    }

    private static Vector2Int FootprintSize(WaveSpawnInfo info)
    {
        var tool = info.prefab.GetComponent<WaveEnvironmentTool>();
        var size = tool != null ? tool.Footprint : Vector2Int.one;
        int steps = ((info.rotationSteps % 4) + 4) % 4;
        return steps % 2 == 1 ? new Vector2Int(size.y, size.x) : size;
    }

    // 장치 원점 = 차지 칸 묶음의 가운데(WavePrefabVisuals.Placement 규칙). 그 둘레에 margin을 더한 사각형.
    private static bool TryFootprint(WaveSpawnInfo info, float margin, out Rect rect)
    {
        rect = default;
        if (info?.prefab == null) return false;
        var size = FootprintSize(info);
        rect = new Rect(info.spawnPosition.x - size.x * .5f - margin, info.spawnPosition.y - size.y * .5f - margin, size.x + margin * 2f, size.y + margin * 2f);
        return true;
    }

    private static bool HasSolidCollider(GameObject prefab)
    {
        foreach (var collider in prefab.GetComponentsInChildren<Collider2D>(true))
            if (collider != null && !collider.isTrigger) return true;
        return false;
    }
}

/// <summary>
/// 방의 지상·공중 생성 후보 지점(4차 R16, 순수 C#). 셀 + 고체 Prop 경계 + 생성 구역 표식으로 후보를 만들고,
/// 몸 크기·다른 적과의 간격·Player 거리를 지켜 하나를 고른다. Tool 미리보기·정적 검사도 같은 Build를 쓴다.
/// 규칙(DESIGN_V4 §2.8):
/// - 실내 = 실내 범위 안에서 셀 바깥 테두리와 이어지지 않은 빈 칸(L·ㄱ의 바깥 오목 자리는 빠진다). 빈 칸 수 A = 실내 − 고체 지형 − 고체 Prop(OneWay 칸은 빈 칸으로 셈).
/// - 지상 후보 = 아래 칸이 받침(지형·OneWay·고체 Prop)인 빈 칸. 몸은 지형·OneWay와 겹치지 않는다(OneWay 위에 서는 것은 됨).
/// - 공중 후보 = 빈 칸 중 바로 아래 2칸이 비어 있는 칸(바닥 위 2칸). 몸 위로 1.5칸 이상 비어야 한다(천장 아래 1.5칸).
/// - 제외 사각형과 겹치는 칸, 실내 밖 칸에는 몸을 두지 않는다.
/// 물리 질의 없음 · 같은 입력과 난수면 같은 결과 · Build 뒤 TryPick은 할당하지 않는다.
/// </summary>
public sealed class DungeonSpawnPointMap
{
    /// <summary>같은 파도의 다른 적과 둘 간격(칸, 몸 크기 + 이 값).</summary>
    public const float BodySpacing = .5f;
    /// <summary>공중 후보의 최소 바닥 위 높이·천장 아래 여유(칸).</summary>
    public const float AirFloorGap = 2f, AirCeilingGap = 1.5f;
    /// <summary>계산하는 격자의 최대 칸 수(WaveCellRoomSpace 한도와 같다).</summary>
    public const int MaxGridCells = 262144;
    /// <summary>Player 몸통 중심 높이(발 위, DungeonDoor·DungeonTeleporter와 같은 기준).</summary>
    public const float PlayerBodyLift = .755f;

    // 칸 표시(비트)
    private const byte Solid = 1, OneWay = 2, Inside = 4, Excluded = 8, PropSolid = 16, Outside = 32;
    // 칸 겹침으로 보지 않는 여유(사각형이 칸 경계에 정확히 닿기만 하면 겹침이 아니다).
    private const float Epsilon = .02f;

    /// <summary>레일 받침 후보가 쓸 걷는 구간의 최소 여유(칸): 구간 x 길이 ≥ 몸 폭 + 이 값(D62).</summary>
    public const float RailRunMargin = 1f;

    private readonly List<DungeonSpawnCandidate> candidates = new List<DungeonSpawnCandidate>();
    // 폐광 3차 G5c(X24): 레일 받침 후보(칸 격자와 Candidates에 넣지 않는 별도 목록)와 후보마다 그 걷는 구간의 x 범위(x = 시작, y = 끝).
    private readonly List<DungeonSpawnCandidate> railCandidates = new List<DungeonSpawnCandidate>();
    private readonly List<Vector2> railSpans = new List<Vector2>();
    private byte[] grid = Array.Empty<byte>();
    private int gx, gy, gw, gh;
    private RectInt interior;
    private int emptyCells;
    private int groundCount, airCount;
    private Vector2 playerFeet;
    private float playerClearance;

    private DungeonSpawnPointMap() { }

    /// <summary>후보 지점을 계산한다(input이 null이거나 격자가 너무 크면 빈 맵).</summary>
    public static DungeonSpawnPointMap Build(DungeonSpawnMapInput input)
    {
        var map = new DungeonSpawnPointMap();
        if (input == null) return map;
        map.playerFeet = input.playerFeet;
        map.playerClearance = Mathf.Max(0f, input.playerClearance);
        map.Compute(input);
        return map;
    }

    /// <summary>후보 지점 수(지상 + 공중).</summary>
    public int Count => candidates.Count;
    /// <summary>지상·공중 후보 수.</summary>
    public int GroundCount => groundCount;
    public int AirCount => airCount;
    /// <summary>후보 지점 전부(Tool 미리보기·검사용). 지상 다음 공중, 각각 아래 → 위·왼쪽 → 오른쪽 순서.</summary>
    public IReadOnlyList<DungeonSpawnCandidate> Candidates => candidates;
    /// <summary>빈 칸 수 A(실내 − 고체 지형 − 고체 Prop). 적 수 공식의 면적.</summary>
    public int EmptyCells => emptyCells;
    /// <summary>실내 범위(칸)와 그 높이(Bulwark 조건 '실내 높이 ≥ 17').</summary>
    public RectInt Interior => interior;
    public int InteriorHeight => interior.height;
    /// <summary>지금 Player 발 위치와 거리 제한.</summary>
    public Vector2 PlayerFeet => playerFeet;
    public float PlayerClearance => playerClearance;
    /// <summary>
    /// 폐광 3차 G5c(X24·D62): 레일 받침 후보(지상, 1칸 간격, 발 = 레일 윗면 + RailFootLift, floorRun = 그 걷는 구간 x 길이 내림).
    /// Count·Candidates에 들지 않고 가중 TryPick의 지상 몸에서만 고른다(입력의 railSurfaces가 비어 있으면 0개).
    /// </summary>
    public IReadOnlyList<DungeonSpawnCandidate> RailCandidates => railCandidates;
    /// <summary>레일 받침 후보 index가 선 걷는 구간의 x 범위(x = 시작, y = 끝).</summary>
    public Vector2 RailSpan(int index) => railSpans[index];

    /// <summary>발 위치가 레일 받침 후보 자리인지(회귀·Tool이 생성 자리 종류를 가를 때).</summary>
    public bool IsRailFeet(Vector2 feet)
    {
        for (int i = 0; i < railCandidates.Count; i++)
            if ((railCandidates[i].feet - feet).sqrMagnitude < 1e-4f) return true;
        return false;
    }

    /// <summary>실행 중 Player 위치·거리 제한을 갱신한다(파도마다 — 첫 파도 8칸, 이후 6칸).</summary>
    public void SetPlayer(Vector2 feet, float clearance)
    {
        playerFeet = feet;
        playerClearance = Mathf.Max(0f, clearance);
    }

    /// <summary>칸이 실내 빈 칸(고체·OneWay 아님)인지. 범위 밖이면 false.</summary>
    public bool IsOpen(int x, int y) => TryFlags(x, y, out byte f) && (f & Inside) != 0 && (f & (Solid | OneWay)) == 0;
    /// <summary>칸이 받침(지형·OneWay·고체 Prop)인지.</summary>
    public bool IsSupport(int x, int y) => TryFlags(x, y, out byte f) && (f & (Solid | OneWay)) != 0;
    /// <summary>칸이 제외 사각형에 걸리는지.</summary>
    public bool IsExcluded(int x, int y) => TryFlags(x, y, out byte f) && (f & Excluded) != 0;

    /// <summary>
    /// body가 들어가는 후보 하나를 가중치로 고른다. occupied(같은 파도에 이미 고른 몸 사각형)와 몸 크기 + BodySpacing 간격,
    /// Player 거리 제한(Player 몸통 중심 ~ 몸 사각형의 가장 가까운 점)을 지킨다. 고르지 못하면 false. 할당 없음.
    /// </summary>
    public bool TryPick(DungeonSpawnBody body, System.Random rng, IReadOnlyList<Rect> occupied, out Vector2 feet)
        => TryPick(body, rng, occupied, null, out feet);

    /// <summary>
    /// 점 가중 오버로드(폐광 3차 G5c — DESIGN 3.6). weight(후보 발)를 후보 가중치에 곱한다(0 이하·NaN이면 그 후보를 빼고 난수를 쓰지 않는다).
    /// weight가 null이면 기존 오버로드와 결과·난수 소비가 바이트 단위로 같다(레일 받침 후보도 보지 않는다).
    /// weight가 있고 지상 몸이면 레일 받침 후보(RailCandidates)도 기존 후보 다음에 같은 저수지로 훑는다: 몸 x 범위가 걷는 구간 안이고
    /// 구간 x 길이 ≥ 몸 폭 + RailRunMargin, 몸 사각형이 실내 빈 칸일 때만(칸 아래 받침 검사 대신 레일이 받침이다).
    /// </summary>
    public bool TryPick(DungeonSpawnBody body, System.Random rng, IReadOnlyList<Rect> occupied, Func<Vector2, float> weight, out Vector2 feet)
    {
        feet = default;
        bool rails = weight != null && !body.air && railCandidates.Count > 0;
        if (rng == null || (candidates.Count == 0 && !rails) || body.size.x <= 0f || body.size.y <= 0f) return false;
        Vector2 player = playerFeet + new Vector2(0f, PlayerBodyLift);
        float clearSq = playerClearance * playerClearance;
        double total = 0d;
        bool found = false;
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.air != body.air || c.weight <= 0f) continue;
            float w = c.weight;
            if (weight != null)
            {
                w *= weight(c.feet);
                if (!(w > 0f)) continue;
            }
            if (!Fits(body, c, out var rect)) continue;
            if (playerClearance > 0f && SqrDistance(rect, player) < clearSq) continue;
            if (occupied != null && Crowded(rect, occupied)) continue;
            // 가중 저수지 추출(하나): 지금까지 합 중 이 후보의 몫만큼 바꾼다 — 한 번 훑어 가중치 비례로 고른다.
            total += w;
            if (rng.NextDouble() * total < w) { feet = c.feet; found = true; }
        }
        if (!rails) return found;
        for (int i = 0; i < railCandidates.Count; i++)
        {
            var c = railCandidates[i];
            if (c.weight <= 0f) continue;
            float w = c.weight * weight(c.feet);
            if (!(w > 0f)) continue;
            if (!FitsRail(body, c, railSpans[i], out var rect)) continue;
            if (playerClearance > 0f && SqrDistance(rect, player) < clearSq) continue;
            if (occupied != null && Crowded(rect, occupied)) continue;
            total += w;
            if (rng.NextDouble() * total < w) { feet = c.feet; found = true; }
        }
        return found;
    }

    // 레일 받침 후보에 몸을 둘 수 있는지(D62): 걷는 구간 x 길이 ≥ 몸 폭 + 1, 몸 x 범위가 구간 안, 연속 바닥 조건(Bulwark)은 구간 길이로, 몸 사각형은 실내 빈 칸.
    // 지상 묶음 몸(fullSupport — 개체를 같은 발 높이에 나란히 세운다)은 받지 않는다: 경사 레일이면 오르막 쪽 개체의 발이 윗면 아래에서 시작해 OneWay를 지나 떨어진다(K35).
    private bool FitsRail(DungeonSpawnBody body, in DungeonSpawnCandidate c, Vector2 span, out Rect rect)
    {
        rect = body.RectAt(c.feet);
        if (body.fullSupport) return false;
        float length = span.y - span.x;
        if (length + Epsilon < body.size.x + RailRunMargin) return false;
        if (rect.xMin < span.x - Epsilon || rect.xMax > span.y + Epsilon) return false;
        if (body.needsFloorRun)
        {
            if (length + Epsilon < body.floorRun) return false;
            if (body.headroom > rect.height) rect.height = body.headroom;
        }
        return RectClear(rect);
    }

    /// <summary>body를 feet에 둘 수 있는지(실내·지형·OneWay·제외·바닥 길이·머리 위·공중 여유). Player·간격은 보지 않는다.</summary>
    public bool CanPlace(DungeonSpawnBody body, Vector2 feet)
    {
        foreach (var c in candidates)
            if (c.air == body.air && (c.feet - feet).sqrMagnitude < 1e-4f) return Fits(body, c, out _);
        return false;
    }

    private bool Fits(DungeonSpawnBody body, in DungeonSpawnCandidate c, out Rect rect)
    {
        rect = body.RectAt(c.feet);
        if (body.needsFloorRun)
        {
            if (c.floorRun < body.floorRun) { return false; }
            if (body.headroom > rect.height) rect.height = body.headroom;
        }
        if (body.air && c.headroom < Mathf.Ceil(body.size.y + AirCeilingGap - Epsilon)) return false;
        if (!body.air && c.headroom < Mathf.Ceil(rect.height - Epsilon)) return false;
        if (!body.air && body.fullSupport && !SupportedBelow(rect)) return false;
        return RectClear(rect);
    }

    // 몸 사각형 폭 전체의 바로 아래 줄이 받침(지형·OneWay·고체 Prop)인지(지상 묶음용).
    private bool SupportedBelow(Rect rect)
    {
        int x0 = Mathf.FloorToInt(rect.xMin + Epsilon), x1 = Mathf.FloorToInt(rect.xMax - Epsilon);
        int y = Mathf.RoundToInt(rect.yMin) - 1;
        for (int x = x0; x <= x1; x++)
            if (!IsSupport(x, y)) return false;
        return true;
    }

    // 사각형이 걸치는 칸이 모두 실내 빈 칸(지형·OneWay·제외 아님)인지.
    private bool RectClear(Rect rect)
    {
        int x0 = Mathf.FloorToInt(rect.xMin + Epsilon), x1 = Mathf.FloorToInt(rect.xMax - Epsilon);
        int y0 = Mathf.FloorToInt(rect.yMin + Epsilon), y1 = Mathf.FloorToInt(rect.yMax - Epsilon);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!TryFlags(x, y, out byte f)) return false;
                if ((f & Inside) == 0 || (f & (Solid | OneWay | Excluded)) != 0) return false;
            }
        return true;
    }

    private static bool Crowded(Rect rect, IReadOnlyList<Rect> occupied)
    {
        var grown = new Rect(rect.x - BodySpacing, rect.y - BodySpacing, rect.width + BodySpacing * 2f, rect.height + BodySpacing * 2f);
        for (int i = 0; i < occupied.Count; i++)
            if (grown.Overlaps(occupied[i])) return true;
        return false;
    }

    private static float SqrDistance(Rect rect, Vector2 point)
    {
        float dx = Mathf.Max(rect.xMin - point.x, 0f, point.x - rect.xMax);
        float dy = Mathf.Max(rect.yMin - point.y, 0f, point.y - rect.yMax);
        return dx * dx + dy * dy;
    }

    private bool TryFlags(int x, int y, out byte flags)
    {
        int ix = x - gx, iy = y - gy;
        if (ix < 0 || iy < 0 || ix >= gw || iy >= gh) { flags = 0; return false; }
        flags = grid[iy * gw + ix];
        return true;
    }

    private void Mark(int x, int y, byte flag)
    {
        int ix = x - gx, iy = y - gy;
        if (ix < 0 || iy < 0 || ix >= gw || iy >= gh) return;
        grid[iy * gw + ix] |= flag;
    }

    private void MarkRect(Rect rect, byte flag)
    {
        int x0 = Mathf.FloorToInt(rect.xMin + Epsilon), x1 = Mathf.FloorToInt(rect.xMax - Epsilon);
        int y0 = Mathf.FloorToInt(rect.yMin + Epsilon), y1 = Mathf.FloorToInt(rect.yMax - Epsilon);
        x0 = Mathf.Max(x0, gx); y0 = Mathf.Max(y0, gy); x1 = Mathf.Min(x1, gx + gw - 1); y1 = Mathf.Min(y1, gy + gh - 1);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) grid[(y - gy) * gw + (x - gx)] |= flag;
    }

    private void Compute(DungeonSpawnMapInput input)
    {
        var cells = input.cells ?? Array.Empty<WaveMapCell>();
        // 격자 범위 = 셀 외접 ∪ 실내 범위, 둘레 1칸(바깥 채우기의 시작점).
        bool any = false;
        int xMin = int.MaxValue, yMin = int.MaxValue, xMax = int.MinValue, yMax = int.MinValue;
        int pxMin = int.MaxValue, pyMin = int.MaxValue, pxMax = int.MinValue, pyMax = int.MinValue;
        foreach (var cell in cells)
        {
            any = true;
            xMin = Mathf.Min(xMin, cell.position.x); yMin = Mathf.Min(yMin, cell.position.y);
            xMax = Mathf.Max(xMax, cell.position.x); yMax = Mathf.Max(yMax, cell.position.y);
            if (cell.kind != WaveCellKind.Platform) continue;
            pxMin = Mathf.Min(pxMin, cell.position.x); pyMin = Mathf.Min(pyMin, cell.position.y);
            pxMax = Mathf.Max(pxMax, cell.position.x); pyMax = Mathf.Max(pyMax, cell.position.y);
        }
        interior = input.interior;
        if (interior.width <= 0 || interior.height <= 0)
        {
            int wall = DungeonRoomTemplateSO.WallThickness;
            interior = pxMin <= pxMax ? new RectInt(pxMin + wall, pyMin + wall, Mathf.Max(0, pxMax - pxMin + 1 - wall * 2), Mathf.Max(0, pyMax - pyMin + 1 - wall * 2)) : default;
        }
        if (interior.width <= 0 || interior.height <= 0) return;
        if (!any) { xMin = interior.xMin; yMin = interior.yMin; xMax = interior.xMax - 1; yMax = interior.yMax - 1; }
        xMin = Mathf.Min(xMin, interior.xMin) - 1; yMin = Mathf.Min(yMin, interior.yMin) - 1;
        xMax = Mathf.Max(xMax, interior.xMax - 1) + 1; yMax = Mathf.Max(yMax, interior.yMax - 1) + 1;
        long w = (long)xMax - xMin + 1, h = (long)yMax - yMin + 1;
        if (w <= 0 || h <= 0 || w * h > MaxGridCells) return;
        gx = xMin; gy = yMin; gw = (int)w; gh = (int)h;
        grid = new byte[gw * gh];

        foreach (var cell in cells) Mark(cell.position.x, cell.position.y, cell.kind == WaveCellKind.Platform ? Solid : OneWay);
        if (input.solidProps != null) foreach (var rect in input.solidProps) MarkRect(rect, (byte)(Solid | PropSolid));

        // 바깥 채우기: 격자 테두리에서 고체가 아닌 칸으로 이어진 곳은 방 밖이다(L·ㄱ의 오목 바깥, 열린 맵).
        var queue = new int[gw * gh];
        int head = 0, tail = 0;
        for (int ix = 0; ix < gw; ix++) { Seed(ix, 0); Seed(ix, gh - 1); }
        for (int iy = 0; iy < gh; iy++) { Seed(0, iy); Seed(gw - 1, iy); }
        void Seed(int ix, int iy)
        {
            int i = iy * gw + ix;
            if ((grid[i] & (Solid | Outside)) != 0) return;
            grid[i] |= Outside;
            queue[tail++] = i;
        }
        while (head < tail)
        {
            int i = queue[head++], ix = i % gw, iy = i / gw;
            if (ix > 0) Seed(ix - 1, iy);
            if (ix < gw - 1) Seed(ix + 1, iy);
            if (iy > 0) Seed(ix, iy - 1);
            if (iy < gh - 1) Seed(ix, iy + 1);
        }
        int inside = 0;
        for (int y = interior.yMin; y < interior.yMax; y++)
            for (int x = interior.xMin; x < interior.xMax; x++)
            {
                int i = (y - gy) * gw + (x - gx);
                if ((grid[i] & (Outside | Solid)) != 0) continue;
                grid[i] |= Inside;
                inside++;
            }
        // 셀이 닫혀 있지 않아 모두 바깥으로 보이면(셀 없는 합성 맵 등) 실내 범위 전체를 실내로 본다.
        if (inside == 0)
            for (int y = interior.yMin; y < interior.yMax; y++)
                for (int x = interior.xMin; x < interior.xMax; x++)
                {
                    int i = (y - gy) * gw + (x - gx);
                    if ((grid[i] & Solid) == 0) { grid[i] |= Inside; inside++; }
                }
        emptyCells = inside;   // OneWay 칸은 빈 칸으로 센다(밀집도 측정과 같은 정의).
        if (input.exclusions != null) foreach (var rect in input.exclusions) MarkRect(rect, Excluded);

        // 지상 후보: 줄마다 '빈 칸 + 아래 받침' 연속 구간을 찾아 길이(floorRun)를 함께 적는다.
        for (int y = interior.yMin; y < interior.yMax; y++)
        {
            int x = interior.xMin;
            while (x < interior.xMax)
            {
                if (!Stand(x, y)) { x++; continue; }
                int start = x;
                while (x < interior.xMax && Stand(x, y)) x++;
                int run = x - start;
                for (int k = start; k < x; k++)
                {
                    if (IsExcluded(k, y)) continue;
                    AddCandidate(new Vector2(k + .5f, y), false, run, Headroom(k, y), input);
                }
            }
        }
        groundCount = candidates.Count;
        // 공중 후보: 빈 칸 중 바로 아래 AirFloorGap칸이 비어 있는 칸.
        int floorGap = Mathf.CeilToInt(AirFloorGap - Epsilon);
        for (int y = interior.yMin; y < interior.yMax; y++)
            for (int x = interior.xMin; x < interior.xMax; x++)
            {
                if (!IsOpen(x, y) || IsExcluded(x, y)) continue;
                bool gap = true;
                for (int d = 1; d <= floorGap && gap; d++) gap = IsOpen(x, y - d);
                if (!gap) continue;
                AddCandidate(new Vector2(x + .5f, y), true, 0, Headroom(x, y), input);
            }
        airCount = candidates.Count - groundCount;
        AddRailCandidates(input);
    }

    // 폐광 3차 G5c(X24·D62): 걷는 구간마다 칸 가운데 x(1칸 간격)의 레일 윗면 + RailFootLift를 발로 하는 지상 후보. 칸 격자에는 표시하지 않는다.
    // 발 칸이 실내 빈 칸이 아니거나 제외 칸이면 뺀다. 바닥에 깔린 레일(발 칸이 이미 기존 지상 후보 칸 — Stand)은 겹치므로 뺀다.
    private void AddRailCandidates(DungeonSpawnMapInput input)
    {
        if (input.railSurfaces == null) return;
        foreach (var surface in input.railSurfaces)
        {
            if (surface == null || surface.Length < 2) continue;
            float x0 = surface[0].x, x1 = surface[surface.Length - 1].x;
            if (x1 - x0 < 1f) continue;
            var span = new Vector2(x0, x1);
            int run = Mathf.FloorToInt(x1 - x0 + Epsilon);
            for (int cx = Mathf.CeilToInt(x0 - .5f); cx + .5f <= x1; cx++)
            {
                float x = cx + .5f;
                if (x < x0) continue;
                float y = RailTop(surface, x) + DungeonSpawnMapInput.RailFootLift;
                int cy = Mathf.FloorToInt(y);
                if (!IsOpen(cx, cy) || IsExcluded(cx, cy) || Stand(cx, cy)) continue;
                float headroom = Headroom(cx, cy) - (y - cy);
                if (headroom <= 0f) continue;
                var feet = new Vector2(x, y);
                railCandidates.Add(new DungeonSpawnCandidate(feet, false, 1f + ZoneBonus(feet, false, input), run, headroom));
                railSpans.Add(span);
            }
        }
    }

    // x 증가 순 다각선의 x에서 높이(겹친 점·세로 구간은 뒤 점 높이).
    private static float RailTop(Vector2[] surface, float x)
    {
        for (int j = 1; j < surface.Length; j++)
        {
            var a = surface[j - 1];
            var b = surface[j];
            if (x > b.x) continue;
            float dx = b.x - a.x;
            return dx > 1e-6f ? Mathf.Lerp(a.y, b.y, Mathf.Clamp01((x - a.x) / dx)) : b.y;
        }
        return surface[surface.Length - 1].y;
    }

    private bool Stand(int x, int y) => IsOpen(x, y) && IsSupport(x, y - 1);

    private int Headroom(int x, int y)
    {
        int n = 0;
        while (IsOpen(x, y + n)) n++;
        return n;
    }

    private void AddCandidate(Vector2 feet, bool air, int floorRun, int headroom, DungeonSpawnMapInput input)
    {
        candidates.Add(new DungeonSpawnCandidate(feet, air, 1f + ZoneBonus(feet, air, input), floorRun, headroom));
    }

    // 발이 든 생성 구역 가중치 중 가장 큰 값(종류가 맞는 구역만, 없으면 0).
    private static float ZoneBonus(Vector2 feet, bool air, DungeonSpawnMapInput input)
    {
        float bonus = 0f;
        if (input.zones != null)
        {
            var probe = feet + new Vector2(0f, .5f);
            foreach (var (rect, kind, weight) in input.zones)
            {
                if (!rect.Contains(probe)) continue;
                bool match = kind == (int)DungeonSpawnZoneKind.Mixed || (air ? kind == (int)DungeonSpawnZoneKind.Air : kind == (int)DungeonSpawnZoneKind.Ground);
                if (match) bonus = Mathf.Max(bonus, Mathf.Max(0f, weight));
            }
        }
        return bonus;
    }
}

/// <summary>
/// 폐광 3차 루프 입장 생성 가중(G5c — DESIGN X24~X26·D63·D72·D74·D75, 순수 C#·물리 질의 없음). DungeonSpawnPointMap.TryPick 가중 오버로드에 Weight를 넘긴다.
/// - Spread(걸어서 입장): 실내 폭을 띠 수로 나누고, 고를 때마다 놓인 수가 가장 적은 띠(같으면 시드로 섞은 순서 앞쪽)를 목표로 '띠 안 1, 밖 .05'.
///   잔해 우선(G5c 후속 D80 — 잔해 가중이 켜져 있을 때만): 상한 ceil(k / 띠 수) + 1(k = 이번 고르기까지 놓인 수)을 넘지 않는 띠 중
///   잔해 가중 질량(Prepare가 잰 값)이 큰 띠를 목표로 하고(같으면 위와 같은 규칙), 상한에 닿은 띠는 밖 가중(.05)도 주지 않는다
///   (D80 원문 '밖 .05 그대로'와 다른 판단값 — 늘 상한에 붙는 잔해 띠로 새지 않게 해 A4 띠 상한을 지킨다. 질량 하한 GuardMassFloor도 판단값).
///   잔해 가중이 꺼져 있으면(기준점 없음·가중 0·반경 0) 위 기본 규칙 그대로다(결과·난수 소비 동일 — 회귀 Edit D80 U1이 옛 규칙 사본과 견준다).
/// - Focus(타고 입장, 6차 D28·D72): d = 후보 발에서 광차 차체 선분(A–B)까지 거리, 가중 exp(−d / scale) — 방향 가중 없음.
///   제외: 몸 사각형이 차체 기둥(선분에서 위로 CartColumnHeight)에서 clearance 안, 빈 광차 진행 레일 기둥에서 laneHalf 안.
///   한쪽 무리(D75): Prepare가 진행 방향 앞·뒤 반평면 중 후보 가중 합이 큰 쪽(같으면 앞)을 고르고, 그 쪽에서 못 고를 때만 반대쪽을 보충한다(Supplements).
/// - 두 방식 모두 남은 잔해 출입구 가중 1 + guardWeight·exp(−(d / guardRadius)²)를 곱한다(d = 가장 가까운 기준점, X25).
/// 고를 때마다 TryPick(map, body, …)이 몸을 먼저 정한다. 같은 입력과 난수면 같은 결과다.
/// </summary>
public sealed class DungeonSpawnWeights
{
    /// <summary>Spread: 목표 띠 밖 후보의 가중(띠 안은 1 — A4).</summary>
    public const float SpreadOutside = .05f;
    /// <summary>Focus 차체·진행 띠 제외 기둥 높이(칸, 레일 높이에서 위로). 들이받기 상자 꼭대기(2.45)와 빈 차체 꼭대기(1.94)를 덮는다(판단값).</summary>
    public const float CartColumnHeight = 2.5f;
    /// <summary>
    /// Spread 잔해 우선(D80): 띠의 잔해 가중 질량이 이 값(후보 1개분의 추가 가중) 미만이면 0으로 본다(판단값).
    /// 잔해에서 먼 띠에 남는 가우스 꼬리(1e-6 수준)가 띠 순서를 정해 가로 분산을 해치지 않게 한다.
    /// </summary>
    public const float GuardMassFloor = 1f;

    private readonly Func<Vector2, float> weight;
    // Spread
    private readonly int bandCount;
    private readonly float bandX0, bandWidth;
    private readonly int[] bandOrder, bandCounts;
    private int targetBand = -1;
    // Spread 잔해 우선(D80): 켜졌는지, 띠별 잔해 가중 질량(Prepare), 지금 고르기에서 상한에 닿아 닫은 띠와 그 닫기를 쓰는 중인지.
    private readonly bool guardFirst;
    private readonly float[] bandMass;
    private readonly bool[] bandShut;
    private bool shutting;
    // Focus
    private Vector2 a, b, center, forward;
    private readonly List<Vector2> lane = new List<Vector2>();
    private Rect laneBounds;
    private readonly float scale, clearance, laneHalf;
    // 잔해 가중(X25)
    private readonly List<Vector2> guards = new List<Vector2>();
    private readonly float guardWeight, guardRadius;
    // 지금 고르는 몸 크기(Focus 제외 판정)
    private Vector2 bodySize;
    private readonly Vector2[] polyA = new Vector2[4], polyB = new Vector2[4];

    private DungeonSpawnWeights(DungeonSpawnPlacement placement, int bands, RectInt interior, float scale, float clearance, float laneHalf,
        IReadOnlyList<Vector2> guardPoints, float guardWeight, float guardRadius)
    {
        Placement = placement;
        weight = Evaluate;
        if (placement == DungeonSpawnPlacement.Spread && bands > 0 && interior.width > 0)
        {
            bandCount = bands;
            bandX0 = interior.xMin;
            bandWidth = interior.width / (float)bands;
            bandOrder = new int[bands];
            for (int i = 0; i < bands; i++) bandOrder[i] = i;
            bandCounts = new int[bands];
        }
        else
        {
            bandOrder = Array.Empty<int>();
            bandCounts = Array.Empty<int>();
        }
        this.scale = Mathf.Max(0f, scale);
        this.clearance = Mathf.Max(0f, clearance);
        this.laneHalf = Mathf.Max(0f, laneHalf);
        if (guardPoints != null) guards.AddRange(guardPoints);
        this.guardWeight = Mathf.Max(0f, guardWeight);
        this.guardRadius = Mathf.Max(0f, guardRadius);
        // D80: 잔해 가중이 실제로 곱해지는 조건(GuardFactor와 같다)일 때만 Spread 잔해 우선을 켠다.
        guardFirst = bandCount > 0 && guards.Count > 0 && this.guardWeight > 0f && this.guardRadius > 0f;
        bandMass = guardFirst ? new float[bandCount] : Array.Empty<float>();
        bandShut = guardFirst ? new bool[bandCount] : Array.Empty<bool>();
    }

    /// <summary>걸어서 입장(Spread) 가중. interior = 맵 실내 범위(칸), bands = 가로 띠 수(0이면 띠 가중 없음).</summary>
    public static DungeonSpawnWeights Spread(RectInt interior, int bands, IReadOnlyList<Vector2> guardPoints, float guardWeight, float guardRadius)
        => new DungeonSpawnWeights(DungeonSpawnPlacement.Spread, bands, interior, 0f, 0f, 0f, guardPoints, guardWeight, guardRadius);

    /// <summary>
    /// 타고 입장(Focus) 가중. a·b = 광차 차체 선분의 뒤·앞 끝(맵 좌표, b − a가 진행 방향 — 같으면 한쪽 규칙을 끈다), scale = 가까움 척도(rideNearScale),
    /// clearance = 차체 여유(rideCartClearance), lane = 빈 광차 진행 레일 점(실은 광차는 빈 목록), laneHalfWidth = 진행 띠 반폭.
    /// </summary>
    public static DungeonSpawnWeights Focus(Vector2 a, Vector2 b, float scale, float clearance, IReadOnlyList<Vector2> lane, float laneHalfWidth,
        IReadOnlyList<Vector2> guardPoints, float guardWeight, float guardRadius)
    {
        var weights = new DungeonSpawnWeights(DungeonSpawnPlacement.Focus, 0, default, scale, clearance, laneHalfWidth, guardPoints, guardWeight, guardRadius);
        weights.SetFocus(a, b, lane);
        return weights;
    }

    /// <summary>Spread 또는 Focus.</summary>
    public DungeonSpawnPlacement Placement { get; }
    /// <summary>TryPick 가중 오버로드에 넘기는 점 가중(할당 없이 같은 대리자).</summary>
    public Func<Vector2, float> Weight => weight;
    /// <summary>Focus 한쪽 무리(D75): +1 진행 방향 앞쪽, −1 뒤쪽, 0 쪽 규칙 없음(Spread·방향 없음·Prepare 전).</summary>
    public int Side { get; private set; }
    /// <summary>Prepare가 잰 앞·뒤 반평면의 후보 가중 합(검사용).</summary>
    public double FrontWeight { get; private set; }
    public double RearWeight { get; private set; }
    /// <summary>고른 쪽에서 자리를 찾지 못해 반대쪽으로 보충한 수(D75 — 생성 직전 다시 고르기 포함, 회귀가 읽는다).</summary>
    public int Supplements { get; private set; }
    /// <summary>Focus 차체 선분·진행 방향·진행 레일 점(맵 좌표, 검사용).</summary>
    public Vector2 FocusA => a;
    public Vector2 FocusB => b;
    public Vector2 Forward => forward;
    public IReadOnlyList<Vector2> FocusLane => lane;
    /// <summary>Spread 띠 수와 띠별로 놓인 적 수(검사용).</summary>
    public int BandCount => bandCount;
    public int PlacedInBand(int band) => band >= 0 && band < bandCount ? bandCounts[band] : 0;
    /// <summary>Spread 잔해 우선(D80)이 켜졌는지(Spread·띠 있음·잔해 기준점 있음·가중 &gt; 0·반경 &gt; 0).</summary>
    public bool GuardFirst => guardFirst;
    /// <summary>Prepare가 잰 띠의 잔해 가중 질량(GuardMassFloor 미만은 0, 잔해 우선이 꺼져 있으면 0 — 검사용).</summary>
    public float BandMass(int band) => guardFirst && band >= 0 && band < bandCount ? bandMass[band] : 0f;
    /// <summary>마지막 고르기의 Spread 목표 띠(첫 고르기 전·띠 없음이면 −1 — 검사용).</summary>
    public int TargetBand => targetBand;
    /// <summary>
    /// Spread 잔해 우선(D80): 열린 띠에 들어갈 자리가 없어 닫기를 풀고 다시 고른 뒤 자리를 찾은 수(검사용). 이때만 띠 상한을 넘을 수 있다
    /// (열린 띠의 후보는 모두 가중 &gt; 0이라, 다시 고른 자리는 늘 닫힌 띠다).
    /// </summary>
    public int GuardReopens { get; private set; }
    /// <summary>Spread 잔해 우선(D80): 열린 띠가 없어(묶음 수가 상한 여유보다 클 때) 기본 규칙으로 고른 수(검사용).</summary>
    public int GuardFallbacks { get; private set; }

    /// <summary>놓인 적이 모두 total마리일 때 띠 하나의 상한(A4): ceil(total / 띠 수) + 1(띠가 없으면 제한 없음).</summary>
    public int BandCap(int total) => bandCount > 0 ? (Mathf.Max(0, total) + bandCount - 1) / bandCount + 1 : int.MaxValue;

    /// <summary>x가 든 Spread 띠 번호(띠가 없으면 −1).</summary>
    public int BandOf(float x)
    {
        if (bandCount <= 0 || bandWidth <= 0f) return -1;
        return Mathf.Clamp(Mathf.FloorToInt((x - bandX0) / bandWidth), 0, bandCount - 1);
    }

    /// <summary>
    /// Focus 차체 선분·진행 레일을 바꾼다(생성 직전 다시 고르기 때 지금 광차 자리). 고른 쪽은 월드 방향으로 유지한다
    /// (광차가 방향을 바꿔 진행 방향이 반대가 되면 Side 부호를 뒤집어 이미 나온 무리와 같은 쪽에 둔다).
    /// </summary>
    public void SetFocus(Vector2 rear, Vector2 front, IReadOnlyList<Vector2> lanePoints)
    {
        var previous = forward;
        a = rear;
        b = front;
        center = (a + b) * .5f;
        var d = b - a;
        forward = d.sqrMagnitude > 1e-8f ? d.normalized : Vector2.zero;
        if (Side != 0 && previous != Vector2.zero && forward != Vector2.zero && Vector2.Dot(previous, forward) < 0f) Side = -Side;
        lane.Clear();
        if (lanePoints != null) lane.AddRange(lanePoints);
        if (lane.Count == 0) { laneBounds = default; return; }
        float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
        foreach (var p in lane)
        {
            xMin = Mathf.Min(xMin, p.x); yMin = Mathf.Min(yMin, p.y);
            xMax = Mathf.Max(xMax, p.x); yMax = Mathf.Max(yMax, p.y);
        }
        laneBounds = Rect.MinMaxRect(xMin - laneHalf, yMin - laneHalf, xMax + laneHalf, yMax + CartColumnHeight + laneHalf);
    }

    /// <summary>
    /// 첫 고르기 전에 한 번(맵의 Player 거리를 정한 뒤): Spread는 띠 순서를 rng로 섞고, Focus는 앞·뒤 반평면 중 후보 가중 합이 큰 쪽을 고른다(같으면 앞, D75).
    /// 가중 합은 Player 거리 밖의 모든 후보(지상·공중·레일 받침)를 발 기준(크기 0 몸)으로 잰다.
    /// Spread 잔해 우선(D80)이 켜져 있으면 같은 후보로 띠별 잔해 가중 질량도 잰다(난수를 쓰지 않는다).
    /// </summary>
    public void Prepare(DungeonSpawnPointMap map, System.Random rng)
    {
        if (Placement == DungeonSpawnPlacement.Spread)
        {
            if (rng != null)
                for (int i = bandOrder.Length - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    (bandOrder[i], bandOrder[j]) = (bandOrder[j], bandOrder[i]);
                }
            if (guardFirst) MeasureBandMass(map);
            return;
        }
        Side = 0;
        FrontWeight = RearWeight = 0d;
        if (Placement != DungeonSpawnPlacement.Focus || map == null || forward == Vector2.zero) return;
        bodySize = Vector2.zero;
        Vector2 player = map.PlayerFeet + new Vector2(0f, DungeonSpawnPointMap.PlayerBodyLift);
        float clear = map.PlayerClearance, clearSq = clear * clear;
        double front = 0d, rear = 0d;
        void Add(in DungeonSpawnCandidate c)
        {
            if (c.weight <= 0f) return;
            if (clear > 0f && (c.feet - player).sqrMagnitude < clearSq) return;
            float w = c.weight * Evaluate(c.feet);
            if (!(w > 0f)) return;
            if (Vector2.Dot(c.feet - center, forward) >= 0f) front += w;
            else rear += w;
        }
        var all = map.Candidates;
        for (int i = 0; i < all.Count; i++) Add(all[i]);
        var rails = map.RailCandidates;
        for (int i = 0; i < rails.Count; i++) Add(rails[i]);
        FrontWeight = front;
        RearWeight = rear;
        Side = front >= rear ? 1 : -1;
    }

    /// <summary>
    /// body 하나를 고른다(map.TryPick 가중 오버로드). Spread는 목표 띠를 정하고, Focus는 고른 쪽에서 먼저 찾은 뒤 없으면 반대쪽으로 보충한다(Supplements +1).
    /// 고른 자리는 부르는 쪽이 Placed로 알린다(Spread 띠 수). 한 마리를 놓는 고르기로 본다(count 1).
    /// </summary>
    public bool TryPick(DungeonSpawnPointMap map, DungeonSpawnBody body, System.Random rng, IReadOnlyList<Rect> occupied, out Vector2 feet)
        => TryPick(map, body, rng, occupied, 1, out feet);

    /// <summary>
    /// count = 이 고르기로 놓을 수(묶음이면 묶음 수 — 뒤이어 Placed(feet, count)로 알릴 값). Spread 잔해 우선(D80)의 띠 상한에만 쓰고,
    /// 잔해 우선이 꺼져 있으면 쓰지 않는다(기존 오버로드와 결과·난수 소비가 같다).
    /// </summary>
    public bool TryPick(DungeonSpawnPointMap map, DungeonSpawnBody body, System.Random rng, IReadOnlyList<Rect> occupied, int count, out Vector2 feet)
    {
        feet = default;
        if (map == null) return false;
        bodySize = body.size;
        if (guardFirst)
        {
            if (GuardTarget(count))
            {
                // D80: 열린 띠(상한 미만)에서 먼저 고르고, 열린 띠에 들어갈 자리가 하나도 없을 때만 닫기를 풀고 한 번 더 고른다
                // (띠 안 1·밖 .05 — 자리 가용성은 기본 규칙과 같다. 이 경우만 상한을 넘을 수 있어 GuardReopens로 센다).
                bool found = map.TryPick(body, rng, occupied, weight, out feet);
                shutting = false;
                if (found) return true;
                if (!map.TryPick(body, rng, occupied, weight, out feet)) return false;
                GuardReopens++;
                return true;
            }
            GuardFallbacks++;
        }
        if (bandCount > 0)
        {
            int best = bandOrder[0];
            for (int k = 1; k < bandOrder.Length; k++)
                if (bandCounts[bandOrder[k]] < bandCounts[best]) best = bandOrder[k];
            targetBand = best;
        }
        if (map.TryPick(body, rng, occupied, weight, out feet)) return true;
        if (Side == 0) return false;
        Side = -Side;
        bool ok = map.TryPick(body, rng, occupied, weight, out feet);
        Side = -Side;
        if (ok) Supplements++;
        return ok;
    }

    /// <summary>고른 자리에 count마리를 놓았다(Spread 띠 수).</summary>
    public void Placed(Vector2 feet, int count)
    {
        int band = BandOf(feet.x);
        if (band >= 0) bandCounts[band] += Mathf.Max(1, count);
    }

    // D80 목표 띠: 이번에 count마리를 더하면 k = 놓인 수 + count. 띠 수 + count ≤ BandCap(k)인 띠만 연다(나머지는 닫아 밖 가중도 0).
    // 연 띠 중 잔해 가중 질량이 큰 띠 → 같으면 놓인 수가 적은 띠 → 같으면 시드로 섞은 순서 앞쪽. 연 띠가 없으면 false(기본 규칙으로 고른다).
    // BandCap은 k에 대해 줄지 않으므로, 매 고르기에서 닫힌 띠에 놓지 않으면 마지막 수 n에서도 모든 띠 ≤ ceil(n / 띠 수) + 1이다.
    private bool GuardTarget(int count)
    {
        shutting = false;
        if (bandCount <= 0) return false;
        int adding = Mathf.Max(1, count), placed = 0;
        for (int i = 0; i < bandCount; i++) placed += bandCounts[i];
        int cap = BandCap(placed + adding);
        int best = -1;
        for (int k = 0; k < bandOrder.Length; k++)
        {
            int band = bandOrder[k];
            bool open = bandCounts[band] + adding <= cap;
            bandShut[band] = !open;
            if (!open) continue;
            if (best < 0 || bandMass[band] > bandMass[best] || (bandMass[band] == bandMass[best] && bandCounts[band] < bandCounts[best])) best = band;
        }
        if (best < 0) return false;
        targetBand = best;
        shutting = true;
        return true;
    }

    // D80 띠 질량: Player 거리 밖의 모든 후보(지상·공중·레일 받침, 발 기준)에 대해 후보 가중 × (잔해 가중 − 1)을 그 발이 든 띠에 더한다.
    // GuardMassFloor 미만은 0(잔해에서 먼 띠의 가우스 꼬리는 '질량 0'으로 본다). Prepare와 같은 후보·Player 기준, 난수 없음.
    private void MeasureBandMass(DungeonSpawnPointMap map)
    {
        Array.Clear(bandMass, 0, bandMass.Length);
        if (map == null) return;
        Vector2 player = map.PlayerFeet + new Vector2(0f, DungeonSpawnPointMap.PlayerBodyLift);
        float clear = map.PlayerClearance, clearSq = clear * clear;
        var sums = new double[bandCount];
        void Add(in DungeonSpawnCandidate c)
        {
            if (c.weight <= 0f) return;
            if (clear > 0f && (c.feet - player).sqrMagnitude < clearSq) return;
            float extra = GuardFactor(c.feet) - 1f;
            if (!(extra > 0f)) return;
            sums[BandOf(c.feet.x)] += (double)c.weight * extra;
        }
        var all = map.Candidates;
        for (int i = 0; i < all.Count; i++) Add(all[i]);
        var rails = map.RailCandidates;
        for (int i = 0; i < rails.Count; i++) Add(rails[i]);
        for (int band = 0; band < bandCount; band++) bandMass[band] = sums[band] >= GuardMassFloor ? (float)sums[band] : 0f;
    }

    /// <summary>알림 문구(구성 notes).</summary>
    public string Describe()
    {
        string guard = guards.Count > 0 && guardWeight > 0f && guardRadius > 0f ? $" · 잔해 가중 출입구 {guards.Count}곳(1 + {guardWeight:0.##}·exp(−(d/{guardRadius:0.#})²))" : " · 잔해 가중 없음";
        if (Placement == DungeonSpawnPlacement.Spread)
        {
            if (bandCount <= 0) return "흩어 배치(띠 없음)" + guard;
            var counts = new string[bandCount];
            for (int i = 0; i < bandCount; i++) counts[i] = bandCounts[i].ToString();
            string first = "";
            if (guardFirst)
            {
                var masses = new string[bandCount];
                for (int i = 0; i < bandCount; i++) masses[i] = bandMass[i].ToString("0.#");
                first = $" · 잔해 우선 띠(질량 {string.Join("/", masses)}, 띠 상한 ceil(n/{bandCount})+1, 닫기 풀고 다시 고름 {GuardReopens}, 연 띠 없어 기본 규칙 {GuardFallbacks})";
            }
            return $"흩어 배치: 띠 {bandCount}개(순서 {string.Join(",", bandOrder)} · 띠별 {string.Join("/", counts)}마리)" + guard + first;
        }
        string side = Side > 0 ? "앞쪽" : Side < 0 ? "뒤쪽" : "쪽 규칙 없음";
        return $"광차 근처: 차체 ({a.x:0.#},{a.y:0.#})–({b.x:0.#},{b.y:0.#}) · exp(−d/{scale:0.#}) · 차체 여유 {clearance:0.#} · 진행 띠 {lane.Count}점 ±{laneHalf:0.#}"
            + $" · 한쪽 무리 {side}(가중 합 앞 {FrontWeight:0.#}/뒤 {RearWeight:0.#}) · 반대쪽 보충 {Supplements}" + guard;
    }

    // ── 가중 ──

    private float Evaluate(Vector2 feet)
    {
        float w = 1f;
        if (Placement == DungeonSpawnPlacement.Spread)
        {
            if (targetBand >= 0)
            {
                int band = BandOf(feet.x);
                if (band != targetBand)
                {
                    // D80: 잔해 우선 고르기 중에는 상한에 닿은 띠에 밖 가중도 주지 않는다(꺼져 있으면 shutting은 늘 거짓 — 기본 규칙 그대로).
                    if (shutting && bandShut[band]) return 0f;
                    w = SpreadOutside;
                }
            }
        }
        else if (Placement == DungeonSpawnPlacement.Focus)
        {
            if (Side != 0 && Vector2.Dot(feet - center, forward) * Side < 0f) return 0f;
            var rect = new Rect(feet.x - bodySize.x * .5f, feet.y, bodySize.x, bodySize.y);
            if (clearance > 0f && ColumnWithin(rect, a, b, clearance)) return 0f;
            if (laneHalf > 0f && lane.Count > 0 && LaneWithin(rect)) return 0f;
            float d = Mathf.Sqrt(SqrPointSegment(feet, a, b));
            w = scale > 0f ? Mathf.Exp(-d / scale) : 1f;
        }
        return w * GuardFactor(feet);
    }

    private float GuardFactor(Vector2 feet)
    {
        if (guards.Count == 0 || guardWeight <= 0f || guardRadius <= 0f) return 1f;
        float best = float.MaxValue;
        for (int i = 0; i < guards.Count; i++) best = Mathf.Min(best, (feet - guards[i]).sqrMagnitude);
        return 1f + guardWeight * Mathf.Exp(-best / (guardRadius * guardRadius));
    }

    // 몸 사각형이 빈 광차 진행 레일 기둥(점 사이 구간마다)에서 laneHalf 안인지.
    private bool LaneWithin(Rect rect)
    {
        if (!laneBounds.Overlaps(rect)) return false;
        if (lane.Count == 1) return ColumnWithin(rect, lane[0], lane[0], laneHalf);
        for (int i = 1; i < lane.Count; i++)
            if (ColumnWithin(rect, lane[i - 1], lane[i], laneHalf)) return true;
        return false;
    }

    // 몸 사각형과 기둥(선분 p–q를 위로 CartColumnHeight만큼 쓴 평행사변형) 사이 거리가 threshold보다 작은지(겹치면 0).
    private bool ColumnWithin(Rect rect, Vector2 p, Vector2 q, float threshold)
    {
        float xMin = Mathf.Min(p.x, q.x), xMax = Mathf.Max(p.x, q.x);
        float yMin = Mathf.Min(p.y, q.y), yMax = Mathf.Max(p.y, q.y) + CartColumnHeight;
        float dx = Mathf.Max(Mathf.Max(xMin - rect.xMax, 0f), rect.xMin - xMax);
        float dy = Mathf.Max(Mathf.Max(yMin - rect.yMax, 0f), rect.yMin - yMax);
        float limit = threshold * threshold;
        if (dx * dx + dy * dy >= limit) return false;   // 외접 상자 거리는 실제 거리의 하한
        polyA[0] = new Vector2(rect.xMin, rect.yMin);
        polyA[1] = new Vector2(rect.xMax, rect.yMin);
        polyA[2] = new Vector2(rect.xMax, rect.yMax);
        polyA[3] = new Vector2(rect.xMin, rect.yMax);
        var up = new Vector2(0f, CartColumnHeight);
        polyB[0] = p;
        polyB[1] = q;
        polyB[2] = q + up;
        polyB[3] = p + up;
        return SqrConvexDistance(polyA, polyB) < limit;
    }

    // 두 볼록 사각형 사이 거리의 제곱(겹치면 0). 분리축(x·y축 + 두 도형의 변 법선)으로 겹침을 보고, 아니면 꼭짓점–변 거리의 최솟값.
    private static float SqrConvexDistance(Vector2[] p, Vector2[] q)
    {
        if (!Separated(p, q, Vector2.right) && !Separated(p, q, Vector2.up) && !SeparatedByEdges(p, q, p) && !SeparatedByEdges(p, q, q)) return 0f;
        float best = float.MaxValue;
        for (int i = 0; i < p.Length; i++)
            for (int j = 0; j < q.Length; j++) best = Mathf.Min(best, SqrPointSegment(p[i], q[j], q[(j + 1) % q.Length]));
        for (int i = 0; i < q.Length; i++)
            for (int j = 0; j < p.Length; j++) best = Mathf.Min(best, SqrPointSegment(q[i], p[j], p[(j + 1) % p.Length]));
        return best;
    }

    private static bool SeparatedByEdges(Vector2[] p, Vector2[] q, Vector2[] edges)
    {
        for (int i = 0; i < edges.Length; i++)
        {
            var e = edges[(i + 1) % edges.Length] - edges[i];
            var axis = new Vector2(-e.y, e.x);
            if (axis.sqrMagnitude < 1e-12f) continue;
            if (Separated(p, q, axis)) return true;
        }
        return false;
    }

    private static bool Separated(Vector2[] p, Vector2[] q, Vector2 axis)
    {
        float pMin = float.MaxValue, pMax = float.MinValue, qMin = float.MaxValue, qMax = float.MinValue;
        for (int i = 0; i < p.Length; i++) { float v = Vector2.Dot(p[i], axis); pMin = Mathf.Min(pMin, v); pMax = Mathf.Max(pMax, v); }
        for (int i = 0; i < q.Length; i++) { float v = Vector2.Dot(q[i], axis); qMin = Mathf.Min(qMin, v); qMax = Mathf.Max(qMax, v); }
        return pMax < qMin || qMax < pMin;
    }

    private static float SqrPointSegment(Vector2 point, Vector2 s0, Vector2 s1)
    {
        var d = s1 - s0;
        float len = d.sqrMagnitude;
        float t = len > 1e-12f ? Mathf.Clamp01(Vector2.Dot(point - s0, d) / len) : 0f;
        return (point - (s0 + d * t)).sqrMagnitude;
    }
}
