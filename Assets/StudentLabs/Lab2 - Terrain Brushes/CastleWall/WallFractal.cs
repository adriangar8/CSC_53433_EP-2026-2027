using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A local change of the fractal amplitude, painted with the brush.</summary>
[Serializable]
public struct WallDab
{
    public Vector2 centre;
    public float radius;
    /// <summary>Metres of amplitude added (negative: smoothed) at the centre, fading to 0 at the radius.</summary>
    public float delta;
}

/// <summary>The final centre line of a wall: the drawn line, its gates and its fractal deformation.</summary>
public sealed class WallLine
{
    public Vector2[] points;
    public bool closed;
    /// <summary>Per segment: it is the straight chord of a gate.</summary>
    public bool[] gateSegment;
    /// <summary>Per point: a corner that deserves a tower.</summary>
    public bool[] corner;
    public List<WallGate> gates = new List<WallGate>();
    public int SegmentCount => closed ? points.Length : points.Length - 1;
    public WallPolyline ToPolyline() => new WallPolyline(points, closed);
}

/// <summary>
/// Fractal deformation of the wall line: Koch-like bastions, then midpoint displacement or fractional Brownian
/// motion along the edge normals, scaled down wherever the wall would fold onto itself.
/// </summary>
public static class WallFractal
{
    const float MaxTurn = 150f;
    const float Straight = 5e-4f;

    /// <summary>Fractal amplitude at a point: the base value plus the painted dabs (raised cosine falloff).</summary>
    public static float AmplitudeAt(Vector2 p, float baseAmplitude, IList<WallDab> dabs)
    {
        float a = baseAmplitude;
        if (dabs != null)
            for (int i = 0; i < dabs.Count; i++)
            {
                var dab = dabs[i];
                float d = (p - dab.centre).magnitude / Mathf.Max(dab.radius, 0.01f);
                if (d < 1f) a += dab.delta * 0.5f * (1f + Mathf.Cos(Mathf.PI * d));
            }
        return Mathf.Clamp(a, 0f, 30f);
    }

    /// <summary>Weight of level k out of <paramref name="levels"/>: g^k / (g^0 + ... + g^(levels-1)), g = 2^-H.</summary>
    public static float LevelWeight(int k, int levels, float roughness)
    {
        float g = Mathf.Pow(2f, -(1f - roughness)), sum = 0f, term = 1f;
        for (int j = 0; j < levels; j++) { sum += term; term *= g; }
        return Mathf.Pow(g, k) / sum;
    }

    /// <summary>
    /// Midpoint displacement of one edge. The number of levels depends only on the edge length, so changing the
    /// amplitude morphs the same fractal. No point strays further than the amplitude from the edge.
    /// </summary>
    public static List<Vector2> MidpointDisplace(Vector2 a, Vector2 b, int key, WallSettings s, IList<WallDab> dabs, float scale)
    {
        var line = new List<Vector2> { a, b };
        float length = (b - a).magnitude;
        int levels = 0;
        while (levels < s.depth && length / (1 << (levels + 1)) >= s.minSegment) levels++;
        var random = new System.Random(key);
        for (int k = 0; k < levels; k++)
        {
            float weight = LevelWeight(k, levels, s.roughness);
            var next = new List<Vector2>(line.Count * 2) { line[0] };
            int pieces = line.Count - 1;
            for (int i = 0; i < pieces; i++)
            {
                Vector2 p = line[i], q = line[i + 1];
                float sign = random.NextDouble() < 0.5 ? -1f : 1f;
                float xi = sign * (0.35f + 0.65f * (float)random.NextDouble());
                float amplitude = AmplitudeAt(Vector2.Lerp(a, b, (i + 0.5f) / pieces), s.amplitude, dabs);
                float offset = xi * weight * amplitude * scale;
                float cap = 0.35f * (q - p).magnitude;
                offset = Mathf.Clamp(offset, -cap, cap);
                next.Add((p + q) * 0.5f + WallMath.Outward((q - p).normalized) * offset);
                next.Add(q);
            }
            line = next;
        }
        return line;
    }

