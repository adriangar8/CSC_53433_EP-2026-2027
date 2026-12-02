using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A heightmap as the wall code sees it: heights in metres above the terrain's base, at grid nodes.</summary>
public interface IWallHeightGrid
{
    int ResolutionX { get; }
    int ResolutionZ { get; }
    /// <summary>Distance between two nodes, in metres.</summary>
    float CellX { get; }
    float CellZ { get; }
    /// <summary>World position of node (0, 0) at height 0.</summary>
    Vector3 Origin { get; }
    /// <summary>Largest height the terrain can store.</summary>
    float MaxHeight { get; }
    /// <summary>Indices must be inside the grid.</summary>
    float Get(int x, int z);
    void Set(int x, int z, float height);
    /// <summary>Publishes the changes (e.g. to the Terrain).</summary>
    void Apply();
}

/// <summary>A heightmap in a plain array, for tests and offline use. Out of range indices throw.</summary>
public sealed class WallArrayGrid : IWallHeightGrid
{
    readonly float[] heights;
    public int ResolutionX { get; }
    public int ResolutionZ { get; }
    public float CellX { get; }
    public float CellZ { get; }
    public Vector3 Origin { get; }
    public float MaxHeight { get; }

    public WallArrayGrid(int resolutionX, int resolutionZ, float cellX, float cellZ, Vector3 origin, float maxHeight)
    {
        ResolutionX = resolutionX;
        ResolutionZ = resolutionZ;
        CellX = cellX;
        CellZ = cellZ;
        Origin = origin;
        MaxHeight = maxHeight;
        heights = new float[resolutionX * resolutionZ];
    }

    int Index(int x, int z)
    {
        if (x < 0 || z < 0 || x >= ResolutionX || z >= ResolutionZ)
            throw new ArgumentOutOfRangeException(nameof(x), "node (" + x + ", " + z + ") is outside the grid");
        return z * ResolutionX + x;
    }

    public float Get(int x, int z) => heights[Index(x, z)];
    public void Set(int x, int z, float height) => heights[Index(x, z)] = height;
    public void Apply() { }

    /// <summary>Sets every node from its world (x, z).</summary>
    public void Fill(Func<float, float, float> height)
    {
        for (int z = 0; z < ResolutionZ; z++)
            for (int x = 0; x < ResolutionX; x++) Set(x, z, height(Origin.x + x * CellX, Origin.z + z * CellZ));
    }

    public WallArrayGrid Copy()
    {
        var c = new WallArrayGrid(ResolutionX, ResolutionZ, CellX, CellZ, Origin, MaxHeight);
        Array.Copy(heights, c.heights, heights.Length);
        return c;
    }

    public float MaxDifference(WallArrayGrid other)
    {
        float max = 0f;
        for (int i = 0; i < heights.Length; i++) max = Mathf.Max(max, Mathf.Abs(heights[i] - other.heights[i]));
        return max;
    }
}

public static class WallGridUtil
{
    /// <summary>World ground height at a world (x, z), bilinear; points outside use the nearest edge.</summary>
    public static float Sample(IWallHeightGrid g, Vector2 p)
    {
        float fx = Mathf.Clamp((p.x - g.Origin.x) / g.CellX, 0f, g.ResolutionX - 1);
        float fz = Mathf.Clamp((p.y - g.Origin.z) / g.CellZ, 0f, g.ResolutionZ - 1);
        int x = Mathf.Min((int)fx, g.ResolutionX - 2), z = Mathf.Min((int)fz, g.ResolutionZ - 2);
        float u = fx - x, v = fz - z;
        float a = Mathf.Lerp(g.Get(x, z), g.Get(x + 1, z), u);
        float b = Mathf.Lerp(g.Get(x, z + 1), g.Get(x + 1, z + 1), u);
        return g.Origin.y + Mathf.Lerp(a, b, v);
    }

