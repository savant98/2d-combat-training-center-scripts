using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 서버 홀 CCTV(연구소, 2026-11-30 사용자 요청 — 훈련 단말기에서 상세 전투 상황을 CCTV로). 서버 홀은 원점에 던전 내내 실제로 서 있으므로
/// (상시 서버 홀 — 습격 적도 실제로 싸운다) 태그 없는 일반 Camera로 그 자리를 RenderTexture에 그린다(요청할 때만 — 단말기를 열 때·CCTV로 바꿀 때).
/// 단말기는 열면 게임이 멈추므로 영상은 그 순간의 실제 장면이다(감시 화면 질감·오버레이는 UI가 그린다).
/// - Cinemachine·MainCamera 태그를 쓰지 않는다(Camera.main·Brain 경쟁 방지). 평소에는 꺼 두고 렌더 요청으로만 그린다.
/// - Player가 홀에 없을 때는 홀 벽면 키트가 지금 방 배경으로 쓰이지 않으므로, CCTV 전용 키트 사본을 홀 실내에 맞춰 렌더 순간에만 켠다.
/// - 3차(2026-12-01, DESIGN_V3 §3.3): 원격 조종 실시간 시야(BeginLive/TickLive/EndLive). 따로 둔 카메라가 화면 비율 RenderTexture에 매 프레임 그린다
///   (메인 카메라의 컬링·후처리·AA·HDR 설정을 따른다 — UI 오버레이 스택은 없다). 원격 조종 화면(UI)이 이 텍스처를 화면 가득 깐다.
///   메인 카메라를 끄지 않는다(Camera.main을 쓰는 곳이 많고, UI 오버레이 카메라가 메인 카메라 스택에 있다).
/// - 4차(2026-12-02 사용자 지적 — 검은 여백): 홀 밖에서 찍을 때 벽면 키트 사본을 실내가 아니라 화면 전체(+1칸)에 맞춰 홀 바깥이 검게 비지 않게 한다.
///   CCTV는 요청 비율(UI 영상 자리)로 그려 UI가 여백 없이 꽉 채운다. Player가 홀에 있으면 시차 배경·화면 안개가 메인 카메라 화면만 덮으므로
///   그 화면 안에서 요청 비율로 잘라 찍는다(홀 전체 대신 지금 보이는 곳 — 빈 가장자리 없음).
/// - 7차(2026-12-02 사용자 — '서버실을 중앙으로, 서버실 중앙과 조종 장비가 같이 보이도록'): 원격 실시간 시야는 서버를 가로 가운데에 두고
///   서버 둘레(습격 적이 모이는 곳)와 조종 중인 장치가 함께 들어오는 크기로 그린다(최소 Player 평소 시야 — 장치가 멀면 그만큼 넓어진다).
/// - 9차(2026-12-03 사용자 — 'CCTV·원격 방어 화면에 PostProcessing이 적용되지 않음, 화면을 볼 때만 적용'): CCTV 카메라도 실시간 시야처럼 메인 카메라의
///   후처리·HDR·볼륨·AA 설정을 따른다(MatchMain). 두 카메라 모두 볼 때만 그린다(CCTV = 렌더 요청, 실시간 시야 = 원격 조종 중에만 켬).
///   텍스처는 HDR로 그려(NewTarget) 화면처럼 UI 오버레이 카메라의 두 번째 블룸까지 받게 한다(LDR이면 밝은 발광이 1로 잘려 화면보다 흐렸다).
/// </summary>
public sealed class DungeonServerCctv
{
    /// <summary>
    /// 원격 실시간 시야 구도(월드, 7차): anchor = 화면 가로 가운데에 둘 점(서버), keep = 화면에 모두 담을 범위(서버 둘레 + 조종 중인 장치).
    /// 세로 가운데는 keep의 가운데다(서버는 홀 바닥에 있어 장치가 위층이면 서버가 화면 아래쪽 — 홀 바닥 밑 벽을 비추지 않는다).
    /// </summary>
    public readonly struct LiveFrame
    {
        public readonly Vector2 anchor;
        public readonly Rect keep;
        public LiveFrame(Vector2 anchor, Rect keep) { this.anchor = anchor; this.keep = keep; }
    }

    private const int Height = 540;
    private const float DefaultAspect = 16f / 9f;
    private readonly Transform parent;
    private Camera camera;
    private RenderTexture texture;
    private GameObject kitPrefab;
    private GameObject kit;
    private RoomWallBackdrop wall;
    private OpticalScenery monitor;
    private Rect kitFitted;

