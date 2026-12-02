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
/// <para>The board places castles on walkable ground only, so shaping can move them: shape, read the board again, and shape
/// again around the new castles until they stop moving (at most settlePasses times).</para>
/// <para>Paint: grass everywhere, dark grass and dirt in noise patches (meadows), rock on slopes steeper than rockSlope,
/// a trampled dirt band along the border, dirt in castle yards, stone in the capitals' squares, soil on gardens. Layers
/// are the ones set below: Tools ▸ Kingdoms ▸ Create Low-Poly Terrain Layers makes flat-colour ones (any layer works).</para>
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
    [Tooltip("Dirt: patches, the trampled band along the border, the castle yards.")]
    public TerrainLayer path;
    [Tooltip("The capitals' squares.")]
    public TerrainLayer stone;
    [Tooltip("Gardens (empty = the path layer).")]
    public TerrainLayer soil;
    [Range(10f, 60f), Tooltip("Slopes steeper than this, in degrees, are painted rock.")]
    public float rockSlope = 18f;
    [Min(0f), Tooltip("Width of the trampled band on each side of the border, in meters.")]
    public float borderBand = 3f;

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

        var castles = Read(board.Castles);
        var gardens = Read(board.Gardens);
        int pass = 0;
        bool moved = true;
        while (moved && pass < settlePasses)
        {
            pass++;
            Heights(data, board, castles, gardens);
            board.Relayout();                                                     // read the new terrain
            var nowCastles = Read(board.Castles);
            var nowGardens = Read(board.Gardens);
            moved = !Same(castles, nowCastles) || !Same(gardens, nowGardens);
            castles = nowCastles;
            gardens = nowGardens;
        }
        if (moved) Heights(data, board, castles, gardens);                      // level the last positions too
        return $"terrain shaped: {pass} pass(es), {castles.Count} castles and {gardens.Count} gardens level" +
               (moved ? "; WARNING: castles still moved after the last pass (try a gentler terrain)" : ", the board is stable");
    }

    static List<(RectInt rect, string owner)> Read(IEnumerable<(RectInt rect, string owner)> squares) => squares.ToList();

    static bool Same(List<(RectInt rect, string owner)> a, List<(RectInt rect, string owner)> b) =>
        a.Count == b.Count && a.Zip(b, (x, y) => x.rect.Equals(y.rect) && x.owner == y.owner).All(s => s);

    void Heights(TerrainData data, KingdomBoard board, List<(RectInt rect, string owner)> castles, List<(RectInt rect, string owner)> gardens)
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
            level.Add((r.center, HalfDiagonal(r) + (capital ? capitalMargin : castleMargin), blend, Land(r.center - origin2, size)));
        }
        foreach (var (r, _) in gardens) level.Add((r.center, HalfDiagonal(r) + gardenMargin, gardenBlend, Land(r.center - origin2, size)));

        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var local = new Vector2(x * size.x / (n - 1), z * size.z / (n - 1));
                float h = Land(local, size);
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
        float hills = 0.5f * (Fbm(local, seed, 1f / hillScale) + Fbm(mirror, seed, 1f / hillScale));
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

        var castles = Read(board.Castles);
        var gardens = Read(board.Gardens);
        var size = data.size;
        var origin = Terrain.GetPosition();
        int n = data.alphamapResolution, count = layers.Count;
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
                Blend(w, d, Mathf.Clamp01((patch - 0.66f) * 6f) * 0.8f);          // bare dirt patches
                Blend(w, r, Mathf.Clamp01((data.GetSteepness(u, v) - rockSlope) / 6f));
                Blend(w, d, Mathf.Clamp01((borderBand + 2f * patch - Mathf.Abs(board.SignedDepth(p))) / 1.5f) * 0.85f);

                string previous = null;
                foreach (var (rect, owner) in castles)
                {
                    bool capital = owner != previous;
                    previous = owner;
                    float dist = Vector2.Distance(new Vector2(p.x, p.z), rect.center);
                    float yard = HalfDiagonal(rect) + (capital ? capitalMargin : castleMargin) * 0.6f;
                    Blend(w, d, Mathf.Clamp01((yard - dist) / 2f));
                    if (capital) Blend(w, s, Mathf.Clamp01((HalfDiagonal(rect) * 0.8f + 2f * patch - dist) / 1.5f));
                }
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
