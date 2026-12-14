using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>기존 방 전투와 동시에 유지하는 비밀 공간 한 곳의 실행 데이터다.</summary>
public sealed class DungeonSecretRoom
{
    private static readonly Vector2Int ChamberOffset = new(0, -112);

    public int HostId { get; private set; }
    public int WallPropIndex { get; set; }
    public int ColorSlot { get; private set; }
    public int Digit { get; private set; }
    public DungeonDoorSocket Opening { get; private set; }
    public Vector2Int MapUnit { get; private set; }
    public Vector2Int HostUnit { get; private set; }
    public DungeonRoomData Chamber { get; private set; }
    public DungeonRoomDetail MapDetail { get; private set; }
    public WaveMapCell[] OpenCells { get; private set; }
    public WaveMapCell[] HatchOpenCells { get; private set; }
    public Vector2 ChamberFace { get; private set; }
    public Vector2 ProjectionPosition { get; private set; }
    public Vector2 TerminalPosition { get; private set; }
    // 비밀방의 전투 공간은 코스 길이와 관계없이 단말기 바닥을 기준으로 정한다.
    public Rect Arena { get; private set; }
    public Vector2 ArenaEntrance => Arena.min;
    public Vector2 EntryPoint => Solved ? ArenaEntrance + new Vector2(2f, .755f) : ToChamber;
    public bool RepairTaken { get; set; }
    public Vector2 GatePosition { get; private set; }
    public bool IsBossGateChamber { get; private set; }
    public Vector2 HostFace => new(Opening.wallFaceX, Opening.floorY);
    public int Direction => Opening.side == DungeonDoorSide.Right ? 1 : -1;
    public int ChamberDirection => IsBossGateChamber ? 1 : -1;
    public bool WallBroken { get; set; }
    public bool Visited { get; set; }
    public bool Solved { get; set; }
    public bool AmbushActive { get; set; }
    public int EncounterOrder { get; set; } = -1;
    public Vector2 ToChamber => ChamberFace + new Vector2(-ChamberDirection * 2f, .755f);
    public Vector2 ToHost => HostFace + new Vector2(-Direction * 2f, .755f);

    private struct Candidate
    {
        public DungeonRoomData room;
        public DungeonDoorSocket socket;
    }

    internal static DungeonSecretRoom[] Build(DungeonFloor floor, Func<DungeonRoomTemplateSO, int[]> styles)
    {
        var asset = floor.settings.secretEvent;
        if (asset == null || asset.rooms == null || asset.rooms.Length != CombatSecretEventSO.RoomCount
            || asset.breakableWall == null || asset.projection == null) return Array.Empty<DungeonSecretRoom>();

        var random = new System.Random(floor.layout.seed ^ 0x568ACB);
        var candidates = new List<Candidate>();
        foreach (var room in floor.rooms.OrderBy(_ => random.Next()))
            AddCandidates(room, candidates);
        var reserved = new HashSet<Vector2Int>(floor.layout.occupancy.Keys);
        var usedRooms = new HashSet<int>();
        var colors = Enumerable.Range(0, CombatSecretEventSO.ColorCount).OrderBy(_ => random.Next()).ToArray();
        var secrets = new List<DungeonSecretRoom>(CombatSecretEventSO.RoomCount);
        foreach (var candidate in candidates.OrderBy(c =>
            floor.layout.occupancy.ContainsKey(c.room.node.gridOrigin + c.socket.unit + DungeonShapes.Outward(c.socket.side))))
        {
            if (!usedRooms.Add(candidate.room.Id)) continue;
            var template = asset.rooms[secrets.Count];
            if (template == null || !TryCreate(floor.rooms.Length + secrets.Count, template, styles(template),
                candidate, reserved, colors[secrets.Count], random.Next(10), out var secret))
                return Array.Empty<DungeonSecretRoom>();
            secrets.Add(secret);
            if (secrets.Count == CombatSecretEventSO.RoomCount) return secrets.ToArray();
        }
        Debug.LogError("[DungeonSecretRoom] 비밀 공간 네 곳을 연결할 수 있는 벽을 찾지 못했습니다.", asset);
        return Array.Empty<DungeonSecretRoom>();
    }

