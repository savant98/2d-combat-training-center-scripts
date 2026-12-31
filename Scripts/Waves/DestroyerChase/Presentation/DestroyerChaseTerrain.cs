using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 추격전 지형의 Collider와 그림. 규칙 쪽 칸(DestroyerChaseGrid)이 바뀐 묶음(8×8칸)만 다시 만든다.
/// Collider는 규칙을 진행한 고정 틱 안에서 바로 맞추고(ApplyColliders), 그림은 화면을 그릴 때 한 번에 맞춘다(ApplyMeshes).
/// 부서진 자리는 다시 메워지지 않고 뚫린 굴로 남는다. 층별 배경·Prop을 정하기 전이라 지형은 검은 더미 블록과 층 색 테두리로만 그린다.
/// </summary>
public sealed class DestroyerChaseTerrain : MonoBehaviour
{
    private const int ChunkSize = 8, WallLayer = 6;
    private const float EdgeWidth = 0.06f, PlatformThickness = 0.2f, OuterWall = 3f, OuterDepth = 6f;

    /// <summary>칸을 채우는 방식.</summary>
    private enum Look : byte { None, Wall, Object, Rubble, Plug, Plank, Glass, Steel, Shutter }

    private sealed class Chunk
    {
        public int x, y;
        public ChaseMeshBuilder front, hollow;
        public MeshRenderer frontRenderer, hollowRenderer;
        public GameObject body;
        public readonly List<BoxCollider2D> colliders = new();
        public bool meshDirty, colliderDirty;
    }

    private struct PlatformRun
    {
        public int from, to;
        public BoxCollider2D collider;
    }

    private DestroyerChaseGrid grid;
    private DestroyerChaseTheme[] rowThemes;
    private Material material;
    private Chunk[] chunks;
    private int columns, rows;
    /// <summary>이 높이부터는 하늘이 보인다(옥상). 지붕이 남은 자리에만 뒷벽을 그린다.</summary>
    private int openSkyFrom;
    private List<PlatformRun>[] platformRuns;
    private bool[] platformDirty;
    private readonly List<BoxCollider2D> sparePlatforms = new();
    private readonly List<PlatformRun> nextRuns = new();
    private readonly List<Chunk> meshQueue = new(), colliderQueue = new();
    private readonly List<int> platformQueue = new();
    private readonly List<RectInt> rects = new();
    private readonly byte[] keys = new byte[ChunkSize * ChunkSize];
    private const byte HollowKey = 1, IndoorKey = 2;
    private Color32 indoorWall;

    /// <summary>검증용: 지금까지 다시 만든 묶음 수.</summary>
    public int RebuiltMeshes { get; private set; }
    public int RebuiltColliders { get; private set; }

    public void Configure(DestroyerChaseGrid source, DestroyerChaseTheme[] themeByRow, int openSky, Material effectMaterial)
    {
        grid = source;
        openSkyFrom = openSky;
        indoorWall = themeByRow[Mathf.Max(0, openSky - 2)].backdrop;
        rowThemes = themeByRow;
        material = effectMaterial;
        columns = (grid.Width + ChunkSize - 1) / ChunkSize;
        rows = (grid.Height + ChunkSize - 1) / ChunkSize;
        chunks = new Chunk[columns * rows];
        for (int cy = 0; cy < rows; cy++)
            for (int cx = 0; cx < columns; cx++)
            {
                var chunk = new Chunk { x = cx, y = cy, body = new GameObject($"Terrain {cx},{cy}") { layer = WallLayer } };
                chunk.body.transform.SetParent(transform, false);
                var bounds = new Bounds(new Vector3((cx + 0.5f) * ChunkSize, (cy + 0.5f) * ChunkSize), new Vector3(ChunkSize + 1, ChunkSize + 1, 1));
                chunk.front = new ChaseMeshBuilder("ChaseTerrain", bounds, 24);
                chunk.frontRenderer = chunk.front.CreateRenderer("Blocks", chunk.body.transform, material, 0, DestroyerChaseSorting.Terrain);
                chunk.hollow = new ChaseMeshBuilder("ChaseHollow", bounds, 4);
                chunk.hollowRenderer = chunk.hollow.CreateRenderer("Hollow", chunk.body.transform, material, 0, DestroyerChaseSorting.Hollow);
                chunks[cy * columns + cx] = chunk;
                MarkMesh(chunk);
                MarkCollider(chunk);
            }
        platformRuns = new List<PlatformRun>[grid.Height];
        platformDirty = new bool[grid.Height];
        for (int y = 0; y < grid.Height; y++) MarkPlatforms(y);
        BuildOuterWalls();
        grid.Changed += OnChanged;
        ApplyColliders();
        ApplyMeshes();
    }

