using System.Collections.Generic;
using System.Linq;
using EvoSim;
using UnityEngine;

/// <summary>
/// Shapes and paints the Kingdoms terrain from the board (Lab 2: procedural terrain). Adapted from Prakhar's scenery builder,
/// for our 192 m board, on the terrain that is already in the scene (nothing else is created).
/// </summary>
/// <remarks>
/// <para>Shape: every heightmap point gets H(p) = base + hills + rim, then is levelled under the castles and gardens.
/// Hills: (n(p) + n(p'))/2 mapped to ±hillHeight, n a 4-octave Perlin fBm, p' the half-turn image of p (the board's own
/// symmetry): both kingdoms get the same land, rotated. Rim: within rimWidth of the edge, rimHeight · s(1 − e/rimWidth) ·
/// (0.45 + 1.1 · rougher noise), e the distance to the edge, s the smoothstep. Levelling: within r = half-diagonal + margin
/// of a castle or garden centre c the height is H(c), the land's own height there (a terrace on the hillside, not a hole
/// down to the base); it blends back to the hills over the next blend metres with the smoothstep.</para>
/// <para>Ridges (slide 37 of the course's "standard creation" chapter, B'(x) = |2B(x) − 1|): each octave can use
/// 1 − |2B − 1| instead of B, which turns round bumps into sharp crests; ridges ∈ [0, 1] blends the two sums.</para>
/// <para>The board places castles on walkable ground only, so shaping can move them: shape, read the board again, and shape
/// again around the new castles until they stop moving (at most settlePasses times).</para>
/// <para>Level squares, after erosion (the teachers' Stream Power Erosion, E = K·A^m·S) or hand edits: the current heights are
/// made symmetric again (h(p) := (h(p) + h(p'))/2, p' the half-turn image, so both kingdoms keep the same land), then every
/// castle and garden square is levelled at its own height as in Shape, with the same settle loop.</para>
/// <para>Paint, all where it can be seen (nothing under the castles, which the buildings cover): grass everywhere, dark
/// grass and dirt in noise patches (meadows), rock on slopes steeper than rockSlope, stone outcrops on the hilltops (land
/// higher than stoneHeight of the way from the lowest to the highest point, broken up by noise), a trampled dirt band
/// along the border, soil on gardens. Layers are the ones set below: Tools ▸ Kingdoms ▸ Create Low-Poly Terrain Layers
/// makes flat-colour ones (any layer works).</para>
/// <para>The buttons are in the inspector (Assets/Student/Editor/KingdomTerrainShaperEditor.cs), Edit mode only, with undo.</para>
/// </remarks>
[RequireComponent(typeof(Terrain))]
public class KingdomTerrainShaper : MonoBehaviour
{
    [Header("Shape")]
    [Tooltip("Seed of the hills and the rim. Change it for another landscape; the board does not change.")]
    public int seed = 23;
    [Min(0f), Tooltip("Height of the flat ground (castles, gardens), in meters. Keep it above 0 to be able to dig.")]
    public float baseHeight = 8f;
    [Min(0f), Tooltip("Hills go this many meters above and below the base.")]
    public float hillHeight = 6f;
    [Min(1f), Tooltip("Size of the largest hills, in meters (wavelength of the first noise octave).")]
    public float hillScale = 55f;
    [Range(0f, 1f), Tooltip("0 = round hills (Perlin fBm), 1 = sharp crests (ridged noise, 1 − |2B − 1| per octave).")]
    public float ridges = 0.5f;
    [Min(0f), Tooltip("Width of the mountain rim along the map edge, in meters (0 = no rim).")]
    public float rimWidth = 0f;
    [Min(0f), Tooltip("Height of the mountain rim, in meters.")]
    public float rimHeight = 10f;
    [Min(0f), Tooltip("Level ground around a capital beyond its half-diagonal, in meters (room for its wall).")]
    public float capitalMargin = 7f;
    [Min(0f), Tooltip("Level ground around another castle beyond its half-diagonal, in meters.")]
    public float castleMargin = 5f;
    [Min(0f), Tooltip("Level ground around a garden beyond its half-diagonal, in meters.")]
    public float gardenMargin = 1.5f;
    [Min(0.5f), Tooltip("Width of the blend from a castle's level ground back to the hills, in meters.")]
    public float blend = 8f;
    [Min(0.5f), Tooltip("Width of the blend from a garden's level ground back to the hills, in meters.")]
    public float gardenBlend = 4f;
    [Range(1, 10), Tooltip("Shape, read the board, shape again: at most this many times, until the castles stop moving.")]
    public int settlePasses = 6;

