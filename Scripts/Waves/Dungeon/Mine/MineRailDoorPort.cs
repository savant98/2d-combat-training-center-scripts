using System;
using UnityEngine;

/// <summary>
/// 던전 출입구 레일 포트(2026-12-08 광차 P2 2단계). 방 기록(MineCartFleet)이 방을 세울 때 출입구 자리마다 만들어 레일 망에 올린다.
/// 레일의 막다른 끝이 출입구 파인 칸 바닥(출입구 가운데 x, 바닥선)에서 Reach칸 안이면 이 포트에 붙는다.
/// - 열린 출입구(PortalOpen): 광차는 감속 없이 달려가 차체 앞이 파인 칸 바깥 가장자리에 닿기 전(가운데에서 바깥쪽 −0.25칸)에 터널로 들어간다(Transit).
///   그 너머는 방 밖 벽이라 끝까지 가면 차체 앞이 벽에 부딪혀 폭발한다.
/// - 잠긴·봉인된 출입구, 잔해로 막힌 출입구(DoorState.Blocked — 열림이 아니므로 PortalOpen false), 연결되지 않은 자리(출입구 대신 벽 — Sealed):
///   막다른 끝처럼 감속해 파인 칸(잠그면 고체) 앞에서 선다(Parked).
/// 정차 간격은 실제 레일 끝 위치(BindEnd — 레일 망이 붙일 때 알려 준다)에서 잰다. 파인 칸 안 레일은 수평으로 둔다(가로 거리로 잰다).
/// </summary>
public sealed class MineRailDoorPort : IMineRailPortal
{
    /// <summary>레일 끝을 붙이는 거리(칸 — 출입구 파인 칸 2칸 너비를 덮는다).</summary>
    public const float Reach = 1.25f;
    /// <summary>광차 차체 반 길이(칸 — 폐광 3차 G9: 조합 광차 앞 3.44·뒤 3.45 중 긴 쪽. 핀에서 차체 앞끝까지 — 어느 쪽이 앞장서도 벽에 닿지 않게).</summary>
    public const float HalfBody = 3.45f;
    /// <summary>차체 앞과 벽 사이에 남기는 틈(칸).</summary>
    public const float TipMargin = .1f;

    private readonly float centerX, floorY, outward;
    private readonly Action<MineRailDoorPort, MineCart> arrived;
    private float endX;

    /// <summary>출입구(연결되지 않은 자리면 null).</summary>
    public DungeonDoor Door { get; }
    public int RoomId { get; }
    public int Socket { get; }
    /// <summary>연결되지 않은 자리(출입구 대신 벽)인지.</summary>
    public bool Sealed => Door == null;
    /// <summary>바깥쪽 가로 부호(오른쪽 출입구 +1, 왼쪽 −1).</summary>
    public float Outward => outward;

    private MineRailDoorPort(float centerX, float floorY, float outward, DungeonDoor door, int room, int socket, Action<MineRailDoorPort, MineCart> arrived)
    {
        this.centerX = centerX;
        this.floorY = floorY;
        this.outward = outward >= 0f ? 1f : -1f;
        this.arrived = arrived;
        Door = door;
        RoomId = room;
        Socket = socket;
        endX = centerX;
    }

    /// <summary>세워진 출입구의 포트.</summary>
    public static MineRailDoorPort ForDoor(DungeonDoor door, Action<MineRailDoorPort, MineCart> arrived)
        => new MineRailDoorPort(door.transform.position.x, door.FloorY, door.Outward.x, door, door.RoomId, door.Socket, arrived);

    /// <summary>연결되지 않은 출입구 자리(벽)의 포트. 자리는 방 데이터의 출입구 루트(파인 칸 2×3 가운데, 방 로컬)다.</summary>
    public static MineRailDoorPort ForWall(int room, DungeonDoorPlacement placement, Vector3 origin)
    {
        Vector2 local = placement.info.position;
        float sign = placement.info.side == DungeonDoorSide.Right ? 1f : -1f;
        return new MineRailDoorPort(origin.x + local.x, origin.y + local.y - DungeonDoor.Height * .5f, sign, null, room, placement.socket, null);
    }

    // ── IMineRailPortal ─────────────────────────────

    public Vector2 StopPoint => new Vector2(centerX, floorY);
    public float AttachTolerance => Reach;
    public bool PortalOpen => Door != null && Door.isActiveAndEnabled && Door.State == DungeonDoor.DoorState.Open;
    public float StopGap => PortalOpen ? OpenGap : ClosedGap;
    public void BindEnd(Vector2 end) => endX = end.x;
    public void CartArrived(MineCart cart) => arrived?.Invoke(this, cart);

    /// <summary>열린 출입구: 레일 끝에서 터널 진입 자리(광차 원점)까지 거리. 도착할 때도 이 자리에 광차를 세운다.</summary>
    public float OpenGap => Mathf.Max(0f, (endX - TransitX) * outward);
    /// <summary>닫힌 출입구·벽: 레일 끝에서 정차 자리(차체 앞이 파인 칸 안쪽 가장자리 앞)까지 거리.</summary>
    public float ClosedGap => Mathf.Max(0f, (endX - ClosedX) * outward);

    // 차체 앞(원점 + 바깥쪽 HalfBody)이 파인 칸 바깥 가장자리(가운데 + 바깥쪽 Depth/2)보다 TipMargin 안.
    private float TransitX => centerX + outward * (DungeonDoor.Depth * .5f - HalfBody - TipMargin);
    // 차체 앞이 파인 칸 안쪽 가장자리(가운데 − 바깥쪽 Depth/2)보다 TipMargin 앞.
    private float ClosedX => centerX - outward * (DungeonDoor.Depth * .5f + HalfBody + TipMargin);
}
