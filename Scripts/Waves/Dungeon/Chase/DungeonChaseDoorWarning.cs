using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 추적자 출입구 경고등(최종훈련 W1, 2026-12-08). 추적 감독(DungeonManager.Chase)이 Player 방 출입구 하나에 붙여 켜고 끈다(표시 전용 — 충돌·물리 없음).
/// - 모양(코드 생성 Mesh 하나, 정점 색): 관 입구 안쪽을 채우는 붉은 빛 + 안쪽 문틀 세로 막대·윗변 + 문 위 작은 마름모 경고등 + 방 안쪽으로 번지는 옅은 빛.
///   +x = 관이 나가는 쪽(방 밖)으로 만들고 왼쪽 벽 출입구에서는 좌우를 뒤집어 놓는다(표시 묶음만 — 기계 몸체 Scale 변형이 아님).
/// - 방식: Warning = 빠른 번쩍임(곧 나온다), Breach = 두드릴 때마다(<see cref="Pulse"/>) 강하게 번쩍, Waiting = 느린 맥동(안전 방 밖 대기).
/// - 정렬: Default 층 order 9(출입구 표시 2~8 위, Player 층 아래). 재질은 Sprites/Default 하나를 함께 쓴다.
/// 규칙 SO의 doorWarningPrefab을 쓰면 그 Prefab을 세우고 이 컴포넌트는 자리·켜고 끄기만 맡는다(코드 Mesh를 만들지 않는다).
/// </summary>
[DisallowMultipleComponent]
public sealed class DungeonChaseDoorWarning : MonoBehaviour
{
    private const string SortingLayer = "Default";
    private const int SortingOrder = 9;
    private static readonly Color Red = new Color(1f, .16f, .1f, 1f);
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static Mesh sharedMesh;
    private static Material sharedMaterial;

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock block;
    private bool procedural;
    private bool suppressed;
    private bool shown;
    private DungeonChaseWarning mode;
    private float flash;
    private float clock;

    /// <summary>지금 켜져 있는지(숨김 중이어도 켜진 상태면 true — 검증용).</summary>
    public bool IsShown => shown;
    public DungeonChaseWarning Mode => mode;