    private void OnDestroy()
    {
        if (grid != null) grid.Changed -= OnChanged;
        if (chunks == null) return;
        foreach (var chunk in chunks)
        {
            chunk.front.Dispose();
            chunk.hollow.Dispose();
        }
    }

    // ------------------------------------------------------------------ 바뀐 칸 모으기

    private void OnChanged(int x, int y)
    {
        Chunk chunk = ChunkAt(x, y);
        MarkMesh(chunk);
        MarkCollider(chunk);
        MarkPlatforms(y);
        // 테두리는 이웃 칸을 보고 정하므로 경계의 칸이 바뀌면 옆 묶음의 그림도 다시 만든다.
        int lx = x % ChunkSize, ly = y % ChunkSize;
        if (lx == 0 && chunk.x > 0) MarkMesh(chunks[chunk.y * columns + chunk.x - 1]);
        if (lx == ChunkSize - 1 && chunk.x < columns - 1) MarkMesh(chunks[chunk.y * columns + chunk.x + 1]);
        if (ly == 0 && chunk.y > 0) MarkMesh(chunks[(chunk.y - 1) * columns + chunk.x]);
        if (ly == ChunkSize - 1 && chunk.y < rows - 1) MarkMesh(chunks[(chunk.y + 1) * columns + chunk.x]);
    }

    private Chunk ChunkAt(int x, int y) => chunks[y / ChunkSize * columns + x / ChunkSize];

    private void MarkMesh(Chunk chunk)
    {
        if (chunk.meshDirty) return;
        chunk.meshDirty = true;
        meshQueue.Add(chunk);
    }

    private void MarkCollider(Chunk chunk)
    {
        if (chunk.colliderDirty) return;
        chunk.colliderDirty = true;
        colliderQueue.Add(chunk);
    }

    private void MarkPlatforms(int y)
    {
        if (platformDirty[y]) return;
        platformDirty[y] = true;
        platformQueue.Add(y);
    }

    // ------------------------------------------------------------------ Collider

    public void ApplyColliders()
    {
        foreach (var chunk in colliderQueue)
        {
            chunk.colliderDirty = false;
            RebuiltColliders++;
            for (int y = 0; y < ChunkSize; y++)
                for (int x = 0; x < ChunkSize; x++)
                {
                    int gx = chunk.x * ChunkSize + x, gy = chunk.y * ChunkSize + y;
                    keys[y * ChunkSize + x] = (byte)(grid.Contains(gx, gy) && grid.Blocks(gx, gy) ? 1 : 0);
                }
            CollectRects();
            for (int i = 0; i < rects.Count; i++)
            {
                if (i == chunk.colliders.Count) chunk.colliders.Add(chunk.body.AddComponent<BoxCollider2D>());
                RectInt r = rects[i];
                Fit(chunk.colliders[i], new Vector2(chunk.x * ChunkSize + r.x + r.width * 0.5f, chunk.y * ChunkSize + r.y + r.height * 0.5f), r.size);
            }
            for (int i = rects.Count; i < chunk.colliders.Count; i++) chunk.colliders[i].enabled = false;
        }
        colliderQueue.Clear();
        foreach (int y in platformQueue) RebuildPlatforms(y);
        platformQueue.Clear();
    }

    // 값이 그대로면 건드리지 않는다(딛고 선 Collider가 끊기지 않게).
    private static void Fit(BoxCollider2D collider, Vector2 offset, Vector2 size)
    {
        if (collider.offset != offset) collider.offset = offset;
        if (collider.size != size) collider.size = size;
        if (!collider.enabled) collider.enabled = true;
    }

    /// <summary>keys에서 값이 같은 이웃 칸을 큰 사각형으로 묶는다(0은 건너뜀).</summary>
    private void CollectRects()
    {
        rects.Clear();
        for (int y = 0; y < ChunkSize; y++)
            for (int x = 0; x < ChunkSize; x++)
            {
                byte key = keys[y * ChunkSize + x];
                if (key == 0) continue;
                int width = 1, height = 1;
                while (x + width < ChunkSize && keys[y * ChunkSize + x + width] == key) width++;
                while (y + height < ChunkSize && RowMatches(x, y + height, width, key)) height++;
                for (int j = 0; j < height; j++) Array.Clear(keys, (y + j) * ChunkSize + x, width);
                rects.Add(new RectInt(x, y, width, height));
                rectKeys[rects.Count - 1] = key;
            }
    }

