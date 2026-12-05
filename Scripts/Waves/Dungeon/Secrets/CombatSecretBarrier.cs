using System;
using UnityEngine;

/// <summary>
/// 비밀방 습격 이벤트 동안 출구를 봉쇄하는 홀로그램 보안 장벽.
/// Platform 레이어 BoxCollider2D로 기존 RaycastMotor2D와 자연스럽게 충돌한다.
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatSecretBarrier : MonoBehaviour
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    [SerializeField] private BoxCollider2D blockCollider;
    [SerializeField] private GameObject activeVisualRoot;
    [SerializeField] private Renderer[] pulseRenderers = Array.Empty<Renderer>();
    [SerializeField] private Transform[] beaconFlares = Array.Empty<Transform>();

    private MaterialPropertyBlock block;
    private bool active;

    public bool IsActive => active;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        SetActiveBarrier(false);
    }

    public void SetActiveBarrier(bool enable)
    {
        active = enable;
        if (blockCollider != null) blockCollider.enabled = enable;
        if (activeVisualRoot != null && activeVisualRoot.activeSelf != enable) activeVisualRoot.SetActive(enable);
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void Update()
    {
        if (!active) return;
        float time = Time.time;
        float dt = Time.deltaTime;
        float pulse = 0.85f + 0.55f * (0.5f + 0.5f * Mathf.Sin(time * 12f));

        if (pulseRenderers != null)
        {
            for (int i = 0; i < pulseRenderers.Length; i++)
            {
                var r = pulseRenderers[i];
                if (r == null || !r.enabled) continue;
                var mat = r.sharedMaterial;
                if (mat == null) continue;
                r.GetPropertyBlock(block);
                if (mat.HasProperty(IntensityId)) block.SetFloat(IntensityId, pulse * 1.4f);
                else if (mat.HasProperty(ColorId))
                {
                    var c = mat.GetColor(ColorId);
                    c.a = Mathf.Clamp01(c.a * (0.7f + 0.3f * Mathf.Sin(time * 12f)));
                    block.SetColor(ColorId, c);
                }
                r.SetPropertyBlock(block);
            }
        }

        if (beaconFlares != null)
        {
            for (int i = 0; i < beaconFlares.Length; i++)
                if (beaconFlares[i] != null) beaconFlares[i].Rotate(0f, 0f, -480f * dt, Space.Self);
        }
    }

    private void OnDisable()
    {
        if (blockCollider != null && blockCollider.enabled)
        {
            blockCollider.enabled = false;
            RaycastMotor2D.InvalidateAttackQuerySync();
        }
        active = false;
    }
}
