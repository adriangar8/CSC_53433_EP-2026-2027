using UnityEngine;

/// <summary>
/// Decorative mountains round the board: a terrain band <see cref="band"/> metres wide on every side of the map,
/// shaped by a generative model (Terrain Diffusion, the lab's AI Terrain Generator model) and painted with our flat-colour
/// layers. Pure scenery: no collider, not part of the EvoSim world, so soldiers never go there.
/// </summary>
/// <remarks>
/// <para>The model. Terrain Diffusion turns a coarse height sketch into realistic relief (trained on real elevation data).
/// Our sketch is a basin: the board's square low (lowland), the band round it rising to realPeak. The model invents the
/// ridges and valleys; we only keep those: the result minus a broad blur of it (its big trend is just our sketch),
/// 0 at the band's 2nd percentile, 1 at its 98th.</para>
/// <para>Heights. At a point at distance d outside the board (the edge of the board is d = 0):
/// h = edge(p) + peakHeight · s(d / band) · (baseRise + (1 − baseRise) · relief(p)), where edge(p) is the board's height at
/// the closest point of its edge and s the smoothstep. So the mountains start exactly at the board's edge height, stay low
/// close to it (the board stays in view) and reach peakHeight only at the outer edge. Under the board the mountains are
/// cut away (terrain holes), except a one-cell rim that follows the board's surface 5 cm under it, so no gap shows and
/// the normals at the seam match the board's.</para>
/// <para>Look: a heightmap about as fine as the board's (resolution 1025 for about 290 m: 0.29 m cells, the board has
/// 0.375 m), so the two meshes meet on nearly the same vertices and no crease shows at the seam; and our flat-colour
/// layers: grass and dark-grass meadows, stone on steep slopes and near the tops, rock on the steepest.</para>
/// <para>The buttons (Editor/KingdomSurroundingsEditor.cs): Preview without AI (a noise relief, to check size and heights),
/// Write AI job, and Import AI result after running the model on a GPU machine.</para>
/// </remarks>
public class KingdomSurroundings : MonoBehaviour
{
    [Tooltip("The board's terrain; the mountains go round it.")]
    public Terrain map;

    [Header("Shape")]
    [Min(5f), Tooltip("Width of the mountain band on each side of the board, in meters.")]
    public float band = 50f;
    [Min(0f), Tooltip("How high the mountains rise above the board's edge at the outer edge, in meters.")]
    public float peakHeight = 15f;
    [Range(0f, 1f), Tooltip("Share of the peak height reached everywhere at the outer edge (the rest comes from the relief).")]
    public float baseRise = 0.3f;
    [Tooltip("Heightmap resolution of the mountains (2^n + 1). Keep it close to the board's cell size (1025 = 0.29 m) so the seam does not show.")]
    public int resolution = 1025;

    [Header("Terrain Diffusion (the model)")]
    [Range(4, 16), Tooltip("Sketch cells per side sent to the model (each stands for 7.7 km of real land).")]
    public int sketchCells = 8;
    [Range(300f, 6000f), Tooltip("How tall the ring is in the real world for the model, in meters: ~500 hills, ~2500 mountains.")]
    public float realPeak = 2000f;
    [Range(0.01f, 1f), Tooltip("Noise mixed into the sketch: low follows it, high invents more (0.05 is the lab's default).")]
    public float noise = 0.05f;
    [Min(0), Tooltip("Another seed, another variation.")]
    public int seed = 0;

    [Header("Paint")]
    public TerrainLayer grass;
    public TerrainLayer grassDark;
    public TerrainLayer stone;
    public TerrainLayer rock;
    [Range(0f, 90f), Tooltip("Stone on slopes steeper than this, in degrees.")]
    public float stoneSlope = 24f;
    [Range(0f, 90f), Tooltip("Rock on slopes steeper than this, in degrees.")]
    public float rockSlope = 38f;
    [Range(0f, 1f), Tooltip("Stone above this share of the peak height (light tops).")]
    public float stoneHigh = 0.75f;
    [Min(0f), Tooltip("Over this distance from the board, in meters, the mountains' paint fades from the board's own paint at its edge.")]
    public float blendWidth = 8f;

