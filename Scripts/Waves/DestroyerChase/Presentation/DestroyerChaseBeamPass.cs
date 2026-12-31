using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 레이저를 후처리까지 끝난 화면 위에 그린다. 화면을 sRGB 값으로 옮긴 캔버스에 그린 뒤 되돌리므로, 빛을 더하는 방식이 눈에 보이는 밝기 기준이고 Bloom이 겹치지 않는다.
/// 하울링 굴절(DestroyerChaseHowlPass)보다 먼저 넣어야 레이저도 함께 일렁인다.
/// </summary>
public sealed class DestroyerChaseBeamPass : ScriptableRenderPass
{
    private const int EncodePass = 0, CoverPass = 1, LightPass = 2, DecodePass = 3;
    private static readonly int MatrixId = Shader.PropertyToID("_ChaseBeamMatrix");

    private sealed class DrawData
    {
        public Mesh halo, cover, light;
        public Material material;
    }

    private Mesh halo, cover, light;
    private Material template, material;

    /// <summary>검증용: 지금까지 기록한 횟수.</summary>
    public int RecordedCount { get; private set; }

    public DestroyerChaseBeamPass()
    {
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        requiresIntermediateTexture = true;
        profilingSampler = new ProfilingSampler("Destroyer Beam");
    }

    /// <summary>그리는 순서는 띠 둘레의 빛(halo) → 덮는 본체(cover) → 빛(light). 원본 재질은 고치지 않고 실행용 사본에만 값을 쓴다.</summary>
    public bool Setup(Camera camera, Material source, Matrix4x4 room, Mesh haloMesh, Mesh coverMesh, Mesh lightMesh)
    {
        if (source == null) return false;
        if (material == null || template != source)
        {
            CoreUtils.Destroy(material);
            material = new Material(source) { name = source.name + " (Runtime)", hideFlags = HideFlags.HideAndDontSave };
            template = source;
        }
        material.SetMatrix(MatrixId, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true) * camera.worldToCameraMatrix * room);
        halo = haloMesh;
        cover = coverMesh;
        light = lightMesh;
        return true;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (material == null) return;
        var resources = frameData.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        TextureHandle screen = resources.activeColorTexture;
        TextureDesc desc = renderGraph.GetTextureDesc(screen);
        desc.name = "_DestroyerBeamCanvas";
        desc.format = GraphicsFormat.R8G8B8A8_UNorm;
        desc.msaaSamples = MSAASamples.None;
        desc.clearBuffer = false;
        TextureHandle canvas = renderGraph.CreateTexture(desc);

        renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(screen, canvas, material, EncodePass), passName: "Destroyer Beam Encode");
        using (var builder = renderGraph.AddRasterRenderPass<DrawData>("Destroyer Beam", out DrawData data, profilingSampler))
        {
            data.halo = halo;
            data.cover = cover;
            data.light = light;
            data.material = material;
            builder.SetRenderAttachment(canvas, 0, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (DrawData d, RasterGraphContext context) =>
            {
                Draw(context.cmd, d.halo, d.material, LightPass);
                Draw(context.cmd, d.cover, d.material, CoverPass);
                Draw(context.cmd, d.light, d.material, LightPass);
            });
        }
        renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(canvas, screen, material, DecodePass), passName: "Destroyer Beam Decode");
        RecordedCount++;
    }

    private static void Draw(RasterCommandBuffer cmd, Mesh mesh, Material material, int pass)
    {
        if (mesh != null) cmd.DrawMesh(mesh, Matrix4x4.identity, material, 0, pass);
    }

    public void Dispose()
    {
        CoreUtils.Destroy(material);
        material = null;
        template = null;
    }
}
