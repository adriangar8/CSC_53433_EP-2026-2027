using System;
using System.Collections.Generic;

/// <summary>
/// A* on a square grid with eight neighbours (global path planning, crowd simulation lecture part 6). Plain C#, so that
/// it can be tested outside Unity. A cell is its index <c>z * Size + x</c>.
/// </summary>
public sealed class GridPath
{
    public readonly int Size;
    readonly float[] best;
    readonly int[] from, seen, closed;
    readonly List<(float f, int cell)> open = new List<(float, int)>();
    int search;

    public GridPath(int size)
    {
        Size = size;
        best = new float[size * size];
        from = new int[size * size];
        seen = new int[size * size];
        closed = new int[size * size];
    }

    /// <summary>The cells from <paramref name="start"/> (not included) to <paramref name="goal"/>. When the goal cannot
    /// be reached, to the reachable cell closest to it.</summary>
    /// <param name="passable">Whether a cell may be entered.</param>
    /// <param name="price">Cost factor of a cell, at least 1 (higher = avoided when there is another way).</param>
    /// <returns>True when the path ends on the goal.</returns>
    public bool Find(int start, int goal, Func<int, bool> passable, Func<int, float> price, List<int> path, int limit = 6000)
    {
        path.Clear();
        search++;
        open.Clear();
        best[start] = 0f;
        seen[start] = search;
        from[start] = -1;
        Push(Guess(start, goal), start);
        int nearest = start;
        float nearestGuess = Guess(start, goal);
        while (open.Count > 0 && limit-- > 0)
        {
            int c = Pop();
            if (closed[c] == search) continue;
            closed[c] = search;
            float g = Guess(c, goal);
            if (g < nearestGuess) { nearestGuess = g; nearest = c; }
            if (c == goal) break;
            int x = c % Size, z = c / Size;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, nz = z + dz;
                    if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= Size || nz >= Size) continue;
                    int n = nz * Size + nx;
                    if (closed[n] == search || !passable(n)) continue;
                    // No squeezing diagonally past a corner.
                    if (dx != 0 && dz != 0 && (!passable(z * Size + nx) || !passable(nz * Size + x))) continue;
                    float cost = best[c] + (dx != 0 && dz != 0 ? 1.41421f : 1f) * price(n);
                    if (seen[n] == search && cost >= best[n]) continue;
                    seen[n] = search;
                    best[n] = cost;
                    from[n] = c;
                    Push(cost + Guess(n, goal), n);
                }
        }
        bool reached = closed[goal] == search;
        for (int c = reached ? goal : nearest; c != start && c >= 0; c = from[c]) path.Add(c);
        path.Reverse();
        return reached;
    }

    /// <summary>Whether every cell on the straight line between two cells may be entered.</summary>
    public bool Sees(int a, int b, Func<int, bool> passable)
    {
        float x = a % Size, z = a / Size, dx = b % Size - x, dz = b / Size - z;
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dz)) * 2f);
        for (int i = 1; i <= steps; i++)
        {
            int cx = (int)Math.Round(x + dx * i / steps), cz = (int)Math.Round(z + dz * i / steps);
            if (!passable(cz * Size + cx)) return false;
        }
        return true;
    }

    float Guess(int a, int b)
    {
        int dx = Math.Abs(a % Size - b % Size), dz = Math.Abs(a / Size - b / Size);
        return Math.Max(dx, dz) + 0.41421f * Math.Min(dx, dz);
    }

    void Push(float f, int cell)
    {
        open.Add((f, cell));
        for (int i = open.Count - 1; i > 0;)
        {
            int up = (i - 1) / 2;
            if (open[up].f <= open[i].f) break;
            (open[up], open[i]) = (open[i], open[up]);
            i = up;
        }
    }

    int Pop()
    {
        int top = open[0].cell;
        open[0] = open[open.Count - 1];
        open.RemoveAt(open.Count - 1);
        for (int i = 0; ;)
        {
            int l = 2 * i + 1, r = l + 1, m = i;
            if (l < open.Count && open[l].f < open[m].f) m = l;
            if (r < open.Count && open[r].f < open[m].f) m = r;
            if (m == i) return top;
            (open[m], open[i]) = (open[i], open[m]);
            i = m;
        }
    }
}
