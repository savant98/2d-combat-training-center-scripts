using System;
using UnityEngine;

/// <summary>
/// 적 하나의 파괴 파편 설계. Editor 도구(tools/Unity/EnemyDebrisSetup.cs)가 웹 시안과 같은 자르기로 만든다.
/// 조각 = 묶음(통째로 떨어지는 부품, 깨지는 판의 한 칸, 부스러기)이고, 조각 안의 부품 그림은 원래 Sprite를 자른 다각형으로 그린다.
/// 조각의 기준 자리는 기준 부품(anchorPath)의 실제 자세에서 계산하므로 죽는 순간의 위치·회전·좌우 방향을 그대로 이어받는다(크기는 Idle).
/// 판·고리는 잘게 나눠 두고 처치마다 풀(pool)별로 일부 칸만 무작위로 튀며, 나머지 칸은 그 자리에서 타며 사라진다.
/// 경로·좌표의 기준 개체: 일반 적 = 적 루트, 강적·보스 = 파괴 효과 Prefab의 본체 Animator 오브젝트(파괴 Animation 마지막 큰 폭발 자세).
/// </summary>
[CreateAssetMenu(menuName = "Feedback/Enemy Debris Profile", fileName = "EnemyDebris")]
public sealed class EnemyDebrisProfileSO : ScriptableObject
{
    public EnemyDebrisSettingsSO settings;
    [Tooltip("튈 때 더하는 위쪽 속도(칸/초). 바닥 적은 크게, 공중·천장 적은 작게")]
    public float upwardBias = 4.5f;
    public Piece[] pieces = Array.Empty<Piece>();
    [Tooltip("파편 없이 깜빡이며 꺼지는 부품(광선 칼날 등)")]
    public Part[] vanish = Array.Empty<Part>();
    [Tooltip("풀마다 한 번에 튀는 칸 수(Piece.pool 번호). 풀에 든 나머지 칸은 타며 사라진다")]
    public int[] poolEmit = Array.Empty<int>();

    [Header("조각 테두리")]
    [Tooltip("조각 테두리 마스크 묶음(R = 바깥 검은 대비 선, G = 잘린 면 발광선, 선형)")]
    public Texture2D border;
    public float borderPixelsPerUnit = 64f;
    [Tooltip("테두리 그림 1칸을 기준 개체 좌표로 바꾸는 배율(강적·보스 = 1 / 파괴 효과 본체 배율)")]
    public Vector2 borderUnit = Vector2.one;

    /// <summary>2D 아핀 변환. x' = a·x + c·y + tx, y' = b·x + d·y + ty</summary>
    [Serializable]
    public struct Affine2
    {
        public float a, b, c, d, tx, ty;

        public static Affine2 FromMatrix(in Matrix4x4 m)
            => new Affine2 { a = m.m00, b = m.m10, c = m.m01, d = m.m11, tx = m.m03, ty = m.m13 };

        public static Affine2 operator *(in Affine2 l, in Affine2 r) => new Affine2
        {
            a = l.a * r.a + l.c * r.b,
            b = l.b * r.a + l.d * r.b,
            c = l.a * r.c + l.c * r.d,
            d = l.b * r.c + l.d * r.d,
            tx = l.a * r.tx + l.c * r.ty + l.tx,
            ty = l.b * r.tx + l.d * r.ty + l.ty,
        };

        public Vector2 Position => new Vector2(tx, ty);
        public Vector2 Apply(Vector2 p) => new Vector2(a * p.x + c * p.y + tx, b * p.x + d * p.y + ty);

        public Affine2 Inverse()
        {
            float det = a * d - b * c;
            if (Mathf.Abs(det) < 1e-12f) return new Affine2 { a = 1f, d = 1f };
            float ia = d / det, ib = -b / det, ic = -c / det, id = a / det;
            return new Affine2 { a = ia, b = ib, c = ic, d = id, tx = -(ia * tx + ic * ty), ty = -(ib * tx + id * ty) };
        }

        // 죽는 순간 조각의 월드 자리: 위치는 기준 부품의 실제 자세 그대로, 방향은 적 루트 + 기준 부품이 Idle에서 돈 각도(+ 좌우 반전)만.
        // 로터처럼 회전을 가로 크기 애니메이션으로 흉내 내는 부품의 비균일 크기는 버린다(조각이 찌그러지지 않게, 그림은 Idle 크기).
        public static Affine2 PieceWorld(in Affine2 root, in Affine2 rootInverse, in Affine2 anchorLive, in Affine2 anchorIdle, Vector2 center)
        {
            var idleInverse = anchorIdle.Inverse();
            Vector2 pos = anchorLive.Apply(idleInverse.Apply(center));
            var delta = rootInverse * anchorLive * idleInverse;   // 루트 기준으로 기준 부품이 Idle에서 바뀐 정도
            bool mirror = delta.a * delta.d - delta.b * delta.c < 0f;
            if (mirror) { delta.a = -delta.a; delta.c = -delta.c; }   // 루트 x축 반전(바라보는 방향)을 떼어 낸다
            float theta = Mathf.Atan2(delta.b - delta.c, delta.a + delta.d);
            float cs = Mathf.Cos(theta), sn = Mathf.Sin(theta);
            float ra = mirror ? -root.a : root.a, rb = mirror ? -root.b : root.b;
            return new Affine2
            {
                a = ra * cs + root.c * sn,
                b = rb * cs + root.d * sn,
                c = -ra * sn + root.c * cs,
                d = -rb * sn + root.d * cs,
                tx = pos.x,
                ty = pos.y,
            };
        }