    public const float Lowland = 100f;                                         // the board, for the model, in meters

    public Vector2 BoardSize => map != null ? new Vector2(map.terrainData.size.x, map.terrainData.size.z) : new Vector2(192f, 192f);

    /// <summary>
    /// The band actually used: as close to <see cref="band"/> as lets the heightmap's grid lines fall exactly on the
    /// board's edges (so the mountains meet the board on shared vertices), e.g. 50.3 m for 50 m at resolution 129.
    /// </summary>
    public float Band
    {
        get
        {
            int cells = resolution - 1;
            float board = BoardSize.x;
            int inside = Mathf.Clamp(Mathf.RoundToInt(board * cells / (board + 2f * band)), 2, cells - 2);
            if ((cells - inside) % 2 != 0) inside--;                         // the same number of cells on both sides
            return 0.5f * (cells - inside) * board / inside;
        }
    }

    public float Total => BoardSize.x + 2f * Band;

    /// <summary>The sketch for the model: n × n heights in real meters, row 0 at the front (z = 0).</summary>
    public float[] Sketch()
    {
        int n = sketchCells;
        var sketch = new float[n * n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                var p = new Vector2((j + 0.5f) / n * Total - Band, (i + 0.5f) / n * Total - Band);   // board coordinates
                sketch[i * n + j] = Lowland + (realPeak - Lowland) * Smooth(Outside(p) / Band);
            }
        return sketch;
    }