    public Texture Texture => texture;
    /// <summary>마지막 영상이 담은 범위(방 로컬).</summary>
    public Rect LocalRect { get; private set; }
    /// <summary>그린 횟수(검사용).</summary>
    public int Renders { get; private set; }

    // ── 원격 조종 실시간 시야(3차) ──
    private const int LiveMaxHeight = 1080;
    private Camera live;
    private RenderTexture liveTexture;
    private bool liveKit;
    private Rect liveSpace;
    private Rect liveView;
    // 7차: 실시간 시야 구도(월드 — 서버를 가로 가운데로, 서버 둘레 + 조종 장치를 담는다)와 최소 직교 크기(Player 평소 시야, 5차). 0이면 기본값.
    private LiveFrame liveFrame;
    private float liveOrtho;
    private const float DefaultLiveOrtho = 8f;
    private Vector3 liveOrigin;

    /// <summary>실시간 시야 텍스처(켜져 있을 때만, 아니면 null).</summary>
    public Texture LiveTexture => live != null && live.enabled ? liveTexture : null;
    /// <summary>실시간 시야 카메라(켜져 있을 때만 — 조준점 화면 좌표·마우스 조준 변환).</summary>
    public Camera LiveCamera => live != null && live.enabled ? live : null;
    /// <summary>실시간 시야 가운데(월드, 켜져 있을 때만 — 원격 조종 중 소리를 듣는 자리).</summary>
    public Vector3? LiveCenter => live != null && live.enabled ? liveOrigin + (Vector3)liveView.center : (Vector3?)null;

    public DungeonServerCctv(Transform parent) => this.parent = parent;

    /// <summary>
    /// 홀(방 로컬 공간 space)을 그린다. origin = 방 로컬 → 월드 기준점, terrainRoot = 벽면 키트를 둘 부모(방 내용의 지형 — WaveRoomBackground와 같은 자리),
    /// wallKit = 홀 벽면 키트 Prefab(없으면 배경 없이), playerInHall = Player가 홀에 있으면 지금 화면 안에서 잘라 찍는다, aspect = 영상 비율(UI 자리).
    /// </summary>
    public bool Render(Rect space, Vector3 origin, Transform terrainRoot, GameObject wallKit, bool playerInHall, float aspect = DefaultAspect)
    {
        if (space.width <= 0f || space.height <= 0f) return false;
        aspect = float.IsNaN(aspect) || aspect <= 0f ? DefaultAspect : Mathf.Clamp(aspect, .5f, 4f);
        Ensure(aspect);
        var main = Camera.main;
        Rect view;
        if (playerInHall && main != null && main.orthographic)
        {
            // 메인 카메라 화면(시차 배경·화면 안개가 덮는 범위) 안에서 요청 비율로 가장 크게.
            float mainHalfH = main.orthographicSize, mainHalfW = mainHalfH * main.aspect;
            float halfH = Mathf.Min(mainHalfH, mainHalfW / aspect), halfW = halfH * aspect;
            Vector2 c = (Vector2)(main.transform.position - origin);
            view = new Rect(c.x - halfW, c.y - halfH, halfW * 2f, halfH * 2f);
        }
        else view = Contain(space, aspect);
        LocalRect = view;
        var center = origin + (Vector3)view.center;
        camera.transform.position = new Vector3(center.x, center.y, -20f);
        camera.orthographicSize = view.height * .5f;
        bool proxy = !playerInHall && PrepareKit(wallKit, terrainRoot, space, Cover(view));
        try
        {
            var request = new RenderPipeline.StandardRequest { destination = texture };
            if (RenderPipeline.SupportsRenderRequest(camera, request)) RenderPipeline.SubmitRenderRequest(camera, request);
            else camera.Render();
            Renders++;
            return true;
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            return false;
        }
        finally
        {
            // 실시간 시야가 키트 사본을 켜 두고 있으면(원격 조종 중) 끄지 않고 실시간 화면에 다시 맞춘다.
            if (proxy && kit != null && !liveKit) kit.SetActive(false);
            else if (liveKit) RefitLiveKit();
        }
    }

