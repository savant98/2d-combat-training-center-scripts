using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 레일건 실사풍 연출 층을 모아 메인 카메라 화면에 합친다.
// - RailFxCanvas는 Renderer 없이 메시만 만든다. 보이는 캔버스는 층(뒤·가운데·앞)에 등록되고, RailFxPass가 스프라이트보다 먼저
//   8비트 그림에 시안 캔버스와 같은 셈(감마 공간의 가산·덮기)으로 그린다. 선형 공간에서 바로 더하면 옅은 빛이 여러 겹
//   겹친 자리(화구·섬광)가 시안보다 훨씬 어둡게 나오기 때문이다.
// - 그림은 두 장이다. 뒤 그림 = 뒤 층(바닥에 드리우는 빛), 위 그림 = 가운데 층(자국·연기·총열 덧그림)을 먼저, 앞 층(섬광·불꽃)을
//   그 위에 그린 것. 가운데와 앞을 한 그림에 모아야 연기 위의 화구처럼 서로 겹치는 자리가 시안과 같은 밝기로 쌓인다.
// - 그림마다 화면을 덮는 판(MeshRenderer) 하나가 그 그림을 읽어 정렬 순서 자리에서 화면에 합친다(Player/RailFx의 Universal2D 패스).
//   뒤 그림 = 캐릭터 뒤("Player" -20), 위 그림 = 기본 광선 위("Particle" 9).
// - 공용 렌더 설정(Renderer2D.asset의 Renderer Feature)과 Layer는 바꾸지 않는다(SelfDistortionRenderer와 같은 방식으로 패스를 넣는다).
// - 게임 화면(메인 카메라)에서만 그린다. 판은 그 카메라를 그리는 동안만 켠다(Scene 뷰·화면 안 모니터용 카메라에는 나오지 않는다).
internal static class RailFxStage
{
    internal enum Layer { Back, Mid, Front }

    internal const int LayerCount = 3;
    /// <summary>그림(판) 수: 0 = 뒤, 1 = 위(가운데 + 앞).</summary>
    internal const int BoardCount = 2;
    private const float IdleRelease = 10f;   // 보이는 캔버스가 없어진 뒤 층 그림을 붙들고 있는 시간(초) — 연사 사이에 다시 만들지 않는다

    private static readonly string[] SortingLayers = { "Player", "Particle" };
    private static readonly int[] SortingOrders = { -20, 9 };
    private static readonly string[] TargetNames = { "_RailFxBack", "_RailFxTop" };
    private static readonly string[] BoardNames = { "RailFxBoardBack", "RailFxBoardTop" };
    // 그림마다 그리는 층(이 순서대로 쌓인다)
    private static readonly Layer[][] BoardLayers = { new[] { Layer.Back }, new[] { Layer.Mid, Layer.Front } };
    private static readonly int LayerId = Shader.PropertyToID("_Layer");

    private static readonly List<RailFxCanvas>[] shown = { new(), new(), new() };
    private static readonly RTHandle[] targets = new RTHandle[BoardCount];
    private static readonly MeshRenderer[] boards = new MeshRenderer[BoardCount];
    private static readonly bool[] composed = new bool[BoardCount];
    private static Mesh boardMesh;
    private static MaterialPropertyBlock block;
    private static RailFxPass pass;
    private static Camera composedCamera;
    private static bool subscribed;
    private static int alive, visible;
    private static float idleSince;

    // 검증용: 패스를 기록한 누적 횟수, 마지막으로 그린 그림 수와 캔버스 수, 그림 크기
    internal static int RecordedPassCount { get; set; }
    internal static int LastLayerCount { get; set; }
    internal static int LastDrawCount { get; set; }
    internal static Vector2Int TargetSize { get; private set; }
    internal static int VisibleCount => visible;