    /// <summary>Ground slope in degrees, from central differences.</summary>
    public static float Steepness(IWallHeightGrid g, Vector2 p)
    {
        float dx = Mathf.Max(g.CellX, 0.25f) * 0.5f, dz = Mathf.Max(g.CellZ, 0.25f) * 0.5f;
        float sx = (Sample(g, p + new Vector2(dx, 0f)) - Sample(g, p - new Vector2(dx, 0f))) / (2f * dx);
        float sz = (Sample(g, p + new Vector2(0f, dz)) - Sample(g, p - new Vector2(0f, dz))) / (2f * dz);
        return Mathf.Atan(Mathf.Sqrt(sx * sx + sz * sz)) * Mathf.Rad2Deg;
    }
}

/// <summary>The heights a wall changed, so that it can be undone.</summary>
[Serializable]
public class WallTerrainPatch
{
    public int resolutionX, resolutionZ;
    /// <summary>Node indices z * resolutionX + x.</summary>
    public int[] cells = new int[0];
    public float[] before = new float[0];
    public float[] after = new float[0];
}

/// <summary>
/// Terrain under and around a wall: a level foundation band, an optional dry moat outside and rampart inside,
/// both interrupted by a causeway at each gate. Nothing under water is touched.
/// </summary>
public static class WallEarthworks
{
    const float ProfileStep = 0.5f;

    /// <summary>
    /// Cross section of a bank or ditch at lateral distance v from its axis, between 0 and 1:
    /// 1 on the flat part |v| &lt;= b, then (1 + cos(pi (|v| - b) / w)) / 2, and 0 beyond b + w.
    /// </summary>
    public static float CrossSection(float v, float halfFlat, float bank)
    {
        float x = Mathf.Abs(v) - halfFlat;
        if (x <= 0f) return 1f;
        if (x >= bank) return 0f;
        return 0.5f * (1f + Mathf.Cos(Mathf.PI * x / bank));
    }

    /// <summary>Distance from the wall line to the axis of the moat.</summary>
    public static float MoatCentre(WallSettings s) => s.HalfBase + s.moatBerm + s.moatBankWidth + s.moatBottomWidth * 0.5f;

    /// <summary>Steepest slope of a bank of the given height and width, in degrees: atan(pi h / (2 w)).</summary>
    public static float BankSlope(float height, float width) => Mathf.Atan(Mathf.PI * height / (2f * width)) * Mathf.Rad2Deg;

