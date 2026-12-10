using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 샘플 운반 표시(최종훈련 W1, 2026-12-08 — 연구소 1차 LabCarryCapsule 되살림). Player 등 뒤에 집은 샘플 수만큼(최대 <see cref="MaxCapsules"/>) 앰버 발광 캡슐을 붙인다.
/// Player.prefab을 고치지 않고 실행 중 만든 표시 개체가 매 프레임(LateUpdate) Player 등 뒤 자리로 옮겨 간다(표시 전용 — 충돌·물리 없음).
/// 바라보는 방향의 반대쪽(등)에 두고, 캡슐마다 조금씩 엇갈려 살짝 흔들린다. 수는 추적 감독(DungeonManager.Chase)이 <see cref="Sync"/>로 넘긴다.
/// </summary>
[DisallowMultipleComponent]
public sealed class SampleCarryDisplay : MonoBehaviour
{
    public const int MaxCapsules = 3;
    private const string SortingLayer = "Player";
    private const int SortingOrder = 30;
    private static Mesh sharedMesh;
    private static Material sharedMaterial;

    private readonly List<Transform> capsules = new();
    private PlayerController player;
    private int count;

    /// <summary>지금 보이는 캡슐 수(검증용).</summary>
    public int Count => count;

    public static SampleCarryDisplay Create(Transform parent)
    {
        var node = new GameObject("SampleCarryDisplay");
        node.transform.SetParent(parent, false);
        return node.AddComponent<SampleCarryDisplay>();
    }

    /// <summary>따라갈 Player와 보일 캡슐 수(0이면 모두 숨김).</summary>
    public void Sync(PlayerController target, int value)
    {
        player = target;
        value = player != null && player.isActiveAndEnabled ? Mathf.Clamp(value, 0, MaxCapsules) : 0;
        if (value == count) return;
        count = value;
        while (capsules.Count < count) capsules.Add(CreateCapsule(transform, capsules.Count));
        for (int i = 0; i < capsules.Count; i++)
            if (capsules[i] != null && capsules[i].gameObject.activeSelf != (i < count)) capsules[i].gameObject.SetActive(i < count);
        if (count > 0) Follow();
    }

    private void LateUpdate()
    {
        if (count > 0) Follow();
    }

    // 등 뒤 자리: 첫 캡슐은 몸 뒤 0.55칸·위 0.95칸(1차와 같음), 다음 캡슐은 0.3칸씩 더 뒤·조금 아래, 기울기는 조금씩 더.
    private void Follow()
    {
        if (player == null) return;
        int facing = player.Facing >= 0 ? 1 : -1;
        var body = player.transform.position;
        for (int i = 0; i < count && i < capsules.Count; i++)
        {
            var capsule = capsules[i];
            if (capsule == null) continue;
            float bob = Mathf.Sin(Time.time * 6f + i * 1.3f) * .04f;
            capsule.position = new Vector3(body.x - facing * (.55f + i * .3f), body.y + .95f - i * .1f + bob, body.z - .01f);
            capsule.rotation = Quaternion.Euler(0f, 0f, facing * (12f + i * 7f));
        }
    }

    private static Transform CreateCapsule(Transform parent, int index)
    {
        var node = new GameObject("SampleCarryCapsule" + index);
        node.transform.SetParent(parent, false);
        node.AddComponent<MeshFilter>().sharedMesh = BuildMesh();
        var renderer = node.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = BuildMaterial();
        renderer.sortingLayerName = SortingLayer;
        renderer.sortingOrder = SortingOrder - index;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return node.transform;
    }

    // 캡슐: 둥근 끝 원통(높이 .72·폭 .34) + 가운데 밝은 심 + 위아래 흰 마개. 정점색 Mesh 하나(1차와 같은 모양).
    private static Mesh BuildMesh()
    {
        if (sharedMesh != null) return sharedMesh;
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var tris = new List<int>();
        void Quad(float x0, float y0, float x1, float y1, Color c)
        {
            int i = verts.Count;
            verts.Add(new Vector3(x0, y0)); verts.Add(new Vector3(x1, y0)); verts.Add(new Vector3(x1, y1)); verts.Add(new Vector3(x0, y1));
            for (int k = 0; k < 4; k++) cols.Add(c);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
        }
        var white = new Color(.93f, .94f, .95f, 1f);
        var amber = new Color(1f, .69f, .13f, 1f);
        var core = new Color(1f, .9f, .55f, 1f);
        var dark = new Color(.23f, .25f, .27f, 1f);
        Quad(-.17f, -.36f, .17f, .36f, dark);
        Quad(-.14f, -.26f, .14f, .26f, amber);
        Quad(-.05f, -.22f, .05f, .22f, core);
        Quad(-.16f, .26f, .16f, .36f, white);
        Quad(-.16f, -.36f, .16f, -.26f, white);
        sharedMesh = new Mesh { name = "SampleCarryCapsule" };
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
        sharedMaterial = new Material(shader) { name = "SampleCarryCapsule" };
        return sharedMaterial;
    }
}