    /// <summary>Offsets an edge by fractional Brownian motion, tapered to zero at both ends.</summary>
    public static List<Vector2> NoiseDisplace(Vector2 a, Vector2 b, int key, WallSettings s, IList<WallDab> dabs, float scale)
    {
        var line = new List<Vector2> { a };
        float length = (b - a).magnitude;
        int pieces = Mathf.FloorToInt(length / s.minSegment);
        Vector2 normal = WallMath.Outward((b - a).normalized);
        float gain = Mathf.Pow(2f, -(1f - s.roughness));
        float phase = WallNoise.Hash01(key, 5) * 997f;
        float taperLength = Mathf.Max(0.5f, Mathf.Min(length * 0.25f, s.noiseWavelength * 0.4f));
        for (int j = 1; j < pieces; j++)
        {
            float along = length * j / pieces;
            Vector2 p = Vector2.Lerp(a, b, j / (float)pieces);
            float noise = Mathf.Clamp(1.8f * WallNoise.Fbm1(along * 2f / s.noiseWavelength + phase, key, s.depth, gain), -1f, 1f);
            float taper = WallMath.Smooth(Mathf.Min(along, length - along) / taperLength);
            line.Add(p + normal * (noise * taper * scale * AmplitudeAt(p, s.amplitude, dabs)));
        }
        line.Add(b);
        return line;
    }

    /// <summary>Replaces edges by outward bastions (a Koch generator, or a square one).</summary>
    static void Bastions(List<Vector2> points, List<bool> apex, WallSettings s, float scale)
    {
        for (int iteration = 0; iteration < s.bastionIterations; iteration++)
        {
            float threshold = iteration == 0 ? s.bastionMinEdge : s.bastionMinEdge / 3f;
            for (int i = points.Count - 2; i >= 0; i--)
            {
                Vector2 a = points[i], d = points[i + 1] - a;
                float length = d.magnitude;
                if (length < threshold - 1e-3f) continue;
                Vector2 n = WallMath.Outward(d / length);
                if (s.bastionShape == WallBastionShape.Koch)
                {
                    float h = Mathf.Min(s.bastionSize * length * Mathf.Sqrt(3f) / 6f, 8f) * scale;
                    points.InsertRange(i + 1, new[] { a + d / 3f, a + d * 0.5f + n * h, a + d * (2f / 3f) });
                    apex.InsertRange(i + 1, new[] { false, iteration == 0 && h > 1.5f, false });
                }
                else
                {
                    float h = Mathf.Min(s.bastionSize * length / 6f, 6f) * scale;
                    Vector2 p = a + d * 0.32f, q = a + d * 0.68f;
                    points.InsertRange(i + 1, new[] { p, p + n * h, q + n * h, q });
                    bool tower = iteration == 0 && h > 1.5f;
                    apex.InsertRange(i + 1, new[] { false, tower, tower, false });
                }
            }
        }
    }

    static void Edge(WallBaseLine baseLine, int i, WallSettings s, IList<WallDab> dabs, float scale,
                     List<Vector2> points, List<bool> corner)
    {
        Vector2 a = baseLine.points[i], b = baseLine.points[(i + 1) % baseLine.points.Length];
        var outline = new List<Vector2> { a, b };
        var apex = new List<bool> { false, false };
        if (s.bastionShape != WallBastionShape.None) Bastions(outline, apex, s, scale);

        var edge = new List<Vector2>();
        var flags = new List<bool>();
        for (int k = 0; k + 1 < outline.Count; k++)
        {
            int key = WallNoise.Hash(s.seed, Mathf.RoundToInt(a.x * 4f) * 73856093 ^ Mathf.RoundToInt(a.y * 4f),
                                     Mathf.RoundToInt(b.x * 4f) * 19349663 ^ Mathf.RoundToInt(b.y * 4f), k);
            var piece = s.deformMode == WallDeformMode.MidpointDisplacement
                ? MidpointDisplace(outline[k], outline[k + 1], key, s, dabs, scale)
                : NoiseDisplace(outline[k], outline[k + 1], key, s, dabs, scale);
            for (int j = 0; j < piece.Count - 1; j++)
            {
                edge.Add(piece[j]);
                flags.Add(j == 0 && apex[k]);
            }
        }
        edge.Add(b);
        flags.Add(false);

        // Keep the start; drop points that add nothing (so amplitude 0 gives back the drawn edge).
        points.Add(a);
        corner.Add(baseLine.corner[i]);
        Vector2 kept = a;
        for (int j = 1; j < edge.Count - 1; j++)
        {
            if (!flags[j] && (WallMath.DistanceToSegment(edge[j], kept, edge[j + 1], out _) < Straight || (edge[j] - kept).magnitude < 0.2f)) continue;
            if ((edge[j] - kept).magnitude < 0.2f) continue;
            points.Add(edge[j]);
            corner.Add(flags[j]);
            kept = edge[j];
        }
    }

