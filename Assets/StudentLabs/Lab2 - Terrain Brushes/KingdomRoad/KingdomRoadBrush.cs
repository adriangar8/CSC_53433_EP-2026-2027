using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kingdom road brush (lab 2, terrain brushes): a raised road, as Roman roads were built on an embankment. Hold the
/// left mouse button and drag: a paved road with a bank of dirt on each side follows the mouse, raised above the land
/// it crosses. On release the whole road is rebuilt smoothly, starting and ending at the land's own height.
/// </summary>
/// <remarks>
/// <para>Size: the cursor circle (Custom Terrain ▸ Brush Radius, in meters here) is the whole area the brush touches:
/// the road is 0.7 of it on each side (paving in the middle, pavingShare of that, then the dirt banks), the outer 0.3 is
/// the slope from the banks down to the land.</para>
/// <para>Height. The road's base follows the land: at every point of the road, the mean height of the land around it,
/// then averaged along the road over smoothing metres so it climbs and falls gently. On that base the paving is raised
/// by raise (with a slight crown), and each bank is a rounded hump bankHeight higher, the same all along the road; on
/// release the road and its slopes get four passes of a 3 × 3 mean, so no heightmap steps show.
/// By default (raise = 0) the paving stays level with the land and only the banks stand up. The raise grows from 0 over the first rampLength metres and falls back to 0 over the
/// last ones (smoothsteps), and along those ramps the base slides to the land right under the road, so the road
/// leaves and rejoins the land exactly at its own height. While you drag, the road is
/// shown with the ramp at its start only; on release the whole road is rebuilt from the land as it was before the
/// stroke, with both ramps.</para>
/// <para>Path: a cubic B-spline (C2: even its curvature is continuous). The control points are means of the mouse points: the mean of those
/// since the last control point becomes the next one once it is steadiness metres away from it (a mean barely moves
/// with the hand's wobble, so the wobble averages out); the spline runs smoothly among them, from where you clicked to
/// where the mouse is. A spline piece depends only on its four nearest control points, so while you drag only the last
/// few pieces move: those are put back and rebuilt each time the mouse moves, the rest of the road stays still.
/// Everything is measured from the land as it was before the stroke, so building never piles up.</para>
/// <para>Paint: paving in the middle fading into dirt on the banks, the banks fading into the land; the slope down to
/// the land keeps its paint. Z undoes the last stroke. Play mode only, like the other lab brushes; edits in Play mode are kept in the
/// terrain asset.</para>
/// </remarks>
public class KingdomRoadBrush : TerrainBrush
{
    [Header("Look")]
    [Tooltip("Middle of the road (Roman paving).")]
    public TerrainLayer centre;
    [Tooltip("Banks along the road (dirt).")]
    public TerrainLayer border;
    [Range(0.3f, 0.9f), Tooltip("Share of the road's width that is paving; the rest is the two dirt banks.")]
    public float pavingShare = 0.6f;

    [Header("Height")]
    [Range(0f, 2f), Tooltip("How far the paving is raised above the land it crosses, in meters (0 = level with the land).")]
    public float raise = 0f;
    [Range(0f, 1f), Tooltip("How much higher the dirt banks stand than the paving, in meters.")]
    public float bankHeight = 0.5f;
    [Min(0.5f), Tooltip("Length over which the road rises from the land at its start, and returns to it at its end, in meters.")]
    public float rampLength = 5f;
    [Min(0f), Tooltip("The road's base follows the land averaged over this length along the road, in meters (larger = gentler).")]
    public float smoothing = 12f;
    [Range(0f, 0.2f), Tooltip("How much higher the middle of the paving is than its sides, in meters.")]
    public float crown = 0.04f;
    [Min(0.5f), Tooltip("Distance between the spline's control points, in meters (larger = steadier road, wider curves).")]
    public float steadiness = 6f;

    [Header("Controls")]
    public KeyCode undoKey = KeyCode.Z;

    const float Spacing = 0.3f;                                                  // between two points of a stroke, in meters

    readonly List<Vector2> raw = new List<Vector2>();                          // the mouse's path, terrain coordinates (x, z)
    readonly List<Vector2> controls = new List<Vector2>();                     // the spline's control points
    readonly List<Vector2> chunk = new List<Vector2>();                        // mouse points since the last control point
    readonly List<Vector2> stroke = new List<Vector2>();                       // the road's centreline: the spline, sampled
    readonly List<float> along = new List<float>();                            // distance along the stroke
    readonly List<float> baseHeight = new List<float>();
    readonly List<float> ground = new List<float>();                           // the land right under each point
    bool drawing;
    float half, shoulder;
    float[,] land;                                                              // heights before the stroke, meters
    float[,,] savedAlphas;
    float[,] nearest;                                                           // per height point: distance to the road
    float[,] nearestPaint;                                                      // per paint pixel: same
    Terrain unityTerrain;

