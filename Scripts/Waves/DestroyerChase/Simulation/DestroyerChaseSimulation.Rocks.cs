using System;
using System.Collections.Generic;

// 떨어지는 것: 천장 바위(낙석) · 길을 막는 덩어리 · 부서지고 남은 조각.
// 보스가 물건이나 발판을 부수면 ① 이어져 있던 남은 조각이 부서진 자리에서 가까운 것부터 하나씩 떨어지고,
// ② 그 울림으로 천장 바위가 부서진 자리에서 Player 쪽으로 번지며 하나씩 떨어진다(바닥에서 천장까지 높은 곳에서만).
public sealed partial class DestroyerChaseSimulation
{
    private const double RockGravity = 48, RockMaxSpeed = 24, RockPlayerHalf = 0.7;
    private const int RockSize = 2, RecentBreakLimit = 6, WaitingBreakLimit = 4;
    /// <summary>이보다 멀리서 부서진 것은 낙석을 부르지 않는다.</summary>
    private const double RockHearing = 30;
    private const int RockSearchDown = 14, RockSearchUp = 24, DropSearch = 30;

    /// <summary>곧 떨어져 나갈 칸.</summary>
    private struct LooseCell
    {
        public int x, y, depth;
        public byte code;
        public double time;
    }

    /// <summary>보스가 물건을 부순 자리. count = 여기서 떨어진 바위 수.</summary>
    private struct BreakMark
    {
        public int x, y, count;
        public double time;
    }

    private readonly List<ChaseFallingRock> rocks = new List<ChaseFallingRock>();
    private List<LooseCell> looseCells = new List<LooseCell>(), looseNext = new List<LooseCell>();
    private readonly List<BreakMark> recentBreaks = new List<BreakMark>(), waitingBreaks = new List<BreakMark>();
    private double nextRockTime;

    /// <summary>떨어지는 중이거나 곧 떨어질 것.</summary>
    public IReadOnlyList<ChaseFallingRock> Rocks => rocks;

    private void ResetRocks()
    {
        rocks.Clear();
        looseCells.Clear();
        recentBreaks.Clear();
        waitingBreaks.Clear();
        nextRockTime = 0;
    }

    private void OnCellBroken(int x, int y, byte code, ChaseBreakCause cause)
    {
        if (cause != ChaseBreakCause.Boss || !ChaseCell.IsObject(code)) return;
        LoosenNeighbours(x, y, code, 0, looseCells);
        MarkBreak(x, y);
    }

    /// <summary>부서진 칸에 이어진 같은 물건의 남은 칸을 차례에 넣는다.</summary>
    private void LoosenNeighbours(int x, int y, byte code, int depth, List<LooseCell> to)
    {
        if (depth > Rules.looseDepth) return;
        for (int k = 0; k < 4; k++)
        {
            int i = x + (k == 0 ? 1 : k == 1 ? -1 : 0), j = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
            byte neighbour = Grid[i, j];
            if (!ChaseCell.IsObject(neighbour) || ChaseCell.Skin(neighbour) != ChaseCell.Skin(code)) continue;
            if (Contains(looseCells, i, j) || (to != looseCells && Contains(to, i, j))) continue;
            to.Add(new LooseCell { x = i, y = j, code = neighbour, depth = depth, time = depth > 0 ? Rules.looseInterval : Rules.looseFirst });
        }
    }

    private static bool Contains(List<LooseCell> cells, int x, int y)
    {
        foreach (var cell in cells)
            if (cell.x == x && cell.y == y) return true;
        return false;
    }

    private void MarkBreak(int x, int y)
    {
        if (Phase != ChasePhase.Run || DestroyerChaseMath.Distance(Player.x, Player.y, x, y) > RockHearing) return;
        foreach (var mark in recentBreaks)
            if (Time - mark.time < Rules.rockMergeTime && DestroyerChaseMath.Distance(mark.x, mark.y, x, y) < Rules.rockMergeDistance) return;
        recentBreaks.Add(new BreakMark { x = x, y = y, time = Time });
        if (recentBreaks.Count > RecentBreakLimit) recentBreaks.RemoveAt(0);
        if (waitingBreaks.Count < WaitingBreakLimit) waitingBreaks.Add(new BreakMark { x = x, y = y });
    }