    private readonly byte[] rectKeys = new byte[ChunkSize * ChunkSize];

    private bool RowMatches(int x, int y, int width, byte key)
    {
        for (int i = 0; i < width; i++)
            if (keys[y * ChunkSize + x + i] != key) return false;
        return true;
    }

    // 통과 발판은 이어진 칸을 Collider 하나로 둔다. 아래로 내려갈 때 모터가 밟던 Collider 하나만 지나가기 때문이다.
    private void RebuildPlatforms(int y)
    {
        platformDirty[y] = false;
        nextRuns.Clear();
        for (int x = 0; x < grid.Width; x++)
        {
            if (ChaseCell.Kind(grid[x, y]) != ChaseCellKind.Platform) continue;
            int from = x;
            while (x + 1 < grid.Width && ChaseCell.Kind(grid[x + 1, y]) == ChaseCellKind.Platform) x++;
            nextRuns.Add(new PlatformRun { from = from, to = x + 1 });
        }
        List<PlatformRun> runs = platformRuns[y];
        if (runs == null)
        {
            if (nextRuns.Count == 0) return;
            runs = platformRuns[y] = new List<PlatformRun>();
        }
        // 그대로인 발판은 같은 Collider를 계속 쓴다.
        for (int i = 0; i < nextRuns.Count; i++)
        {
            PlatformRun run = nextRuns[i];
            int old = runs.FindIndex(r => r.collider != null && r.from == run.from && r.to == run.to);
            if (old < 0) continue;
            run.collider = runs[old].collider;
            nextRuns[i] = run;
            runs[old] = default;
        }
        foreach (var run in runs)
        {
            if (run.collider == null) continue;
            run.collider.enabled = false;
            sparePlatforms.Add(run.collider);
        }
        runs.Clear();
        foreach (var next in nextRuns)
        {
            PlatformRun run = next;
            if (run.collider == null)
            {
                run.collider = TakePlatform();
                Fit(run.collider, new Vector2((run.from + run.to) * 0.5f, y + 1 - PlatformThickness * 0.5f), new Vector2(run.to - run.from, PlatformThickness));
            }
            runs.Add(run);
        }
    }

    private BoxCollider2D TakePlatform()
    {
        if (sparePlatforms.Count > 0)
        {
            var spare = sparePlatforms[sparePlatforms.Count - 1];
            sparePlatforms.RemoveAt(sparePlatforms.Count - 1);
            return spare;
        }
        var node = new GameObject("Platform") { layer = OneWayPlatform.SurfaceLayer };
        node.transform.SetParent(transform, false);
        var collider = node.AddComponent<BoxCollider2D>();
        node.AddComponent<OneWayPlatform>();
        return collider;
    }

    // 옥상 양 끝과 바닥 아래처럼 칸이 없는 바깥을 막는다.
    private void BuildOuterWalls()
    {
        var node = new GameObject("Outer Walls") { layer = WallLayer };
        node.transform.SetParent(transform, false);
        float height = grid.Height + OuterDepth;
        Fit(node.AddComponent<BoxCollider2D>(), new Vector2(-OuterWall * 0.5f, height * 0.5f - OuterDepth), new Vector2(OuterWall, height));
        Fit(node.AddComponent<BoxCollider2D>(), new Vector2(grid.Width + OuterWall * 0.5f, height * 0.5f - OuterDepth), new Vector2(OuterWall, height));
        Fit(node.AddComponent<BoxCollider2D>(), new Vector2(grid.Width * 0.5f, -OuterDepth * 0.5f), new Vector2(grid.Width + OuterWall * 2, OuterDepth));
    }

    // ------------------------------------------------------------------ 그림

    public void ApplyMeshes()
    {
        foreach (var chunk in meshQueue)
        {
            chunk.meshDirty = false;
            RebuiltMeshes++;
            BuildBlocks(chunk);
            BuildHollow(chunk);
        }
        meshQueue.Clear();
    }

