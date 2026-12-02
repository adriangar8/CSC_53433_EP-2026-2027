using System.Collections.Generic;
using UnityEngine;

// Terrain-aware routing: lets the road leave the drawn stroke by up to "routeCorridor" metres to find
// easier ground. Each control point P_i may move sideways by an offset o_i (a few discrete values);
// dynamic programming (Viterbi) finds the sequence of offsets with the smallest total cost
//
//   sum over segments of  length
//                       +  3 * integral (grade / maxGrade)^2           avoid climbing
//                       + 0.375 * integral (crossSlope / maxGrade)^2   avoid hillsides (earthworks)
//                       +  8 * metres of water                         short bridges
//                       +  6 * (change of offset / spacing)^2 * spacing   stay smooth
//                       +  0.6 * (offset / corridor)^2 * length     stay near the stroke
//
// The two endpoints never move.
public static class AncientRoadRouter
{
    const int HalfSteps = 8;
    const float LengthWeight = 1f;
    const float GradeWeight = 3f;
    const float SideWeight = 0.375f;
    const float WaterWeight = 8f;
    const float BendWeight = 6f;
    const float StrayWeight = 0.6f;

    public static List<Vector2> Route(IList<Vector2> controls, AncientRoadGrid grid, AncientRoadSettings settings)
    {
        var s = settings.Sanitized();
        int n = controls.Count;
        if (s.routeCorridor <= 0 || n < 3)
            return new List<Vector2>(controls);

        const int K = 2 * HalfSteps + 1;
        float offsetStep = s.routeCorridor / HalfSteps;

        // Candidate positions
        var candidate = new Vector2[n, K];
        var usable = new bool[n, K];
        for (int i = 0; i < n; i++)
        {
            Vector2 tangent = controls[Mathf.Min(n - 1, i + 1)] - controls[Mathf.Max(0, i - 1)];
            var normal = new Vector2(-tangent.y, tangent.x).normalized;
            bool end = i == 0 || i == n - 1;
            for (int k = 0; k < K; k++)
            {
                float o = (k - HalfSteps) * offsetStep;
                Vector2 p = end ? controls[i] : controls[i] + normal * o;
                candidate[i, k] = p;
                bool inside = p.x >= 1 && p.y >= 1 && p.x <= grid.SizeX - 1 && p.y <= grid.SizeZ - 1;
                usable[i, k] = end ? k == HalfSteps : (inside || k == HalfSteps);
            }
        }

        var cost = new float[n, K];
        var from = new int[n, K];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < K; k++)
                cost[i, k] = float.PositiveInfinity;
        cost[0, HalfSteps] = 0;

        for (int i = 1; i < n; i++)
        {
            float spacing = Mathf.Max(0.1f, Vector2.Distance(controls[i - 1], controls[i]));
            for (int k = 0; k < K; k++)
            {
                if (!usable[i, k])
                    continue;
                float o = i == n - 1 ? 0 : (k - HalfSteps) * offsetStep;
                // Try the offsets nearest to this one first, so equal costs keep the straightest choice
                for (int d = 0; d < K; d++)
                {
                    int j = k + ((d & 1) == 0 ? d / 2 : -(d + 1) / 2);
                    if (j < 0 || j >= K || float.IsPositiveInfinity(cost[i - 1, j]))
                        continue;
                    float oj = i - 1 == 0 ? 0 : (j - HalfSteps) * offsetStep;
                    float change = (o - oj) / spacing;
                    if (Mathf.Abs(change) > 1.2f)
                        continue;
                    float c = cost[i - 1, j]
                              + SegmentCost(candidate[i - 1, j], candidate[i, k], grid, s)
                              + BendWeight * change * change * spacing;
                    float stray = o / s.routeCorridor;
                    c += StrayWeight * stray * stray * spacing;
                    if (c < cost[i, k] - 1e-5f)
                    {
                        cost[i, k] = c;
                        from[i, k] = j;
                    }
                }
            }
        }

        var result = new List<Vector2>(controls);
        int state = HalfSteps;
        if (float.IsPositiveInfinity(cost[n - 1, state]))
            return result;
        for (int i = n - 1; i > 0; i--)
        {
            result[i] = candidate[i, state];
            state = from[i, state];
        }
        result[0] = controls[0];
        result[n - 1] = controls[n - 1];
        return result;
    }

    static float SegmentCost(Vector2 a, Vector2 b, AncientRoadGrid grid, AncientRoadSettings s)
    {
        float length = Vector2.Distance(a, b);
        if (length < 1e-4f)
            return 0;
        Vector2 dir = (b - a) / length;
        var normal = new Vector2(-dir.y, dir.x);
        int pieces = Mathf.Max(1, Mathf.CeilToInt(length));
        float ds = length / pieces;
        float half = s.width * 0.5f + s.shoulderWidth;
        float total = LengthWeight * length;
        float previous = grid.Sample(a.x, a.y);
        for (int i = 1; i <= pieces; i++)
        {
            Vector2 p = a + dir * (ds * i);
            float h = grid.Sample(p.x, p.y);
            // Water counts as flat: the road crosses it on a bridge, so the river bed's shape is irrelevant
            bool wet = s.useWaterLevel && h < s.waterLevel;
            if (s.useWaterLevel)
                h = Mathf.Max(h, s.waterLevel);
            if (wet)
            {
                total += WaterWeight * ds;
            }
            else
            {
                float grade = (h - previous) / (ds * s.maxGrade);
                total += GradeWeight * grade * grade * ds;
                Vector2 l = p + normal * half, r = p - normal * half;
                float hl = grid.Sample(l.x, l.y), hr = grid.Sample(r.x, r.y);
                if (s.useWaterLevel)
                {
                    hl = Mathf.Max(hl, s.waterLevel);
                    hr = Mathf.Max(hr, s.waterLevel);
                }
                float cross = (hl - hr) / (2 * half * s.maxGrade);
                total += SideWeight * cross * cross * ds;
            }
            previous = h;
        }
        return total;
    }
}
