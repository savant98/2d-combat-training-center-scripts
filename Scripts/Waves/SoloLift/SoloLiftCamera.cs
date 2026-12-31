using Unity.Cinemachine;
using UnityEngine;

// 진입로를 지나 탑승하면 전투 갑판 왼쪽으로 카메라가 새지 않게 한다.
// 교전 렌즈와 추적은 기존 PlayerCameraFraming이 맡고 분기 중에만 갑판 중심을 잡는다.
public sealed class SoloLiftCamera : CinemachineExtension
{
    SoloLiftTraining source;
    CinemachineConfiner2D confiner;
    BoxCollider2D frame;
    Vector2 original, expanded;
    public SoloLiftTraining Source
    {
        get => source;
        set { RestoreFrame(); source = value; }
    }

    // RoomViewRules는 출력 직전에 시야를 방 경계 안으로 다시 제한한다.
    // 분기에서만 이 방의 카메라 영역을 열고, 충돌 셀과 기본 렌즈는 유지한다.
    void OpenFrame(float full, float aspect)
    {
        if (confiner == null) confiner = GetComponent<CinemachineConfiner2D>();
        if (confiner == null || confiner.BoundingShape2D is not BoxCollider2D bounds) return;
        if (frame != bounds)
        {
            RestoreFrame();
            frame = bounds;
            original = frame.size;
        }
        else if (frame.size != expanded) original = frame.size;
        Vector2 center = Source.Deck + Vector3.up*(full*212/432);
        Vector2 delta = (Vector2)frame.transform.InverseTransformPoint(center)-frame.offset;
        var scale = frame.transform.lossyScale;
        expanded = Vector2.Max(original,2*new Vector2(
            Mathf.Abs(delta.x)+(full*aspect+.5f)/Mathf.Abs(scale.x),
            Mathf.Abs(delta.y)+(full+.5f)/Mathf.Abs(scale.y)));
        if (expanded == frame.size) return;
        frame.size = expanded;
        confiner.InvalidateBoundingShapeCache();
    }

    void RestoreFrame()
    {
        if (frame != null && frame.size == expanded)
        {
            frame.size = original;
            if (confiner != null) confiner.InvalidateBoundingShapeCache();
        }
        frame = null;
    }

    void OnDisable() => RestoreFrame();

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam, CinemachineCore.Stage stage,
        ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize) return;
        if (Source == null || !Source.Running || Source.Stage == 0) { RestoreFrame(); return; }
        var lens = state.Lens;
        float min = Source.Deck.x - 16 + lens.OrthographicSize * lens.Aspect;
        var pos = state.RawPosition;
        if (pos.x < min) pos.x = Mathf.Lerp(pos.x, min, Mathf.SmoothStep(0, 1, Source.Altitude / 9f));
        float wide = Source.Wide;
        if (wide > 0)
        {
            float full = Mathf.Max(10.4f, 16.6f / Mathf.Max(.5f,lens.Aspect));
            OpenFrame(full,lens.Aspect);
            var deck = Source.Deck;
            pos.x = Mathf.Lerp(pos.x,deck.x,wide);
            pos.y = Mathf.Lerp(pos.y,deck.y+full*(212f/432f),wide);
            lens.OrthographicSize = Mathf.Lerp(lens.OrthographicSize,full,wide);
            state.Lens = lens;
        }
        else RestoreFrame();
        state.RawPosition = pos;
    }
}