        // 회전(도)과 크기로 나눈다(기울임 없는 TRS 계층 가정). 좌우 반전은 음수 y 크기로 나타난다.
        public void Decompose(out float degrees, out Vector2 scale)
        {
            float sx = Mathf.Sqrt(a * a + b * b);
            degrees = Mathf.Atan2(b, a) * Mathf.Rad2Deg;
            float det = a * d - b * c;
            scale = new Vector2(sx, sx > 1e-6f ? det / sx : 0f);
        }
    }

    /// <summary>조각 안의 부품 그림 하나.</summary>
    [Serializable]
    public sealed class Part
    {
        public string path;
        public Sprite sprite;
        public Material material;
        [Tooltip("원래 Sprite 사각형 안 픽셀 좌표(왼쪽 아래 원점)의 볼록 다각형. 비어 있으면 원래 그림 그대로")]
        public Vector2[] cut = Array.Empty<Vector2>();
        [Tooltip("GlowMultiply(가산) 재질이면 참 — 색은 _EmissionColor, 아니면 SpriteRenderer.color")]
        public bool additive = true;
        [Tooltip("뜨거울 때 색(선형, 세기 포함)")]
        public Color hot = Color.white;
        [Tooltip("식은 색(선형)")]
        public Color dead = Color.gray;
        [Tooltip("조각 기준 자리에서의 위치·회전(도)·크기")]
        public Vector2 position;
        public float rotation;
        public Vector2 scale = Vector2.one;
        public int sortingLayerId;
        public int sortingOrder;
        [Tooltip("회전 뒤 비균일 크기처럼 회전·크기로 나타낼 수 없는(기울어진) 변환이면 참 — 2×2 행렬(a, b, c, d)을 자른 그림 정점에 굽고 회전·크기는 쓰지 않는다")]
        public bool bakeLinear;
        public Vector4 linear = new Vector4(1f, 0f, 0f, 1f);
        [Tooltip("잔해 뒤 판: 이 부품 그림의 선으로 닫힌 안쪽(알파, Sprite 텍스처와 같은 UV). 닫힌 안쪽이 없으면 비어 있다(EnemyDebrisSetup.BuildFills)")]
        public Texture2D fill;
    }

    [Serializable]
    public sealed class Piece
    {
        public string group;
        [Tooltip("죽는 순간 자세를 읽을 기준 부품(적 루트 기준 경로)")]
        public string anchorPath;
        [Tooltip("기준 부품의 Idle 변환(적 루트 기준)")]
        public Affine2 anchorIdle;
        [Tooltip("조각 기준 자리(적 루트 기준, Idle). 축은 루트 축")]
        public Vector2 center;
        public bool core;
        public bool crumb;
        public bool heavy;
        [Tooltip("통째로 떨어지는 부품의 기본 회전 속도(라디안/초). 0이면 크기에 따라 무작위")]
        public float spin;
        [Tooltip("칠해진 면적(칸²) — 작을수록 빠르게 튄다")]
        public float area;
        [Tooltip("회전하지 않는 정사각 충돌 상자의 반폭(칸) — 가장 얇은 두께의 절반")]
        public float half;
        [Tooltip("칠해진 모양의 볼록 껍질(조각 기준 자리). 바닥에 눕는 각도와 닿는 높이에 쓴다")]
        public Vector2[] hull = Array.Empty<Vector2>();
        public Part[] parts = Array.Empty<Part>();
        [Tooltip("풀 번호(EnemyDebrisProfileSO.poolEmit). -1이면 처치마다 항상 튄다(통째로 떨어지는 부품·부스러기)")]
        public int pool = -1;

        [Tooltip("테두리 마스크 묶음 안 픽셀 사각형. 폭이 0이면 테두리 없음")]
        public Rect borderRect;
        [Tooltip("사각형 안 조각 기준 자리(픽셀, 왼쪽 아래 원점)")]
        public Vector2 borderPivot;
        [Tooltip("잘린 면 발광선이 있으면 참(통째로 떨어지는 부품은 검은 대비 선만)")]
        public bool borderLine;
        [Tooltip("발광선 뜨거운 색·식은 색(선형, 묶음에서 가장 밝은 발광 부품 기준)")]
        public Color lineHot = Color.white;
        public Color lineDead = Color.gray;
        public int ringLayerId, ringOrder, lineLayerId, lineOrder;
    }
}