    public static WallTerrainPatch Shape(IWallHeightGrid grid, WallLine line, WallSettings s, List<string> warnings)
    {
        var patch = new WallTerrainPatch { resolutionX = grid.ResolutionX, resolutionZ = grid.ResolutionZ };
        var path = line.ToPolyline();
        if (path.SegmentCount == 0) return patch;
        if (s.moat && BankSlope(s.moatDepth, s.moatBankWidth) > s.maxWalkableSteepness)
            warnings.Add("The moat banks are steeper than the walkable slope (" + BankSlope(s.moatDepth, s.moatBankWidth).ToString("0") + " degrees).");
        if (s.rampart && BankSlope(s.rampartHeight, s.rampartBankWidth) > s.maxWalkableSteepness)
            warnings.Add("The rampart bank is steeper than the walkable slope (" + BankSlope(s.rampartHeight, s.rampartBankWidth).ToString("0") + " degrees).");

        // Height profile along the line, from the untouched ground.
        int count = Mathf.Max(2, Mathf.CeilToInt(path.Length / ProfileStep) + 1);
        float step = path.Length / (path.Closed ? count : count - 1);
        var raw = new float[count];
        var dry = new bool[count];
        for (int i = 0; i < count; i++)
        {
            raw[i] = WallGridUtil.Sample(grid, path.PointAt(i * step));
            dry[i] = s.waterMode != WallWaterMode.Skip || raw[i] >= s.waterLevel;
        }
        var level = new float[count];
        var dryness = new float[count];
        int window = Mathf.Max(1, Mathf.RoundToInt(4f / step)), near = Mathf.Max(1, Mathf.RoundToInt(2f / step));
        for (int i = 0; i < count; i++)
        {
            float sum = 0f;
            int n = 0, nearDry = 0, nearAll = 0;
            for (int k = -window; k <= window; k++)
            {
                int j = i + k;
                if (path.Closed) j = ((j % count) + count) % count;
                else if (j < 0 || j >= count) continue;
                if (Mathf.Abs(k) <= near) { nearAll++; if (dry[j]) nearDry++; }
                if (!dry[j]) continue;
                sum += raw[j];
                n++;
            }
            level[i] = n > 0 ? sum / n : raw[i];
            dryness[i] = nearAll > 0 ? nearDry / (float)nearAll : 1f;
        }
        // Gates stand on one level.
        foreach (var gate in line.gates)
        {
            float at = path.Project(gate.centre, out _);
            float gateLevel = WallGridUtil.Sample(grid, gate.centre);
            for (int i = 0; i < count; i++)
            {
                float d = Mathf.Abs(i * step - at);
                if (path.Closed) d = Mathf.Min(d, path.Length - d);
                float w = 1f - WallMath.Smooth((d - gate.ChordHalf) / 4f);
                level[i] = Mathf.Lerp(level[i], gateLevel, w);
            }
        }

        float flat = s.foundationHalfWidth, blend = s.foundationBlend;
        float reach = flat + blend;
        if (s.moat) reach = Mathf.Max(reach, MoatCentre(s) + s.moatBottomWidth * 0.5f + s.moatBankWidth);
        if (s.rampart) reach = Mathf.Max(reach, s.HalfBase + s.rampartTopWidth + s.rampartBankWidth);
        reach += 0.5f;

        // Node rectangle around the line, clipped to the terrain.
        Vector2 min = path.Points[0], max = path.Points[0];
        foreach (var p in path.Points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        int x0 = Node(min.x - reach - grid.Origin.x, grid.CellX, grid.ResolutionX, false);
        int x1 = Node(max.x + reach - grid.Origin.x, grid.CellX, grid.ResolutionX, true);
        int z0 = Node(min.y - reach - grid.Origin.z, grid.CellZ, grid.ResolutionZ, false);
        int z1 = Node(max.y + reach - grid.Origin.z, grid.CellZ, grid.ResolutionZ, true);
        if (x1 < x0 || z1 < z0) return patch;
        int width = x1 - x0 + 1, height = z1 - z0 + 1;
        var distance = new float[width * height];
        var along = new float[width * height];
        var side = new float[width * height];
        var overshoot = new float[width * height];
        for (int i = 0; i < distance.Length; i++) distance[i] = float.MaxValue;

        int segments = path.SegmentCount;
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = path.Start(i), b = path.End(i), d = path.SegmentDirection(i);
            int sx0 = Mathf.Max(x0, Node(Mathf.Min(a.x, b.x) - reach - grid.Origin.x, grid.CellX, grid.ResolutionX, false));
            int sx1 = Mathf.Min(x1, Node(Mathf.Max(a.x, b.x) + reach - grid.Origin.x, grid.CellX, grid.ResolutionX, true));
            int sz0 = Mathf.Max(z0, Node(Mathf.Min(a.y, b.y) - reach - grid.Origin.z, grid.CellZ, grid.ResolutionZ, false));
            int sz1 = Mathf.Min(z1, Node(Mathf.Max(a.y, b.y) + reach - grid.Origin.z, grid.CellZ, grid.ResolutionZ, true));
            for (int z = sz0; z <= sz1; z++)
                for (int x = sx0; x <= sx1; x++)
                {
                    var p = new Vector2(grid.Origin.x + x * grid.CellX, grid.Origin.z + z * grid.CellZ);
                    float dist = WallMath.DistanceToSegment(p, a, b, out float t);
                    int c = (z - z0) * width + (x - x0);
                    if (dist >= distance[c]) continue;
                    distance[c] = dist;
                    along[c] = path.SegmentStartS(i) + t * path.SegmentLength(i);
                    // Which side, and how far past the end of an open wall.
                    Vector2 normal = WallMath.Outward(d);
                    if (t <= 0f && (path.Closed || i > 0)) normal += WallMath.Outward(path.SegmentDirection((i + segments - 1) % segments));
                    if (t >= 1f && (path.Closed || i < segments - 1)) normal += WallMath.Outward(path.SegmentDirection((i + 1) % segments));
                    side[c] = Vector2.Dot(p - (a + (b - a) * t), normal) >= 0f ? 1f : -1f;
                    overshoot[c] = 0f;
                    if (!path.Closed && i == 0) overshoot[c] = Mathf.Max(overshoot[c], -Vector2.Dot(p - a, d));
                    if (!path.Closed && i == segments - 1) overshoot[c] = Mathf.Max(overshoot[c], Vector2.Dot(p - b, d));
                }
        }

        bool tooLow = false;
        var cells = new List<int>();
        var before = new List<float>();
        var after = new List<float>();
        float causeway = Mathf.Max(2f, 2.7f * Mathf.Max(s.moat ? s.moatDepth : 0f, s.rampart ? s.rampartHeight : 0f));
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = (z - z0) * width + (x - x0);
                float d = distance[c];
                if (d > reach) continue;
                float old = grid.Get(x, z);
                float world = grid.Origin.y + old;
                if (s.waterMode == WallWaterMode.Skip && world < s.waterLevel) continue;
                var p = new Vector2(grid.Origin.x + x * grid.CellX, grid.Origin.z + z * grid.CellZ);
                float u = d * (path.Closed ? (WallMath.PointInPolygon(p, path.Points) ? -1f : 1f) : side[c]);

                float f = along[c] / step;
                int i0 = Mathf.Clamp((int)f, 0, count - 1);
                int i1 = path.Closed ? (i0 + 1) % count : Mathf.Min(i0 + 1, count - 1);
                float target = Mathf.Lerp(level[i0], level[i1], f - i0);
                float dryHere = Mathf.Lerp(dryness[i0], dryness[i1], f - i0);
                float weight = 1f - WallMath.Smooth((d - flat) / blend);
                float result = world + s.foundationStrength * weight * dryHere * (target - world);

                float delta = 0f;
                if (s.moat) delta -= s.moatDepth * CrossSection(u - MoatCentre(s), s.moatBottomWidth * 0.5f, s.moatBankWidth);
                if (s.rampart)
                    delta += s.rampartHeight * CrossSection(u + s.HalfBase + s.rampartTopWidth * 0.5f, s.rampartTopWidth * 0.5f, s.rampartBankWidth)
                             * (1f - WallMath.Smooth((u + s.HalfBase) / (2f * s.HalfBase)));
                if (delta != 0f)
                {
                    delta *= 1f - WallMath.Smooth(overshoot[c] / 4f);
                    delta *= dryHere;
                    foreach (var gate in line.gates)
                    {
                        Vector2 rel = p - gate.centre;
                        float lateral = Mathf.Abs(Vector2.Dot(rel, gate.tangent)), through = Mathf.Abs(Vector2.Dot(rel, gate.outward));
                        float corridor = 1f - WallMath.Smooth((through - reach - 1f) / 3f);
                        float keep = WallMath.Smooth((lateral - gate.width * 0.5f - 0.5f) / causeway);
                        delta *= 1f - corridor * (1f - keep);
                    }
                    result += delta;
                }

                // Earthworks never create new water.
                if (world >= s.waterLevel && result < world) result = Mathf.Max(result, Mathf.Min(world, s.waterLevel + s.waterMargin));
                tooLow |= result - grid.Origin.y < -0.05f;
                float updated = Mathf.Clamp(result - grid.Origin.y, 0f, grid.MaxHeight);
                if (Mathf.Abs(updated - old) <= 1e-4f) continue;
                grid.Set(x, z, updated);
                cells.Add(z * grid.ResolutionX + x);
                before.Add(old);
                after.Add(updated);
            }
        if (tooLow) warnings.Add("The ground is too close to the terrain's minimum height to dig the full moat: raise the terrain first.");
        patch.cells = cells.ToArray();
        patch.before = before.ToArray();
        patch.after = after.ToArray();
        grid.Apply();
        return patch;
    }

    static int Node(float metres, float cell, int resolution, bool roundUp)
    {
        float f = metres / cell;
        int i = roundUp ? Mathf.CeilToInt(f) : Mathf.FloorToInt(f);
        // One past the edge keeps an off-terrain rectangle empty.
        return roundUp ? Mathf.Clamp(i, -1, resolution - 1) : Mathf.Clamp(i, 0, resolution);
    }

    /// <summary>
    /// Puts back the old heights wherever nothing else changed them since. Returns the number of nodes restored,
    /// or -1 when the patch belongs to a terrain of another resolution.
    /// </summary>
    public static int Restore(IWallHeightGrid grid, WallTerrainPatch patch)
    {
        if (patch == null || patch.cells.Length == 0) return 0;
        if (patch.resolutionX != grid.ResolutionX || patch.resolutionZ != grid.ResolutionZ) return -1;
        // A Unity heightmap stores 16 bits per node.
        float tolerance = Mathf.Max(0.002f, grid.MaxHeight / 12000f);
        int restored = 0;
        for (int i = patch.cells.Length - 1; i >= 0; i--)
        {
            int x = patch.cells[i] % grid.ResolutionX, z = patch.cells[i] / grid.ResolutionX;
            if (Mathf.Abs(grid.Get(x, z) - patch.after[i]) > tolerance) continue;
            grid.Set(x, z, patch.before[i]);
            restored++;
        }
        grid.Apply();
        return restored;
    }
}

