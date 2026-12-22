using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// 화면 어둠 Render Graph 패스(2026-12-08). 현재 화면 색을 복사한 뒤 어둠 Material로 원래 대상에 다시 그린다(ScreenDistortionPass와 같은 2단계).
// - Volume(DarknessVolume)은 기록 시점에 읽는다. intensity가 0이면(어둠 Zone이 없으면) 아무것도 기록하지 않는다.
// - 광원 배열은 항상 16칸(float4 × 5)으로 넘기고 남는 칸은 0이다. 0번 칸 = Player 시야(몸 중심에서 조금 위, 반경 = Volume 시야 반경 ×
//   DarknessSight 배수), 1~15번 칸 = 화면에 걸친 DarknessLight 중 점수(세기 × 반경 / (반경 + 화면 중앙까지 거리)) 상위.
// - 2026-12-11 어둠 개편: 칸마다 가운데 색·가장자리 색(선형)과 꼬리 F를 함께 넘긴다(셰이더가 색 있는 빛을 더한다). 세기는 0~2.
// - 화면 위치는 카메라 투영(뷰포트 좌표)을 그대로 Blit UV로 쓴다(ScreenDistortionPass 머리 주석 — GL.GetGPUProjectionMatrix를 쓰면
//   D3D에서 상하가 뒤집힌다). 반경은 화면 높이 비율로 넘기고, 셰이더는 (UV 차이 × (가로세로비, 1))로 월드에서 둥근 원을 만든다.
// - 원뿔 방향은 (빛 위치 + 월드 방향)을 투영한 화면 방향(가로세로비를 곱한 공간, 길이 1)이다.
// - 배경 발광 보호(폐광 3차 B6): Volume의 backdropGlowKeep > 0이고 BackdropGlowLayer가 켜져 있을 때만 반 해상도 RT(R11G11B10)에
//   메인 카메라 컬링 결과의 BackdropGlowProtect 패스(Default 레이어·투명 정렬)를 그려 어둠 Material에 넘긴다. 아니면 검정 텍스처와 세기 0을
//   넘겨 지금과 같은 결과다(RT를 만들지 않음). RT는 이 패스가 들고 있는 RTHandle(크기가 바뀔 때만 다시 만듦)을 Render Graph에 가져와 쓴다.
// - 어둠 위 표시(2026-12-23): AboveDarkness 표시 층(Player 기술·적 쉴드 발광)만 검은 바탕에 한 번 더 그린 S를 어둠 Material에 넘긴다.
//   셰이더가 화면에서 S를 뺀 나머지만 어둡게 하고 S를 되돌려, 광원과 관계없이 원래 색으로 보이면서 빛 안에서 두 배로 밝아지지 않는다.
public sealed class DarknessPass : ScriptableRenderPass
{
    public const string ShaderName = "Hidden/2DCTC/ScreenDarkness";
    private const float DefaultSightHeight = 0.3f;

    private static readonly int LightsId = Shader.PropertyToID("_DarknessLights");
    private static readonly int ConesId = Shader.PropertyToID("_DarknessCones");
    private static readonly int ShapesId = Shader.PropertyToID("_DarknessShapes");
    private static readonly int ColorsId = Shader.PropertyToID("_DarknessColors");
    private static readonly int EdgesId = Shader.PropertyToID("_DarknessEdges");
    private static readonly int CountId = Shader.PropertyToID("_DarknessCount");
    private static readonly int AxisId = Shader.PropertyToID("_DarknessAxis");
    private static readonly int AmbientId = Shader.PropertyToID("_DarknessAmbient");
    private static readonly int ParamsId = Shader.PropertyToID("_DarknessParams");
    private static readonly int GradeId = Shader.PropertyToID("_DarknessGrade");
    private static readonly int GlowId = Shader.PropertyToID("_DarknessGlow");
    private static readonly int GlowTexId = Shader.PropertyToID("_BackdropGlowTex");
    private static readonly int AboveTexId = Shader.PropertyToID("_AboveDarknessTex");
    private static readonly ShaderTagId GlowProtectTag = new("BackdropGlowProtect");
    // 2D 렌더러가 본 화면을 그릴 때와 같은 태그
    private static readonly List<ShaderTagId> DrawTags = new() { new ShaderTagId("SRPDefaultUnlit"), new ShaderTagId("Universal2D") };
    private const int DefaultLayerMask = 1 << 0;

