using System.Collections.Generic;
using UnityEngine;

/// <summary>Plane geometry on the ground plane: a Vector2 is (world x, world z).</summary>
public static class WallMath
{
    public static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    /// <summary>Right-hand normal of a direction: it points out of a counter-clockwise loop.</summary>
    public static Vector2 Outward(Vector2 direction) => new Vector2(direction.y, -direction.x);

    /// <summary>Cubic smoothstep of t clamped to [0, 1].</summary>
    public static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b, out float t)
    {
        Vector2 d = b - a;
        float len2 = d.sqrMagnitude;
        t = len2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / len2) : 0f;
        return (a + d * t - p).magnitude;
    }

    /// <summary>True when segments ab and cd cross or touch; x is a common point.</summary>
    public static bool SegmentsIntersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 x)
    {
        x = default;
        Vector2 r = b - a, s = d - c;
        float denominator = Cross(r, s);
        if (Mathf.Abs(denominator) > 1e-7f * Mathf.Max(1f, r.magnitude * s.magnitude))
        {
            float t = Cross(c - a, s) / denominator, u = Cross(c - a, r) / denominator;
            const float e = 1e-5f;
            if (t < -e || t > 1f + e || u < -e || u > 1f + e) return false;
            x = a + r * Mathf.Clamp01(t);
            return true;
        }
        // Parallel: they only meet when collinear and overlapping.
        if (DistanceToSegment(c, a, b, out _) < 1e-4f) { x = c; return true; }
        if (DistanceToSegment(d, a, b, out _) < 1e-4f) { x = d; return true; }
        if (DistanceToSegment(a, c, d, out _) < 1e-4f) { x = a; return true; }
        return false;
    }

    public static float SegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        if (SegmentsIntersect(a, b, c, d, out _)) return 0f;
        return Mathf.Min(Mathf.Min(DistanceToSegment(a, c, d, out _), DistanceToSegment(b, c, d, out _)),
                         Mathf.Min(DistanceToSegment(c, a, b, out _), DistanceToSegment(d, a, b, out _)));
    }

    /// <summary>Shoelace area: positive when the polygon runs counter-clockwise (x right, z up).</summary>
    public static float SignedArea(IList<Vector2> p)
    {
        float sum = 0f;
        for (int i = 0; i < p.Count; i++) sum += Cross(p[i] - p[0], p[(i + 1) % p.Count] - p[0]);
        return 0.5f * sum;
    }

    public static bool PointInPolygon(Vector2 q, IList<Vector2> p)
    {
        bool inside = false;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                inside = !inside;
        return inside;
    }
}

/// <summary>
/// The wall's own hash and value noise: the same input and seed give the same value on every machine
/// (neither UnityEngine.Random nor Mathf.PerlinNoise is used).
/// </summary>
public static class WallNoise
{
    static uint Mix(uint h)
    {
        unchecked
        {
            h ^= h >> 16; h *= 0x7feb352du;
            h ^= h >> 15; h *= 0x846ca68bu;
            h ^= h >> 16;
            return h;
        }
    }

    public static int Hash(int a, int b = 0, int c = 0, int d = 0)
    {
        unchecked
        {
            uint h = Mix((uint)a + 0x9e3779b9u);
            h = Mix(h ^ ((uint)b + 0x85ebca6bu));
            h = Mix(h ^ ((uint)c + 0xc2b2ae35u));
            h = Mix(h ^ ((uint)d + 0x27d4eb2fu));
            return (int)h;
        }
    }

    /// <summary>A uniform value in [0, 1) from integer coordinates.</summary>
    public static float Hash01(int a, int b = 0, int c = 0, int d = 0) => ((uint)Hash(a, b, c, d) >> 8) / 16777216f;

    static float Signed(int a, int b, int c, int seed) => Hash01(a, b, c, seed) * 2f - 1f;

    /// <summary>Smooth 1D value noise in [-1, 1], one random value per integer.</summary>
    public static float Value1(float x, int seed)
    {
        int i = Mathf.FloorToInt(x);
        float t = WallMath.Smooth(x - i);
        return Mathf.Lerp(Signed(i, 0, 0, seed), Signed(i + 1, 0, 0, seed), t);
    }

    /// <summary>Smooth 3D value noise in [-1, 1].</summary>
    public static float Value3(Vector3 p, int seed)
    {
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
        float u = WallMath.Smooth(p.x - x), v = WallMath.Smooth(p.y - y), w = WallMath.Smooth(p.z - z);
        float a = Mathf.Lerp(Mathf.Lerp(Signed(x, y, z, seed), Signed(x + 1, y, z, seed), u),
                             Mathf.Lerp(Signed(x, y + 1, z, seed), Signed(x + 1, y + 1, z, seed), u), v);
        float b = Mathf.Lerp(Mathf.Lerp(Signed(x, y, z + 1, seed), Signed(x + 1, y, z + 1, seed), u),
                             Mathf.Lerp(Signed(x, y + 1, z + 1, seed), Signed(x + 1, y + 1, z + 1, seed), u), v);
        return Mathf.Lerp(a, b, w);
    }

    /// <summary>Fractional Brownian motion: octaves of value noise, normalised to [-1, 1].</summary>
    public static float Fbm1(float x, int seed, int octaves, float gain)
    {
        float sum = 0f, norm = 0f, weight = 1f, frequency = 1f;
        for (int k = 0; k < Mathf.Max(1, octaves); k++)
        {
            sum += weight * Value1(x * frequency + k * 17.31f, seed + k * 101);
            norm += weight;
            weight *= gain;
            frequency *= 2f;
        }
        return sum / norm;
    }

    public static float Fbm3(Vector3 p, int seed, int octaves, float gain)
    {
        float sum = 0f, norm = 0f, weight = 1f, frequency = 1f;
        for (int k = 0; k < Mathf.Max(1, octaves); k++)
        {
            sum += weight * Value3(p * frequency, seed + k * 101);
            norm += weight;
            weight *= gain;
            frequency *= 2f;
        }
        return sum / norm;
    }
}
