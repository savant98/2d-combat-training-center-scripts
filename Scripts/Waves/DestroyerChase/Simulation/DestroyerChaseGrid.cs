using System;

/// <summary>무엇이 칸을 부쉈는지. 파편의 방향과 색을 정할 때 쓴다.</summary>
public enum ChaseBreakCause { Boss, Laser, Crumble, Opened, Door }

/// <summary>
/// 실행 중의 지형 칸. 부수는 규칙만 다루고, Collider와 그림은 Changed를 받는 DestroyerChaseTerrain이 맞춘다.
/// 한번 부서진 칸은 되살아나지 않는다(되돌아올 자리로 돌아갈 때만 그때의 지형으로 되돌린다).
/// </summary>
public sealed class DestroyerChaseGrid
{
    /// <summary>양옆 바깥 틀 두 칸은 바꾸지 않는다.</summary>
    private const int FrameWidth = 2;
    public static readonly byte Rubble = ChaseCell.Code(ChaseCellKind.Solid, ChaseCellSkin.Rubble);

    private readonly byte[] initial;
    private readonly byte[] cells;
    private readonly byte[] crumbleIds;

    public DestroyerChaseGrid(DestroyerChaseCourse course)
    {
        Width = course.width;
        Height = course.height;
        initial = (byte[])course.cells.Clone();
        cells = (byte[])course.cells.Clone();
        crumbleIds = new byte[cells.Length];
        for (int k = 0; k < course.crumbles.Length; k++)
        {
            ChaseRect r = course.crumbles[k].area;
            for (int y = r.y; y < r.Top; y++)
                for (int x = r.x; x < r.Right; x++)
                    crumbleIds[y * Width + x] = (byte)(k + 1);
        }
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>지금까지 부순 칸 수(진동 세기에 쓴다).</summary>
    public int BrokenCount { get; private set; }

    /// <summary>벽 속의 철골을 부수지 않는다(벽을 뚫고 솟구치는 동안 — 드러난 철골이 다음 길이 된다).</summary>
    public bool ProtectSteel { get; set; }

    /// <summary>칸 하나가 바뀌었다(x, y).</summary>
    public event Action<int, int> Changed;
    /// <summary>칸 하나가 부서졌다(x, y, 부서지기 전 코드, 원인).</summary>
    public event Action<int, int, byte, ChaseBreakCause> Broken;

    public bool Contains(int x, int y) => x >= 0 && x < Width && y >= 0 && y < Height;
    public byte this[int x, int y] => Contains(x, y) ? cells[y * Width + x] : (byte)ChaseCellKind.Frame;
    public byte Initial(int x, int y) => Contains(x, y) ? initial[y * Width + x] : (byte)ChaseCellKind.Frame;
    public bool Blocks(int x, int y) => ChaseCell.Blocks(this[x, y]);
    public bool IsEmpty(int x, int y) => ChaseCell.Kind(this[x, y]) == ChaseCellKind.Empty;
    /// <summary>처음에는 막혀 있었는데 지금은 뚫린 자리.</summary>
    public bool IsCarved(int x, int y) => Contains(x, y) && IsEmpty(x, y) && ChaseCell.Blocks(initial[y * Width + x]);

    /// <summary>이 칸의 무너지는 바닥 번호(없으면 −1).</summary>
    public int CrumbleAt(int x, int y) => Contains(x, y) ? crumbleIds[y * Width + x] - 1 : -1;

    public byte[] Snapshot() => (byte[])cells.Clone();

    public void Restore(byte[] snapshot)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == snapshot[i]) continue;
            cells[i] = snapshot[i];
            Changed?.Invoke(i % Width, i / Width);
        }
    }

    public void ResetToInitial()
    {
        ProtectSteel = false;
        Restore(initial);
    }

    private bool Editable(int x, int y) => x >= FrameWidth && x < Width - FrameWidth && y >= 0 && y < Height;

    public void Set(int x, int y, byte code)
    {
        if (!Editable(x, y)) return;
        int i = y * Width + x;
        if (cells[i] == code) return;
        cells[i] = code;
        Changed?.Invoke(x, y);
    }

    public void SetRect(ChaseRect rect, byte code)
    {
        for (int y = rect.y; y < rect.Top; y++)
            for (int x = rect.x; x < rect.Right; x++)
                Set(x, y, code);
    }

    public bool Break(int x, int y, ChaseBreakCause cause)
    {
        if (!Editable(x, y)) return false;
        int i = y * Width + x;
        byte code = cells[i];
        ChaseCellKind kind = ChaseCell.Kind(code);
        if (kind != ChaseCellKind.Solid && kind != ChaseCellKind.Platform) return false;
        if (ProtectSteel && ChaseCell.Skin(code) == ChaseCellSkin.Steel) return false;
        cells[i] = (byte)ChaseCellKind.Empty;
        BrokenCount++;
        Changed?.Invoke(x, y);
        Broken?.Invoke(x, y, code, cause);
        return true;
    }

    /// <summary>부서지고 남은 조각이 떨어져 나간다. 칸은 비지만 부서진 것으로 알리지는 않는다.</summary>
    public void Detach(int x, int y)
    {
        cells[y * Width + x] = (byte)ChaseCellKind.Empty;
        BrokenCount++;
        Changed?.Invoke(x, y);
    }

    public void BreakRect(ChaseRect rect, ChaseBreakCause cause)
    {
        for (int y = rect.y; y < rect.Top; y++)
            for (int x = rect.x; x < rect.Right; x++)
                Break(x, y, cause);
    }

    public void BreakDisc(double cx, double cy, double radius, ChaseBreakCause cause)
    {
        int x0 = DestroyerChaseMath.Floor(cx - radius), x1 = DestroyerChaseMath.Floor(cx + radius);
        int y0 = DestroyerChaseMath.Floor(cy - radius), y1 = DestroyerChaseMath.Floor(cy + radius);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                if (dx * dx + dy * dy <= radius * radius) Break(x, y, cause);
            }
    }

    /// <summary>몸(반폭 half)이 단단한 칸에 걸리는지.</summary>
    public bool BlocksBody(double x, double y, double half)
    {
        for (int j = DestroyerChaseMath.Floor(y - half); j <= DestroyerChaseMath.Floor(y + half); j++)
            for (int i = DestroyerChaseMath.Floor(x - half); i <= DestroyerChaseMath.Floor(x + half); i++)
                if (Blocks(i, j)) return true;
        return false;
    }

    private const double SightStep = 0.25;

    /// <summary>두 점 사이가 단단한 칸에 가리지 않는지(양 끝은 보지 않는다).</summary>
    public bool Sees(double x0, double y0, double x1, double y1)
    {
        int n = (int)Math.Ceiling(DestroyerChaseMath.Distance(x0, y0, x1, y1) / SightStep);
        for (int i = 1; i < n; i++)
            if (Blocks(DestroyerChaseMath.Floor(x0 + (x1 - x0) * i / n), DestroyerChaseMath.Floor(y0 + (y1 - y0) * i / n))) return false;
        return true;
    }
}
