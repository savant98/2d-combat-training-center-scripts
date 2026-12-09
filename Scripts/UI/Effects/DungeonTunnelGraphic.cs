using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 던전 방 이동 중 화면을 덮는 통로 그래픽의 공통 틀(2026-12-09 폐광 2차 R4c — 관 속·폐광 갱도 등 맵 컨셉마다 그리는 방식만 다르다).
/// DungeonPassageOverlay가 진행 방향·덮는 정도·흐름·초점을 넘긴다.
/// </summary>
/// <remarks>
/// - 덮는 정도(head 0~1)와 걷힌 정도(tail 0~1)는 연출이 프레임마다 넘기고, 흐름(Advance)은 오버레이가 실제 시간으로 넘긴다.
///   head 1·tail 0이면 화면 전체를 불투명하게 덮어야 한다(연출은 이 동안 방을 바꾼다). 덮고 걷는 모양(옆에서 밀기·가운데서 열기 등)은 그래픽마다 정한다.
/// - 초점(SetEntryFocus·SetExitFocus)은 출발·도착 출입구가 화면에 보이는 자리(0~1 화면 비율)다. 쓰지 않는 그래픽은 무시한다.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public abstract class DungeonTunnelGraphic : MaskableGraphic
{
    private int direction = 1;
    private Vector2 heading = Vector2.right;
    private float head, tail;

    /// <summary>가로 진행 방향(+1 = 화면 오른쪽으로 지나감, -1 = 왼쪽).</summary>
    public int Direction
    {
        get => direction;
        set => SetHeading(new Vector2(value < 0 ? -1f : 1f, 0f));
    }
    /// <summary>진행 방향(월드 — 출입구의 Outward, 정규화). 세로 출입구면 y 성분이 크다.</summary>
    public Vector2 Heading => heading;
    public float Head => head;
    public float Tail => tail;
    /// <summary>화면 전체를 덮었는지.</summary>
    public bool FullyCovered => head >= 1f && tail <= 0f;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
    }

    /// <summary>진행 방향을 정한다. 가로 방향은 x 부호(0이면 오른쪽)로 정한다.</summary>
    public void SetHeading(Vector2 value)
    {
        if (value.sqrMagnitude < 1e-6f) value = Vector2.right;
        value.Normalize();
        int next = value.x < 0f ? -1 : 1;
        if (next == direction && (value - heading).sqrMagnitude < 1e-6f) return;
        direction = next;
        heading = value;
        SetVerticesDirty();
    }

    public void SetCoverage(float nextHead, float nextTail)
    {
        nextHead = Mathf.Clamp01(nextHead); nextTail = Mathf.Clamp01(nextTail);
        if (Mathf.Approximately(nextHead, head) && Mathf.Approximately(nextTail, tail)) return;
        head = nextHead; tail = nextTail;
        SetVerticesDirty();
    }

    /// <summary>출발 출입구가 화면에 보이는 자리(0~1 화면 비율). 덮기가 이 자리에서 시작하는 그래픽만 쓴다.</summary>
    public virtual void SetEntryFocus(Vector2 viewport) { }
    /// <summary>도착 출입구가 화면에 보이는 자리(0~1 화면 비율). 걷기가 이 자리로 열리는 그래픽만 쓴다.</summary>
    public virtual void SetExitFocus(Vector2 viewport) { }

    /// <summary>흐름(무늬 위치·초점)을 처음 상태로 되돌린다. 오버레이가 연출을 시작할 때 부른다.</summary>
    public abstract void ResetFlow();
    /// <summary>흐름을 deltaTime(실제 초)만큼 진행한다. 덮인 구역이 있을 때만 다시 그리면 된다.</summary>
    public abstract void Advance(float deltaTime);
}
