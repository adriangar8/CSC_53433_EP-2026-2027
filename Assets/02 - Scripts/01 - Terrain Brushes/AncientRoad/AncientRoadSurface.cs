using UnityEngine;

// One cobble / flagstone seen at a point
public struct AncientRoadStone
{
    public bool present;      // false where the old paving has gone
    public float joint;       // 1 in the gap between two stones, 0 on a stone
    public float random;      // [0, 1), constant over one stone
}

// The small-scale surface of an old road, as functions of the world position, so the relief and the
// texture agree, and two roads meeting each other share the same stones. "cell" is the spacing of the
// grid that will sample the function: details too small for it are faded out (Nyquist).
public static class AncientRoadSurface
{
    // Cellular (Worley) paving: each cell of the noise is one stone; F2 - F1 is zero on the border
    // between two stones, so it draws the joints. The lookup position is warped by noise for
    // irregular outlines.
    public static AncientRoadStone Stone(AncientRoadNoise noise, AncientRoadSettings s, float x, float z, float cell)
    {
        float size = s.stoneSize;
        float px = x / size + 0.18f * noise.Noise(x / (2 * size) + 8.1f, z / (2 * size));
        float pz = z / size + 0.18f * noise.Noise(x / (2 * size), z / (2 * size) + 27.4f);
        var w = noise.Worley(px, pz);
        float toBorder = 0.5f * (w.f2 - w.f1) * size;                         // metres
        AncientRoadCrossSection.Prefilter(0.5f * s.jointWidth, 1f, 0.5f * cell, out float half, out float depth);

        var stone = new AncientRoadStone();
        stone.joint = depth * (1 - AncientRoadMath.SmoothStep(0.5f * half, 1.5f * half, toBorder));
        stone.random = noise.Hash01(w.cellX, w.cellY, 7);
        float patch = Mathf.Clamp01(0.5f + 0.9f * noise.Noise(w.pointX * size / s.pavingPatch + 3.3f,
                                                              w.pointY * size / s.pavingPatch + 64.2f));
        stone.present = 0.6f * patch + 0.4f * noise.Hash01(w.cellX, w.cellY, 11) < s.paving;
        return stone;
    }

    // Height of the paving relative to the smooth road: stones stand a little proud with different
    // heights, joints and missing stones are hollows
    public static float StoneRelief(AncientRoadNoise noise, AncientRoadSettings s, float x, float z, float cell)
    {
        // Needs several heightmap samples per stone, otherwise it would only alias into spikes
        float visible = AncientRoadMath.SmoothStep(1.5f, 3.5f, s.stoneSize / cell);
        if (visible <= 0 || s.stoneRelief <= 0)
            return 0;
        var stone = Stone(noise, s, x, z, cell);
        float h = stone.present
            ? (1 - stone.joint) * (0.7f + 0.6f * stone.random) - 0.5f
            : -0.35f;
        return s.stoneRelief * visible * h;
    }

    // Potholes: each square of side "potholeSpacing" holds one with probability "potholeChance",
    // with random position, radius r and depth d, shaped d (1 - (rho / r)^2)^2 (smooth at the rim)
    public static float Pothole(AncientRoadNoise noise, AncientRoadSettings s, float x, float z, float cell)
    {
        if (s.potholeChance <= 0 || s.potholeDepth <= 0 || s.potholeRadius <= 0)
            return 0;
        float spacing = s.potholeSpacing;
        int cx = Mathf.FloorToInt(x / spacing), cz = Mathf.FloorToInt(z / spacing);
        float deepest = 0;
        for (int j = cz - 1; j <= cz + 1; j++)
        {
            for (int i = cx - 1; i <= cx + 1; i++)
            {
                if (noise.Hash01(i, j, 21) >= s.potholeChance)
                    continue;
                float centreX = (i + noise.Hash01(i, j, 22)) * spacing;
                float centreZ = (j + noise.Hash01(i, j, 23)) * spacing;
                float r = s.potholeRadius * (0.55f + 0.45f * noise.Hash01(i, j, 24));
                float rho2 = ((x - centreX) * (x - centreX) + (z - centreZ) * (z - centreZ)) / (r * r);
                if (rho2 >= 1)
                    continue;
                float visible = AncientRoadMath.SmoothStep(1f, 2.5f, 2 * r / cell);
                float depth = s.potholeDepth * (0.5f + 0.5f * noise.Hash01(i, j, 25)) * visible;
                deepest = Mathf.Min(deepest, -depth * (1 - rho2) * (1 - rho2));
            }
        }
        return deepest;
    }

    // Uneven surface: three octaves of gradient noise, each only if the grid can show it
    public static float Roughness(AncientRoadNoise noise, AncientRoadSettings s, float x, float z, float cell)
    {
        if (s.surfaceNoise <= 0)
            return 0;
        float wavelength = s.surfaceWavelength, amplitude = 1, sum = 0;
        for (int octave = 0; octave < 3; octave++)
        {
            float visible = AncientRoadMath.SmoothStep(2f, 4f, wavelength / cell);
            if (visible > 0)
                sum += amplitude * visible * noise.Noise(x / wavelength + 19.9f * octave, z / wavelength + 77.7f);
            wavelength *= 0.5f;
            amplitude *= 0.5f;
        }
        return s.surfaceNoise * sum / 1.75f;
    }
}
