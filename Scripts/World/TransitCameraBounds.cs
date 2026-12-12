using Unity.Cinemachine;
using UnityEngine;

internal static class TransitCameraBounds
{
    internal static Rect TrainingInterior(TrainingRoomHost host)
    {
        var data = host.PlayData;
        var local = data != null ? WaveRoomState.LayoutAt(data, 0).bounds : new Rect(-4f, -3f, 26f, 17f);
        Vector2 a = host.transform.TransformPoint(local.min), b = host.transform.TransformPoint(local.max);
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    internal static void Apply(CinemachineCamera rideCamera, BoxCollider2D rideBounds, Rect world)
    {
        if (rideBounds == null) return;
        var t = rideBounds.transform;
        t.position = new Vector3(world.center.x, world.center.y, t.position.z);
        t.rotation = Quaternion.identity;
        rideBounds.offset = Vector2.zero;
        var scale = t.lossyScale;
        rideBounds.size = new Vector2(world.width / Mathf.Max(.0001f, Mathf.Abs(scale.x)), world.height / Mathf.Max(.0001f, Mathf.Abs(scale.y)));
        var confiner = rideCamera != null ? rideCamera.GetComponent<CinemachineConfiner2D>() : null;
        if (confiner != null) confiner.InvalidateBoundingShapeCache();
    }
}