    TerrainData Data => (unityTerrain != null ? unityTerrain : unityTerrain = GetComponent<Terrain>()).terrainData;

    // Grid coordinates, the other entry point of the Brush interface.
    public override void draw(int x, int z)
    {
        Vector3 world = terrain.grid2world(x, z);
        callDraw(world.x, world.z);
    }

    // Called by CustomTerrain every frame while the mouse button is held on the terrain (world x, z).
    public override void callDraw(float x, float z)
    {
        var here = new Vector2(x - transform.position.x, z - transform.position.z);
        if (!drawing) Begin(here);
        else if (Vector2.Distance(raw[raw.Count - 1], here) >= Spacing)
        {
            raw.Add(here);
            chunk.Add(here);
            // The mean of the mouse points since the last control point (it barely moves with the hand's wobble); once
            // it is steadiness metres from that control point, it becomes the next one.
            Vector2 sum = Vector2.zero;
            foreach (var p in chunk) sum += p;
            Vector2 mean = sum / chunk.Count;
            if (Vector2.Distance(controls[controls.Count - 1], mean) >= steadiness)
            {
                controls.Add(mean);
                chunk.Clear();
            }
            Derive();
            // Preview, smoothed as you draw: only the last stretch moves (the smoothing reaches that far back), so it
            // is put back and rebuilt; the ramp is at the start only until you release.
            float tail = along[along.Count - 1] - (3f * steadiness + 0.5f * smoothing + 3f);
            int first = 0;
            while (first < along.Count - 1 && along[first + 1] < tail) first++;
            Vector2 lo = stroke[first], hi = stroke[first];
            for (int i = first; i < stroke.Count; i++) { lo = Vector2.Min(lo, stroke[i]); hi = Vector2.Max(hi, stroke[i]); }
            float reach = half + shoulder + 1f;
            lo -= Vector2.one * reach;
            hi += Vector2.one * reach;
            Restore(lo, hi);
            int from = 0;                                                       // every piece that reaches into it
            while (from < stroke.Count - 2 && !Touches(stroke[from], stroke[from + 1], lo, hi, half + shoulder)) from++;
            Build(from, stroke.Count - 1, false);
            Upload(lo, hi);                                                     // only what changed, not the whole map
        }
        if (terrain.debug != null)
            terrain.debug.text = $"Road: {along[along.Count - 1]:0} m so far, {2f * half:0.0} m wide. Release to finish; Z undoes the last road.";
    }

    void Update()
    {
        if (drawing && !Input.GetMouseButton(0)) Finish();
        else if (!drawing && isActive() && land != null && Input.GetKeyDown(undoKey)) Undo();
    }

    void Begin(Vector2 here)
    {
        var data = Data;
        int res = data.heightmapResolution, paint = data.alphamapResolution;
        land = new float[res, res];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                land[z, x] = terrain.get(x, z);
        savedAlphas = data.GetAlphamaps(0, 0, paint, paint);
        nearest = Filled(res, res);
        nearestPaint = Filled(paint, paint);
        half = 0.7f * terrain.brush_radius;
        shoulder = 0.3f * terrain.brush_radius;
        raw.Clear(); raw.Add(here);
        controls.Clear(); controls.Add(here);                                   // the road starts exactly where you click
        chunk.Clear();
        Derive();
        drawing = true;
    }

    // On release: smooth the stroke, its base along it, and rebuild the whole road from the land with both ramps.
    void Finish()
    {
        drawing = false;
        if (stroke.Count < 2) return;
        Vector2 lo = stroke[0], hi = stroke[0];
        foreach (var p in stroke) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
        float reach = half + shoulder + 2f;
        Restore(lo - Vector2.one * reach, hi + Vector2.one * reach);
        Build(0, stroke.Count - 1, true);
        Soften(lo - Vector2.one * reach, hi + Vector2.one * reach);
        terrain.save();
        if (terrain.debug != null)
            terrain.debug.text = $"Road built: {along[along.Count - 1]:0} m, raised {raise:0.00} m (banks +{bankHeight:0.00} m). Z undoes it.";
    }

