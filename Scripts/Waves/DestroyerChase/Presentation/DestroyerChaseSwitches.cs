using UnityEngine;

/// <summary>
/// 추격전의 레버와 옥상 문. 상호작용 지점(방 Prefab에 심은 FacilityInteractPoint)이 받은 입력을 규칙에 넘기고,
/// 레버와 셔터까지 이어지는 바닥 신호선을 그린다. 이미 쓴 지점은 꺼서 크레인 붙기 입력을 가로막지 않는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class DestroyerChaseSwitches : MonoBehaviour, IFacilityInteractTarget
{
    /// <summary>문 지점의 번호는 이 값 + 사건 번호. 레버 지점의 번호는 레버 번호 그대로다.</summary>
    public const int DoorSlot = 100;

    private const float SwingTime = 0.2f, SwingAngle = 0.62f, SightX = 12f, SightY = 3f;

    private static readonly Color32 Base = DestroyerChaseTheme.Rgb(0x22272f), BaseEdge = DestroyerChaseTheme.Rgb(0x6d7886), Body = DestroyerChaseTheme.Rgb(0x333a45),
        BodyEdge = DestroyerChaseTheme.Rgb(0x7f8b99), Handle = DestroyerChaseTheme.Rgb(0xa7b2bf), Wire = new(95, 184, 255, 90), WireUsed = new(127, 240, 255, 217);

    private DestroyerChaseSimulation sim;
    private FacilityInteractPoint[] points;
    private ChaseMeshBuilder mesh;
    private bool drawn;

    public void Configure(DestroyerChaseSimulation simulation, Material material)
    {
        sim = simulation;
        points = GetComponentsInChildren<FacilityInteractPoint>(true);
        mesh = new ChaseMeshBuilder("DestroyerChaseSwitches", ChaseMeshBuilder.RoomBounds(simulation.Course), 48);
        mesh.CreateRenderer("Levers", transform, material, 0, DestroyerChaseSorting.Switch);
    }

    private void OnDestroy() => mesh?.Dispose();

    // ------------------------------------------------------------------ 상호작용

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        sim != null && (point.Slot < DoorSlot ? sim.CanPullLever(point.Slot) : sim.CanOpenDoor(point.Slot - DoorSlot));

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        bool used = sim != null && (point.Slot < DoorSlot ? sim.PullLever(point.Slot) : sim.OpenDoor(point.Slot - DoorSlot));
        if (used) point.HideHint();
        else point.Reject();
    }

    private bool IsUsed(int slot) => slot < DoorSlot ? sim.LeverTimer(slot) != 0 : sim.IncidentTimer(slot - DoorSlot) != 0;

    // ------------------------------------------------------------------ 그림

    /// <summary>window = 카메라에 보이는 범위(방 좌표).</summary>
    public void Present(Rect window)
    {
        foreach (var point in points)
        {
            bool ready = !IsUsed(point.Slot);
            if (point.gameObject.activeSelf != ready) point.gameObject.SetActive(ready);
        }
        mesh.Clear();
        for (int i = 0; i < sim.Course.levers.Length; i++)
        {
            ChaseLever lever = sim.Course.levers[i];
            var at = new Vector2((float)lever.x, (float)lever.y);
            if (at.x < window.xMin - SightX || at.x > window.xMax + SightX || at.y < window.yMin - SightY || at.y > window.yMax + SightY) continue;
            Draw(at, lever.gate.x, (float)sim.LeverTimer(i));
        }
        if (mesh.QuadCount == 0 && !drawn) return;
        drawn = mesh.QuadCount > 0;
        mesh.Upload();
    }

    private void Draw(Vector2 at, float gateX, float time)
    {
        bool used = time > 0f;
        mesh.Box(Mathf.Min(at.x, gateX), at.y, Mathf.Abs(gateX - at.x), 0.05f, used ? WireUsed : Wire);
        if (used && time < DestroyerChaseSimulation.LeverTime)
            mesh.Box(Mathf.Lerp(at.x, gateX, time / (float)DestroyerChaseSimulation.LeverTime) - 0.2f, at.y - 0.03f, 0.4f, 0.12f, Color.white);

        mesh.Box(at.x - 0.62f, at.y, 1.24f, 0.2f, Base);
        mesh.Box(at.x - 0.62f, at.y + 0.17f, 1.24f, 0.05f, BaseEdge);
        mesh.Box(at.x - 0.325f, at.y + 0.155f, 0.65f, 0.69f, BodyEdge);
        mesh.Box(at.x - 0.275f, at.y + 0.205f, 0.55f, 0.59f, Body);

        float angle = Mathf.Lerp(SwingAngle, -SwingAngle, Mathf.SmoothStep(0f, 1f, time / SwingTime));
        var pivot = new Vector2(at.x, at.y + 0.72f);
        var up = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
        Color32 lamp = used ? DestroyerChasePalette.DeviceUsed : DestroyerChasePalette.Device;
        mesh.Tile(pivot + up * 0.525f, 0.13f, 1.05f, angle, Handle);
        mesh.Disc(pivot + up * 1.1f, 0.17f, lamp, ChaseMeshBuilder.Fill.Dot, false);
        mesh.Disc(new Vector2(at.x, at.y + 0.44f), 0.1f, lamp, ChaseMeshBuilder.Fill.Dot, false);
    }
}
