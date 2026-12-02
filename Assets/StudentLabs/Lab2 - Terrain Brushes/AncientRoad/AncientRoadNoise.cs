using System;

// Result of a cellular (Worley) noise lookup, in cell units.
public struct AncientRoadWorley
{
    public float f1, f2;          // distance to the nearest and second nearest feature point
    public int cellX, cellY;      // cell that owns the nearest feature point (the "stone")
    public float pointX, pointY;  // that feature point
}

// Seeded noise for the ancient road: gradient (Perlin-style) noise, fractal sums, cellular noise and
// per-cell random numbers. Written here so results depend only on the seed (no UnityEngine.Random,
// no Mathf.PerlinNoise).
public class AncientRoadNoise
{
    readonly int[] perm = new int[512];
    readonly uint salt;

    public AncientRoadNoise(int seed)
    {
        var random = new Random(seed);
        var p = new int[256];
        for (int i = 0; i < 256; i++)
            p[i] = i;
        for (int i = 255; i > 0; i--)   // Fisher-Yates shuffle
        {
            int j = random.Next(i + 1);
            int t = p[i];
            p[i] = p[j];
            p[j] = t;
        }
        for (int i = 0; i < 512; i++)
            perm[i] = p[i & 255];
        salt = (uint)random.Next();
    }

    // A repeatable random number in [0, 1) for an integer cell. "channel" gives independent values.
    public float Hash01(int x, int y, int channel)
    {
        unchecked
        {
            uint h = salt;
            h ^= (uint)x * 0x8da6b343u;
            h ^= (uint)y * 0xd8163841u;
            h ^= (uint)channel * 0xcb1ab31fu;
            // finalizer of MurmurHash3: mixes all bits
            h ^= h >> 16;
            h *= 0x85ebca6bu;
            h ^= h >> 13;
            h *= 0xc2b2ae35u;
            h ^= h >> 16;
            return (h >> 8) * (1f / 16777216f);
        }
    }

    // Gradient noise in [-1, 1]: random gradients on the integer grid, blended with the quintic
    // fade 6t^5 - 15t^4 + 10t^3 (continuous first and second derivatives).
    public float Noise(float x, float y)
    {
        int xi = FloorToInt(x), yi = FloorToInt(y);
        float xf = x - xi, yf = y - yi;
        int X = xi & 255, Y = yi & 255;
        float u = Fade(xf), v = Fade(yf);
        float a = Gradient(perm[perm[X] + Y], xf, yf);
        float b = Gradient(perm[perm[X + 1] + Y], xf - 1, yf);
        float c = Gradient(perm[perm[X] + Y + 1], xf, yf - 1);
        float d = Gradient(perm[perm[X + 1] + Y + 1], xf - 1, yf - 1);
        float ab = a + (b - a) * u;
        float cd = c + (d - c) * u;
        float n = (ab + (cd - ab) * v) * 1.41421356f;
        return n < -1 ? -1 : (n > 1 ? 1 : n);
    }

    // Fractal sum: each octave has half the wavelength and half the amplitude. Result in [-1, 1].
    public float Fbm(float x, float y, int octaves)
    {
        float sum = 0, amplitude = 1, total = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += amplitude * Noise(x + o * 17.31f, y + o * 5.17f);
            total += amplitude;
            amplitude *= 0.5f;
            x *= 2;
            y *= 2;
        }
        return total > 0 ? sum / total : 0;
    }

    // Cellular noise: one random feature point per integer cell, jittered inside the cell.
    public AncientRoadWorley Worley(float x, float y)
    {
        const float jitter = 0.85f;
        int xi = FloorToInt(x), yi = FloorToInt(y);
        float best = float.MaxValue, second = float.MaxValue;
        var result = new AncientRoadWorley();
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int cx = xi + dx, cy = yi + dy;
                float px = cx + 0.5f + (Hash01(cx, cy, 101) - 0.5f) * jitter;
                float py = cy + 0.5f + (Hash01(cx, cy, 102) - 0.5f) * jitter;
                float d = (px - x) * (px - x) + (py - y) * (py - y);
                if (d < best)
                {
                    second = best;
                    best = d;
                    result.cellX = cx;
                    result.cellY = cy;
                    result.pointX = px;
                    result.pointY = py;
                }
                else if (d < second)
                {
                    second = d;
                }
            }
        }
        result.f1 = (float)Math.Sqrt(best);
        result.f2 = (float)Math.Sqrt(second);
        return result;
    }

    static int FloorToInt(float v)
    {
        int i = (int)v;
        return v < i ? i - 1 : i;
    }

    static float Fade(float t)
    {
        return t * t * t * (t * (t * 6 - 15) + 10);
    }

    static float Gradient(int hash, float x, float y)
    {
        switch (hash & 7)
        {
            case 0: return x * 0.92387953f + y * 0.38268343f;
            case 1: return x * 0.38268343f + y * 0.92387953f;
            case 2: return -x * 0.38268343f + y * 0.92387953f;
            case 3: return -x * 0.92387953f + y * 0.38268343f;
            case 4: return -x * 0.92387953f - y * 0.38268343f;
            case 5: return -x * 0.38268343f - y * 0.92387953f;
            case 6: return x * 0.38268343f - y * 0.92387953f;
            default: return x * 0.92387953f - y * 0.38268343f;
        }
    }
}
