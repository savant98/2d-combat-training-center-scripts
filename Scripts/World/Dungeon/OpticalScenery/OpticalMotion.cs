using System.IO;
using System.IO.Compression;
using UnityEngine;

// 내보낸 시점은 동작의 키다. 방을 열 때 이웃한 키의 부품을 연결하고,
// 그 사이의 이동·회전·크기·밝기는 전투훈련처럼 현재 렌더 시각에 맞춘다.
internal sealed class OpticalMotion
{
    struct Pose
    {
        public CombatScenery.Slice sprite;
        public Matrix4x4 matrix;
        public float alpha;
        public Vector2 scale;
        public float angle;

        public void Measure()
        {
            var x = new Vector2(matrix.m00, matrix.m10);
            var y = new Vector2(matrix.m01, matrix.m11);
            float sign = x.x * y.y < x.y * y.x ? -1 : 1;
            scale = new Vector2(x.magnitude, sign * y.magnitude);
            // 가는 케이블은 긴 축의 각도가 양자화 오차에 덜 민감하다.
            angle = x.sqrMagnitude >= y.sqrMagnitude
                ? Mathf.Atan2(x.y, x.x) : Mathf.Atan2(-sign * y.x, sign * y.y);
        }

        public Matrix4x4 Between(in Pose other, float t)
        {
            var m = matrix;
            m.m03 = Mathf.LerpUnclamped(m.m03, other.matrix.m03, t);
            m.m13 = Mathf.LerpUnclamped(m.m13, other.matrix.m13, t);
            if (m.m00 == other.matrix.m00 && m.m01 == other.matrix.m01 &&
                m.m10 == other.matrix.m10 && m.m11 == other.matrix.m11) return m;

            // 회전하는 롤러·팬이 중간에 줄어들지 않도록 두 축 길이와 각도를 따로 보간한다.
            float delta = other.angle - angle;
            if (delta > Mathf.PI) delta -= 2 * Mathf.PI;
            if (delta < -Mathf.PI) delta += 2 * Mathf.PI;
            float a = angle + delta * t;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            var size = Vector2.LerpUnclamped(scale, other.scale, t);
            m.m00 = size.x * c;
            m.m10 = size.x * s;
            m.m01 = -size.y * s;
            m.m11 = size.y * c;
            return m;
        }
    }

    readonly Pose[] poses;
    struct Key
    {
        public ushort pose, next;
    }

    readonly Key[] order;
    readonly int[] starts;
    readonly int fps;
    int firstList;
    float blend;

    public OpticalMotion(TextAsset clip, CombatScenery.Slice[] rig, int fps)
    {
        this.fps = fps;
        using var input = new MemoryStream(clip.bytes, false);
        using var stream = new DeflateStream(input, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        stream.CopyTo(raw);
        raw.Position = 0;
        using var reader = new BinaryReader(raw);
        poses = new Pose[reader.ReadUInt16()];
        for (int i = 0; i < poses.Length; i++)
        {
            ref var p = ref poses[i];
            p.sprite = rig[reader.ReadUInt16()];
            p.matrix = Matrix4x4.identity;
            p.matrix.m03 = reader.ReadInt16() / 1024f;
            p.matrix.m13 = reader.ReadInt16() / 1024f;
            p.matrix.m00 = reader.ReadInt16() / 1024f;
            p.matrix.m10 = reader.ReadInt16() / 1024f;
            p.matrix.m01 = reader.ReadInt16() / 1024f;
            p.matrix.m11 = reader.ReadInt16() / 1024f;
            p.alpha = reader.ReadByte() / 255f;
            p.Measure();
        }

        int lists = fps * 12 * 2;
        starts = new int[lists + 1];
        order = new Key[(raw.Length - raw.Position) / 2 - lists];
        int n = 0;
        for (int i = 0; i < lists; i++)
        {
            starts[i] = n;
            int count = reader.ReadUInt16();
            for (int j = 0; j < count; j++) order[n++].pose = reader.ReadUInt16();
        }
        starts[lists] = n;
        if (raw.Position != raw.Length || n != order.Length) throw new InvalidDataException(clip.name);
        for (int i = 0; i < lists; i++) Link(i, (i + 2) % lists);
    }

    // 본체와 발광 목록은 각각 다음 시점의 같은 층에 연결한다. 꺼진 램프와 가려진
    // 부품은 목록에서 빠지므로 뒤쪽 부품까지 엉뚱한 상대와 이어지지 않게 한다.
    void Link(int list, int next)
    {
        int j = starts[next], limit = starts[next + 1];
        bool sameCount = starts[list + 1] - starts[list] == limit - j;
        for (int i = starts[list]; i < starts[list + 1]; i++)
        {
            ref var key = ref order[i];
            if (sameCount)
            {
                // 같은 순번의 표시가 다른 모양으로 바뀌어도 주변의 같은 색 표시를 쫓지 않는다.
                var other = order[j++].pose;
                key.next = Distance(key.pose, other) < 1f ? other : key.pose;
                continue;
            }

            // 일부 표시가 사라진 경우만 남은 순서에서 가장 가까운 같은 부품을 찾는다.
            key.next = key.pose;
            float best = 1f;
            int match = -1;
            for (int k = j; k < limit; k++)
            {
                float d = Distance(key.pose, order[k].pose);
                if (d >= best) continue;
                best = d;
                match = k;
                if (d == 0f) break;
            }
            if (match < 0) continue;
            // 사라지는 분무나 표시등이 옆 장치의 다음 위치를 가져가지 않게 역방향도 확인한다.
            ushort candidate = order[match].pose;
            if (best > 0f && HasCloserPose(i + 1, starts[list + 1], candidate, best)) continue;
            key.next = candidate;
            j = match + 1;
        }
    }

    bool HasCloserPose(int start, int end, ushort candidate, float distance)
    {
        for (int i = start; i < end; i++)
            if (Distance(order[i].pose, candidate) < distance) return true;
        return false;
    }

    float Distance(ushort a, ushort b)
    {
        if (a == b) return 0f;
        ref var p = ref poses[a];
        ref var q = ref poses[b];
        if (p.sprite != q.sprite || p.scale.y * q.scale.y < 0) return float.PositiveInfinity;
        // 연속 동작은 한 키에 한 칸 미만이다. 펄스의 복귀나 좌우 거치대의 순서 교환은
        // 이전 위치를 유지하다 키에서 바꿔, 광선이 장비 사이를 가로지르지 않게 한다.
        float x = p.matrix.m03 - q.matrix.m03, y = p.matrix.m13 - q.matrix.m13;
        return x * x + y * y;
    }

    public void Sample(float clock)
    {
        float sample = clock * fps;
        int index = Mathf.FloorToInt(sample);
        firstList = (index * 2) % (starts.Length - 1);
        blend = sample - index;
    }

    public void Draw(SceneryLayer target, bool glow)
    {
        int list = firstList + (glow ? 1 : 0);
        for (int i = starts[list]; i < starts[list + 1]; i++)
        {
            ref var key = ref order[i];
            ref var p = ref poses[key.pose];
            float alpha = p.alpha;
            if (key.pose == key.next || blend == 0f) target.Local = p.matrix;
            else
            {
                ref var q = ref poses[key.next];
                target.Local = p.Between(in q, blend);
                alpha = Mathf.LerpUnclamped(alpha, q.alpha, blend);
            }
            target.Stamp(p.sprite, 0, 0, 1, 1, alpha);
        }
    }
}