    // The road's centreline from the mouse's path (evenly spaced, smoothed), with the land under it and its base:
    // the land's mean height around each point, averaged along the road over smoothing metres.
    void Derive()
    {
        var knots = new List<Vector2>(controls);
        var head = raw[raw.Count - 1];                                          // and ends exactly at the mouse
        if (Vector2.Distance(knots[knots.Count - 1], head) > 0.05f) knots.Add(head);
        var points = Spline(knots);
        stroke.Clear(); along.Clear(); baseHeight.Clear(); ground.Clear();
        float length = 0f;
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0) length += Vector2.Distance(points[i - 1], points[i]);
            stroke.Add(points[i]);
            along.Add(length);
            baseHeight.Add(MeanLand(points[i], 1.5f * half));
            ground.Add(LandAt(points[i]));
        }
        var level = new List<float>(baseHeight);                               // averaged along the road
        int window = Mathf.Max(0, Mathf.RoundToInt(0.5f * smoothing / Spacing));
        for (int i = 0; i < level.Count; i++)
        {
            float sum = 0f;
            int n = 0;
            int w = Mathf.Min(window, Mathf.Min(i, level.Count - 1 - i));   // centred, even near the ends
            for (int k = i - w; k <= i + w; k++) { sum += baseHeight[k]; n++; }
            level[i] = sum / n;
        }
        baseHeight.Clear();
        baseHeight.AddRange(level);
    }

    // Four passes of a 3 × 3 mean over the road and its slopes (the heightmap's 0.375 m steps otherwise show as ridges).
    void Soften(Vector2 lo, Vector2 hi)
    {
        var data = Data;
        float cell = data.heightmapScale.x, outer = half + shoulder;
        int res = data.heightmapResolution;
        Box(lo, hi, 0f, cell, res, 0f, out int x0, out int x1, out int z0, out int z1);
        x0 = Mathf.Max(1, x0); z0 = Mathf.Max(1, z0); x1 = Mathf.Min(res - 2, x1); z1 = Mathf.Min(res - 2, z1);
        if (x1 < x0 || z1 < z0) return;
        var h = new float[z1 - z0 + 3, x1 - x0 + 3];
        for (int pass = 0; pass < 4; pass++)
        {
            for (int z = z0 - 1; z <= z1 + 1; z++)
                for (int x = x0 - 1; x <= x1 + 1; x++)
                    h[z - z0 + 1, x - x0 + 1] = terrain.get(x, z);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (nearest[z, x] >= outer + 0.5f) continue;                  // only on and next to the road
                    float sum = 0f;
                    for (int dz = 0; dz <= 2; dz++)
                        for (int dx = 0; dx <= 2; dx++)
                            sum += h[z - z0 + dz, x - x0 + dx];
                    terrain.set(x, z, sum / 9f);
                }
        }
    }

    // Sends the heights in the box lo..hi to the terrain (CustomTerrain.save sends the whole map, too slow every frame).
    void Upload(Vector2 lo, Vector2 hi)
    {
        var data = Data;
        float cell = data.heightmapScale.x, scale = data.heightmapScale.y;
        Box(lo, hi, 0f, cell, data.heightmapResolution, 0f, out int x0, out int x1, out int z0, out int z1);
        if (x1 < x0 || z1 < z0) return;
        var block = new float[z1 - z0 + 1, x1 - x0 + 1];
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                block[z - z0, x - x0] = terrain.get(x, z) / scale;
        data.SetHeights(x0, z0, block);
    }

    // Whether the segment a → b comes within margin of the box lo..hi.
    static bool Touches(Vector2 a, Vector2 b, Vector2 lo, Vector2 hi, float margin) =>
        Mathf.Max(a.x, b.x) + margin >= lo.x && Mathf.Min(a.x, b.x) - margin <= hi.x &&
        Mathf.Max(a.y, b.y) + margin >= lo.y && Mathf.Min(a.y, b.y) - margin <= hi.y;

    // Shapes and paints the road between stroke points from and to; ends = ramp at both ends (else at the start only).
    void Build(int from, int to, bool ends)
    {
        var data = Data;
        float total = along[along.Count - 1];
        float outer = half + shoulder, inner = pavingShare * half;

        // Heights
        float cell = data.heightmapScale.x;
        int res = data.heightmapResolution;
        for (int i = from; i < to; i++)
        {
            Vector2 a = stroke[i], b = stroke[i + 1];
            Box(a, b, outer, cell, res, 0f, out int x0, out int x1, out int z0, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2(x * cell, z * cell);
                    float d = Distance(p, a, b, out float t);
                    if (d >= outer || d >= nearest[z, x]) continue;
                    nearest[z, x] = d;
                    float s = Mathf.Lerp(along[i], along[i + 1], t);
                    float up = Smooth(s / rampLength) * (ends ? Smooth((total - s) / rampLength) : 1f);
                    // On the ramps the base slides from the land right under the road to the road's own base,
                    // so the road leaves and rejoins the land exactly at its height.
                    float top = Mathf.Lerp(Mathf.Lerp(ground[i], ground[i + 1], t), Mathf.Lerp(baseHeight[i], baseHeight[i + 1], t), up);
                    // A smooth cross-section: the paving's gentle crown, then each bank a rounded hump (a smoothstep
                    // bell centred on the bank), the same all along the road.
                    float crest = 0.5f * (inner + half), spread = 0.5f * (half - inner) + 0.6f;
                    float hump = Smooth(1f - Mathf.Abs(d - crest) / spread);
                    float dome = d < inner ? crown * (1f - (d / inner) * (d / inner)) : 0f;
                    top += up * (raise + dome + bankHeight * hump);
                    float weight = d <= half ? 1f : Smooth(1f - (d - half) / shoulder);
                    terrain.set(x, z, Mathf.Max(0f, Mathf.Lerp(land[z, x], top, weight)));
                }
        }

        // Paint
        var layers = data.terrainLayers;
        int paving = System.Array.IndexOf(layers, centre), dirt = System.Array.IndexOf(layers, border);
        if (paving < 0 || dirt < 0) return;
        int pixels = data.alphamapResolution, count = layers.Length;
        float size = data.size.x / pixels, edge = half + 0.6f;
        Vector2 lo = stroke[from], hi = stroke[from];
        for (int i = from; i <= to; i++) { lo = Vector2.Min(lo, stroke[i]); hi = Vector2.Max(hi, stroke[i]); }
        Box(lo, hi, edge, size, pixels, 0.5f, out int px0, out int px1, out int pz0, out int pz1);
        if (px1 < px0 || pz1 < pz0) return;
        var maps = data.GetAlphamaps(px0, pz0, px1 - px0 + 1, pz1 - pz0 + 1);
        for (int i = from; i < to; i++)
        {
            Vector2 a = stroke[i], b = stroke[i + 1];
            Box(a, b, edge, size, pixels, 0.5f, out int x0, out int x1, out int z0, out int z1);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + 0.5f) * size, (z + 0.5f) * size);
                    float d = Distance(p, a, b, out _);
                    if (d >= edge || d >= nearestPaint[z, x]) continue;
                    nearestPaint[z, x] = d;
                    float stone = 1f - Smooth((d - inner + 0.25f) / 0.5f);           // paving, fading into the banks over 0.5 m
                    float amount = d <= half ? 1f : Smooth(1f - (d - half) / 0.6f);  // and the banks into the land over 0.6 m
                    for (int k = 0; k < count; k++)
                    {
                        float target = (k == paving ? stone : 0f) + (k == dirt ? 1f - stone : 0f);
                        maps[z - pz0, x - px0, k] = Mathf.Lerp(savedAlphas[z, x, k], target, amount);
                    }
                }
        }
        data.SetAlphamaps(px0, pz0, maps);
    }

    // Puts back the land and the paint in the box lo..hi (before rebuilding the road there).
    void Restore(Vector2 lo, Vector2 hi)
    {
        var data = Data;
        float cell = data.heightmapScale.x;
        int res = data.heightmapResolution;
        Box(lo, hi, 0f, cell, res, 0f, out int x0, out int x1, out int z0, out int z1);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                terrain.set(x, z, land[z, x]);
                nearest[z, x] = float.MaxValue;
            }
        int pixels = data.alphamapResolution;
        float size = data.size.x / pixels;
        Box(lo, hi, 0f, size, pixels, 0.5f, out int px0, out int px1, out int pz0, out int pz1);
        if (px1 < px0 || pz1 < pz0) return;
        int count = savedAlphas.GetLength(2);
        var maps = new float[pz1 - pz0 + 1, px1 - px0 + 1, count];
        for (int z = pz0; z <= pz1; z++)
            for (int x = px0; x <= px1; x++)
            {
                for (int k = 0; k < count; k++) maps[z - pz0, x - px0, k] = savedAlphas[z, x, k];
                nearestPaint[z, x] = float.MaxValue;
            }
        if (count == data.alphamapLayers) data.SetAlphamaps(px0, pz0, maps);
    }

    void Undo()
    {
        var data = Data;
        int res = land.GetLength(0);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                terrain.set(x, z, land[z, x]);
        terrain.save();
        if (savedAlphas.GetLength(2) == data.alphamapLayers) data.SetAlphamaps(0, 0, savedAlphas);
        land = null;
        savedAlphas = null;
        if (terrain.debug != null) terrain.debug.text = "Road: last road undone.";
    }

    // A uniform cubic B-spline on the knots, sampled about every Spacing metres. A B-spline does not pass through its
    // knots but runs smoothly among them (its curvature is continuous too, C2, smoother than an interpolating spline);
    // the first and last knots are repeated three times so it still starts and ends exactly on them.
    static List<Vector2> Spline(List<Vector2> knots)
    {
        var points = new List<Vector2>();
        if (knots.Count < 2) { points.AddRange(knots); return points; }
        var q = new List<Vector2> { knots[0], knots[0] };
        q.AddRange(knots);
        q.Add(knots[knots.Count - 1]);
        q.Add(knots[knots.Count - 1]);
        for (int i = 0; i + 3 < q.Count; i++)
        {
            float span = 0.5f * (Vector2.Distance(q[i], q[i + 1]) + Vector2.Distance(q[i + 1], q[i + 2]) + Vector2.Distance(q[i + 2], q[i + 3]));
            int steps = Mathf.Max(1, Mathf.CeilToInt(span / Spacing));
            for (int k = 0; k < steps; k++) points.Add(BSpline(q[i], q[i + 1], q[i + 2], q[i + 3], (float)k / steps));
        }
        points.Add(knots[knots.Count - 1]);
        return points;
    }

    static Vector2 BSpline(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float u)
    {
        float u2 = u * u, u3 = u2 * u, v = 1f - u;
        return (v * v * v * p0 + (3f * u3 - 6f * u2 + 4f) * p1 + (-3f * u3 + 3f * u2 + 3f * u + 1f) * p2 + u3 * p3) / 6f;
    }

    // Mean height of the land (before the stroke) within radius r of p, meters, sampled every other point.
    float MeanLand(Vector2 p, float r)
    {
        float cell = Data.heightmapScale.x;
        int res = land.GetLength(0);
        int cx = Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, res - 1), cz = Mathf.Clamp(Mathf.RoundToInt(p.y / cell), 0, res - 1);
        int cr = Mathf.Max(1, Mathf.RoundToInt(r / cell));
        float sum = 0f;
        int n = 0;
        for (int z = cz - cr; z <= cz + cr; z += 2)
            for (int x = cx - cr; x <= cx + cr; x += 2)
            {
                if (x < 0 || z < 0 || x >= res || z >= res || (x - cx) * (x - cx) + (z - cz) * (z - cz) > cr * cr) continue;
                sum += land[z, x];
                n++;
            }
        return n > 0 ? sum / n : land[cz, cx];
    }

    // Height of the land (before the stroke) right under p, meters.
    float LandAt(Vector2 p)
    {
        float cell = Data.heightmapScale.x;
        int res = land.GetLength(0);
        return land[Mathf.Clamp(Mathf.RoundToInt(p.y / cell), 0, res - 1), Mathf.Clamp(Mathf.RoundToInt(p.x / cell), 0, res - 1)];
    }

    // Grid cells (spacing cell, offset 0 or 0.5) within margin of the box spanned by a and b.
    static void Box(Vector2 a, Vector2 b, float margin, float cell, int res, float offset,
                    out int x0, out int x1, out int z0, out int z1)
    {
        x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - margin) / cell - offset));
        x1 = Mathf.Min(res - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + margin) / cell - offset));
        z0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - margin) / cell - offset));
        z1 = Mathf.Min(res - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + margin) / cell - offset));
    }

    static float[,] Filled(int rows, int cols)
    {
        var a = new float[rows, cols];
        for (int z = 0; z < rows; z++)
            for (int x = 0; x < cols; x++)
                a[z, x] = float.MaxValue;
        return a;
    }

    // Distance from p to the segment a → b, and where along it (0 at a, 1 at b) the closest point is.
    static float Distance(Vector2 p, Vector2 a, Vector2 b, out float t)
    {
        var ab = b - a;
        float length2 = ab.sqrMagnitude;
        t = length2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / length2) : 0f;
        return Vector2.Distance(p, a + t * ab);
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
}
