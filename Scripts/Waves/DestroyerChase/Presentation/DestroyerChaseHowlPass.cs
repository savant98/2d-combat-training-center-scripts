using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

/// <summary>하울링 굴절에 넣는 값(월드 자리).</summary>
public struct ChaseHowlFrame
{
    public const int MaxHowls = 2;
    public Vector2 center0, center1;
    /// <summary>x 지난 시간, y 지속 시간, z 입이 향한 각, w 세기.</summary>
    public Vector4 howl0, howl1;
    /// <summary>넓게 퍼지는 정도(0~1).</summary>
    public float wide0, wide1;
    public Vector2 beamFrom, beamTo;
    public float beamRadius, beamFire, beamCharge;
    /// <summary>Player 자리: 둘레를 덜 흔든다.</summary>
    public Vector2 calm;

    public bool IsActive => howl0.w > 0f || howl1.w > 0f || beamFire > 0f || beamCharge > 0f;
}

/// <summary>
/// 화면 색을 복사한 뒤 노멀맵으로 굴절시켜 다시 그린다(ScreenDistortionPass와 같은 2단계). 후처리와 레이저까지 끝난 화면을 굴절시킨다.
/// 값은 화면 왼쪽 아래를 (0, 0)으로 하는 칸 단위로 바꿔 넘긴다.
/// </summary>
public sealed class DestroyerChaseHowlPass : ScriptableRenderPass
{
    private static readonly int ViewId = Shader.PropertyToID("_HowlView"), SourcesId = Shader.PropertyToID("_HowlSources"), DirectionsId = Shader.PropertyToID("_HowlDirections"),
        BeamId = Shader.PropertyToID("_HowlBeam"), BeamShapeId = Shader.PropertyToID("_HowlBeamShape"), CalmId = Shader.PropertyToID("_HowlCalm");

    private readonly Vector4[] sources = new Vector4[ChaseHowlFrame.MaxHowls], directions = new Vector4[ChaseHowlFrame.MaxHowls];
    private Vector4 view, beam, beamShape, calm;
    private Material template, material;

    /// <summary>검증용: 지금까지 기록한 횟수.</summary>
    public int RecordedCount { get; private set; }

    public DestroyerChaseHowlPass()
    {
        renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
        requiresIntermediateTexture = true;
        profilingSampler = new ProfilingSampler("Destroyer Howl");
    }

    /// <summary>원본 재질은 고치지 않고 실행용 사본에만 값을 쓴다.</summary>
    public bool Setup(Camera camera, Material source, in ChaseHowlFrame frame)
    {
        if (!camera.orthographic || source == null || !frame.IsActive) return false;
        if (material == null || template != source)
        {
            CoreUtils.Destroy(material);
            material = new Material(source) { name = source.name + " (Runtime)", hideFlags = HideFlags.HideAndDontSave };
            template = source;
        }
        float height = camera.orthographicSize * 2f, width = height * camera.aspect;
        Vector2 corner = (Vector2)camera.transform.position - new Vector2(width, height) * 0.5f;
        view = new Vector4(width, height, Mathf.Repeat(Time.time, 1000f), 0f);
        Set(0, frame.center0 - corner, frame.howl0, frame.wide0);
        Set(1, frame.center1 - corner, frame.howl1, frame.wide1);
        Vector2 from = frame.beamFrom - corner, to = frame.beamTo - corner;
        beam = new Vector4(from.x, from.y, to.x, to.y);
        beamShape = new Vector4(Mathf.Max(0.01f, frame.beamRadius), frame.beamFire, frame.beamCharge, 0f);
        calm = frame.calm - corner;
        return true;
    }

    private void Set(int index, Vector2 at, Vector4 howl, float wide)
    {
        sources[index] = new Vector4(at.x, at.y, howl.x, howl.y);
        directions[index] = new Vector4(Mathf.Cos(howl.z), Mathf.Sin(howl.z), howl.w, wide);
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (material == null) return;
        var resources = frameData.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer) return;
        material.SetVector(ViewId, view);
        material.SetVectorArray(SourcesId, sources);
        material.SetVectorArray(DirectionsId, directions);
        material.SetVector(BeamId, beam);
        material.SetVector(BeamShapeId, beamShape);
        material.SetVector(CalmId, calm);

        var desc = renderGraph.GetTextureDesc(resources.cameraColor);
        desc.name = "_DestroyerHowlSource";
        desc.clearBuffer = false;
        TextureHandle copy = renderGraph.CreateTexture(desc);
        renderGraph.AddBlitPass(resources.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "Destroyer Howl Copy");
        renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(copy, resources.activeColorTexture, material, 0), passName: "Destroyer Howl");
        RecordedCount++;
    }

    public void Dispose()
    {
        CoreUtils.Destroy(material);
        material = null;
        template = null;
    }
}