    private void StepRocks()
    {
        ShedLooseCells();
        ShedCeiling();
        if (rocks.Count == 0) return;
        int kept = 0;
        for (int i = 0; i < rocks.Count; i++)
            if (StepRock(rocks[i])) rocks[kept++] = rocks[i];
        rocks.RemoveRange(kept, rocks.Count - kept);
    }

    private void ShedLooseCells()
    {
        if (looseCells.Count == 0) return;
        looseNext.Clear();
        for (int i = 0; i < looseCells.Count; i++)
        {
            LooseCell cell = looseCells[i];
            cell.time -= Tick;
            looseCells[i] = cell;
            if (cell.time > 0) looseNext.Add(cell);
        }
        for (int i = 0; i < looseCells.Count; i++)
        {
            LooseCell cell = looseCells[i];
            if (cell.time > 0 || Grid[cell.x, cell.y] != cell.code) continue;
            Grid.Detach(cell.x, cell.y);
            rocks.Add(new ChaseFallingRock { x = cell.x, y = cell.y, width = 1, height = 1, code = cell.code, ground = cell.y, startY = cell.y });
            Cue(new ChaseCue { kind = ChaseCueKind.PieceLoosened, x = cell.x + 0.5, y = cell.y + 0.5, code = cell.code });
            LoosenNeighbours(cell.x, cell.y, cell.code, cell.depth + 1, looseNext);
        }
        (looseCells, looseNext) = (looseNext, looseCells);
    }

    /// <summary>부서진 자리의 차례대로, 그 자리에서 Player 쪽으로 번지며 바위를 하나씩 떨어뜨린다.</summary>
    private void ShedCeiling()
    {
        if (nextRockTime > 0)
        {
            nextRockTime -= Tick;
            return;
        }
        if (waitingBreaks.Count == 0 || Phase != ChasePhase.Run) return;
        int falling = 0;
        foreach (var rock in rocks)
            if (rock.width > 1 && !rock.pile) falling++;
        if (falling >= Rules.rockMax) return;
        BreakMark mark = waitingBreaks[0];
        double x = mark.x + (Player.x >= mark.x ? 1 : -1) * Rules.rockPitch * mark.count;
        mark.count++;
        waitingBreaks[0] = mark;
        if (mark.count >= Rules.rockChain) waitingBreaks.RemoveAt(0);
        if (TryDropCeiling(x, mark.y)) nextRockTime = Pick(Rules.rockInterval);
    }

    /// <summary>특수 구간이 Player 근처 천장에서 바위 하나를 떨어뜨린다.</summary>
    internal bool TryDropCeiling(double x) => DropCeiling(x, Player.y, fromBreak: false);
    private bool TryDropCeiling(double x, double y) => DropCeiling(x, y, fromBreak: true);

    private bool DropCeiling(double centerX, double fromY, bool fromBreak)
    {
        int x = (int)DestroyerChaseMath.Clamp(DestroyerChaseMath.Round(centerX) - 1, 3, Grid.Width - 6);
        int start = DestroyerChaseMath.Floor(fromY), floor = start, ceiling = start + 1;
        bool Solid(int y) => Grid.Blocks(x, y) || Grid.Blocks(x + 1, y);
        // 오르는 동안에는 머리 위가 아니라 옆으로 떨어진다.
        if (fromBreak && (Solid(start) || (Climbing && Math.Abs(x + 1 - Player.x) < 2.6))) return false;
        while (floor > start - RockSearchDown && !Solid(floor - 1)) floor--;
        while (ceiling < floor + RockSearchUp && !Solid(ceiling)) ceiling++;
        if (ceiling - floor < Rules.rockRoom || !Solid(ceiling)) return false;
        foreach (var rock in rocks)
            if (!rock.IsPiece && Math.Abs(rock.x - x) < 2.2 && rock.time < 0.8) return false;
        DropRock(x, ceiling - RockSize, RockSize, RockSize, Rules.rockWarn, pile: false);
        return true;
    }

