using Unity.Cinemachine;
using UnityEngine;

/// <summary>4단계 착탄점에만 잠깐 초점을 맞춘다. 방이나 보스전의 렌즈 설정은 유지한다.</summary>
[DisallowMultipleComponent]
public sealed class HammerGroundFlatteningFocus : CinemachineExtension
{
    private HammerGroundFlatteningColumn owner;

    internal static HammerGroundFlatteningFocus Begin(HammerGroundFlatteningColumn column)
    {
        var camera = Camera.main;
        if (camera == null || !camera.TryGetComponent<CinemachineBrain>(out var brain)
            || brain.IsBlending || brain.ActiveVirtualCamera is not CinemachineCamera active) return null;
        if (!active.TryGetComponent<HammerGroundFlatteningFocus>(out var focus))
            focus = active.gameObject.AddComponent<HammerGroundFlatteningFocus>();
        focus.owner = column;
        focus.enabled = true;
        return focus;
    }

    internal void End(HammerGroundFlatteningColumn column)
    {
        if (owner != column) return;
        owner = null;
        enabled = false;
    }

    protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize || owner == null || !state.Lens.Orthographic) return;
        const float launch = HammerGroundFlatteningColumn.Delay;
        float weight = Mathf.SmoothStep(0f, 1f, owner.Age / launch)
            * (1f - Mathf.SmoothStep(0f, 1f, (owner.Age - launch) / .085f));
        float scale = 1f / (1f + .042f * weight);
        var lens = state.Lens;
        lens.OrthographicSize *= scale;
        state.Lens = lens;
        Vector3 aim = owner.BlastPoint + Vector3.up * 1.5f - state.GetCorrectedPosition();
        state.PositionCorrection += new Vector3(aim.x, aim.y, 0f) * (1f - scale);
    }
}