    // 실내에 사방 1칸 여유를 두고 비율 aspect로 감싼다(홀 전체가 보이게 — 남는 쪽은 홀 바깥).
    private static Rect Contain(Rect space, float aspect)
    {
        var rect = Rect.MinMaxRect(space.xMin - 1f, space.yMin - 1f, space.xMax + 1f, space.yMax + 1f);
        float halfHeight = Mathf.Max(rect.height * .5f, rect.width * .5f / aspect);
        return new Rect(rect.center.x - halfHeight * aspect, rect.center.y - halfHeight, halfHeight * aspect * 2f, halfHeight * 2f);
    }

    // 벽면 키트 사본이 덮을 범위: 화면 전체 + 사방 1칸(정수 칸으로 — 같은 화면이면 다시 맞추지 않는다).
    private static Rect Cover(Rect view)
        => Rect.MinMaxRect(Mathf.Floor(view.xMin) - 1f, Mathf.Floor(view.yMin) - 1f, Mathf.Ceil(view.xMax) + 1f, Mathf.Ceil(view.yMax) + 1f);

    // CCTV 전용 홀 벽면 키트 사본(꺼 둔 채 보관 — 렌더 순간에만 켠다). area = 덮을 범위(화면 전체 + 1칸, 방 로컬).
    private bool PrepareKit(GameObject prefab, Transform root, Rect space, Rect area)
    {
        if (prefab == null || root == null) return false;
        if (kit == null || kitPrefab != prefab)
        {
            if (kit != null) { kit.SetActive(false); Object.Destroy(kit); }
            wall = null;
            monitor = null;
            kitPrefab = prefab;
            kitFitted = default;
            if (OpticalScenery.Monitor(prefab) != null)
            {
                // 서버 홀 위치에 고정한다. 전체 감시와 장비 조종의 시야가 바뀌어도 장비 위치가 같다.
                monitor = OpticalScenery.Create(root);
                kit = monitor.gameObject;
            }
            else
            {
                var staging = new GameObject("CctvKitStaging");
                staging.SetActive(false);
                kit = Object.Instantiate(prefab, staging.transform, false);
                kit.SetActive(false);
                kit.transform.SetParent(root, false);
                Object.Destroy(staging);
                wall = kit.GetComponent<RoomWallBackdrop>();
                if (wall == null) { Object.Destroy(kit); kit = null; return false; }
                kit.transform.localPosition = Vector3.zero;
            }
            kit.name = "CctvHallWall";
        }
        if (monitor != null) return monitor.Show(OpticalScenery.Monitor(prefab), space, area);
        if (kitFitted != area) { wall.Fit(area); kitFitted = area; }
        kit.SetActive(true);
        return true;
    }