    [Header("Paint")]
    public TerrainLayer grass;
    [Tooltip("Darker meadows, in noise patches (empty = none).")]
    public TerrainLayer grassDark;
    [Tooltip("Steep slopes.")]
    public TerrainLayer rock;
    [Tooltip("Dirt: patches and the trampled band along the border.")]
    public TerrainLayer path;
    [Tooltip("Outcrops on the hilltops.")]
    public TerrainLayer stone;
    [Tooltip("Gardens (empty = the path layer).")]
    public TerrainLayer soil;
    [Range(10f, 60f), Tooltip("Slopes steeper than this, in degrees, are painted rock.")]
    public float rockSlope = 18f;
    [Min(0f), Tooltip("Width of the trampled band on each side of the border, in meters.")]
    public float borderBand = 3f;
    [Range(0f, 1f), Tooltip("Share of the land covered by dirt patches (about).")]
    public float dirtPatches = 0.2f;
    [Range(0f, 1f), Tooltip("Stone on land higher than this share of the way from the lowest to the highest point.")]
    public float stoneHeight = 0.72f;

    Terrain Terrain => GetComponent<Terrain>();

    /// <summary>The board of the World this terrain belongs to.</summary>
    public KingdomBoard Board
    {
        get
        {
            var world = GetComponentInParent<World>(true);
            return world != null ? world.GetComponentInChildren<KingdomBoard>(true) : null;
        }
    }

    // ---- shape --------------------------------------------------------------------------------------------------

    /// <summary>Shapes the terrain around the board's castles and gardens, until the castles stop moving.</summary>
    /// <returns>One line for the Console.</returns>
    public string Shape()
    {
        var board = Board;
        var data = Terrain.terrainData;
        if (board == null || data == null) return "no board or no terrain data";
        float top = baseHeight + hillHeight + (rimWidth > 0f ? rimHeight * 1.55f : 0f);
        if (top > data.size.y)
            Debug.LogWarning($"KingdomTerrainShaper: the land can reach {top:F0} m but the terrain is {data.size.y:F0} m tall (Terrain Settings > Terrain Height): the peaks are cut.");
        if (baseHeight - hillHeight < 0f)
            Debug.LogWarning("KingdomTerrainShaper: Base Height is lower than Hill Height: the valleys are cut flat at 0 m.");

        var size = data.size;
        return Settle(data, board, local => Land(local, size), "terrain shaped");
    }

    /// <summary>
    /// After erosion or hand edits: makes the current heights symmetric again (both kingdoms the same land) and levels every
    /// castle and garden square at its own height, until the board's castles stop moving.
    /// </summary>
    /// <returns>One line for the Console.</returns>
    public string LevelSquares()
    {
        var board = Board;
        var data = Terrain.terrainData;
        if (board == null || data == null) return "no board or no terrain data";
        int n = data.heightmapResolution;
        var size = data.size;
        var now = data.GetHeights(0, 0, n, n);
        var land = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                land[z, x] = 0.5f * (now[z, x] + now[n - 1 - z, n - 1 - x]) * size.y;   // the half-turn image, in meters
        return Settle(data, board, local => Sample(land, local, size), "squares levelled on the current land (made symmetric)");
    }

    /// <summary>Bilinear sample of a height grid (meters) at a point in terrain coordinates.</summary>
    static float Sample(float[,] grid, Vector2 local, Vector3 size)
    {
        int n = grid.GetLength(0);
        float fx = Mathf.Clamp(local.x / size.x * (n - 1), 0f, n - 1.001f), fz = Mathf.Clamp(local.y / size.z * (n - 1), 0f, n - 1.001f);
        int x = (int)fx, z = (int)fz;
        float tx = fx - x, tz = fz - z;
        return Mathf.Lerp(Mathf.Lerp(grid[z, x], grid[z, x + 1], tx), Mathf.Lerp(grid[z + 1, x], grid[z + 1, x + 1], tx), tz);
    }