    private Look LookAt(int x, int y)
    {
        byte code = grid[x, y];
        if (!ChaseCell.Blocks(code)) return Look.None;
        switch (ChaseCell.Skin(code))
        {
            case ChaseCellSkin.Rubble: return Look.Rubble;
            case ChaseCellSkin.Plug: return Look.Plug;
            case ChaseCellSkin.Plank: return Look.Plank;
            case ChaseCellSkin.Glass: return Look.Glass;
            case ChaseCellSkin.Steel: return Look.Steel;
            case ChaseCellSkin.Shutter: return Look.Shutter;
            case ChaseCellSkin.Wall:
            case ChaseCellSkin.Rock:
            case ChaseCellSkin.Ledge: return Look.Wall;
            default: return Look.Object;
        }
    }

    private static Color32 FillColor(Look look) => look switch
    {
        Look.Object => DestroyerChasePalette.Object,
        Look.Rubble => DestroyerChasePalette.Rubble,
        Look.Plank => DestroyerChasePalette.Rubble,
        Look.Glass => DestroyerChasePalette.GlassFill,
        Look.Steel => DestroyerChasePalette.Steel,
        Look.Shutter => DestroyerChasePalette.Shutter,
        _ => DestroyerChasePalette.Block,
    };

    private void BuildBlocks(Chunk chunk)
    {
        ChaseMeshBuilder mesh = chunk.front;
        mesh.Clear();
        int ox = chunk.x * ChunkSize, oy = chunk.y * ChunkSize;
        for (int y = 0; y < ChunkSize; y++)
            for (int x = 0; x < ChunkSize; x++)
                keys[y * ChunkSize + x] = grid.Contains(ox + x, oy + y) ? (byte)LookAt(ox + x, oy + y) : (byte)0;
        CollectRects();
        for (int i = 0; i < rects.Count; i++)
            mesh.Block(ox + rects[i].x, oy + rects[i].y, rects[i].width, rects[i].height, FillColor((Look)rectKeys[i]));

        for (int y = oy; y < oy + ChunkSize && y < grid.Height; y++)
            for (int x = ox; x < ox + ChunkSize && x < grid.Width; x++)
            {
                byte code = grid[x, y];
                if (ChaseCell.Kind(code) == ChaseCellKind.Platform)
                {
                    Platform(mesh, x, y, ChaseCell.Skin(code));
                    continue;
                }
                Look look = LookAt(x, y);
                if (look == Look.None) continue;
                Edge(mesh, x, y, look, 0, 1);
                Edge(mesh, x, y, look, 0, -1);
                Edge(mesh, x, y, look, -1, 0);
                Edge(mesh, x, y, look, 1, 0);
                if (look == Look.Plug) Cracks(mesh, x, y, DestroyerChasePalette.CrackLine);
                else if (look == Look.Steel) Beam(mesh, x, y);
                else if (look == Look.Shutter) mesh.Box(x, y + 0.44f, 1, 0.1f, ChaseMeshBuilder.Fade(rowThemes[y].line, 0.22f));
            }
        chunk.frontRenderer.enabled = mesh.QuadCount > 0;
        mesh.Upload();
    }

    // 통과 발판: 얇은 상판. 다리는 아래에 트러스를 두고, 벽이 무너져 드러난 철골은 강철 테두리로 나눈다.
    private void Platform(ChaseMeshBuilder mesh, int x, int y, ChaseCellSkin skin)
    {
        bool rubble = skin == ChaseCellSkin.Rubble, steel = skin == ChaseCellSkin.Steel;
        Color32 line = rubble ? DestroyerChasePalette.RubbleEdge : steel ? DestroyerChasePalette.SteelEdge : rowThemes[y].line;
        mesh.Box(x, y + 1 - PlatformThickness, 1, PlatformThickness, rubble ? DestroyerChasePalette.Rubble : steel ? DestroyerChasePalette.Steel : DestroyerChasePalette.Object);
        mesh.Box(x, y + 1 - EdgeWidth, 1, EdgeWidth, line);
        if (skin != ChaseCellSkin.Deck) return;
        Color32 truss = ChaseMeshBuilder.Fade(line, 0.5f);
        float top = y + 1 - PlatformThickness, low = y + 0.32f;
        mesh.Line(new Vector2(x, top), new Vector2(x + 0.5f, low), 0.07f, truss, false);
        mesh.Line(new Vector2(x + 0.5f, low), new Vector2(x + 1, top), 0.07f, truss, false);
        mesh.Box(x, low - 0.04f, 1, 0.07f, truss);
    }

