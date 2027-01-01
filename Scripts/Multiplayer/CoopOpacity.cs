using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>호스트 카메라를 그리는 동안만 동료의 공격 표시를 바꾼다. 풀 반환 전에 기존 속성을 복구한다.</summary>
internal sealed class CoopOpacity
{
    readonly List<Renderer> renderers = new();
    readonly List<MaterialPropertyBlock> saved = new();
    readonly List<Renderer> changed = new();
    readonly MaterialPropertyBlock temporary = new();
    static readonly int Alpha = Shader.PropertyToID("_Alpha");
    readonly CoopSession session;

    public CoopOpacity(CoopSession owner)
    {
        session = owner;
        RenderPipelineManager.beginCameraRendering += Before;
        RenderPipelineManager.endCameraRendering += After;
    }

    void Before(ScriptableRenderContext context, Camera camera)
    {
        if (!session.Hosting || session.Party.Count < 2 || CoopPanel.Opacity >= 1 || camera != Camera.main) return;
        for (int i=1; i<4; i++)
        {
            var p = session.bodies[i];
            if (p != null && p.isActiveAndEnabled && p.IsPerformingAttack) Apply(p,true);
        }
        if (WorldEntityPool.Instance != null)
            foreach (var e in WorldEntityPool.Instance.ActiveSnapshot())
                if (e != null && e.Owner is PlayerController { IsRemote: true }) Apply(e,false);
    }

    void Apply(Component root, bool weapon)
    {
        root.GetComponentsInChildren(false,renderers);
        foreach (var r in renderers)
        {
            if (!r.enabled || r.sharedMaterial == null || (weapon && !CoopSnapshot.Weapon(r))) continue;
            if (!r.sharedMaterial.HasProperty(Alpha)) continue;
            if (saved.Count == changed.Count) saved.Add(new MaterialPropertyBlock());
            var previous = saved[changed.Count];
            r.GetPropertyBlock(previous);
            r.GetPropertyBlock(temporary);
            float alpha = previous.HasFloat(Alpha) ? previous.GetFloat(Alpha) : r.sharedMaterial.GetFloat(Alpha);
            temporary.SetFloat(Alpha, alpha * CoopPanel.Opacity);
            r.SetPropertyBlock(temporary);
            changed.Add(r);
        }
    }

    void After(ScriptableRenderContext context, Camera camera)
    {
        for (int i=changed.Count-1; i>=0; i--)
            if (changed[i] != null) changed[i].SetPropertyBlock(saved[i].isEmpty ? null : saved[i]);
        changed.Clear();
    }

    internal void Dispose()
    {
        After(default,null);
        RenderPipelineManager.beginCameraRendering -= Before;
        RenderPipelineManager.endCameraRendering -= After;
    }
}