    // 원형 광원의 원뿔 칸: 방향 0, cos 안쪽 −1.5·cos 바깥 −2라 셰이더의 smoothstep이 모든 방향에서 1이다.
    private static readonly Vector4 CircleCone = new(0f, 0f, -1.5f, -2f);

    private struct Candidate
    {
        public Vector4 light, cone, shape, color, edge;
        public float score;
    }

    private static readonly Comparison<Candidate> ByScore = (a, b) => b.score.CompareTo(a.score);

    private sealed class GlowPassData
    {
        public RendererListHandle list;
    }

    private sealed class AbovePassData
    {
        public RendererListHandle list;
    }

    private sealed class CompositePassData
    {
        public TextureHandle source, above;
        public Material material;
    }

    // 칸별 값. lights = (UV x, UV y, 반경(화면 높이 비율), 세기), cones = (화면 방향 x, y, cos 안쪽 반각, cos 바깥 반각),
    // shapes = (부드러움, 깜박임 배율, 꼬리 F, 0), colors·edges = 가운데·가장자리 색(선형 rgb)
    private readonly Vector4[] lightData = new Vector4[DarknessRenderer.MaxLights];
    private readonly Vector4[] coneData = new Vector4[DarknessRenderer.MaxLights];
    private readonly Vector4[] shapeData = new Vector4[DarknessRenderer.MaxLights];
    private readonly Vector4[] colorData = new Vector4[DarknessRenderer.MaxLights];
    private readonly Vector4[] edgeData = new Vector4[DarknessRenderer.MaxLights];
    private readonly List<Candidate> candidates = new();
    private Material material;
    private bool warned;
    private PlayerController bodyOwner;
    private Collider2D playerBody;
    private int count;
    private float sightMultiplier;
    private float sightRadiusWorld;
    private RTHandle glowHandle;

    public DarknessPass()
    {
        renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
        requiresIntermediateTexture = true;
        profilingSampler = new ProfilingSampler("Screen Darkness");
    }

    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        if (DarknessRenderer.SuppressedForVerification)
            return;

        var stack = VolumeManager.instance.stack;
        var volume = stack != null ? stack.GetComponent<DarknessVolume>() : null;
        if (volume == null || !volume.IsActive())
            return;

        var resources = frameData.Get<UniversalResourceData>();
        if (resources.isActiveTargetBackBuffer)
            return;

        var camera = frameData.Get<UniversalCameraData>().camera;
        if (camera == null || !EnsureMaterial())
            return;

        float aspect = Mathf.Max(0.0001f, camera.aspect);
        Fill(camera, volume, aspect);

        Color tint = volume.ambientTint.value.linear;
        float ambient = volume.ambient.value;
        var ambientVector = new Vector4(tint.r * ambient, tint.g * ambient, tint.b * ambient, ambient);
        var parameters = new Vector4(volume.intensity.value, volume.emissionThreshold.value, volume.dither.value, Time.frameCount % 64);
        var grade = new Vector4(volume.desaturation.value, volume.blueShift.value, 0f, 0f);

        material.SetVectorArray(LightsId, lightData);
        material.SetVectorArray(ConesId, coneData);
        material.SetVectorArray(ShapesId, shapeData);
        material.SetVectorArray(ColorsId, colorData);
        material.SetVectorArray(EdgesId, edgeData);
        material.SetFloat(CountId, count);
        material.SetVector(AxisId, new Vector4(aspect, 1f, 0f, 0f));
        material.SetVector(AmbientId, ambientVector);
        material.SetVector(ParamsId, parameters);
        material.SetVector(GradeId, grade);

        var desc = renderGraph.GetTextureDesc(resources.cameraColor);

        // 배경 발광 보호(B6): 켠 어둠(backdropGlowKeep > 0)에 배경 발광 층이 있을 때만 보호 RT를 그린다.
        float glowKeep = volume.backdropGlowKeep.value;
        bool protect = glowKeep > 0f && BackdropGlowLayer.ActiveCount > 0 && RecordGlowProtect(renderGraph, frameData, desc);
        material.SetVector(GlowId, new Vector4(protect ? glowKeep : 0f, 0f, 0f, 0f));
        material.SetTexture(GlowTexId, protect ? (Texture)glowHandle.rt : Texture2D.blackTexture);

        TextureHandle above = RecordAbove(renderGraph, frameData, desc);

        desc.name = "_ScreenDarknessSource";
        desc.clearBuffer = false;
        TextureHandle copy = renderGraph.CreateTexture(desc);

