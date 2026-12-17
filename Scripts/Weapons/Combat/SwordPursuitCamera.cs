using Unity.Cinemachine;
using UnityEngine;
using static SwordPursuit;

// 시간 정지 중에도 검의 타격 시계로 구도와 진동을 갱신한다. 방의 기존 카메라와 진동 설정은 건드리지 않는다.
internal sealed class SwordPursuitCamera
{
    private readonly CinemachineCamera shot;
    private readonly SpriteRenderer flash, dim;
    private CinemachineBrain brain;
    private Camera output;
    private Vector3 initial;
    private float size;
    private int handle = -1;

    internal SwordPursuitCamera(Transform root)
    {
        shot = new GameObject("PursuitCamera").AddComponent<CinemachineCamera>();
        shot.enabled = false;
        shot.Priority = -1000;
        shot.transform.SetParent(root, false);
        flash = WeaponTraitEffects.MakeSprite("PursuitFlash", root, null, 29990);
        var layers = SortingLayer.layers;
        flash.sortingLayerID = layers[layers.Length - 1].id;
        flash.enabled = false;
        dim = WeaponTraitEffects.MakeSprite("PursuitDim", root, null, 29990);
        dim.sortingLayerName = "Default";
        dim.enabled = false;
    }

    internal void Begin()
    {
        output = Camera.main;
        if (output == null || !output.orthographic || !output.TryGetComponent(out brain)) return;
        size = output.orthographicSize;
        initial = output.transform.position;
        shot.Lens = LensSettings.FromCamera(output);
        shot.transform.SetPositionAndRotation(initial, output.transform.rotation);
    }

    internal void Frame(Vector2 origin, Vector2 target, int facing, float elapsed, float span = 0f)
    {
        if (brain == null || output == null || SwordFinisherCinematic.MenuBlocked) return;
        float impactAge = elapsed - StormStart - Impact;
        float blendIn = SwordPursuitVisual.Ramp(elapsed, .072f, StormStart);
        float blendOut = SwordPursuitVisual.Ramp(impactAge, .025f, Mathf.Min(.436f, span + FollowTime));
        float weight = blendIn * (1f - blendOut);
        if (weight <= 0f) { End(); return; }

        var focus = new Vector3(target.x, initial.y + target.y - origin.y - .23f, initial.z);
        focus.x -= facing * 1.04f * SwordPursuitPose.Pulse(impactAge, 0f, .246f, .636f);
        Vector2 kick = Vector2.zero;
        float zoom = 1.105f;
        float stormTime = elapsed - StormStart;
        for (int i = 0; i < CutCount; i++)
        {
            float dt = stormTime - (i + .5f) * Beat;
            if (dt < 0f || dt >= .11f) continue;
            float power = (i == CutCount - 1 ? .155f : .105f) * Mathf.Exp(-dt * 27f);
            float angle = 2.4f * i + dt * 90f;
            kick += new Vector2(Mathf.Cos(angle), .83f * Mathf.Sin(angle)) * power;
        }
        if (impactAge >= 0f && impactAge < .24f)
        {
            float power = .297f * Mathf.Exp(-16f * impactAge);
            float phase = (StormStart + Impact) * 5f;
            kick += power * new Vector2(-Mathf.Cos(impactAge * 141f + phase), Mathf.Sin(impactAge * 198f + phase));
            zoom += .19f * power;
        }
        if (span > 0f && impactAge >= span)
        {
            float dt = impactAge - span;
            kick.x += .18f * Mathf.Exp(-24f * dt) * Mathf.Cos(dt * 121f);
        }
        kick.x *= facing;
        shot.Lens.OrthographicSize = size / zoom;
        shot.transform.position = focus + (Vector3)kick;
        handle = brain.SetCameraOverride(handle, 100, null, shot, weight, -1f);

        // 정지 구간 자체는 SwordFinisherCinematic의 암막이 담당한다.
        float opacity = stormTime < 0f ? SwordPursuitVisual.Ramp(stormTime, -.061f, 0f)
            : impactAge >= 0f ? 1f - SwordPursuitVisual.Ramp(impactAge, 0f, .136f) : 0f;
        float white = impactAge < 0f ? 0f : 1f - SwordPursuitVisual.Ramp(impactAge, 0f, .115f);
        dim.enabled = opacity > 0f;
        flash.enabled = white > 0f;
        if (!dim.enabled && !flash.enabled) return;
        dim.color = new Color(0f, 0f, .012f, .9f * opacity);
        flash.color = new Color(.95f, .835f, 1f, white * .25f);
        dim.transform.position = flash.transform.position = new Vector3(output.transform.position.x, output.transform.position.y, 0f);
        dim.transform.localScale = flash.transform.localScale = new Vector3(size * output.aspect * 2.5f, size * 2.5f, 1f);
    }

    internal void End()
    {
        if (brain != null && handle >= 0) brain.ReleaseCameraOverride(handle);
        handle = -1;
        dim.enabled = flash.enabled = false;
    }
}
