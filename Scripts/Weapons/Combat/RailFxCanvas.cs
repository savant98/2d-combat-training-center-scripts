using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

// 레일건 실사풍 연출의 즉시 그리기 메시. 사격실 시안(tools/Art/RailgunPreview/styles/real.js)의 그리기 도구를 같은 이름·같은 인자로 옮겼다.
// - 좌표는 시안과 같다: 칸 단위, y는 아래가 +, 각도는 시계 방향이 +. Begin의 mirror(보는 쪽 ±1)가 좌우를, 기본 행렬이 위아래를 뒤집어 Unity 좌표로 바꾼다.
// - Save·Restore·Translate·Rotate·Scale은 캔버스 2D와 같은 순서로 행렬에 곱한다. Lighter(가산)·RoundCap도 함께 저장된다.
// - 한 프레임에 그린 순서대로 삼각형이 쌓인다(나중에 그린 것이 위). 가산과 알파 혼합을 한 재질(Player/RailFx)이 함께 칠한다.
// - Renderer는 없다. 그릴 것이 있는 캔버스는 RailFxStage의 층에 등록되고, 층 그림에 모아 그린 뒤 화면에 합쳐진다.
// - Neon(시안의 neon 표식)이 켜져 있으면 선·고리·아크가 흰 심 + 셰이더 번짐으로 그려진다(기존 인게임 발광 방식).
// 시각만으로 그림이 정해지도록 난수는 RailFxKit.H(시안 hash01과 같은 값)를 쓴다.
internal sealed class RailFxCanvas
{
    internal enum Tint { Hot, Orange, Ember, Warm, Blue, Rose, Pale, Soot }

    private const float Pad = .03f;         // 가장자리 다듬기와 최소 선폭을 위한 여유(칸)
    private const float HaloReach = 9f;     // 번짐이 닿는 거리(반폭의 배수, 셰이더와 같다)
    private const int KindSoft = 0, KindHot = 1, KindStroke = 2, KindSolid = 3, KindTile = 4, KindSoot = 5, KindWide = 6;
    private const int CapRoundStart = 1, CapRoundEnd = 2, CapFlatStart = 4, CapFlatEnd = 8, FlagNeon = 16, FlagArc = 32;
    private const int MaxVertices = 64000;