    static WallLine Assemble(WallBaseLine baseLine, WallSettings s, IList<WallDab> dabs, float[] scale, List<int> owner)
    {
        var points = new List<Vector2>();
        var corner = new List<bool>();
        var gate = new List<bool>();
        owner.Clear();
        for (int i = 0; i < baseLine.SegmentCount; i++)
        {
            int before = points.Count;
            if (baseLine.gateSegment[i])
            {
                points.Add(baseLine.points[i]);
                corner.Add(baseLine.corner[i]);
            }
            else Edge(baseLine, i, s, dabs, scale[i], points, corner);
            for (int k = before; k < points.Count; k++)
            {
                owner.Add(i);
                gate.Add(baseLine.gateSegment[i]);
            }
        }
        if (!baseLine.closed)
        {
            points.Add(baseLine.points[baseLine.points.Length - 1]);
            corner.Add(false);
        }
        var line = new WallLine { points = points.ToArray(), corner = corner.ToArray(), closed = baseLine.closed, gateSegment = gate.ToArray() };
        line.gates.AddRange(baseLine.gates);
        return line;
    }

    /// <summary>Base edges whose deformation makes the wall fold, cross or touch itself, or close a gate.</summary>
    static HashSet<int> Offenders(WallLine line, List<int> owner, float clearance, float halfBase)
    {
        var offenders = new HashSet<int>();
        var path = line.ToPolyline();
        int n = path.SegmentCount;
        for (int i = 0; i < n; i++)
        {
            int next = i + 1 < n ? i + 1 : (line.closed ? 0 : -1);
            if (next >= 0 && Vector2.Angle(path.End(i) - path.Start(i), path.End(next) - path.Start(next)) > MaxTurn)
            {
                offenders.Add(owner[i]);
                offenders.Add(owner[next]);
            }
            Vector2 a = path.Start(i), b = path.End(i);
            if (!line.gateSegment[i])
                foreach (var gate in line.gates)
                    if (gate.PassageDistance(a, b) < halfBase + 0.05f) offenders.Add(owner[i]);
            for (int j = i + 2; j < n; j++)
            {
                if (line.closed && i == 0 && j == n - 1) continue;
                Vector2 c = path.Start(j), d = path.End(j);
                if (Mathf.Max(a.x, b.x) < Mathf.Min(c.x, d.x) - clearance || Mathf.Min(a.x, b.x) > Mathf.Max(c.x, d.x) + clearance ||
                    Mathf.Max(a.y, b.y) < Mathf.Min(c.y, d.y) - clearance || Mathf.Min(a.y, b.y) > Mathf.Max(c.y, d.y) + clearance) continue;
                float apart = path.SegmentStartS(j) - (path.SegmentStartS(i) + path.SegmentLength(i));
                if (line.closed) apart = Mathf.Min(apart, path.SegmentStartS(i) + path.Length - path.SegmentStartS(j) - path.SegmentLength(j));
                float distance = WallMath.SegmentDistance(a, b, c, d);
                if (distance <= 1e-3f || (apart > 3f * clearance && distance < clearance))
                {
                    offenders.Add(owner[i]);
                    offenders.Add(owner[j]);
                }
            }
        }
        return offenders;
    }

    public static WallLine Deform(WallBaseLine baseLine, WallSettings s, IList<WallDab> dabs, List<string> warnings)
    {
        var scale = new float[baseLine.SegmentCount];
        for (int i = 0; i < scale.Length; i++) scale[i] = 1f;
        var owner = new List<int>();
        var line = Assemble(baseLine, s, dabs, scale, owner);
        float clearance = 2f * s.HalfBase + 0.5f;
        var reduced = new HashSet<int>();
        for (int attempt = 0; attempt < 12; attempt++)
        {
            bool changed = false;
            foreach (int i in Offenders(line, owner, clearance, s.HalfBase))
            {
                if (baseLine.gateSegment[i] || scale[i] <= 0f) continue;
                // An edge that was never deformed cannot be the cause.
                var probe = new List<Vector2>();
                Edge(baseLine, i, s, dabs, scale[i], probe, new List<bool>());
                if (probe.Count <= 1) continue;
                scale[i] = scale[i] * 0.6f < 0.1f ? 0f : scale[i] * 0.6f;
                reduced.Add(i);
                changed = true;
            }
            if (!changed) break;
            line = Assemble(baseLine, s, dabs, scale, owner);
        }
        if (line.ToPolyline().HasSelfIntersection())
        {
            for (int i = 0; i < scale.Length; i++) scale[i] = 0f;
            line = Assemble(baseLine, s, dabs, scale, owner);
            warnings.Add("The deformation crossed itself: the drawn line is used as it is.");
            if (line.ToPolyline().HasSelfIntersection()) warnings.Add("The drawn line crosses itself.");
        }
        else if (reduced.Count > 0)
            warnings.Add("Deformation reduced on " + reduced.Count + " edge(s) so the wall does not run into itself.");
        return line;
    }
}