        renderGraph.AddBlitPass(resources.activeColorTexture, copy, Vector2.one, Vector2.zero, passName: "Screen Darkness Copy");
        using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>("Screen Darkness", out var data, profilingSampler))
        {
            data.source = copy;
            data.above = above;
            data.material = material;
            builder.UseTexture(copy);
            builder.UseTexture(above);
            builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.WriteAll);
            builder.SetRenderFunc(static (CompositePassData pass, RasterGraphContext context) =>
            {
                pass.material.SetTexture(AboveTexId, pass.above);
                Blitter.BlitTexture(context.cmd, pass.source, new Vector4(1f, 1f, 0f, 0f), pass.material, 0);
            });
        }

        DarknessRenderer.RecordedPassCount++;
        DarknessRenderer.LastAppliedFrame = Time.frameCount;
        DarknessRenderer.LastFrame = new DarknessFrameInfo
        {
            frame = Time.frameCount,
            count = count,
            sight = lightData[0],
            sightShape = shapeData[0],
            sightColor = colorData[0],
            sightEdge = edgeData[0],
            sightRadius = sightRadiusWorld,
            sightMultiplier = sightMultiplier,
            aspect = aspect,
            ambient = ambientVector,
            parameters = parameters,
            grade = grade,
            glowKeep = protect ? glowKeep : 0f,
            glowProtect = protect,
        };
    }

    // 어둠 위 표시 층만 검은 바탕에 다시 그린 S. 크기·형식·태그·정렬은 본 화면과 같고, 깊이·스텐실도 본 화면 것을 이어 써서
    // 입체 무기의 앞뒤와 SpriteMask가 같게 나온다. 앞 물체에 가린 부분은 어둠 셰이더가 화면 값으로 잘라 낸다.
    private TextureHandle RecordAbove(RenderGraph renderGraph, ContextContainer frameData, TextureDesc colorDesc)
    {
        colorDesc.name = "_AboveDarknessTex";
        colorDesc.clearBuffer = true;
        colorDesc.clearColor = Color.clear;
        TextureHandle target = renderGraph.CreateTexture(colorDesc);

        var resources = frameData.Get<UniversalResourceData>();
        var renderingData = frameData.Get<UniversalRenderingData>();
        var drawing = CreateDrawingSettings(DrawTags, renderingData, frameData.Get<UniversalCameraData>(),
            frameData.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
        var filtering = new FilteringSettings(RenderQueueRange.all, -1, AboveDarkness.Mask);

        using (var builder = renderGraph.AddRasterRenderPass<AbovePassData>("Above Darkness", out var data))
        {
            data.list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));
            builder.UseRendererList(data.list);
            builder.SetRenderAttachment(target, 0, AccessFlags.Write);
            if (resources.activeDepthTexture.IsValid())
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.ReadWrite);
            builder.SetRenderFunc(static (AbovePassData pass, RasterGraphContext context) => context.cmd.DrawRendererList(pass.list));
        }

        return target;
    }

    // 반 해상도 보호 RT에 배경 발광 층(BackdropGlowProtect 패스)만 그린다. 앞 물체 가림은 어둠 셰이더가 화면 값과 비교해 판정한다.
    private bool RecordGlowProtect(RenderGraph renderGraph, ContextContainer frameData, TextureDesc colorDesc)
    {
        int width = Mathf.Max(1, colorDesc.width / 2), height = Mathf.Max(1, colorDesc.height / 2);
        if (glowHandle == null || glowHandle.rt == null || glowHandle.rt.width != width || glowHandle.rt.height != height)
        {
            glowHandle?.Release();
            glowHandle = RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.B10G11R11_UFloatPack32,
                filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: "_BackdropGlowTex");
        }

        if (glowHandle == null || glowHandle.rt == null)
            return false;

        var renderingData = frameData.Get<UniversalRenderingData>();
        var cameraData = frameData.Get<UniversalCameraData>();
        var lightData = frameData.Get<UniversalLightData>();
        var drawing = CreateDrawingSettings(GlowProtectTag, renderingData, cameraData, lightData, SortingCriteria.CommonTransparent);
        var filtering = new FilteringSettings(RenderQueueRange.transparent, DefaultLayerMask);
        TextureHandle target = renderGraph.ImportTexture(glowHandle);

        using (var builder = renderGraph.AddRasterRenderPass<GlowPassData>("Backdrop Glow Protect", out var data))
        {
            data.list = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));
            builder.UseRendererList(data.list);
            builder.SetRenderAttachment(target, 0, AccessFlags.Write);
            builder.AllowPassCulling(false);
            builder.SetRenderFunc((GlowPassData pass, RasterGraphContext context) =>
            {
                context.cmd.ClearRenderTarget(false, true, Color.clear);
                context.cmd.DrawRendererList(pass.list);
            });
        }

        return true;
    }

    public void Dispose()
    {
        CoreUtils.Destroy(material);
        material = null;
        glowHandle?.Release();
        glowHandle = null;
    }

    private bool EnsureMaterial()
    {
        if (material != null)
            return true;

        // 빌드에는 설정 에셋(Resources/Camera/DarknessSettings)이 참조하는 셰이더만 들어간다. Shader.Find는 편집기 대비용이다.
        var settings = DarknessSettingsSO.Default;
        Shader shader = settings != null ? settings.shader : null;
        if (shader == null)
            shader = Shader.Find(ShaderName);

        if (shader == null || !shader.isSupported)
        {
            if (!warned)
            {
                warned = true;
                Debug.LogWarning($"[Darkness] '{ShaderName}' 셰이더를 찾지 못해 화면 어둠을 그리지 않습니다. Resources/Camera/DarknessSettings에 셰이더를 연결하세요.");
            }

            return false;
        }

        material = CoreUtils.CreateEngineMaterial(shader);
        return material != null;
    }

    private void Fill(Camera camera, DarknessVolume volume, float aspect)
    {
        for (int i = 0; i < DarknessRenderer.MaxLights; i++)
        {
            lightData[i] = Vector4.zero;
            coneData[i] = CircleCone;
            shapeData[i] = Vector4.zero;
            colorData[i] = Vector4.zero;
            edgeData[i] = Vector4.zero;
        }

        Matrix4x4 viewProjection = camera.projectionMatrix * camera.worldToCameraMatrix;
        var settings = DarknessSettingsSO.Default;
        float sightHeight = settings != null ? settings.sightHeight : DefaultSightHeight;

        // 0번 칸: Player 시야(Player가 없으면 비워 두고 ambient만 남는다).
        sightMultiplier = DarknessSight.Current;
        sightRadiusWorld = volume.sightRadius.value * sightMultiplier;
        if (sightRadiusWorld > 0f && TryGetSight(sightHeight, out Vector3 sightWorld)
            && TryProject(viewProjection, sightWorld, out Vector2 sightUv))
        {
            float radius = sightRadiusWorld * UnitToHeight(camera, viewProjection, sightWorld, sightUv);
            if (radius > 0f)
            {
                lightData[0] = new Vector4(sightUv.x, sightUv.y, radius, volume.sightIntensity.value);
                shapeData[0] = new Vector4(volume.sightSoftness.value, 1f, volume.sightTail.value, 0f);
                colorData[0] = Linear(volume.sightColor.value);
                edgeData[0] = Linear(volume.sightEdgeColor.value);
            }
        }

        // 1~15번 칸: 화면에 걸친 광원
        candidates.Clear();
        var lights = DarknessRenderer.LightList;
        for (int i = lights.Count - 1; i >= 0; i--)
        {
            var light = lights[i];
            if (light == null)
            {
                lights.RemoveAt(i);
                continue;
            }

            if (!light.isActiveAndEnabled)
                continue;

            float strength = light.EffectiveIntensity;
            if (strength <= 0.001f)
                continue;

            light.GetPose(out Vector3 world, out Vector2 worldDir);
            if (!TryProject(viewProjection, world, out Vector2 uv))
                continue;

            float radius = light.Radius * UnitToHeight(camera, viewProjection, world, uv);
            if (radius <= 0f)
                continue;

            // 원이 화면에 전혀 걸치지 않으면 넣지 않는다.
            if (uv.x + radius / aspect < 0f || uv.x - radius / aspect > 1f || uv.y + radius < 0f || uv.y - radius > 1f)
                continue;

            Vector4 cone = CircleCone;
            if (light.Shape == DarknessLight.LightShape.Cone
                && TryProject(viewProjection, world + (Vector3)worldDir, out Vector2 tip))
            {
                var direction = new Vector2((tip.x - uv.x) * aspect, tip.y - uv.y);
                if (direction.sqrMagnitude > 1e-12f)
                {
                    direction.Normalize();
                    cone = new Vector4(direction.x, direction.y, light.CosInner, light.CosOuter);
                }
            }

            float gap = new Vector2((uv.x - 0.5f) * aspect, uv.y - 0.5f).magnitude;
            candidates.Add(new Candidate
            {
                light = new Vector4(uv.x, uv.y, radius, Mathf.Clamp(strength, 0f, DarknessLight.MaxIntensity)),
                cone = cone,
                shape = new Vector4(light.Softness, light.Flicker, light.Tail, 0f),
                color = Linear(light.Color),
                edge = Linear(light.EdgeColor),
                score = strength * radius / (radius + gap + 0.05f),
            });
        }

        // 넘칠 때만 점수 순으로 고른다(16칸 중 0번은 시야).
        int capacity = DarknessRenderer.MaxLights - 1;
        if (candidates.Count > capacity)
            candidates.Sort(ByScore);

        int take = Mathf.Min(candidates.Count, capacity);
        for (int i = 0; i < take; i++)
        {
            var candidate = candidates[i];
            lightData[i + 1] = candidate.light;
            coneData[i + 1] = candidate.cone;
            shapeData[i + 1] = candidate.shape;
            colorData[i + 1] = candidate.color;
            edgeData[i + 1] = candidate.edge;
        }

        count = 1 + take;
    }

    // 인스펙터 색(sRGB)을 셰이더용 선형 rgb로.
    private static Vector4 Linear(Color color)
    {
        Color linear = color.linear;
        return new Vector4(linear.r, linear.g, linear.b, 0f);
    }

    // 화면용(보간) 포즈 기준 Player 몸 중심(루트 Collider 중심) + 위로 height칸.
    private bool TryGetSight(float height, out Vector3 world)
    {
        world = default;
        var manager = GameManager.Instance;
        var player = manager != null ? manager.Player : null;
        if (player == null || !player.gameObject.activeInHierarchy)
            return false;

        if (player != bodyOwner)
        {
            bodyOwner = player;
            player.TryGetComponent(out playerBody);
        }

        var target = player.transform;
        FixedMotionBody.GetPresentationPose(target, out Vector3 position, out Quaternion rotation);
        if (playerBody != null)
            position += rotation * Vector3.Scale(playerBody.offset, target.lossyScale);

        world = position + Vector3.up * height;
        return true;
    }

    // 월드 1칸이 화면 높이의 몇 배인지(직교 카메라는 1 / (2 × orthographicSize)).
    private static float UnitToHeight(Camera camera, Matrix4x4 viewProjection, Vector3 world, Vector2 uv)
    {
        if (camera.orthographic)
            return 1f / (2f * Mathf.Max(0.0001f, camera.orthographicSize));

        return TryProject(viewProjection, world + camera.transform.up, out Vector2 up) ? Mathf.Abs(up.y - uv.y) : 0f;
    }

    private static bool TryProject(Matrix4x4 viewProjection, Vector3 world, out Vector2 uv)
    {
        Vector4 clip = viewProjection * new Vector4(world.x, world.y, world.z, 1f);
        if (clip.w <= 0.0001f)
        {
            uv = Vector2.zero;
            return false;
        }

        uv = new Vector2(clip.x / clip.w * 0.5f + 0.5f, clip.y / clip.w * 0.5f + 0.5f);
        return true;
    }
}

// 마지막으로 기록한 어둠 프레임의 값(검증용, DarknessRenderer.LastFrame).
public struct DarknessFrameInfo
{
    public int frame;
    // 넘긴 광원 칸 수(0번 시야 포함)
    public int count;
    // 0번 칸 = (UV x, UV y, 반경(화면 높이 비율), 세기). Player가 없으면 0
    public Vector4 sight;
    // 0번 칸 모양(부드러움, 1, 꼬리 F, 0)과 가운데·가장자리 색(선형)
    public Vector4 sightShape;
    public Vector4 sightColor;
    public Vector4 sightEdge;
    // 시야 반경(칸)과 그때의 DarknessSight 배수
    public float sightRadius;
    public float sightMultiplier;
    public float aspect;
    // (선형 ambient × 색조 r·g·b, ambient)
    public Vector4 ambient;
    // (intensity, 발광 보존 문턱, 디더, 프레임 % 64)
    public Vector4 parameters;
    // (채도 감소, 푸른 색조)
    public Vector4 grade;
    // 배경 발광 보호(B6): 넘긴 보호 세기(0 = 끔)와 보호 RT를 그렸는지
    public float glowKeep;
    public bool glowProtect;
}