    /// <summary>
    /// Heights of the mountains (0..1 of <paramref name="height"/>, resolution × resolution, row = z) from a relief (same size,
    /// 0..1), and which cells are holes (false = hole, under the board).
    /// </summary>
    public float[,] Compose(float[,] relief, float height, out bool[,] solid)
    {
        int res = resolution;
        float band = Band, cell = Total / (res - 1), eps = 0.01f;
        var mapData = map.terrainData;
        var board = BoardSize;
        var h = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                var p = new Vector2(x * cell - band, z * cell - band);
                float d = Outside(p);
                var q = new Vector2(Mathf.Clamp(p.x, 0f, board.x), Mathf.Clamp(p.y, 0f, board.y));
                float edge = mapData.GetInterpolatedHeight(q.x / board.x, q.y / board.y);
                bool under = p.x > eps && p.y > eps && p.x < board.x - eps && p.y < board.y - eps;
                // The board's slope across its edge, carried on outwards and faded over blendWidth, so the ground keeps
                // its slope through the seam (no crease in the shading where the two terrains meet).
                float carry = 0f;
                if (!under && d > 0f)
                {
                    var inward = (q - p) / d;
                    var inside = q + 2f * inward;
                    float slope = (edge - mapData.GetInterpolatedHeight(inside.x / board.x, inside.y / board.y)) / 2f;
                    carry = slope * d * (1f - Smooth(d / Mathf.Max(0.1f, blendWidth)));
                }
                float metres = under                                                // the rim: the board's own surface, just under it
                    ? mapData.GetInterpolatedHeight(p.x / board.x, p.y / board.y) - 0.05f
                    : edge + carry + peakHeight * Smooth(d / band) * (baseRise + (1f - baseRise) * relief[z, x]);   // on the edge: = board
                h[z, x] = Mathf.Clamp01(metres / height);
            }
        solid = new bool[res - 1, res - 1];
        for (int z = 0; z < res - 1; z++)
            for (int x = 0; x < res - 1; x++)
            {
                // A cell is cut away when it lies inside the board by more than one cell.
                float x0 = x * cell - band, x1 = x0 + cell, z0 = z * cell - band, z1 = z0 + cell;
                x0 += 0.01f; z0 += 0.01f; x1 -= 0.01f; z1 -= 0.01f;
                bool under = x0 >= cell && z0 >= cell && x1 <= board.x - cell && z1 <= board.y - cell;
                solid[z, x] = !under;
            }
        return h;
    }

    /// <summary>A noise relief (ridged fBm), to preview the mountains without the model.</summary>
    public float[,] NoiseRelief()
    {
        int res = resolution;
        var r = new float[res, res];
        float cell = Total / (res - 1);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float sum = 0f, amp = 0.5f, f = 1f / 40f;
                for (int o = 0; o < 4; o++)
                {
                    float b = Mathf.PerlinNoise(x * cell * f + seed * 7.1f + 3.3f, z * cell * f + seed * 3.7f + 9.1f);
                    sum += amp * (1f - Mathf.Abs(2f * b - 1f));
                    amp *= 0.5f;
                    f *= 2f;
                }
                r[z, x] = Mathf.Clamp01((sum - 0.35f) / 0.5f);
            }
        return r;
    }

    /// <summary>
    /// The mountains' layers: the board's own, in the same order (so its paint can be carried over the seam), plus ours if
    /// the board lacks one.
    /// </summary>
    public TerrainLayer[] Layers()
    {
        var list = new System.Collections.Generic.List<TerrainLayer>(map.terrainData.terrainLayers);
        foreach (var layer in new[] { grass, grassDark, stone, rock })
            if (layer != null && !list.Contains(layer)) list.Add(layer);
        return list.ToArray();
    }

    /// <summary>
    /// Paint weights for the mountains (alphamap res × res × the layers of <see cref="Layers"/>): grass and dark-grass
    /// meadows, stone on steep slopes and near the tops, rock on the steepest; within blendWidth of the board they fade from
    /// the board's own paint mirrored across its edge (softened over 1.5 m, water and paving read as grass), so no line
    /// shows where the two terrains meet.
    /// </summary>
    public float[,,] Paint(TerrainData data, TerrainLayer[] layers)
    {
        int res = data.alphamapResolution, count = layers.Length;
        int ig = System.Array.IndexOf(layers, grass), igd = System.Array.IndexOf(layers, grassDark);
        int ist = System.Array.IndexOf(layers, stone), irk = System.Array.IndexOf(layers, rock);
        var maps = new float[res, res, count];
        var board = BoardSize;
        var mapData = map.terrainData;
        int boardRes = mapData.alphamapResolution;
        var boardLayers = mapData.terrainLayers;
        // The board's paint, softened over 1.5 m, with
        // water, paving and cobbles counted as grass (they stop at the board's edge).
        var boardPaint = mapData.GetAlphamaps(0, 0, boardRes, boardRes);
        int boardGrass = System.Array.IndexOf(boardLayers, grass);
        for (int k = 0; k < boardLayers.Length; k++)
        {
            string name = boardLayers[k] != null ? boardLayers[k].name : "";
            if (k == boardGrass || boardGrass < 0 || (name != "Water" && name != "Paving" && name != "Cobble")) continue;
            for (int z = 0; z < boardRes; z++)
                for (int x = 0; x < boardRes; x++)
                {
                    boardPaint[z, x, boardGrass] += boardPaint[z, x, k];
                    boardPaint[z, x, k] = 0f;
                }
        }
        boardPaint = Blur(boardPaint, Mathf.Max(1, Mathf.RoundToInt(1.5f / (board.x / boardRes))));
        var own = new float[count];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                float u = (x + 0.5f) / res, v = (z + 0.5f) / res;
                var p = new Vector2(u * Total - Band, v * Total - Band);
                var q = new Vector2(Mathf.Clamp(p.x, 0f, board.x), Mathf.Clamp(p.y, 0f, board.y));
                float edge = mapData.GetInterpolatedHeight(q.x / board.x, q.y / board.y);
                float up = peakHeight > 0f ? (data.GetInterpolatedHeight(u, v) - edge) / peakHeight : 0f;
                float slope = data.GetSteepness(u, v);
                float meadow = Mathf.Clamp01((Mathf.PerlinNoise(p.x / 25f + 4.2f, p.y / 25f + 8.6f) - 0.45f) * 6f);
                float stoneShare = Mathf.Max(Mathf.Clamp01((slope - stoneSlope) / 6f), Mathf.Clamp01((up - stoneHigh) / 0.1f));
                float rockShare = Mathf.Clamp01((slope - rockSlope) / 6f);
                float green = (1f - stoneShare) * (1f - rockShare);
                System.Array.Clear(own, 0, count);
                own[ig] += green * (1f - meadow);
                own[igd] += green * meadow;
                own[ist] += stoneShare * (1f - rockShare);
                own[irk] += rockShare;
                // The board's paint mirrored across its edge (its patches carry on outwards, no stripes), fading into ours.
                float t = blendWidth > 0f ? Smooth(Outside(p) / blendWidth) : 1f;
                var m = new Vector2(Mathf.Clamp(2f * q.x - p.x, 0f, board.x), Mathf.Clamp(2f * q.y - p.y, 0f, board.y));
                float fx = Mathf.Clamp(m.x / board.x * boardRes - 0.5f, 0f, boardRes - 1.001f);
                float fz = Mathf.Clamp(m.y / board.y * boardRes - 0.5f, 0f, boardRes - 1.001f);
                int bx = (int)fx, bz = (int)fz;
                float ax = fx - bx, az = fz - bz;
                int bx1 = Mathf.Min(bx + 1, boardRes - 1), bz1 = Mathf.Min(bz + 1, boardRes - 1);
                for (int k = 0; k < count; k++) maps[z, x, k] = t * own[k];
                for (int k = 0; k < boardLayers.Length; k++)
                {
                    int to = System.Array.IndexOf(layers, boardLayers[k]);
                    if (to < 0) continue;
                    float b = Mathf.Lerp(Mathf.Lerp(boardPaint[bz, bx, k], boardPaint[bz, bx1, k], ax),
                                         Mathf.Lerp(boardPaint[bz1, bx, k], boardPaint[bz1, bx1, k], ax), az);
                    maps[z, x, to] += (1f - t) * b;
                }
            }
        return maps;
    }

    // Box blur of every layer of a paint array (radius r pixels), as two 1D running sums.
    static float[,,] Blur(float[,,] a, int r)
    {
        int rows = a.GetLength(0), cols = a.GetLength(1), layers = a.GetLength(2);
        var tmp = new float[rows, cols, layers];
        var result = new float[rows, cols, layers];
        for (int k = 0; k < layers; k++)
        {
            for (int z = 0; z < rows; z++)
            {
                float sum = 0f; int n = 0;
                for (int x = 0; x <= Mathf.Min(cols - 1, r); x++) { sum += a[z, x, k]; n++; }
                for (int x = 0; x < cols; x++)
                {
                    tmp[z, x, k] = sum / n;
                    int add = x + r + 1, drop = x - r;
                    if (add < cols) { sum += a[z, add, k]; n++; }
                    if (drop >= 0) { sum -= a[z, drop, k]; n--; }
                }
            }
            for (int x = 0; x < cols; x++)
            {
                float sum = 0f; int n = 0;
                for (int z = 0; z <= Mathf.Min(rows - 1, r); z++) { sum += tmp[z, x, k]; n++; }
                for (int z = 0; z < rows; z++)
                {
                    result[z, x, k] = sum / n;
                    int add = z + r + 1, drop = z - r;
                    if (add < rows) { sum += tmp[add, x, k]; n++; }
                    if (drop >= 0) { sum -= tmp[drop, x, k]; n--; }
                }
            }
        }
        return result;
    }

    // Distance from p (board coordinates, meters) to the board's square; 0 inside it.
    float Outside(Vector2 p)
    {
        var board = BoardSize;
        float dx = Mathf.Max(0f, Mathf.Max(-p.x, p.x - board.x));
        float dz = Mathf.Max(0f, Mathf.Max(-p.y, p.y - board.y));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
}
