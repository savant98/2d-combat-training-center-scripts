using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// 어둠에 묻히면 안 되는 World Space Canvas(DarknessRenderer.ProtectedLayer로 옮겨 둔 피해 숫자 등)를 어둠 패스 바로 뒤에 그린다
// (2026-12-08, ScreenDistortionProtectedPass와 같은 방식). 그 Layer만 따로 컬링한 결과를 2D 렌더러와 같은 셰이더 태그
// (Universal2D·SRPDefaultUnlit)와 정렬(CommonTransparent)로 그린다. 어둠(500) 다음·화면 왜곡과 Bloom 앞이라 Bloom은 그대로 받는다.
public sealed class DarknessProtectedPass : ScriptableRenderPass
{
    private static readonly List<ShaderTagId> ShaderTags = new()
    {
        new ShaderTagId("Universal2D"),
        new ShaderTagId("SRPDefaultUnlit"),
    };

    private sealed class PassData
    {
        public RendererListHandle rendererList;
    }

    private CullingResults cullResults;
    private bool ready;

    public DarknessProtectedPass()
    {
        renderPassEvent = RenderPassEvent.AfterRenderingTransparents + 1;
        requiresIntermediateTexture = true;
        profilingSampler = new ProfilingSampler("Screen Darkness Protected");
    }

    public void Setup(CullingResults results)
    {
        cullResults = results;
        ready = true;
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (!ready)
            return;
        ready = false;

        var resources = frameData.Get<UniversalResourceData>();
        var renderingData = frameData.Get<UniversalRenderingData>();
        var cameraData = frameData.Get<UniversalCameraData>();
        var lightData = frameData.Get<UniversalLightData>();

        var drawSettings = CreateDrawingSettings(ShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
        var filterSettings = new FilteringSettings(RenderQueueRange.all, DarknessRenderer.ProtectedLayerMask);

        using (var builder = renderGraph.AddRasterRenderPass<PassData>("Screen Darkness Protected", out var passData, profilingSampler))
        {
            passData.rendererList = renderGraph.CreateRendererList(new RendererListParams(cullResults, drawSettings, filterSettings));
            builder.UseRendererList(passData.rendererList);
            builder.SetRenderAttachment(resources.activeColorTexture, 0);
            if (resources.activeDepthTexture.IsValid())
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
            builder.SetRenderFunc((PassData data, RasterGraphContext context) => context.cmd.DrawRendererList(data.rendererList));
        }
        DarknessRenderer.ProtectedPassCount++;
    }
}
