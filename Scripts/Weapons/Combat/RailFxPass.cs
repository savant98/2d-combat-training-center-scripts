using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

// 레일건 실사풍 연출 층 그리기 패스: 보이는 RailFxCanvas 메시를 그림 두 장(뒤, 위 = 가운데 + 앞)에 나눠 그린다.
// - 2D 렌더러에서 BeforeRenderingOpaques는 카메라 값 설정 뒤·스프라이트 그리기 앞에 기록된다. 그래서 같은 프레임의 스프라이트
//   그리기에서 RailFxStage의 화면 판이 이 그림을 읽을 수 있다(그림은 RailFxStage가 쥔 RTHandle을 가져와 쓴다).
// - 카메라의 뷰·투영을 그대로 쓰므로 그림의 픽셀 자리가 화면과 같다. 판은 자기 픽셀 자리의 값을 그대로 읽는다.
// - 캔버스의 행렬은 기록 시점에 읽는다(고정 스텝 보간 자세가 이미 적용된 뒤라 스프라이트와 같은 자리에 그려진다).
internal sealed class RailFxPass : ScriptableRenderPass
{
    internal struct Draw
    {
        internal Mesh mesh;
        internal Matrix4x4 matrix;
        internal Material material;
        internal int pass;
    }

    private sealed class LayerData
    {
        internal List<Draw> draws;
    }

    private static readonly string[] PassNames = { "Rail Fx Back", "Rail Fx Top" };

    private readonly List<Draw>[] draws = { new(), new() };

    internal RailFxPass()
    {
        renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;
        profilingSampler = new ProfilingSampler("Rail Fx Layers");
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        int layers = 0, count = 0;
        for (int i = 0; i < RailFxStage.BoardCount; i++)
        {
            List<Draw> list = draws[i];
            list.Clear();
            if (!RailFxStage.Composed(i)) continue;
            RTHandle target = RailFxStage.Target(i);
            if (target == null || target.rt == null) continue;

            RailFxStage.Collect(i, list);
            TextureHandle texture = renderGraph.ImportTexture(target);
            using (var builder = renderGraph.AddRasterRenderPass<LayerData>(PassNames[i], out var data, profilingSampler))
            {
                data.draws = list;
                builder.SetRenderAttachment(texture, 0, AccessFlags.Write);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (LayerData d, RasterGraphContext context) =>
                {
                    // 그릴 것이 없어도 비운다(판이 지난 프레임의 그림을 읽지 않게).
                    context.cmd.ClearRenderTarget(false, true, Color.clear);
                    for (int k = 0; k < d.draws.Count; k++)
                    {
                        Draw draw = d.draws[k];
                        if (draw.mesh != null && draw.material != null)
                            context.cmd.DrawMesh(draw.mesh, draw.matrix, draw.material, 0, draw.pass);
                    }
                });
            }
            layers++;
            count += list.Count;
        }
        if (layers == 0) return;
        RailFxStage.RecordedPassCount++;
        RailFxStage.LastLayerCount = layers;
        RailFxStage.LastDrawCount = count;
    }
}
