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
    public Vector2 ChamberFace { get; private set; }
    public Vector2 ProjectionPosition { get; private set; }
    public Vector2 HostFace => new(Opening.wallFaceX, Opening.floorY);
    public int Direction => Opening.side == DungeonDoorSide.Right ? 1 : -1;
    public bool WallBroken { get; set; }
    public bool Visited { get; set; }
    public Vector2 ToChamber => ChamberFace + new Vector2(2f, .755f);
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
        var projection = template.MapLayer.spawnObjects.FirstOrDefault(item => item?.prefab != null && item.prefab.TryGetComponent<DungeonSecretProjection>(out _));
        if (projection == null) return false;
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
}