/// <summary>
/// The check the simulation will make: on a 1 m grid of walkable cells (dry, not too steep, not in a wall),
/// how much of a town's inside can be reached from outside it.
/// </summary>
public static class WallReachability
{
    public static float Share(IWallHeightGrid grid, WallLine line, WallFootprint footprint, WallSettings s)
    {
        if (!line.closed) return 1f;
        int sizeX = Mathf.FloorToInt((grid.ResolutionX - 1) * grid.CellX + 0.01f);
        int sizeZ = Mathf.FloorToInt((grid.ResolutionZ - 1) * grid.CellZ + 0.01f);
        Vector2 min = line.points[0], max = line.points[0];
        foreach (var p in line.points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        const float margin = 12f;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(min.x - margin - grid.Origin.x)), x1 = Mathf.Min(sizeX - 1, Mathf.CeilToInt(max.x + margin - grid.Origin.x));
        int z0 = Mathf.Max(0, Mathf.FloorToInt(min.y - margin - grid.Origin.z)), z1 = Mathf.Min(sizeZ - 1, Mathf.CeilToInt(max.y + margin - grid.Origin.z));
        if (x1 < x0 || z1 < z0) return 0f;
        int width = x1 - x0 + 1, height = z1 - z0 + 1;
        var walkable = new bool[width * height];
        var inside = new bool[width * height];
        var seen = new bool[width * height];
        var queue = new Queue<int>();
        int insideTotal = 0;
        for (int z = 0; z < height; z++)
            for (int x = 0; x < width; x++)
            {
                var p = new Vector2(grid.Origin.x + x0 + x + 0.5f, grid.Origin.z + z0 + z + 0.5f);
                int c = z * width + x;
                inside[c] = WallMath.PointInPolygon(p, line.points);
                walkable[c] = WallGridUtil.Sample(grid, p) > s.waterLevel && WallGridUtil.Steepness(grid, p) <= s.maxWalkableSteepness
                              && !footprint.Blocks(p, s.agentRadius);
                if (!walkable[c]) continue;
                if (inside[c]) insideTotal++;
                else if (x == 0 || z == 0 || x == width - 1 || z == height - 1) { seen[c] = true; queue.Enqueue(c); }
            }
        int reached = 0;
        while (queue.Count > 0)
        {
            int c = queue.Dequeue(), x = c % width, z = c / width;
            if (inside[c]) reached++;
            if (x > 0) Visit(c - 1);
            if (x < width - 1) Visit(c + 1);
            if (z > 0) Visit(c - width);
            if (z < height - 1) Visit(c + width);
        }
        void Visit(int c)
        {
            if (seen[c] || !walkable[c]) return;
            seen[c] = true;
            queue.Enqueue(c);
        }
        return insideTotal == 0 ? 0f : reached / (float)insideTotal;
    }
}