    /// <summary>Writes the land levelled under the board's squares, re-reads the board, repeats until the castles stay put.</summary>
    string Settle(TerrainData data, KingdomBoard board, System.Func<Vector2, float> land, string what)
    {
        var castles = Read(board.Castles);
        var gardens = Read(board.Gardens);
        int pass = 0;
        bool moved = true;
        while (moved && pass < settlePasses)
        {
            pass++;
            Heights(data, castles, gardens, land);
            board.Relayout();                                                     // read the new terrain
            var nowCastles = Read(board.Castles);
            var nowGardens = Read(board.Gardens);
            moved = !Same(castles, nowCastles) || !Same(gardens, nowGardens);
            castles = nowCastles;
            gardens = nowGardens;
        }
        if (moved) Heights(data, castles, gardens, land);                      // level the last positions too
        return $"{what}: {pass} pass(es), {castles.Count} castles and {gardens.Count} gardens level" +
               (moved ? "; WARNING: castles still moved after the last pass (try a gentler terrain)" : ", the board is stable");
    }

    static List<(RectInt rect, string owner)> Read(IEnumerable<(RectInt rect, string owner)> squares) => squares.ToList();

    static bool Same(List<(RectInt rect, string owner)> a, List<(RectInt rect, string owner)> b) =>
        a.Count == b.Count && a.Zip(b, (x, y) => x.rect.Equals(y.rect) && x.owner == y.owner).All(s => s);