    private struct Vertex
    {
        internal Vector3 position;
        internal Color color;
        internal Vector4 uv0, uv1, uv2;
    }
    private static readonly VertexAttributeDescriptor[] Layout =
    {
        new(VertexAttribute.Position),
        new(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
        new(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
        new(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        new(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4)
    };
    private struct State
    {
        internal float a, b, c, d, e, f;   // (x, y) → (a·x + c·y + e, b·x + d·y + f)
        internal bool lighter, roundCap;
        internal int clips;
    }

    private readonly Mesh mesh;
    private readonly List<Vertex> vertices = new(2048);
    private readonly List<ushort> indices = new(3072);
    private readonly State[] stack = new State[24];
    private readonly Vector3[] clipPlanes = new Vector3[4];   // 메시 좌표의 반평면: x·nx + y·ny + z ≥ 0만 남긴다
    private readonly Vector2[] path = new Vector2[72];
    private readonly Vertex[] clipA = new Vertex[12], clipB = new Vertex[12];
    private State s;
    private int depth;
    private Vector2 min, max;
    private int vertexCapacity, indexCapacity;

    /// <summary>시안의 neon 표식. 0보다 크면 선·고리·아크를 인게임 발광 방식으로 그린다.</summary>
    internal int Neon;

    /// <summary>캔버스의 자리(부모를 따라간다). 메시 좌표는 이 Transform의 로컬이다.</summary>
    internal Transform Transform { get; }
    internal Mesh Mesh => mesh;
    internal Material Material { get; }
    /// <summary>층 그림에 그릴 때 쓰는 셰이더 패스(RailFxDraw). 없으면 -1.</summary>
    internal int DrawPass { get; }
    internal RailFxStage.Layer Layer { get; }
    /// <summary>RailFxStage의 층에 등록되어 있는가(RailFxStage만 바꾼다).</summary>
    internal bool Shown { get; set; }
    internal bool Visible => Shown;

    internal RailFxCanvas(Transform parent, string name, Material material, RailFxStage.Layer layer)
    {
        var node = new GameObject(name) { hideFlags = HideFlags.DontSave };
        if (parent != null) node.layer = parent.gameObject.layer;
        Transform = node.transform;
        Transform.SetParent(parent, false);
        mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
        mesh.MarkDynamic();
        Material = material;
        DrawPass = material != null ? material.FindPass("RailFxDraw") : -1;
        Layer = layer;
        RailFxStage.Attach();
    }

    internal void Dispose()
    {
        RailFxStage.Detach(this);
        if (mesh != null) UnityEngine.Object.Destroy(mesh);
    }

    internal void Hide() => RailFxStage.SetShown(this, false);

    // ---------- 프레임 ----------
    /// <summary>한 프레임의 그리기를 시작한다. mirror = 보는 쪽(오른쪽 1, 왼쪽 -1). 시작 상태는 가산(시안의 lighter)·평평한 선 끝이다.</summary>
    internal void Begin(float mirror = 1f, bool lighter = true)
    {
        vertices.Clear();
        indices.Clear();
        depth = 0;
        Neon = 0;
        s = new State { a = mirror < 0f ? -1f : 1f, d = -1f, lighter = lighter };
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);
    }

    internal void End()
    {
        bool any = indices.Count > 0;
        RailFxStage.SetShown(this, any);
        if (!any) return;
        if (vertices.Count > vertexCapacity)
        {
            vertexCapacity = NextPowerOfTwo(vertices.Count);
            mesh.SetVertexBufferParams(vertexCapacity, Layout);
        }
        if (indices.Count > indexCapacity)
        {
            indexCapacity = NextPowerOfTwo(indices.Count);
            mesh.SetIndexBufferParams(indexCapacity, IndexFormat.UInt16);
        }
        const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        mesh.SetVertexBufferData(vertices, 0, 0, vertices.Count, 0, quiet);
        mesh.SetIndexBufferData(indices, 0, 0, indices.Count, quiet);
        mesh.subMeshCount = 1;
        mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices.Count), quiet);
        Vector2 size = max - min;
        mesh.bounds = new Bounds((min + max) * .5f, new Vector3(size.x + .2f, size.y + .2f, 1f));
    }

    // ---------- 상태 ----------
    internal bool Lighter { get => s.lighter; set => s.lighter = value; }
    internal bool RoundCap { get => s.roundCap; set => s.roundCap = value; }

    internal void Save()
    {
        if (depth < stack.Length) stack[depth] = s;
        depth++;
    }

    internal void Restore()
    {
        if (depth <= 0) return;
        depth--;
        if (depth < stack.Length) s = stack[depth];
    }

    internal void Translate(float x, float y)
    {
        s.e += s.a * x + s.c * y;
        s.f += s.b * x + s.d * y;
    }

    internal void Rotate(float angle)
    {
        float cos = Cos(angle), sin = Sin(angle);
        float a = s.a * cos + s.c * sin, b = s.b * cos + s.d * sin;
        s.c = -s.a * sin + s.c * cos;
        s.d = -s.b * sin + s.d * cos;
        s.a = a;
        s.b = b;
    }

    internal void Scale(float x, float y)
    {
        s.a *= x; s.b *= x;
        s.c *= y; s.d *= y;
    }

    /// <summary>지금 좌표계에서 a·x + b·y + c ≥ 0인 쪽만 그린다(Restore로 풀린다). 시안의 clip 사각형을 변 하나씩 건다.</summary>
    internal void Clip(float a, float b, float c)
    {
        if (s.clips >= clipPlanes.Length) return;
        // 경계 위의 한 점과 경계 방향을 메시 좌표로 옮겨 반평면을 다시 세운다.
        float n2 = a * a + b * b;
        if (n2 < 1e-12f) return;
        Vector2 point = At(-a * c / n2, -b * c / n2);
        Vector2 inside = At(-a * c / n2 + a, -b * c / n2 + b) - point;
        Vector2 along = At(-a * c / n2 - b, -b * c / n2 + a) - point;
        var normal = new Vector2(-along.y, along.x);
        if (Vector2.Dot(normal, inside) < 0f) normal = -normal;
        normal.Normalize();
        clipPlanes[s.clips++] = new Vector3(normal.x, normal.y, -Vector2.Dot(normal, point));
    }

