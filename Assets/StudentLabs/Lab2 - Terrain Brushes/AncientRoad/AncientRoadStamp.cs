using System.Collections.Generic;
using UnityEngine;

public class AncientRoadHeightResult
{
    public float[,] Heights;                          // new heightfield in metres, [z, x]
    public List<int> Changed = new List<int>();       // indices z * ResX + x of the modified samples
    public float CutVolume, FillVolume;               // cubic metres
    public float MaxCut, MaxFill;                     // metres
    public float MaxCarriagewaySlope;                 // degrees
    public int SteepCells;                            // carriageway samples steeper than 35 degrees
    public int Clipped;                               // samples limited by the terrain's height range
    public int TruncatedBanks;                        // banks cut short by Max Batter Width
}

// Writes a planned road into a heightfield.
//
// Within the formation (carriageway, shoulders, ditches) the height is
//     design + cross-section(u) + paving relief + potholes + roughness.
// Outside it, the ground g is clamped between two banks of slope k = tan(batter angle),
//     max over the road of (z_edge - k d)  <=  height  <=  min over the road of (z_edge + k d),
// where d is the distance beyond the formation edge,
// so cuttings and embankments reach exactly as far as the terrain requires and are never steeper than
// the batter angle (unless the ground already was). Finally the formation is relaxed until no step
// between neighbouring samples exceeds the walkable slope. Ground under water is never modified, and
// dry ground is never lowered into the water.
public static class AncientRoadStamp
{
    const float WalkLimit = 35f;     // the simulation's limit (TerrainGround)

    // Does not modify "grid"
    public static AncientRoadHeightResult Apply(AncientRoadPlan plan, AncientRoadGrid grid, IList<AncientRoadRecord> existing)
    {
        var s = plan.Settings;
        var result = new AncientRoadHeightResult { Heights = (float[,])grid.H.Clone() };
        var h = result.Heights;
        int resX = grid.ResX, resZ = grid.ResZ;
        float cell = grid.Cell;

        // The ditch may be widened on coarse grids, so take the reach from the widened shape
        float widestDitch = AncientRoadCrossSection.Create(s, cell, 1f, 1f, 0f).ditchWidth;
        float reach = plan.MaxFormationHalfWidth - s.ditchWidth + widestDitch + s.maxBatterWidth + cell;
        var field = new AncientRoadField(plan, resX, resZ, grid.CellX, grid.CellZ, 0, reach, false);
        var protection = field.Protection(existing);

        var formation = new bool[field.CountX * field.CountZ];
        var carriageway = new bool[formation.Length];
        var movable = new bool[resX * resZ];
        float bankSlope = Mathf.Tan(s.batterAngle * Mathf.Deg2Rad);
        field.Banks(s.shoulderWidth + widestDitch, s.shoulderSlope * s.shoulderWidth, bankSlope, s.maxBatterWidth,
                    out float[] low, out float[] high);

        for (int z = field.Z0; z < field.Z0 + field.CountZ; z++)
        {
            for (int x = field.X0; x < field.X0 + field.CountX; x++)
            {
                if (!field.TryGet(x, z, out var p))
                    continue;
                float g = grid.H[z, x];
                if (s.useWaterLevel && g < s.waterLevel)
                    continue;   // river bed
                float wx = x * grid.CellX, wz = z * grid.CellZ;

                int k = (z - field.Z0) * field.CountX + (x - field.X0);

                var section = AncientRoadCrossSection.Create(s, cell, p.halfWidth, p.ditchScale, p.rutOffset);
                float edge = section.FormationHalfWidth;
                float a = Mathf.Abs(p.u);
                bool inside = a <= edge && p.beyond <= 0.5f * cell;
                float target;
                bool nearEdge = inside;     // formation plus a rim of two samples: where slopes are relaxed
                if (inside)
                {
                    target = p.design + section.Offset(p.u);
                    float core = 1 - AncientRoadMath.SmoothStep(p.halfWidth - 0.3f, p.halfWidth + 0.2f, a);
                    if (core > 0)
                        target += core * (AncientRoadSurface.StoneRelief(plan.Noise, s, wx, wz, cell)
                                          + AncientRoadSurface.Pothole(plan.Noise, s, wx, wz, cell));
                    target += (1 - AncientRoadMath.SmoothStep(edge - 0.6f, edge, a))
                              * AncientRoadSurface.Roughness(plan.Noise, s, wx, wz, cell);
                }
                else
                {
                    float across = Mathf.Max(0, a - edge);
                    float d = Mathf.Sqrt(across * across + p.beyond * p.beyond);
                    if (d >= s.maxBatterWidth)
                        continue;
                    nearEdge = d <= 2 * cell;
                    float lo = low[k], hi = high[k];
                    if (lo > hi)                            // two arms of the road at very different heights
                        lo = hi = 0.5f * (lo + hi);
                    float round = Mathf.Min(0.5f, 0.25f * (hi - lo));       // rounded top and toe of the bank
                    target = AncientRoadMath.SmoothMax(g, lo, round);
                    target = AncientRoadMath.SmoothMin(target, hi, round);
                    float fade = AncientRoadMath.SmoothStep(0.55f * s.maxBatterWidth, s.maxBatterWidth, d);
                    if (fade > 0 && Mathf.Abs(target - g) > 0.5f)
                        result.TruncatedBanks++;
                    target = Mathf.Lerp(target, g, fade);
                }

                // Leave the carriageway of older roads alone, except where the new carriageway covers it
                float newCore = 1 - AncientRoadMath.SmoothStep(p.halfWidth, p.halfWidth + s.shoulderWidth + 0.01f, a);
                if (p.beyond > 0.5f * cell)
                    newCore = 0;
                float keep = protection[k] * (1 - newCore);
                target = Mathf.Lerp(target, g, keep);

                target = Guard(target, g, s);
                float clamped = Mathf.Clamp(target, 0, grid.MaxHeight);
                if (Mathf.Abs(clamped - target) > 0.01f)
                    result.Clipped++;
                target = clamped;

                formation[k] = nearEdge;
                carriageway[k] = inside && a <= p.halfWidth;
                movable[z * resX + x] = keep < 0.5f && (inside || Mathf.Abs(target - g) > 1e-4f);
                h[z, x] = target;
            }
        }

        Relax(grid, h, field, formation, movable, s);

        // Statistics, and restore samples that did not really change
        float area = grid.CellX * grid.CellZ;
        for (int z = field.Z0; z < field.Z0 + field.CountZ; z++)
        {
            for (int x = field.X0; x < field.X0 + field.CountX; x++)
            {
                float diff = h[z, x] - grid.H[z, x];
                if (Mathf.Abs(diff) <= 1e-4f)
                {
                    h[z, x] = grid.H[z, x];
                    continue;
                }
                result.Changed.Add(z * resX + x);
                if (diff < 0)
                {
                    result.CutVolume -= diff * area;
                    result.MaxCut = Mathf.Max(result.MaxCut, -diff);
                }
                else
                {
                    result.FillVolume += diff * area;
                    result.MaxFill = Mathf.Max(result.MaxFill, diff);
                }
            }
        }
        for (int z = field.Z0; z < field.Z0 + field.CountZ; z++)
        {
            for (int x = field.X0; x < field.X0 + field.CountX; x++)
            {
                if (!carriageway[(z - field.Z0) * field.CountX + (x - field.X0)] || NextToWater(grid, x, z, s))
                    continue;
                float slope = grid.SlopeDegrees(h, x, z);
                result.MaxCarriagewaySlope = Mathf.Max(result.MaxCarriagewaySlope, slope);
                if (slope > WalkLimit)
                    result.SteepCells++;
            }
        }
        return result;
    }