    private void Ensure(float aspect)
    {
        if (camera == null)
        {
            var node = new GameObject("ServerHallCctvCamera");
            node.transform.SetParent(parent, false);
            node.tag = "Untagged";
            camera = node.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 200f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .055f, .06f, 1f);
            camera.allowMSAA = false;
            int ui = LayerMask.NameToLayer("UI");
            camera.cullingMask = ui >= 0 ? ~(1 << ui) : ~0;
            // 9차(2026-12-03 사용자 — 'CCTV 화면에 PostProcessing이 적용되지 않음, 화면을 볼 때만 적용'): 메인 화면과 같은 후처리·HDR·볼륨 설정을 따른다.
            // 이 카메라는 평소 꺼져 있고 렌더 요청(단말기에서 CCTV를 볼 때)으로만 그리므로 후처리 비용도 볼 때만 든다.
            MatchMain(camera, Camera.main);
        }
        // 영상 비율이 바뀌면(UI 자리) 텍스처를 다시 만든다 — 높이 540 고정, 너비는 비율대로.
        int width = Mathf.Clamp(Mathf.RoundToInt(Height * aspect), 16, 2048);
        if (texture != null && (texture.width != width || texture.height != Height))
        {
            camera.targetTexture = null;
            texture.Release();
            Object.Destroy(texture);
            texture = null;
        }
        if (texture == null)
        {
            texture = NewTarget(width, Height, "ServerHallCctv");
            camera.targetTexture = texture;
        }
    }

    /// <summary>
    /// 원격 조종 실시간 시야를 켠다: frame(월드 — 7차: 서버를 가로 가운데로, 서버 둘레 + 조종 장치를 담는다)을 최소 ortho(Player 평소 시야 — 메인 카메라
    /// 직교 크기, 5차) 크기로, 홀(방 로컬 space + 1칸) 밖으로 나가지 않게 매 프레임 그린다. playerInHall이 아니면 홀 벽면 키트 사본을 켜 둔다.
    /// </summary>
    public bool BeginLive(Rect space, Vector3 origin, Transform terrainRoot, GameObject wallKit, bool playerInHall, LiveFrame frame, float ortho)
    {
        if (space.width <= 0f || space.height <= 0f) return false;
        EnsureLive();
        if (live == null) return false;
        liveSpace = space;
        liveOrigin = origin;
        liveFrame = frame;
        liveOrtho = ortho > .5f ? ortho : DefaultLiveOrtho;
        if (LiveSizeChanged()) RecreateLiveTexture();
        FitLive();
        liveKit = !playerInHall && PrepareKit(wallKit, terrainRoot, space, Cover(liveView));
        live.enabled = true;
        return true;
    }

    /// <summary>실시간 시야 매 프레임: 화면 크기가 바뀌면 텍스처를 다시 만든다.</summary>
    public void TickLive()
    {
        if (live == null || !live.enabled) return;
        if (!LiveSizeChanged()) return;
        RecreateLiveTexture();
        FitLive();
        RefitLiveKit();
    }

    // 실시간 화면이 바뀌면(화면 크기·CCTV가 키트를 다른 범위로 맞춘 뒤) 키트 사본을 실시간 화면 전체에 다시 맞춘다.
    private void RefitLiveKit()
    {
        if (!liveKit || kit == null) return;
        var area = Cover(liveView);
        if (monitor != null) { monitor.FitMonitor(area); return; }
        if (kitFitted != area) { wall.Fit(area); kitFitted = area; }
        kit.SetActive(true);
    }

    /// <summary>실시간 시야를 끈다(키트 사본도 끔 — 카메라·텍스처는 다음 원격 조종을 위해 남긴다).</summary>
    public void EndLive()
    {
        if (live != null) live.enabled = false;
        if (liveKit && kit != null) kit.SetActive(false);
        liveKit = false;
    }

    // 7차: 서버(anchor)를 가로 가운데로, 담을 범위(keep — 서버 둘레 + 조종 장치)가 모두 들어오는 크기로(최소 Player 평소 시야 liveOrtho — 5차),
    // 홀(실내 + 사방 1칸) 밖으로 나가지 않게 당긴다(게임 카메라 RoomViewRules처럼). 가로는 서버 양쪽으로 같은 폭이라 장치가 먼 쪽에 맞춰 넓어진다.
    private void FitLive()
    {
        if (live == null || liveTexture == null) return;
        float aspect = Mathf.Max(.1f, (float)liveTexture.width / Mathf.Max(1, liveTexture.height));
        var area = Rect.MinMaxRect(liveSpace.xMin - 1f, liveSpace.yMin - 1f, liveSpace.xMax + 1f, liveSpace.yMax + 1f);
        Vector2 anchor = liveFrame.anchor - (Vector2)liveOrigin;
        var keep = new Rect(liveFrame.keep.position - (Vector2)liveOrigin, liveFrame.keep.size);
        float needHalfW = Mathf.Max(0f, anchor.x - keep.xMin, keep.xMax - anchor.x);
        float halfH = Mathf.Max(liveOrtho > .5f ? liveOrtho : DefaultLiveOrtho, keep.height * .5f, needHalfW / aspect), halfW = halfH * aspect;
        var c = new Vector2(anchor.x, keep.height > 0f ? keep.center.y : anchor.y);
        c.x = area.width <= halfW * 2f ? area.center.x : Mathf.Clamp(c.x, area.xMin + halfW, area.xMax - halfW);
        c.y = area.height <= halfH * 2f ? area.center.y : Mathf.Clamp(c.y, area.yMin + halfH, area.yMax - halfH);
        liveView = new Rect(c.x - halfW, c.y - halfH, halfW * 2f, halfH * 2f);
        var center = liveOrigin + (Vector3)liveView.center;
        var main = Camera.main;
        float z = main != null ? main.transform.position.z : -10f;
        live.transform.position = new Vector3(center.x, center.y, z);
        live.orthographicSize = liveView.height * .5f;
    }

    private static Vector2Int LiveSize()
    {
        int sw = Mathf.Max(16, Screen.width), sh = Mathf.Max(16, Screen.height);
        int h = Mathf.Min(sh, LiveMaxHeight);
        return new Vector2Int(Mathf.Max(16, Mathf.RoundToInt(h * (float)sw / sh)), h);
    }

    private bool LiveSizeChanged()
    {
        if (liveTexture == null) return true;
        var size = LiveSize();
        return liveTexture.width != size.x || liveTexture.height != size.y;
    }

    private void RecreateLiveTexture()
    {
        if (live != null) live.targetTexture = null;
        if (liveTexture != null) { liveTexture.Release(); Object.Destroy(liveTexture); }
        var size = LiveSize();
        liveTexture = NewTarget(size.x, size.y, "ServerHallLive");
        if (live != null) live.targetTexture = liveTexture;
    }

    // CCTV·실시간 시야 텍스처. 스텐실(SpriteMask)이 되도록 깊이 24.
    // 9차: 메인 카메라가 HDR이면 HDR(선형) 텍스처에 그린다. 화면은 메인 카메라 → UI 오버레이 카메라 스택을 HDR로 거치며 블룸을 두 번 받는데('후처리 이중' —
    // 사용자 결정), LDR(ARGB32)에 그리면 밝은 발광이 1로 잘려 UI 오버레이 카메라의 두 번째 블룸(문턱 1.2)을 받지 못해 화면보다 흐리게 보였다.
    private static RenderTexture NewTarget(int width, int height, string name)
    {
        var main = Camera.main;
        bool hdr = (main == null || main.allowHDR) && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.DefaultHDR);
        var target = hdr
            ? new RenderTexture(width, height, 24, RenderTextureFormat.DefaultHDR, RenderTextureReadWrite.Linear)
            : new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        target.name = name;
        target.filterMode = FilterMode.Bilinear;
        target.Create();
        return target;
    }

    // 메인 카메라 설정을 따르는 실시간 카메라(태그 없음 — Camera.main·Brain과 겹치지 않음).
    private void EnsureLive()
    {
        if (live != null) return;
        var main = Camera.main;
        var node = new GameObject("ServerHallLiveCamera");
        node.transform.SetParent(parent, false);
        node.tag = "Untagged";
        live = node.AddComponent<Camera>();
        live.enabled = false;
        live.orthographic = true;
        live.clearFlags = CameraClearFlags.SolidColor;
        live.backgroundColor = main != null ? main.backgroundColor : new Color(.05f, .055f, .06f, 1f);
        live.nearClipPlane = main != null ? main.nearClipPlane : .1f;
        live.farClipPlane = main != null ? main.farClipPlane : 200f;
        int ui = LayerMask.NameToLayer("UI");
        live.cullingMask = main != null ? main.cullingMask : (ui >= 0 ? ~(1 << ui) : ~0);
        live.allowMSAA = false;
        live.depth = main != null ? main.depth - 1f : -2f;
        MatchMain(live, main);
        RecreateLiveTexture();
    }

    // 메인 카메라의 HDR·후처리·볼륨·AA 설정을 따른다(CCTV·실시간 시야 공용 — 9차에서 CCTV도 함께). 메인 카메라가 없으면 후처리를 켠다.
    // 렌더러는 메인과 같은 파이프라인 기본 렌더러다(둘 다 번호 -1).
    private static void MatchMain(Camera target, Camera main)
    {
        target.allowHDR = main == null || main.allowHDR;
        var extra = target.GetUniversalAdditionalCameraData();
        extra.renderType = CameraRenderType.Base;
        var source = main != null ? main.GetUniversalAdditionalCameraData() : null;
        extra.renderPostProcessing = source == null || source.renderPostProcessing;
        extra.renderShadows = false;
        if (source == null) return;
        extra.antialiasing = source.antialiasing;
        extra.antialiasingQuality = source.antialiasingQuality;
        extra.volumeLayerMask = source.volumeLayerMask;
        target.SetVolumeFrameworkUpdateMode(main.GetVolumeFrameworkUpdateMode());
        extra.stopNaN = source.stopNaN;
        extra.dithering = source.dithering;
    }

    /// <summary>던전 끝: 카메라·텍스처·키트 사본을 정리한다.</summary>
    public void Release()
    {
        if (live != null) { live.targetTexture = null; Object.Destroy(live.gameObject); live = null; }
        if (liveTexture != null) { liveTexture.Release(); Object.Destroy(liveTexture); liveTexture = null; }
        liveKit = false;
        if (camera != null) { camera.targetTexture = null; Object.Destroy(camera.gameObject); camera = null; }
        if (texture != null) { texture.Release(); Object.Destroy(texture); texture = null; }
        if (kit != null) { Object.Destroy(kit); kit = null; }
        kitPrefab = null;
        LocalRect = default;
    }
}