    // Domain Reload를 끈 Play 설정에서도 이전 Play의 구독·목록·그림이 남지 않게 한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        for (int i = 0; i < LayerCount; i++) shown[i].Clear();
        alive = 0;
        visible = 0;
        RecordedPassCount = 0;
        LastLayerCount = 0;
        LastDrawCount = 0;
        Release();
    }

    // ---------- 캔버스 등록 ----------
    internal static void Attach() => alive++;

    /// <summary>캔버스가 없어질 때 부른다. 마지막 캔버스가 없어지면 그림과 판을 모두 치운다.</summary>
    internal static void Detach(RailFxCanvas canvas)
    {
        SetShown(canvas, false);
        if (alive > 0) alive--;
        if (alive == 0) Release();
    }

    internal static void SetShown(RailFxCanvas canvas, bool value)
    {
        if (canvas.Shown == value) return;
        canvas.Shown = value;
        var list = shown[(int)canvas.Layer];
        if (value)
        {
            list.Add(canvas);
            visible++;
            SetSubscribed(true);
            return;
        }
        if (!list.Remove(canvas)) return;
        visible--;
        if (visible == 0) idleSince = Time.unscaledTime;
    }

    /// <summary>이번 카메라에서 합칠 그림인가(판을 켠 그림).</summary>
    internal static bool Composed(int board) => composed[board];

    internal static RTHandle Target(int board) => targets[board];

    /// <summary>그림에 그릴 캔버스(켜져 있고 그릴 것이 있는 것)를 층 순서, 등록 순서대로 모은다.</summary>
    internal static void Collect(int board, List<RailFxPass.Draw> output)
    {
        foreach (Layer layer in BoardLayers[board])
        {
            var list = shown[(int)layer];
            for (int i = 0; i < list.Count; i++)
            {
                RailFxCanvas canvas = list[i];
                Transform node = canvas.Transform;
                // 풀로 돌아가 꺼진 개체의 캔버스는 Renderer처럼 그리지 않는다.
                if (node == null || !node.gameObject.activeInHierarchy || canvas.Material == null || canvas.DrawPass < 0) continue;
                output.Add(new RailFxPass.Draw { mesh = canvas.Mesh, matrix = node.localToWorldMatrix, material = canvas.Material, pass = canvas.DrawPass });
            }
        }
    }

    // ---------- 카메라 ----------
    private static void SetSubscribed(bool value)
    {
        if (subscribed == value) return;
        subscribed = value;
        if (value)
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }
        else
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        }
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        HideBoards();
        // 게임 화면(메인 카메라)만 다룬다.
        if (camera.cameraType != CameraType.Game || !camera.CompareTag("MainCamera")) return;
        if (visible == 0)
        {
            // 한동안 쓰지 않으면 그림을 놓아준다(다음 사격 때 다시 만든다).
            if (Time.unscaledTime - idleSince > IdleRelease)
            {
                ReleaseTargets();
                SetSubscribed(false);
            }
            return;
        }

        var cameraData = camera.GetUniversalAdditionalCameraData();
        if (cameraData == null || cameraData.scriptableRenderer == null) return;

        // 그림은 카메라가 그리는 대상과 같은 크기로 만든다(URP의 scaledWidth·scaledHeight와 같은 식).
        float scale = 1f;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset asset && Mathf.Abs(1f - asset.renderScale) >= .05f)
            scale = asset.renderScale;
        int width = Mathf.Max(1, (int)(camera.pixelWidth * scale)), height = Mathf.Max(1, (int)(camera.pixelHeight * scale));
        TargetSize = new Vector2Int(width, height);

        bool any = false;
        for (int i = 0; i < BoardCount; i++)
        {
            RailFxCanvas first = First(i);
            if (first == null) continue;
            RTHandle target = EnsureTarget(i, width, height);
            if (target == null) continue;
            ShowBoard(i, camera, first, target);
            composed[i] = true;
            any = true;
        }
        if (!any) return;

        pass ??= new RailFxPass();
        cameraData.scriptableRenderer.EnqueuePass(pass);
        composedCamera = camera;
    }

    private static void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (camera == composedCamera) HideBoards();
    }

    // 그림의 첫 캔버스(판의 재질·Layer·깊이를 여기서 가져온다). 호스트와 함께 사라진 캔버스는 목록에서 뺀다.
    private static RailFxCanvas First(int board)
    {
        RailFxCanvas first = null;
        foreach (Layer layer in BoardLayers[board])
        {
            var list = shown[(int)layer];
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i].Transform != null) continue;
                list[i].Shown = false;
                list.RemoveAt(i);
                visible--;
                if (visible == 0) idleSince = Time.unscaledTime;
            }
            for (int i = 0; first == null && i < list.Count; i++)
                if (list[i].Material != null && list[i].DrawPass >= 0)
                    first = list[i];
        }
        return first;
    }

    // ---------- 그림 ----------
    private static RTHandle EnsureTarget(int board, int width, int height)
    {
        RTHandle target = targets[board];
        if (target != null && target.rt != null && target.rt.width == width && target.rt.height == height) return target;
        target?.Release();
        // 8비트·색 공간 변환 없음: 브라우저 캔버스와 같은 값이 쌓이고 1에서 잘린다.
        target = targets[board] = RTHandles.Alloc(width, height, colorFormat: GraphicsFormat.R8G8B8A8_UNorm,
            filterMode: FilterMode.Bilinear, wrapMode: TextureWrapMode.Clamp, name: TargetNames[board]);
        return target != null && target.rt != null ? target : null;
    }

    private static void ReleaseTargets()
    {
        for (int i = 0; i < BoardCount; i++)
        {
            targets[i]?.Release();
            targets[i] = null;
        }
    }

    // ---------- 화면 판 ----------
    private static void ShowBoard(int index, Camera camera, RailFxCanvas first, RTHandle target)
    {
        MeshRenderer board = boards[index];
        if (board == null) board = boards[index] = CreateBoard(index);
        GameObject node = board.gameObject;
        int objectLayer = first.Transform.gameObject.layer;
        if (node.layer != objectLayer) node.layer = objectLayer;
        if (board.sharedMaterial != first.Material) board.sharedMaterial = first.Material;

        // 컬링에 걸리도록 판을 연출이 있는 깊이에 화면 크기로 둔다(그릴 때는 정점을 클립 좌표로 써서 화면 전체를 덮는다).
        Transform view = camera.transform;
        float depth = Vector3.Dot(first.Transform.position - view.position, view.forward);
        depth = Mathf.Clamp(depth, camera.nearClipPlane + .01f, camera.farClipPlane - .01f);
        float half = camera.orthographic ? camera.orthographicSize : depth * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        Transform t = board.transform;
        t.SetPositionAndRotation(view.position + view.forward * depth, view.rotation);
        t.localScale = new Vector3(half * camera.aspect, half, 1f);

        block ??= new MaterialPropertyBlock();
        block.SetTexture(LayerId, target.rt);
        board.SetPropertyBlock(block);
        board.forceRenderingOff = false;
    }

    private static MeshRenderer CreateBoard(int index)
    {
        if (boardMesh == null)
        {
            boardMesh = new Mesh { name = "RailFxBoard", hideFlags = HideFlags.HideAndDontSave };
            boardMesh.SetVertices(new List<Vector3> { new(-1f, -1f), new(1f, -1f), new(1f, 1f), new(-1f, 1f) });
            boardMesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            boardMesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 2f, .1f));
        }
        var node = new GameObject(BoardNames[index]) { hideFlags = HideFlags.HideAndDontSave };
        node.AddComponent<MeshFilter>().sharedMesh = boardMesh;
        var board = node.AddComponent<MeshRenderer>();
        board.shadowCastingMode = ShadowCastingMode.Off;
        board.receiveShadows = false;
        board.lightProbeUsage = LightProbeUsage.Off;
        board.reflectionProbeUsage = ReflectionProbeUsage.Off;
        board.sortingLayerName = SortingLayers[index];
        board.sortingOrder = SortingOrders[index];
        AboveDarkness.Include(board);
        board.forceRenderingOff = true;
        return board;
    }

    private static void HideBoards()
    {
        for (int i = 0; i < BoardCount; i++)
        {
            composed[i] = false;
            if (boards[i] != null) boards[i].forceRenderingOff = true;
        }
        composedCamera = null;
    }

    private static void Release()
    {
        SetSubscribed(false);
        HideBoards();
        ReleaseTargets();
        for (int i = 0; i < BoardCount; i++)
        {
            if (boards[i] != null) CoreUtils.Destroy(boards[i].gameObject);
            boards[i] = null;
        }
        CoreUtils.Destroy(boardMesh);
        boardMesh = null;
        pass = null;
    }
}
