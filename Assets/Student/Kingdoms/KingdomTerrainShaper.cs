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
/// (0.45 + 1.1 · rougher noise), e the distance to the edge, s the smoothstep. Levelling: within about margin metres
/// of a castle or garden square of centre c the height is H(c), the land's own height there (a terrace on the hillside, not
/// a hole down to the base); it blends back to the hills over about the next blend metres with the smoothstep. Both
/// distances wander with noise, and the distance is taken from a noise-warped point, so no terrace is round.</para>
/// <para>Erosion (Shape): the land, before any square is levelled, is eroded by <see cref="KingdomErosion.Erode"/>: the
/// lab's stream power erosion plus our rock layers (hard ledges, soft slopes) and deposition (valley floors, fans), then
/// made symmetric again. Paint then reads the processes on the final land: stone where a slope cuts hard rock, dirt
/// where sediment settles, water where it collects.</para>
/// <para>Ridges (slide 37 of the course's "standard creation" chapter, B'(x) = |2B(x) − 1|): each octave can use
/// 1 − |2B − 1| instead of B, which turns round bumps into sharp crests; ridges ∈ [0, 1] blends the two sums.</para>
/// <para>Where the squares go: Shape writes the land as it is, lets the board place its castles and gardens there (the
/// board keeps them off steep ground: see its Max Slope settings), saves that layout in the board, and only then levels
/// the land under them. Play mode uses the saved layout, so the squares cannot move once the land is levelled.</para>
/// <para>Level squares, after erosion (the teachers' Stream Power Erosion, E = K·A^m·S) or hand edits: the current heights are
/// made symmetric again (h(p) := (h(p) + h(p'))/2, p' the half-turn image, so both kingdoms keep the same land), then every
/// castle and garden square of the board's saved layout is levelled at its own height (the squares do not move).</para>
/// <para>Paint: sand (the Path layer) on each castle's place, its square plus an irregular band; grass everywhere, dark
/// grass in noise patches (meadows), dirt where sediment settles, stone on slopes steeper than stoneSlope where they cut
/// hard rock (or broken up by noise without rock layers), rock on slopes
/// steeper than rockSlope: both by slope, not by height; a thin dirt edge round the stone and rock (rockEdge metres wide, on
/// about rockEdgeShare of the edge: a noise picks where, its threshold the matching quantile of the noise over the map);
/// water where it collects (streams where enough land drains through, ponds in pits; nothing flows) with wet grass along
/// it, soil on each garden's square plus an irregular border on top of it (turned, bowed, rounded; fieldTurn, fieldBend, fieldGrow) with a band of sand round it
/// (gardenSand), round every garden grass only (no stone, rock or dirt), out to an irregular reach that differs from garden to garden,
/// a trampled dirt band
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
    [Header("Valley")]
    [Min(0f), Tooltip("How much higher the two capitals stand than the middle of the map, in meters (0 = no valley).")]
    public float valleyHeight = 12f;
    [Range(0.5f, 3f), Tooltip("Shape of the valley's sides: 1 = straight (V), 2 = round (U), below 1 = steep near the middle.")]
    public float valleyShape = 1.5f;
    float capitalReach = 1f;   // |2t − 1| at the capitals (t = place along the diagonal), set by Shape
    [Min(0f), Tooltip("Width of the mountain rim along the map edge, in meters (0 = no rim).")]
    public float rimWidth = 0f;
    [Min(0f), Tooltip("Height of the mountain rim, in meters.")]
    public float rimHeight = 10f;
    [Min(0f), Tooltip("Level ground around a capital beyond its square, in meters (on average; room for its wall).")]
    public float capitalMargin = 7f;
    [Min(0f), Tooltip("Level ground around another castle beyond its square, in meters (on average).")]
    public float castleMargin = 5f;
    [Min(0f), Tooltip("Level ground around a garden beyond its square, in meters (on average: each garden's outline is irregular).")]
    public float gardenMargin = 1.5f;
    [Min(0.5f), Tooltip("Width of the blend from a castle's level ground back to the hills, in meters.")]
    public float blend = 8f;
    [Min(0.5f), Tooltip("Width of the blend from a garden's level ground back to the hills, in meters.")]
    public float gardenBlend = 4f;
    [Min(0f), Tooltip("Castles stand this many meters above the land around them (a raised plateau). Applied by Shape only.")]
    public float castleRaise;
    [Min(0f), Tooltip("How far the terraces' outlines bulge and dent (castles and gardens), in meters: larger = less round.")]
    public float warp = 3f;

    [Header("Erosion (stream power, as the lab's Stream Power Erosion tool; run by Shape)")]
    [Range(0, 200), Tooltip("Erosion steps run by Shape, on the land before the squares are levelled (0 = no erosion).")]
    public int erosionIterations = 50;
    [Range(0f, 0.1f), Tooltip("K: how easily the ground erodes. Above ~0.05 the hills wash away.")]
    public float erodibility = 0.02f;
    [Range(0.2f, 0.8f), Tooltip("m: how much the drainage area matters (0.5 usual).")]
    public float areaExponent = 0.5f;
    [Range(0f, 0.01f), Tooltip("Tiny random bumps (terrain units) so water can pick different paths on smooth slopes.")]
    public float roughness = 0.002f;
    [Range(0f, 0.25f), Tooltip("D: soil creep, rounds hilltops and ridges (0 = off).")]
    public float diffusion = 0.05f;
    [Range(10f, 90f), Tooltip("Slopes steeper than this collapse into scree, in degrees (90 = off).")]
    public float talusAngle = 45f;
    [Min(0f), Tooltip("Rock layers: thickness of one layer (hard rock under soft), in meters (0 = no layers).")]
    public float strataThickness = 1.5f;
    [Range(0f, 1f), Tooltip("Share of each layer that is hard rock.")]
    public float hardShare = 0.35f;
    [Range(0f, 1f), Tooltip("How fast hard rock erodes compared with soft ground (K × this).")]
    public float hardErodibility = 0.2f;
    [Range(10f, 90f), Tooltip("Hard rock stands up to this slope before it collapses, in degrees (ledges, small cliffs).")]
    public float hardTalus = 70f;
    [Min(0f), Tooltip("How far a slow noise raises or lowers the layers, in meters (0 = perfectly flat layers).")]
    public float strataTilt = 1.5f;
    [Range(0f, 1f), Tooltip("Deposition: share of the extra sediment that settles where the flow slows (0 = off).")]
    public float deposition = 0.5f;
    [Min(0f), Tooltip("How much sediment the flow can carry, compared with what it erodes (lower = more settles).")]
    public float sedimentCapacity = 1.5f;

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
    [Range(0f, 1f), Tooltip("Share of the land painted dirt where sediment settles (valley floors, foot of slopes).")]
    public float dirtPatches = 0.12f;
    [Range(5f, 60f), Tooltip("Slopes steeper than this, in degrees, get stone (in patches); steeper than Rock Slope, rock.")]
    public float stoneSlope = 12f;
    [Min(0f), Tooltip("How far the grass round a garden wanders beyond its terrace, in meters (no stone, rock or dirt there).")]
    public float gardenGrass = 4f;
    [Min(0f), Tooltip("Sand round every garden, in meters on average: an irregular band all round, then scattered patches (0 = none).")]
    public float gardenSand = 1.4f;
    [Min(0f), Tooltip("How much a garden's irregular border bows in and out, in meters (0 = straight sides).")]
    public float fieldBend = 0.5f;
    [Range(0f, 45f), Tooltip("How far a garden's irregular border can be turned from its square, in degrees (about; each garden its own).")]
    public float fieldTurn = 4f;
    [Min(0f), Tooltip("How far a garden's irregular border reaches beyond its square, in meters (the square itself is always soil).")]
    public float fieldGrow = 0.6f;
    [Tooltip("Paving of the road brush: kept on the terrain so the brush can paint it (Paint itself does not use it).")]
    public TerrainLayer roadCentre;
    [Tooltip("Kerbs of the road brush: kept on the terrain so the brush can paint them (Paint itself does not use them).")]
    public TerrainLayer roadBorder;
    [Tooltip("Water, painted where the water collects on the final land: streams and ponds (empty = none; nothing flows).")]
    public TerrainLayer water;
    [Min(1f), Tooltip("A stream starts where this much land drains through a point, in square meters (larger = fewer streams).")]
    public float streamArea = 300f;
    [Min(0f), Tooltip("Width of the streams, in meters.")]
    public float streamWidth = 0.8f;
    [Min(0f), Tooltip("A pit deeper than this, in meters, holds a pond (filled up to its lowest rim).")]
    public float pondDepth = 0.35f;
    [Min(0f), Tooltip("Band of wet, darker grass along the water, in meters.")]
    public float bankWidth = 1.2f;
    [Min(0f), Tooltip("Width of the dirt edge round stone and rock, in meters (0 = none).")]
    public float rockEdge = 1f;
    [Range(0f, 1f), Tooltip("Share of the stone and rock edges that get dirt (the rest stays grass).")]
    public float rockEdgeShare = 0.8f;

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
        float top = baseHeight + hillHeight + castleRaise + (rimWidth > 0f ? rimHeight * 1.55f : 0f);
        if (top > data.size.y)
            Debug.LogWarning($"KingdomTerrainShaper: the land can reach {top:F0} m but the terrain is {data.size.y:F0} m tall (Terrain Settings > Terrain Height): the peaks are cut.");
        if (baseHeight - hillHeight < 0f)
            Debug.LogWarning("KingdomTerrainShaper: Base Height is lower than Hill Height: the valleys are cut flat at 0 m.");

        var size = data.size;
        var origin = Terrain.GetPosition();
        foreach (var (rect, _) in board.Castles)                 // the first castle is the red capital (the blue one is its half-turn image)
        {
            float t = 0.5f * ((rect.center.x - origin.x) / size.x + (rect.center.y - origin.z) / size.z);
            capitalReach = Mathf.Max(0.05f, Mathf.Abs(2f * t - 1f));
            break;
        }
        return Settle(data, board, local => Land(local, size), "terrain shaped", true, true, castleRaise);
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
        return Settle(data, board, local => Sample(land, local, size), "squares levelled on the current land (made symmetric)", false, false, 0f);
    }

    /// <summary>
    /// The land after stream power erosion (<see cref="KingdomErosion.Erode"/>), averaged with its half-turn image so both
    /// kingdoms keep the same land. Erodes the land alone, before any square is levelled.
    /// </summary>
    System.Func<Vector2, float> Eroded(TerrainData data, System.Func<Vector2, float> land)
    {
        int n = data.heightmapResolution;
        var size = data.size;
        var h = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                h[z, x] = Mathf.Clamp01(land(new Vector2(x * size.x / (n - 1), z * size.z / (n - 1))) / size.y);
        var tilt = new float[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                tilt[z * n + x] = StrataTilt(new Vector2(x * size.x / (n - 1), z * size.z / (n - 1)), size);
        KingdomErosion.Erode(h, erosionIterations, erodibility, areaExponent, roughness, diffusion, talusAngle,
                             size.x / (n - 1), size.y, seed, tilt, strataThickness, hardShare, hardErodibility, hardTalus,
                             deposition, sedimentCapacity);
        var eroded = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                eroded[z, x] = 0.5f * (h[z, x] + h[n - 1 - z, n - 1 - x]) * size.y;
        return local => Sample(eroded, local, size);
    }

    /// <summary>How far the rock layers are raised at a point (terrain coordinates), in meters: a slow noise, the same at
    /// the point's half-turn image.</summary>
    float StrataTilt(Vector2 local, Vector3 size)
    {
        var mirror = new Vector2(size.x, size.z) - local;
        float f = 1f / (2f * hillScale);
        return (Fbm(local, seed + 71, f) + Fbm(mirror, seed + 71, f) - 1f) * 2f * strataTilt;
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

    /// <summary>
    /// Chooses the squares and levels them. With <paramref name="choose"/>: the land is written as it is, the board places
    /// its castles and gardens there (on ground flat by nature, see the board's Max Slope settings) and saves that layout;
    /// without it, the board's saved squares are kept. Then the land is written again, levelled under those squares.
    /// The saved layout is what Play mode uses, so the squares cannot move once the land is levelled.
    /// </summary>
    string Settle(TerrainData data, KingdomBoard board, System.Func<Vector2, float> land, string what, bool choose, bool erode, float raise)
    {
        if (erode && erosionIterations > 0)
        {
            land = Eroded(data, land);                                            // the land itself is eroded, then the
            what += $", eroded ({erosionIterations} steps)";                     // squares are levelled on it
        }
        var none = new List<(RectInt rect, string owner)>();
        if (choose || !board.HasSavedLayout)
        {
            board.ForgetLayout();
            Heights(data, none, none, land, 0f);                                      // the land itself
            board.Relayout();
            board.SaveLayout();                                                   // the squares it suggests, kept from now on
        }
        var castles = Read(board.Castles);
        var gardens = Read(board.Gardens);
        Heights(data, castles, gardens, land, raise);
        board.Relayout();
        return $"{what}: {castles.Count} castles and {gardens.Count} gardens on level ground" +
               (choose ? " (chosen on the land itself, layout saved in the board)" : " (the board's saved layout)");
    }

    static List<(RectInt rect, string owner)> Read(IEnumerable<(RectInt rect, string owner)> squares) => squares.ToList();

    void Heights(TerrainData data, List<(RectInt rect, string owner)> castles, List<(RectInt rect, string owner)> gardens, System.Func<Vector2, float> land, float raise)
    {
        int n = data.heightmapResolution;
        var size = data.size;
        var origin = Terrain.GetPosition();
        var heights = new float[n, n];
        var origin2 = new Vector2(origin.x, origin.z);
        // Every square gets a terrace of its own irregular outline (key: gardens 0, 1, …; castles 100, 101, …).
        var level = new List<(RectInt rect, int key, float margin, float blend, float height)>();
        string previous = null;
        for (int j = 0; j < castles.Count; j++)
        {
            var (r, owner) = castles[j];
            bool capital = owner != previous;                                   // each kingdom's first castle is its capital
            previous = owner;
            level.Add((r, 100 + j, capital ? capitalMargin : castleMargin, blend, land(r.center - origin2) + raise));
        }
        for (int i = 0; i < gardens.Count; i++)
            level.Add((gardens[i].rect, i, gardenMargin, gardenBlend, land(gardens[i].rect.center - origin2)));

        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var local = new Vector2(x * size.x / (n - 1), z * size.z / (n - 1));
                float h = land(local);
                var p = origin2 + local;
                foreach (var (rect, key, margin, blendWidth, height) in level)
                {
                    if (Away(rect, p) >= ReachMax(margin, blendWidth)) continue;
                    float d = WarpedAway(rect, p, key);
                    Terrace(key, p, margin, blendWidth, out float flat, out float width);
                    if (d < flat + width) h = Mathf.Lerp(h, height, Smooth(1f - Mathf.Clamp01((d - flat) / width)));
                }
                foreach (var (rect, _, _, _, height) in level)                  // a neighbour's terrace never tilts a square
                    if (Away(rect, p) < 0.5f) h = height;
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
        float t = 0.5f * (local.x / size.x + local.y / size.z);          // 0 at the red corner, 1 at the blue corner
        float u = Mathf.Min(1f, Mathf.Abs(2f * t - 1f) / capitalReach);  // 0 at the border, 1 at the capitals and behind them
        float h = baseHeight + valleyHeight * Mathf.Pow(u, valleyShape) + (hills - 0.5f) * 2f * hillHeight * (1f - u * u);
        float edge = Mathf.Min(Mathf.Min(local.x, local.y), Mathf.Min(size.x - local.x, size.z - local.y));
        if (rimWidth > 0f && edge < rimWidth)
        {
            float rough = 0.5f * (Fbm(local, seed + 5, 2.7f / hillScale) + Fbm(mirror, seed + 5, 2.7f / hillScale));
            h += rimHeight * Smooth(1f - edge / rimWidth) * (0.45f + 1.1f * rough);
        }
        return h;
    }

    /// <summary>Distance from a point to a square (0 inside).</summary>
    static float Away(RectInt r, Vector2 p)
    {
        float dx = Mathf.Max(r.xMin - p.x, Mathf.Max(p.x - r.xMax, 0f));
        float dz = Mathf.Max(r.yMin - p.y, Mathf.Max(p.y - r.yMax, 0f));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// The level ground round square <paramref name="key"/>, seen from point p: flat out to <paramref name="flat"/> meters
    /// from the square, then blending back to the hills over <paramref name="width"/> meters. Both wander with a noise of
    /// the square's own (flat 0.5 to 2 × margin but at least 1.2 m, room for a turned field, width 0.7 to 1.6 × blend, at least 2 m).
    /// </summary>
    void Terrace(int key, Vector2 p, float margin, float blendWidth, out float flat, out float width)
    {
        flat = Mathf.Max(1.2f, margin * (0.5f + 3f * (Fbm(p, seed + 41 + 13 * key, 1f / 4f) - 0.25f)));
        width = blendWidth * (0.7f + 1.8f * (Fbm(p, seed + 43 + 13 * key, 1f / 5f) - 0.25f));
        width = Mathf.Max(2f, width);                                           // no little cliffs
    }

    /// <summary>
    /// Distance from p to the square, measured from a point pushed up to warp meters by a noise of the square's own (a
    /// domain warp): the outline bulges and dents instead of staying round. Next to the square (under 1 m) the plain
    /// distance is kept, so the square itself always stays flat.
    /// </summary>
    float WarpedAway(RectInt rect, Vector2 p, int key)
    {
        float plain = Away(rect, p);
        // One smooth octave, slow enough that the warp never folds the land over itself (no creases).
        float f = 1f / 10f, sx = (seed + 51 + 13 * key) * 13.17f, sz = (seed + 53 + 13 * key) * 5.71f;
        var push = new Vector2(Mathf.PerlinNoise(p.x * f + sx, p.y * f + sz) - 0.5f, Mathf.PerlinNoise(p.x * f + sz, p.y * f + sx + 7.3f) - 0.5f) * (2f * warp);
        return Mathf.Lerp(plain, Away(rect, p + push), Mathf.Clamp01(plain));
    }

    /// <summary>
    /// Signed distance (meters, negative inside) to garden i's field: the square itself (where the plants grow, always
    /// all soil), plus an irregular border on top of it: the square turned by a few degrees (fieldTurn), its sides bowed
    /// by a slow noise (fieldBend), its corners rounded, its edge a little ragged and grown by fieldGrow; each field its own.
    /// </summary>
    float FieldDistance(RectInt rect, Vector2 p, int i) => Outline(rect, p, i, fieldBend, fieldTurn, fieldGrow);

    /// <summary>The square plus an irregular border of its own (key), as in <see cref="FieldDistance"/>.</summary>
    float Outline(RectInt rect, Vector2 p, int i, float bend, float turnDegrees, float grow)
    {
        var c = rect.center;
        float turn = (Mathf.PerlinNoise(i * 0.618f + 0.31f, seed * 0.37f + 0.5f) - 0.5f) * 4f * turnDegrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
        var v = p - c;
        var local = new Vector2(cos * v.x - sin * v.y, sin * v.x + cos * v.y);
        float f = 1f / 3f, sx = (seed + 57 + 13 * i) * 13.17f, sz = (seed + 59 + 13 * i) * 5.71f;
        local += new Vector2(Mathf.PerlinNoise(p.x * f + sx, p.y * f + sz) - 0.5f, Mathf.PerlinNoise(p.x * f + sz, p.y * f + sx + 7.3f) - 0.5f) * (3f * bend);
        float corner = 0.25f * Mathf.Min(rect.width, rect.height);
        float qx = Mathf.Abs(local.x) - (0.5f * rect.width - corner), qz = Mathf.Abs(local.y) - (0.5f * rect.height - corner);
        float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qz, 0f) * Mathf.Max(qz, 0f));
        float distance = outside + Mathf.Min(Mathf.Max(qx, qz), 0f) - corner;
        float border = distance - grow + (Fbm(p, seed + 61 + 13 * i, 1.3f) - 0.5f) * 0.25f;  // a slightly ragged edge, about ±0.05 m
        float sx2 = Mathf.Abs(v.x) - 0.5f * rect.width, sz2 = Mathf.Abs(v.y) - 0.5f * rect.height;   // the square, as it is
        float square = Mathf.Sqrt(Mathf.Max(sx2, 0f) * Mathf.Max(sx2, 0f) + Mathf.Max(sz2, 0f) * Mathf.Max(sz2, 0f)) + Mathf.Min(Mathf.Max(sx2, sz2), 0f);
        return Mathf.Min(square, border);
    }

    /// <summary>
    /// Sand round a square (key: gardens 0, 1, …; castles 100, 101, …): measured from its outline (the square plus a
    /// border of grow metres bowed by bend) seen from a slightly warped point, so it never runs parallel to it yet no side
    /// gets more than the others: small lobes whose width swings between 0.75 and 1.25 × width, then a few scattered
    /// patches that thin out. The noise scales with width, so a castle's wide band looks like a garden's narrow one.
    /// </summary>
    float SandAround(RectInt rect, Vector2 q, int key, float width, float bend, float grow)
    {
        if (width <= 0f) return 0f;
        float f = 1f / (1.8f * width), sx = (seed + 67 + 13 * key) * 13.17f, sz = (seed + 69 + 13 * key) * 5.71f;
        var push = new Vector2(Mathf.PerlinNoise(q.x * f + sx, q.y * f + sz) - 0.5f, Mathf.PerlinNoise(q.x * f + sz, q.y * f + sx + 7.3f) - 0.5f) * (0.5f * width);
        float edge = Outline(rect, q + push, key, bend, fieldTurn, grow);
        float lobes = Mathf.Clamp(0.75f + 1f * (Fbm(q, seed + 47 + 13 * key, 1f / (1.4f * width)) - 0.25f), 0.75f, 1.25f);
        float sandy = width * lobes;
        float band = Mathf.Clamp01((0.3f + sandy - edge) / 0.8f);
        float speck = Fbm(q, seed + 63 + 13 * key, 1f / (0.85f * width));
        float patches = Mathf.Clamp01((speck - 0.52f - 0.3f * (edge - sandy) / width) * 5f);
        return Mathf.Max(band, 0.9f * patches);
    }

    float ReachMax(float margin, float blendWidth) => margin * 2.5f + blendWidth * 2f + warp + 0.5f;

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
        int g = Index(grass), gd = Index(grassDark), r = Index(rock), d = Index(path), s = Index(stone), o = Index(soilLayer), wl = Index(water);
        Index(roadCentre);
        Index(roadBorder);
        data.terrainLayers = layers.ToArray();

        var gardens = Read(board.Gardens);
        var castlePlaces = new List<(RectInt rect, float margin)>();
        string previous = null;
        foreach (var (rect, owner) in board.Castles)
        {
            bool capital = owner != previous;                                   // each kingdom's first castle is its capital
            previous = owner;
            castlePlaces.Add((rect, capital ? capitalMargin : castleMargin));
        }
        var size = data.size;
        var origin = Terrain.GetPosition();
        int n = data.alphamapResolution, count = layers.Count;
        // Stone and rock first, alone: their edge (a dilation, minus themselves) gets the dirt.
        var hard = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (z + 0.5f) / n;
                var q = new Vector2(origin.x + u * size.x, origin.z + v * size.z);
                hard[z, x] = Mathf.Max(StoneAmount(data, u, v, q, s), RockAmount(data, u, v, r));
            }
        var spread = Dilate(hard, Mathf.RoundToInt(rockEdge / (size.x / n)));
        float gateAt = EdgeGate(origin, size);

        // Where the water collects on the final land (KingdomErosion.Water): streams where enough land drains through,
        // ponds in the pits; then a band of wet grass along them. On the heightmap grid, read back per pixel below.
        int hn = data.heightmapResolution;
        float cell = size.x / (hn - 1);
        float[,] wet = null, bank = null;
        var heights = data.GetHeights(0, 0, hn, hn);
        for (int z = 0; z < hn; z++)
            for (int x = 0; x < hn; x++)
                heights[z, x] *= size.y;
        KingdomErosion.Water(heights, cell, areaExponent, sedimentCapacity, out var depth, out var area, out var sediment);
        // Sediment: dirt on the dirtPatches share of the land where most settles, softened over a few points.
        var settledDirt = SedimentShare(sediment, dirtPatches);
        if (wl >= 0)
        {
            var stream = new float[hn, hn];
            float start = Mathf.Log10(streamArea / (cell * cell));
            for (int z = 0; z < hn; z++)
                for (int x = 0; x < hn; x++)
                    stream[z, x] = Mathf.Clamp01((Mathf.Log10(area[z, x]) - start) * 2f)    // fades in over half a decade,
                                 * Mathf.Clamp01(1f - depth[z, x] / 0.03f);                  // only where it runs downhill (not
                                                                                             // across a filled flat: straight lines)
            wet = Dilate(stream, Mathf.RoundToInt(0.5f * streamWidth / cell));
            for (int z = 0; z < hn; z++)
                for (int x = 0; x < hn; x++)
                    wet[z, x] = Mathf.Max(wet[z, x], Mathf.Clamp01((depth[z, x] - pondDepth) / 0.05f));   // ponds
            bank = Dilate(wet, Mathf.RoundToInt(bankWidth / cell));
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
                {
                    int sz = Mathf.Clamp(Mathf.RoundToInt(v * (hn - 1)), 0, hn - 1), sx = Mathf.Clamp(Mathf.RoundToInt(u * (hn - 1)), 0, hn - 1);
                    Blend(w, d, 0.85f * settledDirt[sz, sx]);                    // dirt where sediment settles
                }
                Blend(w, s, StoneAmount(data, u, v, q, s));                      // stone on the slopes, in patches
                Blend(w, r, RockAmount(data, u, v, r));                           // rock on the steepest slopes
                float edge = Mathf.Clamp01(spread[z, x] - hard[z, x]);           // just outside the stone and rock
                if (edge > 0f) Blend(w, d, edge * Mathf.Clamp01((Fbm(q, seed + 17, 1f / 7f) - gateAt) * 12f));   // dirt on most of that edge
                Blend(w, d, Mathf.Clamp01((borderBand + 2f * patch - Mathf.Abs(board.SignedDepth(p))) / 1.5f) * 0.85f);
                if (wet != null)
                {
                    // read a little off to the side, by a smooth noise, so the 8-direction streams meander
                    float wx = (Mathf.PerlinNoise(q.x * 0.35f + 11.3f, q.y * 0.35f + 4.7f) - 0.5f) * 2f * streamWidth;
                    float wz = (Mathf.PerlinNoise(q.x * 0.35f + 2.9f, q.y * 0.35f + 17.1f) - 0.5f) * 2f * streamWidth;
                    int hz = Mathf.Clamp(Mathf.RoundToInt(v * (hn - 1) + wz / cell), 0, hn - 1), hx = Mathf.Clamp(Mathf.RoundToInt(u * (hn - 1) + wx / cell), 0, hn - 1);
                    float dry = 1f;                                               // no water on a castle's place
                    foreach (var (rect, margin) in castlePlaces) dry = Mathf.Min(dry, Mathf.Clamp01((Away(rect, q) - margin) / 3f));
                    if (gd >= 0) Blend(w, gd, 0.7f * dry * Mathf.Clamp01(bank[hz, hx] - wet[hz, hx]));   // wet grass along it
                    Blend(w, wl, dry * wet[hz, hx]);                              // streams and ponds
                }
                for (int j = 0; j < castlePlaces.Count; j++)                    // sand on each castle's place: its square,
                {                                                                 // then an irregular band of its own round it
                    var (rect, margin) = castlePlaces[j];
                    if (Away(rect, q) > 2f * margin + 3f) continue;
                    Blend(w, d, SandAround(rect, q, 100 + j, 0.5f * margin, fieldBend, 0f));
                }

                for (int i = 0; i < gardens.Count; i++)
                {
                    var rect = gardens[i].rect;
                    float away = Away(rect, q);                                      // 0 on the garden
                    if (away > ReachMax(gardenMargin, gardenBlend) + gardenGrass + 3f) continue;
                    float bent = WarpedAway(rect, q, i);                             // the same irregular outline as its terrace
                    // The grass round it follows the garden's own irregular terrace (its flat part and half its slope),
                    // give or take gardenGrass with another noise, never under 1 m; its fading edge wanders too.
                    Terrace(i, q, gardenMargin, gardenBlend, out float flat, out float width);
                    float wander = Fbm(q, seed + 31 + 13 * i, 1f / 3f);
                    float reach = Mathf.Max(1f, flat + 0.5f * width + gardenGrass * (2f * wander - 1f));
                    float fade = 1f + 2f * Fbm(q, seed + 37 + 13 * i, 1f / 2f);
                    float grassy = Mathf.Clamp01((reach + fade - bent) / fade);       // grass and dark grass only
                    float keep = w[g] + (gd >= 0 ? w[gd] : 0f);
                    for (int k = 0; k < count; k++) if (k != g && k != gd) w[k] *= 1f - grassy;
                    float taken = grassy * (1f - keep);                             // what is taken goes back to the meadow
                    float dark = gd >= 0 ? Mathf.Clamp01((meadow - 0.47f) * 6f) : 0f;  // of that place, light or dark grass
                    w[g] += taken * (1f - dark);
                    if (gd >= 0) w[gd] += taken * dark;
                }
                for (int i = 0; i < gardens.Count; i++)                          // after every clearing, so none erases them
                {
                    var rect = gardens[i].rect;
                    if (Away(rect, q) > 3.5f * gardenSand + fieldBend + fieldGrow + 3f) continue;
                    Blend(w, d, SandAround(rect, q, i, gardenSand, fieldBend, fieldGrow));   // sand all round, a little irregular
                }
                foreach (var (rect, _) in castlePlaces)                          // each castle's own square stays all sand
                    if (Away(rect, q) <= 0f) Blend(w, d, 1f);
                for (int i = 0; i < gardens.Count; i++)                          // last, so no neighbour's sand covers it
                {
                    if (Away(gardens[i].rect, q) > fieldBend + fieldGrow + 2f) continue;
                    Blend(w, o, Mathf.Clamp01((0.3f - FieldDistance(gardens[i].rect, q, i)) / 0.25f));   // the field itself: soil
                }
                for (int k = 0; k < count; k++) maps[z, x, k] = w[k];
            }
        data.SetAlphamaps(0, 0, maps);
        return $"terrain painted with {count} layers ({string.Join(", ", layers.Select(l => l.name))})";
    }

    /// <summary>Stone where a slope cuts through hard rock (the erosion's layers), or in noise patches without layers.</summary>
    float StoneAmount(TerrainData data, float u, float v, Vector2 q, int layer)
    {
        if (layer < 0) return 0f;
        float crag;
        if (strataThickness > 0f && hardShare > 0f)
        {
            var local = new Vector2(u * data.size.x, v * data.size.z);
            crag = KingdomErosion.Hardness(data.GetInterpolatedHeight(u, v) + StrataTilt(local, data.size), strataThickness, hardShare);
        }
        else crag = Fbm(q, seed + 11, 4f / hillScale);
        return Mathf.Clamp01((data.GetSteepness(u, v) - stoneSlope) / 4f + 2f * (crag - 0.5f));
    }

    float RockAmount(TerrainData data, float u, float v, int layer) =>
        layer < 0 ? 0f : Mathf.Clamp01((data.GetSteepness(u, v) - rockSlope) / 6f);

    /// <summary>The value of the edge noise above which a point gets dirt: its (1 − rockEdgeShare) quantile over the map.</summary>
    float EdgeGate(Vector3 origin, Vector3 size)
    {
        if (rockEdgeShare >= 1f) return -1f;
        if (rockEdgeShare <= 0f) return 2f;
        var values = new float[64 * 64];
        for (int j = 0; j < 64; j++)
            for (int i = 0; i < 64; i++)
                values[j * 64 + i] = Fbm(new Vector2(origin.x + (i + 0.5f) / 64f * size.x, origin.z + (j + 0.5f) / 64f * size.z), seed + 17, 1f / 7f);
        System.Array.Sort(values);
        return values[Mathf.Clamp(Mathf.RoundToInt((1f - rockEdgeShare) * values.Length), 0, values.Length - 1)];
    }

    /// <summary>
    /// 0..1 where sediment settles: full on the given share of the points where most settles, fading in from half that
    /// amount, then a 5 × 5 box blur so it reads as patches, not single points.
    /// </summary>
    static float[,] SedimentShare(float[,] sediment, float share)
    {
        int rows = sediment.GetLength(0), cols = sediment.GetLength(1);
        var result = new float[rows, cols];
        if (share <= 0f) return result;
        var values = new float[rows * cols];
        int k = 0;
        foreach (float value in sediment) values[k++] = value;
        System.Array.Sort(values);
        float full = values[Mathf.Clamp(Mathf.RoundToInt((1f - share) * values.Length), 0, values.Length - 1)];
        if (full <= 0f) return result;
        var raw = new float[rows, cols];
        for (int z = 0; z < rows; z++)
            for (int x = 0; x < cols; x++)
                raw[z, x] = Mathf.Clamp01((sediment[z, x] / full - 0.5f) * 2f);
        for (int z = 0; z < rows; z++)
            for (int x = 0; x < cols; x++)
            {
                float sum = 0f;
                int count = 0;
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int zz = z + dz, xx = x + dx;
                        if (zz < 0 || xx < 0 || zz >= rows || xx >= cols) continue;
                        sum += raw[zz, xx];
                        count++;
                    }
                result[z, x] = Mathf.Clamp01(1.5f * sum / count);
            }
        return result;
    }

    /// <summary>Square dilation (max over a (2r+1)² window), done as two 1D passes.</summary>
    static float[,] Dilate(float[,] a, int r)
    {
        int n = a.GetLength(0), m = a.GetLength(1);
        if (r <= 0) return a;
        var row = new float[n, m];
        var result = new float[n, m];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < m; x++)
            {
                float best = 0f;
                for (int k = Mathf.Max(0, x - r); k <= Mathf.Min(m - 1, x + r); k++) best = Mathf.Max(best, a[z, k]);
                row[z, x] = best;
            }
        for (int z = 0; z < n; z++)
            for (int x = 0; x < m; x++)
            {
                float best = 0f;
                for (int k = Mathf.Max(0, z - r); k <= Mathf.Min(n - 1, z + r); k++) best = Mathf.Max(best, row[k, x]);
                result[z, x] = best;
            }
        return result;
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
