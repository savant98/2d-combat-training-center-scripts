using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>로비의 각 후경을 저해상도로 렌더링하고 깊이별 흐림과 명도로 합성한다.</summary>
[DisallowMultipleComponent]
public class LobbyBackdropDepth : MonoBehaviour
{
    [Serializable]
    private class DepthBand
    {
        public Transform Root;
        public Transform[] AdditionalRoots;
        public string CaptureLayer;
        [Range(.2f, 1f)] public float Resolution = .5f;
        [Range(0f, 12f)] public float BlurPixels = 2f;
        [Range(0f, 1f)] public float Brightness = .6f;
        public Color Tint = Color.white;
        public Color FogColor = Color.clear;
        [Range(0f, 1f)] public float FogAmount;
        // 후경 층 사이에 깊이 안개(ScreenReadability) 같은 다른 Renderer가 끼는 배경은 합성 면 순서를 밴드마다 원본 Renderer 범위에 맞춘다.
        // 끄면 기존처럼 모든 밴드를 −5에 그리고 깊이(z) 순으로 겹친다.
        public bool OverrideSortingOrder;
        public int SortingOrder = -5;
    }

    [SerializeField] private Shader depthShader;
    [SerializeField] private DepthBand[] bands;
    [SerializeField] private bool blurInComposite;

    private class BandResources
    {
        public DepthBand Settings;
        public Camera Camera;
        public MeshRenderer Surface;
        public Material Material;
        public RenderTexture Raw;
        public RenderTexture Blurred;
        public Transform[] Objects;
        public int[] OriginalLayers;
        public bool VolumeScripted;
    }

    private BandResources[] resources;
    private Camera mainCamera;
    private int captureMask;
    private Mesh surfaceMesh;

    // 같은 캡처 층을 쓰는 깊이 합성(Lobby·구 로비·폐광 방 배경)이 켜지고 꺼지는 순서가 엇갈려도(Scene 시작 때 방 루트가 켜졌다 꺼지는 순서 등)
    // 메인 카메라가 캡처 층을 다시 직접 그리지 않게, 층마다 켜진 수를 세고 마지막 것이 꺼질 때만 처음 값으로 되돌린다(하나만 쓰면 예전과 같다).
    private static readonly int[] captureUsers = new int[32];
    private static int capturedBits;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCaptureUsers()
    {
        Array.Clear(captureUsers, 0, captureUsers.Length);
        capturedBits = 0;
    }