    /// <summary>지금 좌표계의 점을 메시 좌표(캔버스 Transform의 로컬)로 바꾼다.</summary>
    internal Vector2 At(float x, float y) => new(s.a * x + s.c * y + s.e, s.b * x + s.d * y + s.f);

    private float Stretch => Sqrt(Abs(s.a * s.d - s.b * s.c));

    internal static Color Ink(uint rgb, float alpha = 1f) =>
        new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);

    // ---------- 빛 점 ----------
    /// <summary>시안 dot(key,x,y,rx,ry,a): 미리 구운 방사형 빛 점.</summary>
    internal void Dot(Tint key, float x, float y, float rx, float ry, float a)
    {
        if (!(a > .003f) || rx <= 0f || ry <= 0f) return;
        switch (key)
        {
            case Tint.Hot: Radial(KindHot, 0xffffff, x, y, rx, ry, a); break;
            case Tint.Orange: Radial(KindSoft, 0xffb060, x, y, rx, ry, a); break;
            case Tint.Ember: Radial(KindSoft, 0xc8401a, x, y, rx, ry, a); break;
            case Tint.Warm: Radial(KindSoft, 0xffd9a0, x, y, rx, ry, a); break;
            case Tint.Blue: Radial(KindSoft, 0x5edaff, x, y, rx, ry, a); break;
            case Tint.Rose: Radial(KindSoft, 0xff99d1, x, y, rx, ry, a); break;
            case Tint.Pale: Radial(KindSoft, 0xdfeaff, x, y, rx, ry, a); break;
            default: Radial(KindSoot, 0x100c0a, x, y, rx, ry, a); break;
        }
    }

    /// <summary>시안 soft(color)로 구운 빛 점을 색을 직접 줘서 그린다.</summary>
    internal void Dot(uint color, float x, float y, float rx, float ry, float a)
    {
        if (!(a > .003f) || rx <= 0f || ry <= 0f) return;
        Radial(KindSoft, color, x, y, rx, ry, a);
    }

    /// <summary>시안 glow(x,y,rx,ry,color,power): 넓게 퍼지는 가산 빛(합성 상태와 무관하게 항상 가산).</summary>
    internal void Glow(float x, float y, float rx, float ry, uint color, float power)
    {
        if (power < .001f) return;
        bool keep = s.lighter;
        s.lighter = true;
        Radial(KindWide, color, x, y, rx, ry, power);
        s.lighter = keep;
    }

    private void Radial(int kind, uint color, float x, float y, float rx, float ry, float a)
    {
        var ink = Ink(color, Min(1f, a));
        var meta = new Vector4(kind, 0f, s.lighter ? 1f : 0f, 0f);
        Quad(At(x - rx, y - ry), At(x + rx, y - ry), At(x + rx, y + ry), At(x - rx, y + ry),
            new Vector4(-1f, -1f), new Vector4(1f, -1f), new Vector4(1f, 1f), new Vector4(-1f, 1f), ink, ink, meta, default);
    }

    // ---------- 선 ----------
    /// <summary>시안 line(x0,y0,x1,y1,w,color,a). fade > 0이면 양 끝 fade 비율만큼 투명해진다(시안의 양 끝 투명 그라디언트 선).</summary>
    internal void Line(float x0, float y0, float x1, float y1, float w, uint color, float a, float fade = 0f)
    {
        if (!(a > .003f)) return;
        if (fade > 0f)
        {
            // 그라디언트는 정점 알파로 낸다: 0 → fade → 1 - fade → 1 지점에서 알파 0 · 1 · 1 · 0
            float dx = x1 - x0, dy = y1 - y0;
            Segment(x0, y0, x0 + dx * fade, y0 + dy * fade, w, color, 0f, a, true, false);
            Segment(x0 + dx * fade, y0 + dy * fade, x1 - dx * fade, y1 - dy * fade, w, color, a, a, false, false);
            Segment(x1 - dx * fade, y1 - dy * fade, x1, y1, w, color, a, 0f, false, true);
            return;
        }
        Segment(x0, y0, x1, y1, w, color, a, a, true, true);
    }

    /// <summary>시안 streak(x,y,dx,dy,width,color,alpha): 최소 선폭 보정이 없는 평평한 선(원본 그리기).</summary>
    internal void Streak(float x, float y, float dx, float dy, float width, uint color, float alpha)
    {
        if (alpha <= 0f) return;
        Segment(x, y, x + dx, y + dy, width, color, Min(1f, alpha), Min(1f, alpha), true, true);
    }

    // 선 한 토막. startEnd·endEnd = 그쪽이 선의 진짜 끝인가(끝 모양을 적용한다).
    private void Segment(float x0, float y0, float x1, float y1, float w, uint color, float a0, float a1, bool startEnd, bool endEnd)
    {
        Vector2 p0 = At(x0, y0), p1 = At(x1, y1);
        Vector2 along = p1 - p0;
        float length = along.magnitude;
        along = length > 1e-6f ? along / length : Vector2.right;
        var side = new Vector2(-along.y, along.x);
        bool neon = Neon > 0;
        float hw = .5f * w * Stretch;
        float reach = (neon ? HaloReach * Max(hw, .008f) : hw) + Pad;
        int flags = neon ? FlagNeon : 0;
        float before = 0f, after = 0f;
        if (startEnd) { flags |= s.roundCap ? CapRoundStart : CapFlatStart; before = s.roundCap ? reach : Pad; }
        if (endEnd) { flags |= s.roundCap ? CapRoundEnd : CapFlatEnd; after = s.roundCap ? reach : Pad; }
        Vector2 a = p0 - along * before, b = p1 + along * after;
        Color c0 = Ink(color, Min(1f, a0)), c1 = Ink(color, Min(1f, a1));
        var meta = new Vector4(KindStroke, flags, s.lighter ? 1f : 0f, 0f);
        var halo = neon ? new Vector4(c0.r, c0.g, c0.b, 1f) : default;
        Quad(a - side * reach, b - side * reach, b + side * reach, a + side * reach,
            new Vector4(-before, -reach, length, hw), new Vector4(length + after, -reach, length, hw),
            new Vector4(length + after, reach, length, hw), new Vector4(-before, reach, length, hw), c0, c1, meta, halo, lengthwise: true);
    }

    // ---------- 고리 ----------
    /// <summary>시안 ring(x,y,r,w,color,a,aspect,from,to): 타원 호를 따라 긋는 선.</summary>
    internal void Ring(float x, float y, float r, float w, uint color, float a, float aspect = 1f, float from = 0f, float to = 2f * PI)
    {
        if (!(a > .003f) || r <= 0f) return;
        float span = to - from;
        bool closed = span >= 2f * PI - 1e-4f;
        if (closed) span = 2f * PI;
        bool neon = Neon > 0;
        float stretch = Stretch, hw = .5f * w * stretch;
        float reach = (neon ? HaloReach * Max(hw, .008f) : hw) + Pad;
        float rx = r * aspect, ry = r;
        // 안쪽으로는 곡률 반지름까지만 내민다(작은 고리에서 면이 겹치지 않게).
        float inner = Min(reach, .98f * Min(rx, ry) * Min(rx, ry) / Max(rx, ry) * stretch);
        int steps = Clamp(CeilToInt(span / (2f * PI) * 56f), 6, 64);
        bool caps = !closed && s.roundCap;
        int flags = (neon ? FlagNeon : 0) | (closed ? 0 : caps ? CapRoundStart | CapRoundEnd : CapFlatStart | CapFlatEnd);
        var ink = Ink(color, Min(1f, a));
        var meta = new Vector4(KindStroke, flags, s.lighter ? 1f : 0f, 0f);
        var halo = neon ? new Vector4(ink.r, ink.g, ink.b, 1f) : default;

        // 호 길이(시안 좌표 → 메시 좌표 배율 포함)
        float total = 0f;
        Vector2 last = default;
        for (int i = 0; i <= steps; i++)
        {
            float t = from + span * i / steps;
            Vector2 p = At(x + rx * Cos(t), y + ry * Sin(t));
            if (i > 0) total += (p - last).magnitude;
            last = p;
        }
        float extend = closed ? 0f : caps ? reach : Pad;
        float lead = extend > 0f ? extend / Max(total / span, 1e-4f) : 0f;   // 끝 모양이 들어갈 만큼 각도를 더 연다
        int first = closed ? 0 : -1, lastStep = closed ? steps : steps + 1;
        float u = -extend;
        Vector2 prevOut = default, prevIn = default;
        float prevU = 0f;
        for (int i = first; i <= lastStep; i++)
        {
            float t = i < 0 ? from - lead : i > steps ? to + lead : from + span * i / steps;
            float cos = Cos(t), sin = Sin(t);
            Vector2 p = At(x + rx * cos, y + ry * sin);
            // 타원의 바깥 법선(시안 좌표) → 메시 좌표
            Vector2 normal = At(x + rx * cos + ry * cos, y + ry * sin + rx * sin) - p;
            normal = normal.sqrMagnitude > 1e-12f ? normal.normalized : Vector2.up;
            if (i > first) u += (p - last).magnitude;
            Vector2 outer = p + normal * reach, innerPoint = p - normal * inner;
            if (i > first)
                Quad(prevIn, innerPoint, outer, prevOut,
                    new Vector4(prevU, -inner, total, hw), new Vector4(u, -inner, total, hw),
                    new Vector4(u, reach, total, hw), new Vector4(prevU, reach, total, hw), ink, ink, meta, halo);
            prevOut = outer; prevIn = innerPoint; prevU = u; last = p;
        }
    }

    // ---------- 꺾은선(아크·아지랑이) ----------
    /// <summary>
    /// 기준선(첫 점 → 끝 점)을 따라 흔들리는 꺾은선을 긋는다. 토막의 경계는 기준선에 수직으로 잘라 겹치거나 벌어지지 않는다.
    /// points는 시안 좌표, alphas가 있으면 점마다의 불투명도(양 끝 투명 그라디언트). halo = 번짐 색(0이면 선 색), arc = 바깥으로 갈수록 짙어지는 아크 번짐.
    /// </summary>
    internal void Polyline(ReadOnlySpan<Vector2> points, float w, uint color, float a, ReadOnlySpan<float> alphas = default, uint halo = 0, bool arc = false,
        bool glow = true)
    {
        int n = points.Length;
        if (n < 2 || n > path.Length || !(a > .003f)) return;
        for (int i = 0; i < n; i++) path[i] = At(points[i].x, points[i].y);
        Vector2 axis = path[n - 1] - path[0];
        float span = axis.magnitude;
        if (span < 1e-6f) return;
        axis /= span;
        var normal = new Vector2(-axis.y, axis.x);
        bool neon = glow && Neon > 0;   // glow = false: 시안이 번짐 없이 직접 긋는 선(아지랑이)
        float hw = .5f * w * Stretch;
        float reach = (neon ? HaloReach * Max(hw, .008f) : hw) + Pad;
        Color ink = Ink(color);
        Color haloInk = halo != 0 ? Ink(halo) : ink;
        var haloValue = neon ? new Vector4(haloInk.r, haloInk.g, haloInk.b, 1f) : default;
        int baseFlags = (neon ? FlagNeon : 0) | (neon && arc ? FlagArc : 0);
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p0 = path[i], p1 = path[i + 1];
            Vector2 along = p1 - p0;
            float length = along.magnitude;
            if (length < 1e-6f) continue;
            along /= length;
            var side = new Vector2(-along.y, along.x);
            int flags = baseFlags;
            float before = 0f, after = 0f;
            if (i == 0) { flags |= s.roundCap ? CapRoundStart : CapFlatStart; before = s.roundCap ? reach : Pad; }
            if (i == n - 2) { flags |= s.roundCap ? CapRoundEnd : CapFlatEnd; after = s.roundCap ? reach : Pad; }
            // 모서리는 기준선 법선 방향으로 내민다. (u, v)는 이 토막 좌표계의 값이다.
            Vector2 a0 = p0 - axis * before, a1 = p1 + axis * after;
            Vector2 q0 = a0 - normal * reach, q1 = a1 - normal * reach, q2 = a1 + normal * reach, q3 = a0 + normal * reach;
            float alpha0 = Min(1f, a * (alphas.IsEmpty ? 1f : alphas[i])), alpha1 = Min(1f, a * (alphas.IsEmpty ? 1f : alphas[i + 1]));
            var c0 = new Color(ink.r, ink.g, ink.b, alpha0);
            var c1 = new Color(ink.r, ink.g, ink.b, alpha1);
            var meta = new Vector4(KindStroke, flags, s.lighter ? 1f : 0f, 0f);
            Quad(q0, q1, q2, q3, Local(q0, p0, along, side, length, hw), Local(q1, p0, along, side, length, hw),
                Local(q2, p0, along, side, length, hw), Local(q3, p0, along, side, length, hw), c0, c1, meta, haloValue, lengthwise: true);
        }
    }

    private static Vector4 Local(Vector2 point, Vector2 origin, Vector2 along, Vector2 side, float length, float hw)
    {
        Vector2 d = point - origin;
        return new Vector4(Vector2.Dot(d, along), Vector2.Dot(d, side), length, hw);
    }

    // ---------- 면·타일 ----------
    /// <summary>시안 polygon(color,alpha,points): 볼록 다각형을 채운다. points = x0,y0,x1,y1,…</summary>
    internal void Polygon(uint color, float alpha, ReadOnlySpan<float> points)
    {
        int n = points.Length / 2;
        if (alpha <= .001f || n < 3) return;
        var ink = Ink(color, Clamp01(alpha));
        var meta = new Vector4(KindSolid, 0f, s.lighter ? 1f : 0f, 0f);
        Vector2 origin = At(points[0], points[1]);
        Vector2 previous = At(points[2], points[3]);
        for (int i = 2; i < n; i++)
        {
            Vector2 next = At(points[2 * i], points[2 * i + 1]);
            Quad(origin, previous, next, next, default, default, default, default, ink, ink, meta, default);
            previous = next;
        }
    }

    /// <summary>
    /// 시안의 세로 선형 그라디언트 fillRect: 가로 띠(x0~x1)를 y 방향 그라디언트로 채운다(광선 몸통의 번짐).
    /// ys = 경계의 y(위에서 아래로), alphas = 그 경계의 불투명도(0~1), power = 전체 세기(시안의 globalAlpha).
    /// </summary>
    internal void Band(float x0, float x1, ReadOnlySpan<float> ys, ReadOnlySpan<float> alphas, uint color, float power)
    {
        int n = Min(ys.Length, alphas.Length);
        if (n < 2 || !(power > .001f)) return;
        var meta = new Vector4(KindSolid, 0f, s.lighter ? 1f : 0f, 0f);
        for (int i = 0; i < n - 1; i++)
        {
            Color c0 = Ink(color, Min(1f, power * alphas[i])), c1 = Ink(color, Min(1f, power * alphas[i + 1]));
            if (c0.a <= .001f && c1.a <= .001f) continue;
            // 위 경계(q0·q3)가 c0, 아래 경계(q1·q2)가 c1
            Quad(At(x0, ys[i]), At(x0, ys[i + 1]), At(x1, ys[i + 1]), At(x1, ys[i]), default, default, default, default, c0, c1, meta, default,
                lengthwise: true);
        }
    }

    /// <summary>연기 타일(RailgunLaser 시트의 128 + index번)을 색을 곱해 그린다. 시안 drawImage(tile,x,y,w,h).</summary>
    internal void Tile(int index, uint tint, float x, float y, float w, float h, float alpha)
    {
        if (!(alpha > .002f)) return;
        var ink = Ink(tint, Min(1f, alpha));
        var meta = new Vector4(KindTile, 0f, s.lighter ? 1f : 0f, 0f);
        float tile = 128 + ((index % 6) + 6) % 6;
        Quad(At(x, y), At(x + w, y), At(x + w, y + h), At(x, y + h),
            new Vector4(0f, 0f, tile), new Vector4(1f, 0f, tile), new Vector4(1f, 1f, tile), new Vector4(0f, 1f, tile), ink, ink, meta, default);
    }

    // ---------- 메시 ----------
    // 네 점은 q0 → q1 → q2 → q3 차례(둘레 순서). lengthwise면 색은 q0·q3 = c0, q1·q2 = c1(길이 방향 그라디언트).
    private void Quad(Vector2 q0, Vector2 q1, Vector2 q2, Vector2 q3, Vector4 u0, Vector4 u1, Vector4 u2, Vector4 u3,
        Color c0, Color c1, Vector4 meta, Vector4 halo, bool lengthwise = false)
    {
        var v0 = new Vertex { position = q0, color = c0, uv0 = u0, uv1 = meta, uv2 = halo };
        var v1 = new Vertex { position = q1, color = lengthwise ? c1 : c0, uv0 = u1, uv1 = meta, uv2 = halo };
        var v2 = new Vertex { position = q2, color = lengthwise ? c1 : c0, uv0 = u2, uv1 = meta, uv2 = halo };
        var v3 = new Vertex { position = q3, color = c0, uv0 = u3, uv1 = meta, uv2 = halo };
        if (s.clips > 0)
        {
            clipA[0] = v0; clipA[1] = v1; clipA[2] = v2; clipA[3] = v3;
            Clipped(4);
            return;
        }
        if (vertices.Count + 4 > MaxVertices) return;
        int start = vertices.Count;
        Push(v0); Push(v1); Push(v2); Push(v3);
        indices.Add((ushort)start); indices.Add((ushort)(start + 1)); indices.Add((ushort)(start + 2));
        indices.Add((ushort)start); indices.Add((ushort)(start + 2)); indices.Add((ushort)(start + 3));
    }

    private void Push(in Vertex v)
    {
        vertices.Add(v);
        if (v.position.x < min.x) min.x = v.position.x;
        if (v.position.y < min.y) min.y = v.position.y;
        if (v.position.x > max.x) max.x = v.position.x;
        if (v.position.y > max.y) max.y = v.position.y;
    }

    // 볼록 다각형(clipA의 count개)을 걸려 있는 반평면으로 차례로 자른 뒤 부채꼴로 넣는다. 정점 값은 변 위에서 선형 보간한다.
    private void Clipped(int count)
    {
        Vertex[] from = clipA, to = clipB;
        for (int k = 0; k < s.clips && count >= 3; k++)
        {
            Vector3 plane = clipPlanes[k];
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                ref Vertex current = ref from[i];
                ref Vertex next = ref from[(i + 1) % count];
                float dc = current.position.x * plane.x + current.position.y * plane.y + plane.z;
                float dn = next.position.x * plane.x + next.position.y * plane.y + plane.z;
                if (dc >= 0f && made < to.Length) to[made++] = current;
                if ((dc >= 0f) != (dn >= 0f) && made < to.Length)
                {
                    float t = dc / (dc - dn);
                    to[made++] = new Vertex
                    {
                        position = Vector3.LerpUnclamped(current.position, next.position, t),
                        color = Color.LerpUnclamped(current.color, next.color, t),
                        uv0 = Vector4.LerpUnclamped(current.uv0, next.uv0, t),
                        uv1 = current.uv1,
                        uv2 = current.uv2
                    };
                }
            }
            count = made;
            (from, to) = (to, from);
        }
        if (count < 3 || vertices.Count + count > MaxVertices) return;
        int start = vertices.Count;
        for (int i = 0; i < count; i++) Push(from[i]);
        for (int i = 1; i < count - 1; i++)
        {
            indices.Add((ushort)start); indices.Add((ushort)(start + i)); indices.Add((ushort)(start + i + 1));
        }
    }
}