    private static void AddCandidates(DungeonRoomData room, List<Candidate> list)
    {
        if (room.Kind != DungeonRoomKind.Combat) return;
        var solids = new HashSet<Vector2Int>(room.cells.Where(c => c.kind == WaveCellKind.Platform).Select(c => c.position));
        foreach (var placement in room.doors)
        {
            if (!placement.Connected && HasApproach(room, solids, placement.info))
                list.Add(new Candidate { room = room, socket = placement.info });
        }

        // 관을 모두 쓰는 방에도 기존 바닥과 벽이 만나는 여유 구간은 입구가 될 수 있다.
        var bounds = room.interior;
        var size = DungeonShapes.Size(room.node.template.shape);
        foreach (var side in new[] { DungeonDoorSide.Left, DungeonDoorSide.Right })
        {
            bool right = side == DungeonDoorSide.Right;
            int face = Mathf.RoundToInt(right ? bounds.xMax : bounds.xMin);
            for (int y = Mathf.RoundToInt(bounds.yMin); y <= bounds.yMax - DungeonDoor.Height; y++)
            {
                int row = Mathf.Clamp(Mathf.FloorToInt((y + .5f - bounds.yMin) / bounds.height * size.y), 0, size.y - 1);
                var unit = new Vector2Int(right ? size.x - 1 : 0, row);
                if (!DungeonShapes.Contains(room.node.template.shape, unit)) continue;
                int cutX = right ? face : face - DungeonDoor.Depth;
                var socket = new DungeonDoorSocket
                {
                    side = side,
                    unit = unit,
                    wallFaceX = face,
                    floorY = y,
                    carve = new RectInt(cutX, y, DungeonDoor.Depth, DungeonDoor.Height),
                };
                if (!HasApproach(room, solids, socket)) continue;
                list.Add(new Candidate { room = room, socket = socket });
                break;
            }
        }
    }

    private static bool HasApproach(DungeonRoomData room, HashSet<Vector2Int> solid, DungeonDoorSocket socket)
    {
        if (room.doors.Any(d => d.Connected && d.info.side == socket.side
            && Mathf.Abs(d.info.wallFaceX - socket.wallFaceX) < 3 && Mathf.Abs(d.info.floorY - socket.floorY) < 4))
            return false;
        bool right = socket.side == DungeonDoorSide.Right;
        int sign = right ? 1 : -1;
        int faceCell = socket.wallFaceX + (right ? 0 : -1);
        for (int x = -2; x < 3; x++)
        {
            int column = faceCell + sign * x;
            if (!solid.Contains(new Vector2Int(column, socket.floorY - 1))) return false;
            for (int y = 0; y < DungeonDoor.Height; y++)
                if (solid.Contains(new Vector2Int(column, socket.floorY + y)) != (x >= 0)) return false;
        }
        var stand = new Vector2(socket.wallFaceX - sign * 1.25f, socket.floorY);
        return !room.props.Any(p => p?.prefab != null
            && Mathf.Abs(p.spawnPosition.x - stand.x) < 1.3f
            && p.spawnPosition.y >= stand.y - .3f && p.spawnPosition.y < stand.y + DungeonDoor.Height
            && p.prefab.GetComponent<IDungeonPropTarget>() == null);
    }