    /// <summary>경고등을 만든다. prefab이 있으면 그것을, 없으면 코드 Mesh를 쓴다. 처음에는 꺼져 있다.</summary>
    public static DungeonChaseDoorWarning Create(Transform parent, GameObject prefab)
    {
        GameObject node;
        bool built = prefab == null;
        if (built)
        {
            node = new GameObject("ChaseDoorWarning");
            node.transform.SetParent(parent, false);
            node.AddComponent<MeshFilter>().sharedMesh = BuildMesh();
            var renderer = node.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = BuildMaterial();
            renderer.sortingLayerName = SortingLayer;
            renderer.sortingOrder = SortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        else
        {
            node = Instantiate(prefab, parent, false);
            node.name = prefab.name;
        }
        var warning = node.GetComponent<DungeonChaseDoorWarning>();
        if (warning == null) warning = node.AddComponent<DungeonChaseDoorWarning>();
        warning.procedural = built;
        warning.meshRenderer = built ? node.GetComponent<MeshRenderer>() : null;
        node.SetActive(false);
        return warning;
    }

    /// <summary>출입구 가운데(center, 월드)·바깥 방향(outward)에 켠다.</summary>
    public void Show(Vector3 center, Vector2 outward, DungeonChaseWarning warningMode)
    {
        if (warningMode == DungeonChaseWarning.Off) { Hide(); return; }
        transform.position = center;
        transform.localScale = new Vector3(outward.x < 0f ? -1f : 1f, 1f, 1f);
        if (!shown || mode != warningMode) clock = 0f;
        mode = warningMode;
        shown = true;
        flash = warningMode == DungeonChaseWarning.Breach ? Mathf.Max(flash, .6f) : flash;
        Apply();
    }

    /// <summary>끈다.</summary>
    public void Hide()
    {
        shown = false;
        mode = DungeonChaseWarning.Off;
        flash = 0f;
        Apply();
    }

    /// <summary>컷씬·출구 미리보기 동안 가린다(켜진 상태는 기억한다).</summary>
    public void SetSuppressed(bool value)
    {
        if (suppressed == value) return;
        suppressed = value;
        Apply();
    }

    /// <summary>두드림·부숨 순간의 강한 번쩍임.</summary>
    public void Pulse() => flash = 1f;

    private void Apply()
    {
        bool active = shown && !suppressed;
        if (gameObject.activeSelf != active) gameObject.SetActive(active);
        if (active) Paint();
    }

    private void Update()
    {
        clock += Time.deltaTime;
        flash = Mathf.MoveTowards(flash, 0f, Time.deltaTime * 3.2f);
        Paint();
    }

    // 방식별 밝기(0~1) → 색 알파.
    private void Paint()
    {
        if (!procedural || meshRenderer == null) return;
        float level;
        switch (mode)
        {
            case DungeonChaseWarning.Warning:
                // 초당 3번 번쩍(켜짐 1 · 꺼짐 0.25).
                level = Mathf.Repeat(clock * 3f, 1f) < .5f ? 1f : .25f;
                break;
            case DungeonChaseWarning.Breach:
                level = .3f + .7f * flash;
                break;
            case DungeonChaseWarning.Waiting:
                level = .2f + .3f * (.5f + .5f * Mathf.Sin(clock * Mathf.PI));
                break;
            default:
                level = 0f;
                break;
        }
        block ??= new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(block);
        block.SetColor(ColorId, new Color(1f, 1f, 1f, Mathf.Clamp01(level)));
        meshRenderer.SetPropertyBlock(block);
    }

    // 오른쪽 벽 출입구 기준(+x = 방 밖, 원점 = 점유 2×3칸 가운데, 실내 쪽 벽면 x = −1). 정점 알파 = 부위별 세기.
    private static Mesh BuildMesh()
    {
        if (sharedMesh != null) return sharedMesh;
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            cols.Add(ca); cols.Add(cb); cols.Add(cc); cols.Add(cd);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
        }
        void Box(float x0, float y0, float x1, float y1, Color c) => Quad(new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1), c, c, c, c);
        Color A(float alpha) => new Color(Red.r, Red.g, Red.b, alpha);
        var hot = new Color(1f, .55f, .45f, 1f);
        // 방 안쪽으로 번지는 옅은 빛(벽면에서 1.6칸, 바깥으로 갈수록 사라짐).
        Quad(new Vector2(-2.6f, -1.5f), new Vector2(-1f, -1.5f), new Vector2(-1f, 1.5f), new Vector2(-2.6f, 1.5f), A(0f), A(.22f), A(.22f), A(0f));
        // 관 입구 안쪽을 채우는 붉은 빛(안쪽이 밝고 관 깊이 쪽이 흐림).
        Quad(new Vector2(-1f, -1.45f), new Vector2(.9f, -1.45f), new Vector2(.9f, 1.45f), new Vector2(-1f, 1.45f), A(.42f), A(.12f), A(.12f), A(.42f));
        // 안쪽 문틀 세로 막대·윗변.
        Box(-1.16f, -1.5f, -.98f, 1.5f, A(.95f));
        Box(-1.16f, 1.34f, .9f, 1.52f, A(.85f));
        // 문 위 마름모 경고등 + 밝은 심.
        var lamp = new Vector2(-1.07f, 1.95f);
        Quad(lamp + new Vector2(0f, -.26f), lamp + new Vector2(.26f, 0f), lamp + new Vector2(0f, .26f), lamp + new Vector2(-.26f, 0f), A(1f), A(1f), A(1f), A(1f));
        Quad(lamp + new Vector2(0f, -.12f), lamp + new Vector2(.12f, 0f), lamp + new Vector2(0f, .12f), lamp + new Vector2(-.12f, 0f), hot, hot, hot, hot);
        sharedMesh = new Mesh { name = "ChaseDoorWarning" };
        sharedMesh.SetVertices(verts);
        sharedMesh.SetColors(cols);
        sharedMesh.SetTriangles(tris, 0);
        sharedMesh.RecalculateBounds();
        return sharedMesh;
    }

    private static Material BuildMaterial()
    {
        if (sharedMaterial != null) return sharedMaterial;
        var shader = Shader.Find("Sprites/Default");
        sharedMaterial = new Material(shader) { name = "ChaseDoorWarning" };
        return sharedMaterial;
    }
}