    // 벽 속에 박힌 철골: H형강의 두 날개와 리벳
    private static void Beam(ChaseMeshBuilder mesh, int x, int y)
    {
        mesh.Box(x, y + 0.14f, 1, 0.08f, DestroyerChasePalette.SteelEdge);
        mesh.Box(x, y + 0.78f, 1, 0.08f, DestroyerChasePalette.SteelEdge);
        mesh.Box(x + 0.42f, y + 0.42f, 0.16f, 0.16f, DestroyerChasePalette.SteelEdge);
    }

    private void Edge(ChaseMeshBuilder mesh, int x, int y, Look look, int dx, int dy)
    {
        int nx = x + dx, ny = y + dy;
        Look other = ny < 0 || nx < 0 || nx >= grid.Width ? Look.Wall : LookAt(nx, ny);
        Color32 color;
        if (other == Look.None)
        {
            color = look switch
            {
                Look.Rubble => DestroyerChasePalette.RubbleEdge,
                Look.Plank => DestroyerChasePalette.PlankEdge,
                Look.Glass => DestroyerChasePalette.GlassEdge,
                Look.Steel => DestroyerChasePalette.SteelEdge,
                _ => grid.IsCarved(nx, ny) ? DestroyerChasePalette.TornEdge : rowThemes[y].line,
            };
        }
        // 벽 앞에 놓인 덩어리는 옅은 테두리로 나눈다.
        else if ((look == Look.Object || look == Look.Shutter) && other != look) color = ChaseMeshBuilder.Fade(rowThemes[y].line, 0.4f);
        else return;
        if (dy != 0) mesh.Box(x, dy > 0 ? y + 1 - EdgeWidth : y, 1, EdgeWidth, color);
        else mesh.Box(dx > 0 ? x + 1 - EdgeWidth : x, y, EdgeWidth, 1, color);
    }

    /// <summary>곧 무너질 칸의 금.</summary>
    public static void Cracks(ChaseMeshBuilder mesh, int x, int y, Color32 color)
    {
        float at = Hash(x, y);
        var from = new Vector2(x + at, y + 1);
        for (int n = 1; n <= 4; n++)
        {
            at = Mathf.Clamp(at + (Hash(x * 7 + n, y * 3) - 0.5f) * 0.6f, 0.06f, 0.94f);
            var to = new Vector2(x + at, y + 1 - n * 0.25f);
            mesh.Line(from, to, 0.05f, color, false);
            if (n == 2) mesh.Line(to, new Vector2(x + (at > 0.5f ? 0 : 1), to.y - 0.12f), 0.04f, color, false);
            from = to;
        }
    }

    /// <summary>자리마다 정해진 0~1 값.</summary>
    public static float Hash(float x, float y)
    {
        float v = Mathf.Sin(x * 127.1f + y * 311.7f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    // 뚫린 자리의 어두운 속과, 옥탑 안쪽의 벽. 옥탑이 무너지면 그 줄부터 하늘이 드러난다.
    private void BuildHollow(Chunk chunk)
    {
        int ox = chunk.x * ChunkSize, oy = chunk.y * ChunkSize;
        for (int y = 0; y < ChunkSize; y++)
            for (int x = 0; x < ChunkSize; x++)
            {
                bool backed = oy + y < openSkyFrom, roofed = !backed && IsRoofed(ox + x, oy + y);
                keys[y * ChunkSize + x] = (backed || roofed) && grid.IsCarved(ox + x, oy + y) ? HollowKey : roofed ? IndoorKey : (byte)0;
            }
        CollectRects();
        chunk.hollow.Clear();
        for (int i = 0; i < rects.Count; i++)
            chunk.hollow.Box(ox + rects[i].x, oy + rects[i].y, rects[i].width, rects[i].height, rectKeys[i] == HollowKey ? DestroyerChasePalette.Hollow : indoorWall);
        chunk.hollowRenderer.enabled = rects.Count > 0;
        if (rects.Count > 0) chunk.hollow.Upload();
    }

    /// <summary>같은 묶음 안에서 위쪽에 막힌 칸이 있는지. 옥탑은 옥상 바로 위의 한 묶음에 들어간다.</summary>
    private bool IsRoofed(int x, int y)
    {
        if (x >= grid.Width) return false;
        for (int up = y + 1; up % ChunkSize != 0 && up < grid.Height; up++)
            if (grid.Blocks(x, up)) return true;
        return false;
    }
}
