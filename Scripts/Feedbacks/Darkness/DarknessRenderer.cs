using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 화면 어둠 패스 연결(2026-12-08). DarknessLight 목록을 관리하고, DarknessController가 살아 있는 동안 메인 카메라 렌더러에
// DarknessPass(AfterRenderingTransparents — 2D 렌더러에서는 주 렌더링 뒤·화면 왜곡과 Bloom 앞)를 넣는다.
// 공용 렌더 설정(Renderer2D.asset의 Renderer Feature)은 바꾸지 않는다. Volume 값은 패스가 기록 시점에 읽고, 어둠이 꺼져 있으면
// (DarknessVolume.intensity 0) 패스가 아무것도 기록하지 않는다.
// 어둠에 묻히면 안 되는 World Space Canvas(기본: FloatingTextManager의 피해 숫자·상태 팝업)는 어둠을 쓰는 동안 루트 Canvas의 Layer를
// ProtectedLayer(30, 이름 없는 빈 Layer — 메인·UI 카메라 모두 그리지 않는다)로 옮기고, 그 Layer만 따로 컬링해 어둠 바로 뒤에 다시 그린다.
// 카메라 컬링 마스크는 바꾸지 않는다(화면 왜곡 보호 Layer와 겹치지 않는다). 어둠이 끝나면 원래 Layer로 되돌린다.
// Player 기술·적 쉴드 발광처럼 Renderer로 그리는 것은 Layer를 옮기지 않고 AboveDarkness 표시 층(Rendering Layer)으로 어둠 위에 남긴다.
public static class DarknessRenderer
{
    public const int MaxLights = 16;
    // 어둠 뒤에 다시 그릴 Canvas의 임시 Layer. TagManager에서 이름이 없는(쓰지 않는) Layer여야 한다(31은 Unity 미리보기 컬링용이라 피한다).
    public const int ProtectedLayer = 30;
    public static int ProtectedLayerMask => 1 << ProtectedLayer;

    private static readonly List<DarknessLight> lights = new();
    private static readonly List<Canvas> extraCanvases = new();
    private static readonly Dictionary<Canvas, int> swappedCanvases = new();
    private static readonly List<Canvas> wantedCanvases = new();
    private static readonly List<Canvas> restoreList = new();
    private static DarknessPass pass;
    private static DarknessProtectedPass protectedPass;
    private static bool subscribed;
    private static bool warnedLayer;
    private static FloatingTextManager cachedManager;
    private static Canvas cachedDamageCanvas;

    public static int LightCount => lights.Count;
    internal static List<DarknessLight> LightList => lights;

    // 검증용: true인 동안 어둠 패스가 아무것도 기록하지 않는다(같은 프레임에 켬·끔 화면을 한 장씩 렌더해 비교할 때만 쓴다).
    public static bool SuppressedForVerification { get; set; }
    // 검증용: 피해 숫자 Canvas 보호를 강제로 켜고 끈다(null이면 설정 에셋 protectFloatingText).
    public static bool? FloatingTextProtectionOverride { get; set; }

    // 화면을 검은 막으로 덮는 연출(일격필살) 동안 true: ProtectCanvas로 더한 Canvas(적 체력바)를 원래 Layer로 돌려 막 뒤에 둔다.
    // 피해 숫자는 연출이 막 위로 올려 쓰므로 그대로 보호한다.
    public static bool HoldExtraCanvases { get; set; }

    // 검증용 누적 횟수: 메인 카메라에 패스를 넣은 횟수, 실제로 어둠을 기록한 횟수, 보호 Canvas를 다시 그린 횟수
    public static int EnqueuedCount { get; private set; }
    public static int RecordedPassCount { get; internal set; }
    public static int ProtectedPassCount { get; internal set; }
    // 마지막으로 어둠을 기록한 프레임(Time.frameCount)과 그때 넘긴 값
    public static int LastAppliedFrame { get; internal set; } = -100;
    public static DarknessFrameInfo LastFrame { get; internal set; }
    // 지금 보호 Layer로 옮겨 둔 Canvas 수
    public static int ProtectedCanvasCount => swappedCanvases.Count;