    // Dry ground never goes below the water level plus a margin; river bed never changes
    static float Guard(float height, float original, AncientRoadSettings s)
    {
        if (!s.useWaterLevel)
            return height;
        if (original < s.waterLevel)
            return original;
        return Mathf.Max(height, Mathf.Min(original, s.waterLevel + s.dryMargin));
    }

    static bool NextToWater(AncientRoadGrid grid, int x, int z, AncientRoadSettings s)
    {
        if (!s.useWaterLevel)
            return false;
        for (int j = Mathf.Max(0, z - 1); j <= Mathf.Min(grid.ResZ - 1, z + 1); j++)
            for (int i = Mathf.Max(0, x - 1); i <= Mathf.Min(grid.ResX - 1, x + 1); i++)
                if (grid.H[j, i] < s.waterLevel)
                    return true;
        return false;
    }

    // Like thermal erosion, restricted to the road: where a formation sample and a neighbour differ by
    // more than tan(max slope) * distance, the excess is moved between the two (Gauss-Seidel sweeps).
    // Checking all 8 neighbours bounds the gradient to within 8 % of the limit in every direction.
    static void Relax(AncientRoadGrid grid, float[,] h, AncientRoadField field, bool[] formation, bool[] movable, AncientRoadSettings s)
    {
        float limit = Mathf.Tan(s.maxSurfaceSlope * Mathf.Deg2Rad);
        float diagonal = Mathf.Sqrt(grid.CellX * grid.CellX + grid.CellZ * grid.CellZ);
        int resX = grid.ResX, resZ = grid.ResZ;
        for (int sweep = 0; sweep < 200; sweep++)
        {
            bool changed = false;
            for (int z = field.Z0; z < field.Z0 + field.CountZ; z++)
            {
                for (int x = field.X0; x < field.X0 + field.CountX; x++)
                {
                    if (!formation[(z - field.Z0) * field.CountX + (x - field.X0)])
                        continue;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz;
                            if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= resX || nz >= resZ)
                                continue;
                            if (s.useWaterLevel && grid.H[nz, nx] < s.waterLevel)
                                continue;
                            float distance = dx != 0 && dz != 0 ? diagonal : (dx != 0 ? grid.CellX : grid.CellZ);
                            float diff = h[z, x] - h[nz, nx];
                            float excess = Mathf.Abs(diff) - limit * distance;
                            if (excess <= 1e-3f)
                                continue;
                            bool here = movable[z * resX + x], there = movable[nz * resX + nx];
                            if (!here && !there)
                                continue;
                            float move = Mathf.Sign(diff) * excess * (here && there ? 0.5f : 1f);
                            if (here)
                                h[z, x] = Mathf.Clamp(Guard(h[z, x] - move, grid.H[z, x], s), 0, grid.MaxHeight);
                            if (there)
                                h[nz, nx] = Mathf.Clamp(Guard(h[nz, nx] + move, grid.H[nz, nx], s), 0, grid.MaxHeight);
                            changed = true;
                        }
                    }
                }
            }
            if (!changed)
                break;
        }
    }
}
