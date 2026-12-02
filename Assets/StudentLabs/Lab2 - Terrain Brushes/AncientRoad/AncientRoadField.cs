using System.Collections.Generic;
using UnityEngine;

// Where a grid sample lies relative to the road
public struct AncientRoadSample
{
    public float distance;       // to the centreline
    public float u;              // signed lateral offset (negative = left of the drawing direction)
    public float beyond;         // how far past a road end / bridge abutment, along the road
    public float design;         // road height there
    public float halfWidth;      // carriageway half width on that side
    public float rutOffset;
    public float ditchScale;
}

// For every sample of a grid near the road: the nearest centreline segment. Works for any grid
// (heightmap, alphamap, detail map). Sample (x, z) lies at ((x + shift) cellX, (z + shift) cellZ).
// Only a window around the road is stored, and each segment only visits the samples within "reach".
public class AncientRoadField
{
    public readonly int X0, Z0, CountX, CountZ;
    readonly AncientRoadPlan plan;
    readonly float cellX, cellZ, shift;
    readonly float[] squared;
    readonly int[] segment;

    // includeBridges: false = bridge segments are ignored (nothing is built under a bridge)
    public AncientRoadField(AncientRoadPlan plan, int resX, int resZ, float cellX, float cellZ, float shift,
                            float reach, bool includeBridges)
    {
        this.plan = plan;
        this.cellX = cellX;
        this.cellZ = cellZ;
        this.shift = shift;
        Vector2 min = plan.Points[0], max = plan.Points[0];
        foreach (var p in plan.Points)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        X0 = Index(min.x - reach, cellX, resX, false);
        Z0 = Index(min.y - reach, cellZ, resZ, false);
        CountX = Mathf.Max(0, Index(max.x + reach, cellX, resX, true) - X0 + 1);
        CountZ = Mathf.Max(0, Index(max.y + reach, cellZ, resZ, true) - Z0 + 1);
        squared = new float[CountX * CountZ];
        segment = new int[CountX * CountZ];
        for (int i = 0; i < segment.Length; i++)
        {
            squared[i] = reach * reach;
            segment[i] = -1;
        }

        for (int i = 0; i + 1 < plan.Points.Length; i++)
        {
            if (!includeBridges && plan.IsBridgeSegment(i))
                continue;
            Vector2 a = plan.Points[i], b = plan.Points[i + 1];
            Vector2 ab = b - a;
            float length2 = ab.sqrMagnitude;
            int xa = Mathf.Max(X0, Index(Mathf.Min(a.x, b.x) - reach, cellX, resX, false));
            int xb = Mathf.Min(X0 + CountX - 1, Index(Mathf.Max(a.x, b.x) + reach, cellX, resX, true));
            int za = Mathf.Max(Z0, Index(Mathf.Min(a.y, b.y) - reach, cellZ, resZ, false));
            int zb = Mathf.Min(Z0 + CountZ - 1, Index(Mathf.Max(a.y, b.y) + reach, cellZ, resZ, true));
            for (int z = za; z <= zb; z++)
            {
                float pz = (z + shift) * cellZ - a.y;
                for (int x = xa; x <= xb; x++)
                {
                    float px = (x + shift) * cellX - a.x;
                    float t = length2 > 1e-8f ? Mathf.Clamp01((px * ab.x + pz * ab.y) / length2) : 0;
                    float dx = px - ab.x * t, dz = pz - ab.y * t;
                    float d = dx * dx + dz * dz;
                    int k = (z - Z0) * CountX + (x - X0);
                    if (d < squared[k])
                    {
                        squared[k] = d;
                        segment[k] = i;
                    }
                }
            }
        }
    }

    int Index(float position, float cell, int resolution, bool up)
    {
        float g = position / cell - shift;
        int i = up ? Mathf.CeilToInt(g) : Mathf.FloorToInt(g);
        return Mathf.Clamp(i, 0, resolution - 1);
    }

    // x, z: indices in the full grid
    public bool TryGet(int x, int z, out AncientRoadSample sample)
    {
        sample = default;
        int lx = x - X0, lz = z - Z0;
        if (lx < 0 || lz < 0 || lx >= CountX || lz >= CountZ)
            return false;
        int k = lz * CountX + lx;
        int i = segment[k];
        if (i < 0)
            return false;

        Vector2 p = new Vector2((x + shift) * cellX, (z + shift) * cellZ);
        Vector2 a = plan.Points[i], b = plan.Points[i + 1];
        Vector2 ab = b - a;
        float length = ab.magnitude;
        Vector2 dir = length > 1e-5f ? ab / length : Vector2.right;
        float along = Vector2.Dot(p - a, dir);
        float t = length > 1e-5f ? Mathf.Clamp01(along / length) : 0;
        float cross = dir.x * (p.y - a.y) - dir.y * (p.x - a.x);   // positive = left
        sample.distance = Mathf.Sqrt(squared[k]);

        // Past the end of the road, or past a bridge abutment?
        bool startOfRun = i == 0 || plan.IsBridgeSegment(i - 1) != plan.IsBridgeSegment(i);
        bool endOfRun = i + 2 >= plan.Points.Length || plan.IsBridgeSegment(i + 1) != plan.IsBridgeSegment(i);
        if (along < 0 && startOfRun)
            sample.beyond = -along;
        else if (along > length && endOfRun)
            sample.beyond = along - length;

        float lateral = sample.beyond > 0 ? Mathf.Abs(cross) : sample.distance;
        sample.u = cross > 0 ? -lateral : lateral;
        sample.design = Mathf.Lerp(plan.Design[i], plan.Design[i + 1], t);
        float[] half = sample.u < 0 ? plan.HalfLeft : plan.HalfRight;
        sample.halfWidth = Mathf.Lerp(half[i], half[i + 1], t);
        sample.rutOffset = Mathf.Lerp(plan.RutOffset[i], plan.RutOffset[i + 1], t);
        sample.ditchScale = Mathf.Lerp(plan.DitchScale[i], plan.DitchScale[i + 1], t);
        return true;
    }