    void Heights(TerrainData data, List<(RectInt rect, string owner)> castles, List<(RectInt rect, string owner)> gardens, System.Func<Vector2, float> land)
    {
        int n = data.heightmapResolution;
        var size = data.size;
        var origin = Terrain.GetPosition();
        var heights = new float[n, n];
        var origin2 = new Vector2(origin.x, origin.z);
        var level = new List<(Vector2 centre, float flat, float blend, float height)>();
        string previous = null;
        foreach (var (r, owner) in castles)
        {
            bool capital = owner != previous;                                   // each kingdom's first castle is its capital
            previous = owner;
            level.Add((r.center, HalfDiagonal(r) + (capital ? capitalMargin : castleMargin), blend, land(r.center - origin2)));
        }
        foreach (var (r, _) in gardens) level.Add((r.center, HalfDiagonal(r) + gardenMargin, gardenBlend, land(r.center - origin2)));

        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var local = new Vector2(x * size.x / (n - 1), z * size.z / (n - 1));
                float h = land(local);
                var p = origin2 + local;
                foreach (var (centre, flat, width, height) in level)
                {
                    float d = Vector2.Distance(p, centre);
                    if (d < flat + width) h = Mathf.Lerp(h, height, Smooth(1f - Mathf.Clamp01((d - flat) / width)));
                }
                heights[z, x] = Mathf.Clamp(h, 0f, size.y) / size.y;
            }
        data.SetHeights(0, 0, heights);
    }

    /// <summary>H(p): base + hills + rim at a point in terrain coordinates (meters from the terrain's corner), before levelling.</summary>
    float Land(Vector2 local, Vector3 size)
    {
        var mirror = new Vector2(size.x, size.z) - local;                      // half-turn image: same land for both kingdoms
        float round = 0.5f * (Fbm(local, seed, 1f / hillScale) + Fbm(mirror, seed, 1f / hillScale));
        float crests = 0.5f * (Ridged(local, seed, 1f / hillScale) + Ridged(mirror, seed, 1f / hillScale));
        float hills = Mathf.Lerp(round, crests, ridges);
        float h = baseHeight + (hills - 0.5f) * 2f * hillHeight;
        float edge = Mathf.Min(Mathf.Min(local.x, local.y), Mathf.Min(size.x - local.x, size.z - local.y));
        if (rimWidth > 0f && edge < rimWidth)
        {
            float rough = 0.5f * (Fbm(local, seed + 5, 2.7f / hillScale) + Fbm(mirror, seed + 5, 2.7f / hillScale));
            h += rimHeight * Smooth(1f - edge / rimWidth) * (0.45f + 1.1f * rough);
        }
        return h;
    }

    static float HalfDiagonal(RectInt r) => 0.5f * Mathf.Sqrt(r.width * r.width + r.height * r.height);

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// <summary>4-octave Perlin fBm in [0, 1] (gain 0.5, lacunarity 2.1).</summary>
    static float Fbm(Vector2 p, int seed, float frequency)
    {
        float v = 0f, a = 0.5f, f = frequency;
        for (int k = 0; k < 4; k++)
        {
            v += a * Mathf.PerlinNoise(p.x * f + seed * 13.17f + k * 7.3f, p.y * f + seed * 5.71f + k * 3.1f);
            a *= 0.5f;
            f *= 2.1f;
        }
        return Mathf.Clamp01(v / 0.9375f);
    }

    /// <summary>Ridged 4-octave noise in [0, 1]: each octave 1 − |2B − 1| (B'(x) = |2B(x) − 1| of the course, upside down: crests).</summary>
    static float Ridged(Vector2 p, int seed, float frequency)
    {
        float v = 0f, a = 0.5f, f = frequency;
        for (int k = 0; k < 4; k++)
        {
            float b = Mathf.PerlinNoise(p.x * f + seed * 13.17f + k * 7.3f, p.y * f + seed * 5.71f + k * 3.1f);
            v += a * (1f - Mathf.Abs(2f * b - 1f));
            a *= 0.5f;
            f *= 2.1f;
        }
        return Mathf.Clamp01(v / 0.9375f);
    }

    // ---- paint --------------------------------------------------------------------------------------------------

    /// <summary>Puts the layers on the terrain and paints them from the board and the slopes.</summary>
    /// <returns>One line for the Console.</returns>
    public string Paint()
    {
        var board = Board;
        var data = Terrain.terrainData;
        if (board == null || data == null) return "no board or no terrain data";
        if (grass == null) return "set at least the Grass layer";
        var soilLayer = soil != null ? soil : path;
        var layers = new List<TerrainLayer>();
        int Index(TerrainLayer l)
        {
            if (l == null) return -1;
            int i = layers.IndexOf(l);
            if (i < 0) { layers.Add(l); i = layers.Count - 1; }
            return i;
        }
        int g = Index(grass), gd = Index(grassDark), r = Index(rock), d = Index(path), s = Index(stone), o = Index(soilLayer);
        data.terrainLayers = layers.ToArray();

        var gardens = Read(board.Gardens);
        var size = data.size;
        var origin = Terrain.GetPosition();
        int n = data.alphamapResolution, count = layers.Count;
        float lowest = float.MaxValue, highest = float.MinValue;
        for (int j = 0; j <= 64; j++)
            for (int i = 0; i <= 64; i++)
            {
                float h = data.GetInterpolatedHeight(i / 64f, j / 64f);
                lowest = Mathf.Min(lowest, h);
                highest = Mathf.Max(highest, h);
            }
        var maps = new float[n, n, count];
        var w = new float[count];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (z + 0.5f) / n;
                var p = new Vector3(origin.x + u * size.x, 0f, origin.z + v * size.z);
                System.Array.Clear(w, 0, count);
                w[g] = 1f;
                var q = new Vector2(p.x, p.z);
                float meadow = Fbm(q, seed + 7, 1.6f / hillScale);
                Blend(w, gd, Mathf.Clamp01((meadow - 0.47f) * 6f));             // darker meadows on about half the land
                float patch = Fbm(q, seed + 9, 3f / hillScale);
                Blend(w, d, Mathf.Clamp01((patch - (0.5f + 0.35f * (1f - dirtPatches) - 0.17f)) * 6f) * 0.8f);   // bare dirt patches
                float height01 = Mathf.InverseLerp(lowest, highest, data.GetInterpolatedHeight(u, v));
                float crag = Fbm(q, seed + 11, 4f / hillScale);
                Blend(w, s, Mathf.Clamp01((height01 - stoneHeight + 0.25f * (crag - 0.5f)) * 8f));   // outcrops on the hilltops
                Blend(w, r, Mathf.Clamp01((data.GetSteepness(u, v) - rockSlope) / 6f));
                Blend(w, d, Mathf.Clamp01((borderBand + 2f * patch - Mathf.Abs(board.SignedDepth(p))) / 1.5f) * 0.85f);

                foreach (var (rect, _) in gardens)
                    if (p.x >= rect.xMin - 0.5f && p.x <= rect.xMax + 0.5f && p.z >= rect.yMin - 0.5f && p.z <= rect.yMax + 0.5f) Blend(w, o, 1f);
                for (int k = 0; k < count; k++) maps[z, x, k] = w[k];
            }
        data.SetAlphamaps(0, 0, maps);
        return $"terrain painted with {count} layers ({string.Join(", ", layers.Select(l => l.name))})";
    }

    /// <summary>Moves a share of every layer's weight to one layer (weights keep summing to 1); no-op without that layer.</summary>
    static void Blend(float[] w, int layer, float amount)
    {
        if (layer < 0) return;
        amount = Mathf.Clamp01(amount);
        for (int i = 0; i < w.Length; i++) w[i] *= 1f - amount;
        w[layer] += amount;
    }
}