    private static bool TryCreate(int id, DungeonRoomTemplateSO template, int[] styles, Candidate candidate,
        HashSet<Vector2Int> reserved, int color, int digit, out DungeonSecretRoom secret)
    {
        secret = null;
        var doors = new List<DungeonDoorSocket>();
        if (template.role != DungeonRoomRole.Secret || !template.TryGetCellBounds(out var box)
            || !template.TryReadDoors(doors, out _) || doors.Count != 1 || doors[0].side != DungeonDoorSide.Left)
            return false;
        var socket = doors[0];
        var objects = template.MapLayer.spawnObjects ?? Array.Empty<WaveSpawnInfo>();
        var projection = objects.FirstOrDefault(item => item?.prefab != null && item.prefab.TryGetComponent<DungeonSecretProjection>(out _));
        if (projection == null) return false;
        var terminal = objects.FirstOrDefault(item => item?.prefab != null && item.prefab.TryGetComponent<CombatSecretTerminal>(out _));
        var chamberCells = template.MapCells.Where(c => !socket.carve.Contains(c.position)).Select(c =>
        {
            c.position += ChamberOffset;
            c.style = c.style >= 0 && c.style < styles.Length ? styles[c.style] : 0;
            c.group = 0;
            return c;
        }).ToArray();
        int margin = DungeonRoomTemplateSO.WallThickness;
        var chamber = new DungeonRoomData
        {
            node = new DungeonRoomNode { id = id, template = template, kind = DungeonRoomKind.Secret },
            cells = chamberCells,
            // 관·단말기·중계 화면은 통로 연출에서 따로 관리한다. 원본 배치 좌표는 바꾸지 않는다.
            props = objects.Where(item => item?.prefab != null && item != terminal && item != projection
                    && !item.prefab.TryGetComponent<DungeonDoor>(out _))
                .Select(item => new WaveSpawnInfo
                {
                    prefab = item.prefab,
                    spawnPosition = item.spawnPosition + ChamberOffset,
                    rotationSteps = item.rotationSteps,
                    deviceSettings = item.deviceSettings,
                    isRequiredToClear = false,
                }).ToArray(),
            interior = new Rect(box.xMin + margin, box.yMin + margin + ChamberOffset.y,
                box.width - margin * 2, box.height - margin * 2),
            backdrop = template.ResolvedBackdrop,
            wallKit = template.wallKit,
        };
        var unit = candidate.room.node.gridOrigin + candidate.socket.unit;
        var mapUnit = unit + DungeonShapes.Outward(candidate.socket.side);
        if (!reserved.Add(mapUnit))
        {
            // 양쪽 격자가 이미 차 있으면 호스트 위·아래의 가까운 빈 지도 칸을 쓴다.
            for (int distance = 1; ; distance++)
            {
                mapUnit = unit + Vector2Int.up * distance;
                if (reserved.Add(mapUnit)) break;
                mapUnit = unit + Vector2Int.down * distance;
                if (reserved.Add(mapUnit)) break;
            }
        }
        Vector2 terminalPos = terminal != null
            ? terminal.spawnPosition + ChamberOffset
            : new Vector2(chamber.interior.center.x, chamber.interior.yMin);
        secret = new DungeonSecretRoom
        {
            HostId = candidate.room.Id,
            HostUnit = unit,
            MapUnit = mapUnit,
            ColorSlot = color,
            Digit = digit,
            Opening = candidate.socket,
            Chamber = chamber,
            ChamberFace = new Vector2(socket.wallFaceX, socket.floorY) + ChamberOffset,
            ProjectionPosition = projection.spawnPosition + ChamberOffset,
            TerminalPosition = terminalPos,
            Arena = new Rect(terminalPos.x - 12f, terminalPos.y, 24f, 13f),
            OpenCells = candidate.room.cells.Where(c => !candidate.socket.carve.Contains(c.position)).Concat(chamberCells).ToArray(),
        };
        secret.MapDetail = new DungeonRoomDetail
        {
            id = id,
            cells = chamber.cells,
            interior = chamber.interior,
            cellBounds = new RectInt(box.position + ChamberOffset, box.size),
            doors = new[] { new DungeonRoomDetailDoor { local = secret.ChamberFace + Vector2.up * 1.5f,
                side = DungeonDoorSide.Left, socket = 0, toRoom = secret.HostId } },
            points = Array.Empty<DungeonRoomDetailPoint>(),
        };
        return true;
    }