    // The banks of the cuttings and embankments, for every sample of the window:
    //   low  = max over all road points of (level - slope * d)      the ground is filled up to this
    //   high = min over all road points of (level + slope * d)      and cut down to this
    // with d the distance beyond the formation edge (formation half width = carriageway + "extra") and
    // level = design - "drop". Taking all points, not only the nearest, keeps both surfaces continuous
    // (never steeper than "slope") on the inside of bends, where the nearest point jumps.
    public void Banks(float extra, float drop, float slope, float maxDistance, out float[] low, out float[] high)
    {
        low = new float[CountX * CountZ];
        high = new float[CountX * CountZ];
        for (int k = 0; k < low.Length; k++)
        {
            low[k] = float.NegativeInfinity;
            high[k] = float.PositiveInfinity;
        }
        for (int i = 0; i + 1 < plan.Points.Length; i++)
        {
            if (plan.IsBridgeSegment(i))
                continue;
            Vector2 a = plan.Points[i], b = plan.Points[i + 1];
            Vector2 ab = b - a;
            float length = ab.magnitude;
            if (length < 1e-5f)
                continue;
            Vector2 dir = ab / length;
            bool startOfRun = i == 0 || plan.IsBridgeSegment(i - 1);
            bool endOfRun = i + 2 >= plan.Points.Length || plan.IsBridgeSegment(i + 1);
            float reach = Mathf.Max(Mathf.Max(plan.HalfLeft[i], plan.HalfLeft[i + 1]),
                                    Mathf.Max(plan.HalfRight[i], plan.HalfRight[i + 1])) + extra + maxDistance;
            int xa = Mathf.Max(X0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach) / cellX - shift));
            int xb = Mathf.Min(X0 + CountX - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach) / cellX - shift));
            int za = Mathf.Max(Z0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach) / cellZ - shift));
            int zb = Mathf.Min(Z0 + CountZ - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach) / cellZ - shift));
            for (int z = za; z <= zb; z++)
            {
                float pz = (z + shift) * cellZ - a.y;
                for (int x = xa; x <= xb; x++)
                {
                    float px = (x + shift) * cellX - a.x;
                    float along = px * dir.x + pz * dir.y;
                    float cross = dir.x * pz - dir.y * px;
                    float t = Mathf.Clamp01(along / length);
                    float half = cross > 0 ? Mathf.Lerp(plan.HalfLeft[i], plan.HalfLeft[i + 1], t)
                                           : Mathf.Lerp(plan.HalfRight[i], plan.HalfRight[i + 1], t);
                    float beyond = along < 0 && startOfRun ? -along : (along > length && endOfRun ? along - length : 0);
                    float d;
                    if (beyond > 0)
                    {
                        float side = Mathf.Max(0, Mathf.Abs(cross) - half - extra);
                        d = Mathf.Sqrt(side * side + beyond * beyond);
                    }
                    else
                    {
                        float ex = px - ab.x * t, ez = pz - ab.y * t;
                        d = Mathf.Max(0, Mathf.Sqrt(ex * ex + ez * ez) - half - extra);
                    }
                    if (d >= maxDistance)
                        continue;
                    float level = Mathf.Lerp(plan.Design[i], plan.Design[i + 1], t) - drop;
                    int k = (z - Z0) * CountX + (x - X0);
                    low[k] = Mathf.Max(low[k], level - slope * d);
                    high[k] = Mathf.Min(high[k], level + slope * d);
                }
            }
        }
    }

    // How strongly each sample of this window belongs to an older road's carriageway (1) or not (0).
    // Used so that a new road's ditches and banks do not trench an older road at junctions.
    public float[] Protection(IList<AncientRoadRecord> existing)
    {
        var result = new float[CountX * CountZ];
        if (existing == null)
            return result;
        const float fade = 0.8f;
        foreach (var road in existing)
        {
            for (int i = 0; i + 1 < road.points.Length; i++)
            {
                if (road.IsBridgeSegment(i))
                    continue;
                var a = new Vector2(road.points[i].x, road.points[i].z);
                var b = new Vector2(road.points[i + 1].x, road.points[i + 1].z);
                float half = Mathf.Max(road.halfWidths[i], road.halfWidths[i + 1]);
                float reach = half + fade;
                Vector2 ab = b - a;
                float length2 = ab.sqrMagnitude;
                int xa = Mathf.Max(X0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach) / cellX - shift));
                int xb = Mathf.Min(X0 + CountX - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach) / cellX - shift));
                int za = Mathf.Max(Z0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach) / cellZ - shift));
                int zb = Mathf.Min(Z0 + CountZ - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach) / cellZ - shift));
                for (int z = za; z <= zb; z++)
                {
                    for (int x = xa; x <= xb; x++)
                    {
                        var p = new Vector2((x + shift) * cellX, (z + shift) * cellZ);
                        float t = length2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length2) : 0;
                        float d = (p - a - ab * t).magnitude;
                        float value = 1 - AncientRoadMath.SmoothStep(half, reach, d);
                        int k = (z - Z0) * CountX + (x - X0);
                        result[k] = Mathf.Max(result[k], value);
                    }
                }
            }
        }
        return result;
    }
}