    private void DropRock(int x, int y, int width, int height, double delay, bool pile)
    {
        int ground = y - 1;
        for (; ground > y - DropSearch; ground--)
        {
            bool blocked = false;
            for (int i = x; i < x + width; i++) blocked |= Grid.Blocks(i, ground);
            if (blocked) break;
        }
        rocks.Add(new ChaseFallingRock { x = x, y = y, width = width, height = height, delay = delay, pile = pile, ground = ground + 1, startY = y });
        Cue(new ChaseCue { kind = ChaseCueKind.RockWarned, x = x, y = y, width = width, height = height, near = ground + 1, duration = delay, big = pile });
    }

    /// <summary>한 틱 떨어진다. 사라졌으면 false.</summary>
    private bool StepRock(ChaseFallingRock rock)
    {
        rock.time += Tick;
        if (rock.time < rock.delay) return true;
        rock.velocity = Math.Min(RockMaxSpeed, rock.velocity + RockGravity * Tick);
        double next = rock.y - rock.velocity * Tick;
        int left = DestroyerChaseMath.Floor(rock.x + 0.01), right = DestroyerChaseMath.Floor(rock.x + rock.width - 0.01), landing = -1;
        for (int j = (int)Math.Ceiling(rock.y) - 1; j >= DestroyerChaseMath.Floor(next) && landing < 0; j--)
            for (int i = left; i <= right; i++)
            {
                if (!Grid.Blocks(i, j)) continue;
                landing = j + 1;
                break;
            }
        bool landed = landing >= 0;
        double y = landed ? landing : next;

        if (rock.IsPiece)
        {
            if (landed) Cue(new ChaseCue { kind = ChaseCueKind.PieceCrumbled, x = rock.x + 0.5, y = y, code = rock.code });
            else rock.y = next;
            return !landed;
        }
        if (!rock.pile && HitsBoss(rock.x + rock.width / 2.0, y + rock.height / 2.0))
        {
            Shatter(rock, y);
            Jolt(0.18);
            return false;
        }
        if (rock.x < Player.x + RockPlayerHalf && rock.x + rock.width > Player.x - RockPlayerHalf
            && y < Player.y + RockPlayerHalf && y + rock.height > Player.y - RockPlayerHalf)
        {
            Hurt(Rules.rockDamage, ChaseHitCause.Rock);
            Shatter(rock, y);
            return false;
        }
        if (!landed)
        {
            rock.y = next;
            return true;
        }
        if (rock.pile)
        {
            Grid.SetRect(new ChaseRect((int)rock.x, landing, rock.width, rock.height), DestroyerChaseGrid.Rubble);
            Cue(new ChaseCue { kind = ChaseCueKind.RockPiled, x = rock.x, y = landing, width = rock.width, height = rock.height });
            Jolt(0.7);
        }
        else
        {
            Shatter(rock, y);
            Jolt(0.22);
        }
        return false;
    }

    private void Shatter(ChaseFallingRock rock, double y) =>
        Cue(new ChaseCue { kind = ChaseCueKind.RockShattered, x = rock.x, y = y, width = rock.width, height = rock.height });

    /// <summary>보스 등에 맞았는지.</summary>
    private bool HitsBoss(double x, double y)
    {
        if (Boss.hidden) return false;
        double reach = DestroyerChaseBoss.HeadReach * 0.7, angle = Boss.HeadAngle, radius = Rules.rockBossRadius;
        if (DestroyerChaseMath.SegmentDistance(x, y, Boss.x, Boss.y, Boss.x + Math.Cos(angle) * reach, Boss.y + Math.Sin(angle) * reach) < radius) return true;
        for (int i = 0; i + 1 < Boss.NodeCount; i++)
        {
            if (Boss.NodeLayers[i] != ChaseNodeLayer.Front || Boss.NodeLayers[i + 1] != ChaseNodeLayer.Front || Math.Abs(Boss.NodeX[i] - x) >= 4) continue;
            if (DestroyerChaseMath.SegmentDistance(x, y, Boss.NodeX[i], Boss.NodeY[i], Boss.NodeX[i + 1], Boss.NodeY[i + 1]) < radius) return true;
        }
        return false;
    }
}