    /// <summary>
    /// Wave 2 Stomper 보스 방 왼쪽 벽 너머의 잠긴 문 전용 방을 구성한다.
    /// 보스 방 왼쪽 벽이 이미 다른 방과 연결되어 있지 않아야 하며, 오른쪽 출입구를 가진 비밀 방 템플릿(gateRoom)을 사용한다.
    /// </summary>
    internal static DungeonSecretRoom BuildBossGateChamber(DungeonFloor floor, CombatSecretEventSO asset, Func<DungeonRoomTemplateSO, int[]> styles)
    {
        if (floor == null || asset == null || asset.gateRoom == null || asset.breakableWall == null || asset.gate == null)
            return null;
        var boss = floor.layout != null ? floor.Room(floor.layout.bossRoom) : null;
        if (boss == null) return null;

        // 보스 방의 연결되지 않은 왼쪽 출입구 자리(또는 왼쪽 벽 바닥 구간)를 찾는다.
        DungeonDoorSocket hostSocket = default;
        bool foundSocket = false;
        foreach (var door in boss.doors)
        {
            if (door == null || door.Connected || door.info.side != DungeonDoorSide.Left) continue;
            hostSocket = door.info;
            foundSocket = true;
            break;
        }
        if (!foundSocket)
        {
            int face = Mathf.RoundToInt(boss.interior.xMin);
            int floorY = Mathf.RoundToInt(boss.interior.yMin);
            bool blockedByDoor = boss.doors.Any(d => d != null && d.Connected && d.info.side == DungeonDoorSide.Left);
            if (blockedByDoor)
            {
                Debug.LogWarning("[DungeonSecretRoom] 보스 방 왼쪽 벽이 이미 다른 방과 연결되어 잠긴 문 비밀 방을 붙이지 못했습니다.", asset);
                return null;
            }
            hostSocket = new DungeonDoorSocket
            {
                side = DungeonDoorSide.Left,
                unit = Vector2Int.zero,
                wallFaceX = face,
                floorY = floorY,
                carve = new RectInt(face - DungeonDoor.Depth, floorY, DungeonDoor.Depth, DungeonDoor.Height),
            };
        }

        var template = asset.gateRoom;
        var doors = new List<DungeonDoorSocket>();
        if (template.role != DungeonRoomRole.Secret || !template.TryGetCellBounds(out var box)
            || !template.TryReadDoors(doors, out _) || doors.Count != 1 || doors[0].side != DungeonDoorSide.Right)
            return null;

        var chamberSocket = doors[0];
        var styleMap = styles(template);
        var chamberCells = template.MapCells.Where(c => !chamberSocket.carve.Contains(c.position)).Select(c =>
        {
            c.position += ChamberOffset;
            c.style = c.style >= 0 && c.style < styleMap.Length ? styleMap[c.style] : 0;
            c.group = 0;
            return c;
        }).ToArray();

        int margin = DungeonRoomTemplateSO.WallThickness;
        int id = floor.rooms.Length + CombatSecretEventSO.RoomCount;
        var chamber = new DungeonRoomData
        {
            node = new DungeonRoomNode { id = id, template = template, kind = DungeonRoomKind.Secret },
            cells = chamberCells,
            interior = new Rect(box.xMin + margin, box.yMin + margin + ChamberOffset.y,
                box.width - margin * 2, box.height - margin * 2),
            backdrop = template.ResolvedBackdrop,
            wallKit = template.wallKit,
        };

        var objects = template.MapLayer?.spawnObjects ?? Array.Empty<WaveSpawnInfo>();
        var gateItem = objects.FirstOrDefault(item => item?.prefab != null && item.prefab.TryGetComponent<CombatSecretGate>(out _));
        Vector2 gatePosition = gateItem != null
            ? gateItem.spawnPosition + ChamberOffset
            : new Vector2(chamber.interior.center.x, chamber.interior.yMin);

        var hostUnit = boss.node.gridOrigin + hostSocket.unit;
        var baseOpen = boss.cells.Where(c => !hostSocket.carve.Contains(c.position)).Concat(chamberCells).ToArray();
        var hatchOpen = BuildHatchOpenCells(boss, hostSocket, chamberCells, gatePosition, styleMap);
        var secret = new DungeonSecretRoom
        {
            HostId = boss.Id,
            HostUnit = hostUnit,
            MapUnit = hostUnit + Vector2Int.left,
            ColorSlot = -1,
            Digit = -1,
            Opening = hostSocket,
            Chamber = chamber,
            ChamberFace = new Vector2(chamberSocket.wallFaceX, chamberSocket.floorY) + ChamberOffset,
            GatePosition = gatePosition,
            IsBossGateChamber = true,
            Solved = true,
            OpenCells = baseOpen,
            HatchOpenCells = hatchOpen,
        };
        secret.MapDetail = new DungeonRoomDetail
        {
            id = id,
            cells = chamber.cells,
            interior = chamber.interior,
            cellBounds = new RectInt(box.position + ChamberOffset, box.size),
            doors = new[]
            {
                new DungeonRoomDetailDoor
                {
                    local = secret.ChamberFace + Vector2.up * 1.5f,
                    side = DungeonDoorSide.Right,
                    socket = 0,
                    toRoom = boss.Id,
                },
            },
            points = Array.Empty<DungeonRoomDetailPoint>(),
        };
        return secret;
    }

