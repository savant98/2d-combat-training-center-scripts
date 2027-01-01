using UnityEngine;

/// <summary>
/// 던전 방 이동 중 화면을 덮는 통로 오버레이. 방 이동 연출(PipePassageEffectSO·MineCartPassageEffectSO)이 실행 중 UI Canvas(암전 바로 앞)에 한 번 만들어 재사용한다.
/// 그리는 그래픽(DungeonTunnelGraphic)만 바꿔 맵 컨셉마다 다른 통로를 보여 준다.
/// Prefab: 관 속 Assets/Resources/UI/DungeonPassageOverlay.prefab(tools/Unity/DungeonPassageSetup.cs), 폐광 갱도 Assets/Prefabs/UI/Dungeon/Mine*TunnelOverlay.prefab
/// (tools/Unity/MinePassageSetup.cs) — 모두 평소 꺼짐.
/// </summary>
/// <remarks>
/// 덮는 정도(head)와 걷히는 정도(tail)는 연출이 프레임마다 넘긴다. 연출이 끊겨(바깥에서 코루틴을 멈춤 등) 구동이 끊기면
/// 잠시 뒤 스스로 꺼져 화면이 덮인 채 남지 않는다. 리브의 흐름은 실제 시간(unscaledDeltaTime)으로 움직인다.
/// </remarks>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class DungeonPassageOverlay : MonoBehaviour
{
    [SerializeField, Tooltip("통로 속을 그리는 그래픽(관 속·폐광 갱도 등 — DungeonTunnelGraphic).")] private DungeonTunnelGraphic tunnel;
    [SerializeField, Min(.1f), Tooltip("연출이 이 시간(실제 초) 넘게 덮는 정도를 넘기지 않으면 스스로 끈다.")] private float idleTimeout = .75f;

    internal static DungeonPassageOverlay Current { get; private set; }
    private float lastDriven;
    private int lastDrivenFrame;

    public bool IsShowing => gameObject.activeSelf;
    public DungeonTunnelGraphic Tunnel => tunnel;

    /// <summary>direction(통과 진행 방향, 월드)으로 지나가는 통로 속을 보여 줄 준비를 한다. 아직 화면을 덮지 않는다(head 0).</summary>
    public void Begin(Vector2 direction)
    {
        if (tunnel == null) tunnel = GetComponentInChildren<DungeonTunnelGraphic>(true);
        if (tunnel != null)
        {
            tunnel.SetHeading(direction);
            tunnel.ResetFlow();
        }
        SetCoverage(0f, 0f);
    }

    /// <summary>출발 지점(월드 — 들어간 출입구)이 지금 화면에 보이는 자리에서 덮기가 시작되게 한다(그 기능이 있는 그래픽만). Begin 뒤에 부른다.</summary>
    public void FocusEntry(Vector3 world)
    {
        if (tunnel != null && TryViewport(world, out var viewport)) tunnel.SetEntryFocus(viewport);
    }

    /// <summary>도착 지점(월드 — 나올 출입구)이 화면에 보이는 자리로 걷기가 열리게 한다(그 기능이 있는 그래픽만). 카메라가 새 방을 비춘 뒤에 부른다.</summary>
    public void FocusExit(Vector3 world)
    {
        if (tunnel != null && TryViewport(world, out var viewport)) tunnel.SetExitFocus(viewport);
    }

    private static bool TryViewport(Vector3 world, out Vector2 viewport)
    {
        viewport = new Vector2(.5f, .5f);
        var view = Camera.main;
        if (view == null) return false;
        Vector3 point = view.WorldToViewportPoint(world);
        viewport = new Vector2(point.x, point.y);
        return !float.IsNaN(point.x) && !float.IsNaN(point.y);
    }

    /// <summary>head: 진행 방향 쪽에서 밀려와 덮은 정도(0~1), tail: 같은 방향으로 걷힌 정도(0~1). 꺼져 있으면 다시 켠다.</summary>
    public void SetCoverage(float head, float tail)
    {
        if (CoopSession.Instance is { Hosting:true }) Current = this;
        lastDriven = Time.unscaledTime;
        lastDrivenFrame = Time.frameCount;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        if (tunnel != null) tunnel.SetCoverage(head, tail);
    }

    public void Hide()
    {
        if (Current == this) Current = null;
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    private void Update()
    {
        if (tunnel != null) tunnel.Advance(Time.unscaledDeltaTime);
        // 연출이 프레임마다 구동하지 않으면(멈춘 코루틴) 덮인 채 남지 않게 끈다. 몇 프레임과 실제 시간을 함께 본다(긴 프레임 하나로 꺼지지 않게).
        if (Time.frameCount - lastDrivenFrame > 3 && Time.unscaledTime - lastDriven > idleTimeout) Hide();
    }
}