    private void OnEnable()
    {
        if (!Application.isPlaying || depthShader == null || !depthShader.isSupported || bands == null) return;
        mainCamera = Camera.main;
        if (mainCamera == null || !mainCamera.orthographic) return;

        // 플레이 카메라만 후경 원본을 제외한다. Scene 편집 화면에서는 원본 설비를 직접 조정한다.
        surfaceMesh = CreateSurfaceMesh();
        resources = new BandResources[bands.Length];
        for (int i = 0; i < bands.Length; i++)
        {
            var settings = bands[i];
            int layer = LayerMask.NameToLayer(settings.CaptureLayer);
            if (settings.Root == null || layer < 0) continue;
            captureMask |= 1 << layer;
            var resource = new BandResources { Settings = settings };
            resources[i] = resource;
            var objects = new HashSet<Transform>(settings.Root.GetComponentsInChildren<Transform>(true));
            if (settings.AdditionalRoots != null)
                foreach (var extra in settings.AdditionalRoots)
                    if (extra != null) objects.UnionWith(extra.GetComponentsInChildren<Transform>(true));
            resource.Objects = new Transform[objects.Count];
            objects.CopyTo(resource.Objects);
            resource.OriginalLayers = new int[resource.Objects.Length];
            for (int j = 0; j < resource.Objects.Length; j++)
            {
                resource.OriginalLayers[j] = resource.Objects[j].gameObject.layer;
                // 배경 발광(BackdropGlowLayer 표식)은 밴드 밖에서 메인 카메라가 그대로 그린다(흐림·밝기 없이 어둠 보호 패스에 들어가게).
                // 표식이 없는 배경은 지금처럼 모두 캡처 층으로 옮긴다.
                if (!resource.Objects[j].TryGetComponent<BackdropGlowLayer>(out _))
                    resource.Objects[j].gameObject.layer = layer;
            }

            var capture = new GameObject("LobbyDepthCamera_" + settings.Root.name);
            capture.hideFlags = HideFlags.HideAndDontSave;
            resource.Camera = capture.AddComponent<Camera>();
            var cameraData = capture.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = false;
            cameraData.renderShadows = false;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;
            cameraData.volumeLayerMask = 0;
            resource.Camera.cullingMask = 1 << layer;
            resource.Camera.depth = mainCamera.depth - bands.Length + i - 1;
            resource.Camera.clearFlags = CameraClearFlags.SolidColor;
            resource.Camera.backgroundColor = Color.clear;
            // 대상 RT가 있는 카메라는 RT 형식(ARGBHalf)이 그대로 카메라 색 형식이 되므로 HDR을 꺼도 1을 넘는 발광 값이 잘리지 않는다.
            // HDR이 켜져 있으면 URP 2D가 같은 형식의 중간 색·깊이 버퍼를 따로 만들어 그린 뒤 RT로 복사(최종 Blit)만 하므로, 꺼서 그 버퍼와 복사를 없앤다.
            resource.Camera.allowHDR = false;
            resource.Camera.allowMSAA = false;
            resource.Camera.useOcclusionCulling = false;

            resource.Material = new Material(depthShader) { hideFlags = HideFlags.HideAndDontSave };
            var surface = new GameObject("LobbyDepthSurface_" + settings.Root.name);
            surface.hideFlags = HideFlags.HideAndDontSave;
            surface.layer = gameObject.layer;
            surface.AddComponent<MeshFilter>().sharedMesh = surfaceMesh;
            resource.Surface = surface.AddComponent<MeshRenderer>();
            resource.Surface.sharedMaterial = resource.Material;
            resource.Surface.sortingOrder = settings.OverrideSortingOrder ? settings.SortingOrder : -5;
            resource.Surface.shadowCastingMode = ShadowCastingMode.Off;
            resource.Surface.receiveShadows = false;
            resource.Surface.lightProbeUsage = LightProbeUsage.Off;
            resource.Surface.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        for (int layer = 0; layer < 32; layer++)
            if ((captureMask & (1 << layer)) != 0 && captureUsers[layer]++ == 0)
                capturedBits = (capturedBits & ~(1 << layer)) | (mainCamera.cullingMask & (1 << layer));
        mainCamera.cullingMask &= ~captureMask;
        RenderPipelineManager.beginCameraRendering += PrepareCamera;
        RenderPipelineManager.endCameraRendering += BlurCamera;
        LateUpdate();
    }

    private void LateUpdate()
    {
        if (resources == null || mainCamera == null) return;
        foreach (var resource in resources)
            if (resource != null) Synchronize(resource);
    }

    private void PrepareCamera(ScriptableRenderContext context, Camera camera)
    {
        if (resources == null || mainCamera == null) return;
        // Cinemachine과 픽셀 스냅 이후의 카메라 위치를 캡처와 합성 면에 함께 반영한다.
        if (camera == mainCamera)
        {
            foreach (var resource in resources)
                if (resource != null) PositionSurface(resource);
            return;
        }
        foreach (var resource in resources)
            if (resource != null && resource.Camera == camera)
            {
                UseScriptedVolumeUpdate(resource);
                Synchronize(resource);
            }
    }

    // 밴드 카메라는 후처리를 끄고 Volume 마스크를 0으로 두어 늘 기본 Volume 값만 받는다.
    // 카메라 설정이 '파이프라인 설정 사용'이면 URP 에셋의 EveryFrame을 따라 밴드마다 매 프레임 VolumeManager.Update를 다시 돌리므로,
    // ViaScripting으로 바꿔 처음 한 번 만든 카메라 전용 스택을 재사용한다. 받는 값이 같아 화면 결과는 같다.
    // OnEnable 시점에는 VolumeManager가 아직 초기화되지 않았을 수 있고(이때 URP가 오류 로그를 남김), 렌더 시작 콜백에서는 초기화가 끝나 있으므로 여기서 한 번만 바꾼다.
    private static void UseScriptedVolumeUpdate(BandResources resource)
    {
        if (resource.VolumeScripted) return;
        resource.Camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
        resource.VolumeScripted = true;
    }

    private void Synchronize(BandResources resource)
    {
        int width = Mathf.Max(16, Mathf.RoundToInt(mainCamera.pixelWidth * resource.Settings.Resolution));
        int height = Mathf.Max(16, Mathf.RoundToInt(mainCamera.pixelHeight * resource.Settings.Resolution));
        bool requiresBlur = !blurInComposite && resource.Settings.BlurPixels > .01f;
        if (resource.Raw == null || resource.Raw.width != width || resource.Raw.height != height)
        {
            resource.Camera.targetTexture = null;
            ReleaseTexture(resource.Raw);
            ReleaseTexture(resource.Blurred);
            resource.Raw = CreateTexture(width, height, 24, "LobbyDepthRaw");
            resource.Blurred = null;
            resource.Camera.targetTexture = resource.Raw;
        }
        if (requiresBlur && resource.Blurred == null)
            resource.Blurred = CreateTexture(width, height, 0, "LobbyDepthBlurred");
        else if (!requiresBlur && resource.Blurred != null)
        {
            ReleaseTexture(resource.Blurred);
            resource.Blurred = null;
        }
        resource.Material.mainTexture = requiresBlur ? resource.Blurred : resource.Raw;
        resource.Camera.transform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
        resource.Camera.orthographic = true;
        resource.Camera.orthographicSize = mainCamera.orthographicSize;
        resource.Camera.aspect = mainCamera.aspect;
        resource.Camera.nearClipPlane = mainCamera.nearClipPlane;
        resource.Camera.farClipPlane = mainCamera.farClipPlane;
        resource.Material.SetFloat("_BlurRadius", resource.Settings.BlurPixels * height / 1080f);
        resource.Material.SetFloat("_CompositeBlurRadius", blurInComposite ? resource.Settings.BlurPixels * height / 1080f : 0);
        resource.Material.SetFloat("_Brightness", resource.Settings.Brightness);
        resource.Material.SetColor("_Tint", resource.Settings.Tint);
        resource.Material.SetColor("_FogColor", resource.Settings.FogColor);
        resource.Material.SetFloat("_FogAmount", resource.Settings.FogAmount);
        PositionSurface(resource);
    }

    private void PositionSurface(BandResources resource)
    {
        var surface = resource.Surface.transform;
        Vector3 position = mainCamera.transform.position;
        position.z = resource.Settings.Root.position.z;
        surface.SetPositionAndRotation(position, mainCamera.transform.rotation);
        surface.localScale = new Vector3(mainCamera.orthographicSize * mainCamera.aspect * 2,
            mainCamera.orthographicSize * 2, 1);
    }

    private void BlurCamera(ScriptableRenderContext context, Camera camera)
    {
        if (resources == null) return;
        foreach (var resource in resources)
        {
            if (resource == null || resource.Camera != camera || resource.Raw == null || resource.Blurred == null) continue;
            var command = CommandBufferPool.Get("Lobby Gaussian Blur");
            command.Blit(resource.Raw, resource.Blurred, resource.Material, 0);
            context.ExecuteCommandBuffer(command);
            CommandBufferPool.Release(command);
            break;
        }
    }

    private static RenderTexture CreateTexture(int width, int height, int depth, string name)
    {
        var texture = new RenderTexture(width, height, depth, RenderTextureFormat.ARGBHalf)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        texture.Create();
        return texture;
    }

    private static Mesh CreateSurfaceMesh()
    {
        var mesh = new Mesh { name = "LobbyDepthSurface", hideFlags = HideFlags.HideAndDontSave };
        mesh.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f),
            new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
        mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void ReleaseTexture(RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        Destroy(texture);
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= PrepareCamera;
        RenderPipelineManager.endCameraRendering -= BlurCamera;
        int restore = 0;
        for (int layer = 0; layer < 32; layer++)
            if ((captureMask & (1 << layer)) != 0 && --captureUsers[layer] <= 0)
            {
                captureUsers[layer] = 0;
                restore |= 1 << layer;
            }
        if (mainCamera != null) mainCamera.cullingMask = (mainCamera.cullingMask & ~restore) | (capturedBits & restore);
        captureMask = 0;
        if (resources == null) return;
        foreach (var resource in resources)
        {
            if (resource == null) continue;
            for (int i = 0; i < resource.Objects.Length; i++)
                if (resource.Objects[i] != null) resource.Objects[i].gameObject.layer = resource.OriginalLayers[i];
            if (resource.Camera != null)
            {
                resource.Camera.enabled = false;
                resource.Camera.targetTexture = null;
                Destroy(resource.Camera.gameObject);
            }
            if (resource.Surface != null)
            {
                resource.Surface.enabled = false;
                Destroy(resource.Surface.gameObject);
            }
            ReleaseTexture(resource.Raw);
            ReleaseTexture(resource.Blurred);
            Destroy(resource.Material);
        }
        Destroy(surfaceMesh);
        resources = null;
        mainCamera = null;
    }
}