    // 잠금해제장치의 바닥 해치가 열릴 때 중앙 바닥 6칸(폭 6, 깊이 3)을 파내고 아래로 이어지는 수직 추락 갱도 벽을 붙인다.
    private static WaveMapCell[] BuildHatchOpenCells(DungeonRoomData boss, DungeonDoorSocket hostSocket,
        WaveMapCell[] chamberCells, Vector2 gatePosition, int[] styleMap)
    {
        int centerX = Mathf.RoundToInt(gatePosition.x);
        int floorY = Mathf.RoundToInt(gatePosition.y);
        int holeMinX = centerX - 3;
        int holeMaxX = centerX + 2; // 6칸: centerX-3 .. centerX+2
        int wallStyle = styleMap != null && styleMap.Length > 0 ? styleMap[0] : 0;

        var list = new List<WaveMapCell>(boss.cells.Length + chamberCells.Length + 64);
        foreach (var c in boss.cells)
            if (!hostSocket.carve.Contains(c.position)) list.Add(c);

        var occupied = new HashSet<Vector2Int>();
        foreach (var c in chamberCells)
        {
            if (c.position.x >= holeMinX && c.position.x <= holeMaxX
                && c.position.y < floorY && c.position.y >= floorY - DungeonRoomTemplateSO.WallThickness)
                continue;
            list.Add(c);
            occupied.Add(c.position);
        }

        // 바닥 아래 수직 추락 갱도 양옆 전체(방 좌·우 끝까지)를 단단한 벽 덩어리로 채우고 최하단에 마감 캡을 둔다.
        // 1) 갱도 좌·우가 빈 공간으로 남지 않아 방 바닥 아래 흰색 외곽선·배경 노출이 완전히 사라지고,
        // 2) WaveRoomFloorShade가 통로 양옆 전체를 자연스럽게 검정 블라인더로 덮어 낙하 통로에만 시선이 집중되며,
        // 3) 실제 1.5초 물리 낙하(~32칸)가 절대 닿지 않는 깊이(52칸 아래) 마감 바닥으로 닫힌 연결 공간을 유지한다.
        int minChamberX = int.MaxValue;
        int maxChamberX = int.MinValue;
        foreach (var c in chamberCells)
        {
            if (c.position.x < minChamberX) minChamberX = c.position.x;
            if (c.position.x > maxChamberX) maxChamberX = c.position.x;
        }
        int leftFillMin = Mathf.Min(minChamberX, holeMinX - DungeonRoomTemplateSO.WallThickness);
        int rightFillMax = Mathf.Max(maxChamberX, holeMaxX + DungeonRoomTemplateSO.WallThickness);

        int chuteTop = floorY - DungeonRoomTemplateSO.WallThickness - 1;
        int chuteBottom = chuteTop - 48;
        int capBottom = chuteBottom - DungeonRoomTemplateSO.WallThickness;
        for (int y = chuteBottom; y <= floorY - 1; y++)
        {
            for (int x = leftFillMin; x < holeMinX; x++)
            {
                var left = new Vector2Int(x, y);
                if (occupied.Add(left))
                    list.Add(new WaveMapCell { position = left, kind = WaveCellKind.Platform, group = 0, style = wallStyle });
            }
            for (int x = holeMaxX + 1; x <= rightFillMax; x++)
            {
                var right = new Vector2Int(x, y);
                if (occupied.Add(right))
                    list.Add(new WaveMapCell { position = right, kind = WaveCellKind.Platform, group = 0, style = wallStyle });
            }
        }
        for (int y = capBottom; y < chuteBottom; y++)
        {
            for (int x = leftFillMin; x <= rightFillMax; x++)
            {
                var cap = new Vector2Int(x, y);
                if (occupied.Add(cap))
                    list.Add(new WaveMapCell { position = cap, kind = WaveCellKind.Platform, group = 0, style = wallStyle });
            }
        }
        return list.ToArray();
    }
}
