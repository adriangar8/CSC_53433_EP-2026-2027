using System;
using System.Collections.Generic;
using UnityEngine;

// Paints a road into the alphamaps (texture weights, [z, x, layer]).
//   carriageway:      paving stones (Worley cells) over worn dirt; stones worn away in the wheel ruts
//   shoulders, ditch: verge, with a ragged noisy fringe
// New weights = old * (1 - coverage) + road weights, then renormalised to sum 1.
// A layer index that does not exist falls back to another of the three; if none exists, nothing is painted.
public static class AncientRoadPainter
{
    // original: the heightfield before the road was built (to keep paint out of the water)
    // beforeChange(x, z): called once before a texel is overwritten (for undo)
    // Returns the number of texels changed.
    public static int Paint(AncientRoadPlan plan, float[,,] alpha, AncientRoadGrid original,
                            IList<AncientRoadRecord> existing, Action<int, int> beforeChange)
    {
        var s = plan.Settings;
        int height = alpha.GetLength(0), width = alpha.GetLength(1), layers = alpha.GetLength(2);
        if (width < 2 || height < 2 || layers < 1 || s.paintStrength <= 0)
            return 0;

        int stoneLayer = Resolve(layers, s.stoneLayer, s.dirtLayer, s.vergeLayer);
        int dirtLayer = Resolve(layers, s.dirtLayer, s.vergeLayer, s.stoneLayer);
        int vergeLayer = Resolve(layers, s.vergeLayer, s.dirtLayer, s.stoneLayer);
        if (stoneLayer < 0)
            return 0;

        // Unity places alphamap texel i at i / (resolution - 1) of the terrain
        float cellX = original.SizeX / (width - 1), cellZ = original.SizeZ / (height - 1);
        float texel = Mathf.Max(cellX, cellZ);
        float soft = Mathf.Max(0.2f, 0.6f * texel);
        var field = new AncientRoadField(plan, width, height, cellX, cellZ, 0,
                                         plan.MaxFormationHalfWidth + 1f + texel, false);
        var protection = field.Protection(existing);
        var weights = new float[layers];
        int changed = 0;

        for (int z = field.Z0; z < field.Z0 + field.CountZ; z++)
        {
            for (int x = field.X0; x < field.X0 + field.CountX; x++)
            {
                if (!field.TryGet(x, z, out var p))
                    continue;
                float wx = x * cellX, wz = z * cellZ;
                if (s.useWaterLevel && original.Sample(wx, wz) < s.waterLevel)
                    continue;

                float a = p.beyond > 0 ? Mathf.Sqrt(p.u * p.u + p.beyond * p.beyond) : Mathf.Abs(p.u);
                a += 0.18f * plan.Noise.Noise(wx / 0.9f + 44.4f, wz / 0.9f);        // ragged fringe
                float formationEdge = p.halfWidth + s.shoulderWidth + s.ditchWidth;
                float core = 1 - AncientRoadMath.SmoothStep(p.halfWidth - soft, p.halfWidth + soft, a);
                float verge = (1 - core) * (1 - AncientRoadMath.SmoothStep(formationEdge - 0.8f, formationEdge + 0.2f, a))
                              * s.vergeStrength * Mathf.Clamp01(0.8f + 0.6f * plan.Noise.Noise(wx / 1.7f, wz / 1.7f + 12.2f));
                verge *= 1 - protection[(z - field.Z0) * field.CountX + (x - field.X0)];
                float coverage = (core + verge) * s.paintStrength;
                if (coverage <= 0.002f)
                    continue;

                float stoneShare = 0;
                if (core > 0)
                {
                    var stone = AncientRoadSurface.Stone(plan.Noise, s, wx, wz, texel);
                    if (stone.present)
                        stoneShare = (1 - stone.joint) * (0.8f + 0.2f * stone.random);
                    var section = AncientRoadCrossSection.Create(s, texel, p.halfWidth, p.ditchScale, p.rutOffset);
                    stoneShare *= 1 - s.rutWear * section.RutMask(p.u);
                }

                float sum = 0;
                for (int l = 0; l < layers; l++)
                {
                    weights[l] = alpha[z, x, l] * (1 - coverage);
                    if (l == stoneLayer)
                        weights[l] += s.paintStrength * core * stoneShare;
                    if (l == dirtLayer)
                        weights[l] += s.paintStrength * core * (1 - stoneShare);
                    if (l == vergeLayer)
                        weights[l] += s.paintStrength * verge;
                    sum += weights[l];
                }
                if (sum <= 1e-5f)
                    continue;
                bool differs = false;
                for (int l = 0; l < layers; l++)
                {
                    weights[l] /= sum;
                    differs |= Mathf.Abs(weights[l] - alpha[z, x, l]) > 0.002f;
                }
                if (!differs)
                    continue;
                beforeChange?.Invoke(x, z);
                for (int l = 0; l < layers; l++)
                    alpha[z, x, l] = weights[l];
                changed++;
            }
        }
        return changed;
    }

    static int Resolve(int layers, int first, int second, int third)
    {
        if (first >= 0 && first < layers)
            return first;
        if (second >= 0 && second < layers)
            return second;
        return third >= 0 && third < layers ? third : -1;
    }
}