    // Domain Reload를 끈 Play 설정에서도 이전 Play의 구독·목록이 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        lights.Clear();
        extraCanvases.Clear();
        swappedCanvases.Clear();
        wantedCanvases.Clear();
        restoreList.Clear();
        SetActive(false);
        SuppressedForVerification = false;
        FloatingTextProtectionOverride = null;
        HoldExtraCanvases = false;
        EnqueuedCount = 0;
        RecordedPassCount = 0;
        ProtectedPassCount = 0;
        LastAppliedFrame = -100;
        LastFrame = default;
        warnedLayer = false;
        cachedManager = null;
        cachedDamageCanvas = null;
        pass?.Dispose();
        pass = null;
        protectedPass = null;
        AboveDarkness.ResetStatics();
    }

    internal static void Register(DarknessLight light)
    {
        if (light != null && !lights.Contains(light))
            lights.Add(light);
    }

    internal static void Unregister(DarknessLight light) => lights.Remove(light);

    /// <summary>
    /// 이 World Space Canvas를 어둠 뒤에 다시 그려 어둠에 묻히지 않게 한다(어둠을 쓰는 동안만 루트 Canvas의 Layer를 ProtectedLayer로 옮긴다).
    /// 적 머리 위 체력바(EnemyUI)·브레이크 합계처럼 광원과 관계없이 읽혀야 하는 Canvas가 켜질 때 부른다. 다 쓰면 UnprotectCanvas.
    /// </summary>
    public static void ProtectCanvas(Canvas canvas)
    {
        if (canvas == null)
            return;

        canvas = Root(canvas);
        if (!extraCanvases.Contains(canvas))
            extraCanvases.Add(canvas);
    }

    public static void UnprotectCanvas(Canvas canvas)
    {
        if (canvas == null)
            return;

        canvas = Root(canvas);
        extraCanvases.Remove(canvas);
        if (swappedCanvases.TryGetValue(canvas, out int layer))
        {
            canvas.gameObject.layer = layer;
            swappedCanvases.Remove(canvas);
        }
    }

    private static Canvas Root(Canvas canvas)
    {
        var root = canvas.rootCanvas;
        return root != null ? root : canvas;
    }

    internal static void SetActive(bool value)
    {
        if (subscribed == value)
            return;

        subscribed = value;
        if (value)
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        else
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
    }

    // DarknessController.LateUpdate에서 매 프레임 부른다. 어둠 Volume을 쓰는 중(또는 방금 어둠을 그린 직후 2프레임)이면 보호할 Canvas를
    // ProtectedLayer로 옮기고, 아니면 원래 Layer로 되돌린다.
    internal static void UpdateCanvasProtection(bool controllerActive)
    {
        bool wanted = controllerActive || Time.frameCount - LastAppliedFrame <= 2;
        wantedCanvases.Clear();
        if (wanted)
        {
            var settings = DarknessSettingsSO.Default;
            bool protectDamage = FloatingTextProtectionOverride ?? (settings == null || settings.protectFloatingText);
            var damageCanvas = protectDamage ? DamageCanvas() : null;
            if (damageCanvas != null)
                wantedCanvases.Add(damageCanvas);

            for (int i = extraCanvases.Count - 1; i >= 0; i--)
            {
                var canvas = extraCanvases[i];
                if (canvas == null)
                {
                    extraCanvases.RemoveAt(i);
                    continue;
                }

                if (!HoldExtraCanvases && !wantedCanvases.Contains(canvas))
                    wantedCanvases.Add(canvas);
            }
        }

        // 더 이상 보호하지 않는 Canvas는 원래 Layer로 되돌린다.
        restoreList.Clear();
        foreach (var pair in swappedCanvases)
            if (pair.Key == null || !wantedCanvases.Contains(pair.Key))
                restoreList.Add(pair.Key);

        foreach (var canvas in restoreList)
        {
            if (canvas != null)
                canvas.gameObject.layer = swappedCanvases[canvas];
            swappedCanvases.Remove(canvas);
        }

        foreach (var canvas in wantedCanvases)
        {
            if (swappedCanvases.ContainsKey(canvas))
            {
                // 다른 코드가 Layer를 바꿨으면 그 값을 원래 값으로 삼고 다시 옮긴다.
                if (canvas.gameObject.layer != ProtectedLayer)
                {
                    swappedCanvases[canvas] = canvas.gameObject.layer;
                    canvas.gameObject.layer = ProtectedLayer;
                }

                continue;
            }

            if (!CanProtect(canvas))
                continue;

            swappedCanvases.Add(canvas, canvas.gameObject.layer);
            canvas.gameObject.layer = ProtectedLayer;
        }
    }

    /// <summary>옮겨 둔 Canvas를 모두 원래 Layer로 되돌린다(어둠 관리자가 꺼질 때).</summary>
    internal static void RestoreCanvases()
    {
        foreach (var pair in swappedCanvases)
            if (pair.Key != null)
                pair.Key.gameObject.layer = pair.Value;
        swappedCanvases.Clear();
    }

    private static Canvas DamageCanvas()
    {
        var manager = FloatingTextManager.Instance;
        if (manager == null)
            return null;

        if (manager != cachedManager || cachedDamageCanvas == null)
        {
            cachedManager = manager;
            var canvas = manager.DamageCanvas;
            cachedDamageCanvas = canvas != null ? canvas.rootCanvas : null;
        }

        return cachedDamageCanvas;
    }

    private static bool CanProtect(Canvas canvas)
    {
        if (canvas == null || canvas.renderMode != RenderMode.WorldSpace)
            return false;

        // 보호 Layer가 다른 용도로 쓰이게 되면(이름이 붙었거나 메인 카메라가 그 Layer를 그리면) 옮기지 않는다 — 두 번 그려지거나 사라진다.
        var main = Camera.main;
        bool layerFree = string.IsNullOrEmpty(LayerMask.LayerToName(ProtectedLayer))
            && (main == null || (main.cullingMask & ProtectedLayerMask) == 0);
        if (layerFree)
            return true;

        if (!warnedLayer)
        {
            warnedLayer = true;
            Debug.LogWarning($"[Darkness] Layer {ProtectedLayer}이(가) 이미 쓰이고 있어 '{canvas.name}' Canvas를 어둠 뒤에 다시 그리지 않습니다. DarknessRenderer.ProtectedLayer를 빈 Layer로 바꾸세요.");
        }

        return false;
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        // 게임 화면(메인 카메라)만 어둡게 한다. Scene 뷰·미리보기·화면 안 모니터용 카메라는 제외한다.
        if (camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera"))
            return;

        var cameraData = camera.GetUniversalAdditionalCameraData();
        if (cameraData == null || cameraData.scriptableRenderer == null)
            return;

        // 어둠 Volume을 쓰지 않으면(Zone 없음) 패스를 넣지 않는다 — 어둠이 없는 방에서는 중간 텍스처 요구·패스 비용이 0이다.
        // 방금 어둠을 그린 직후 2프레임과 보호 Canvas가 남아 있는 동안은 넣는다(끄는 순간 Canvas가 한 프레임 사라지지 않게).
        // Volume 값 갱신은 이 이벤트 뒤에 일어나므로 실제 켜짐 판단(intensity)은 여전히 패스가 기록 시점에 한다.
        if (!DarknessController.IsApplying && Time.frameCount - LastAppliedFrame > 2 && swappedCanvases.Count == 0)
            return;

        // 컬링 전이라 여기서 켠 표시 층이 이번 프레임부터 적용된다.
        AboveDarkness.RefreshPlayer();
        pass ??= new DarknessPass();
        cameraData.scriptableRenderer.EnqueuePass(pass);
        EnqueuedCount++;

        // 보호 Layer로 옮긴 Canvas는 메인 컬링에서 빠지므로 따로 컬링해 어둠 다음에 그린다(어둠을 기록하지 않는 프레임에도 그린다).
        if (swappedCanvases.Count > 0 && camera.TryGetCullingParameters(out var cullingParameters))
        {
            protectedPass ??= new DarknessProtectedPass();
            cullingParameters.cullingMask = (uint)ProtectedLayerMask;
            protectedPass.Setup(context.Cull(ref cullingParameters));
            cameraData.scriptableRenderer.EnqueuePass(protectedPass);
        }
    }
}
