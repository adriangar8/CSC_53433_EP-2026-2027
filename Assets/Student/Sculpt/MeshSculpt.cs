using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>The tools of the sculpt brush (<see cref="MeshSculptBrush"/>).</summary>
public enum SculptTool { Sweep, Dent, Smooth }

/// <summary>
/// The deformation core of the sculpt brush: a mesh's vertices are moved by strokes of three tools. Arrays in, arrays out, no editor
/// API, so tests reach it. Positions are in the mesh's own space.
/// </summary>
/// <remarks>
/// <para><b>Welding.</b> Imported meshes split a vertex wherever its UV or normal changes (seams, poles). The core works on
/// <i>points</i>, the vertices welded by position, so a seam neither tears nor stops a stroke; <see cref="Vertices"/> writes every
/// point back to all its copies.</para>
/// <para><b>Falloff over the surface.</b> A stroke weighs each point by f(d / r) = (1 − (d / r)²)². Only points reached along the
/// surface count (Dijkstra on the edges of the welded mesh), so a stroke never leaks into a part that is close in space but not
/// connected (an arm next to the body). d = max(distance in space, surface distance / <see cref="SurfaceSlack"/>): where the surface
/// folds back, the surface distance rules; elsewhere the straight distance does, which keeps the falloff round and smooth (edge-path
/// distances have polygonal level sets whose kinks would crease the surface).</para>
/// <para><b>Mirror</b> about the plane x = 0 (on by default): each point's mirror partner gets the same weight and the mirrored
/// motion, so a symmetric mesh stays exactly symmetric. Points without a partner only get their own stroke.</para>
/// <para><b>Base lock</b>: points that were less than <see cref="BaseLock"/> above the mesh's lowest point in the mesh as first given
/// (the <c>original</c> of the constructor) never move, so a statue keeps standing flat on the ground; a point pushed below that
/// height later stays free.</para>
/// <para><b>Winding.</b> Unity's front faces wind clockwise. A closed mesh's winding is read from the sign of its volume (either works);
/// an open mesh is taken to be wound as Unity winds it.</para>
/// <para>The three tools follow lecture 2 (Expressive design, p. 11–15): <see cref="Sweep"/> is Angelidis et al. 2004
/// (Sweepers), <see cref="Dent"/> is Ferley et al. 2001 (a push tool makes a hole surrounded by bulges) with the volume kept as in
/// Dewaele and Cani 2004, <see cref="Smooth"/> is weighted Laplacian smoothing. No randomness.</para>
/// </remarks>
public sealed class MeshSculpt
{
    /// <summary>Largest |∇f| · (motion of one step) a sweep allows: each step is then a one-to-one map, so faces never fold.</summary>
    public const float StepLimit = 0.5f;
    /// <summary>max |f'(s)| of f(s) = (1 − s²)², reached at s = 1/√3: 8 / (3√3).</summary>
    const float FalloffSlope = 1.5396f;
    /// <summary>How much longer than the straight distance an edge path may be before the surface distance takes over.</summary>
    public const float SurfaceSlack = 1.25f;

    readonly int[] weld;               // vertex -> point
    readonly int[] faces;              // triangles, on points
    readonly int[][] neighbours;       // point -> points sharing an edge with it
    readonly int[][] pointFaces;       // point -> the triangles (index of their first corner in faces) that use it
    readonly int[] mirror;             // point -> its mirror partner about x = 0, -1 if none
    readonly Vector3[] points;
    readonly Vector3[] start;          // the points as given
    readonly Vector3[] origin;         // the vertices as given: a vertex keeps its own position plus its point's displacement
    readonly float[] lockHeight;       // point -> its y in the original mesh (base lock)
    readonly float lowest;             // the lowest y of the original mesh
    readonly float outward;            // +1 if the triangles wind counter-clockwise seen from outside, -1 if clockwise (Unity's)

    readonly float[] distance;         // Dijkstra scratch, +inf outside the current stroke
    readonly List<int> touched = new List<int>();
    readonly Heap heap = new Heap();

    /// <summary>True when every edge (welded) has exactly two triangles: the mesh encloses a volume.</summary>
    public bool Closed { get; }

    /// <summary>Mirror every stroke about the plane x = 0.</summary>
    public bool Mirror = true;
    /// <summary>Height above the mesh's lowest point under which points never move; 0 = off.</summary>
    public float BaseLock;

    /// <param name="vertices">The mesh's vertices (copied).</param>
    /// <param name="triangles">The mesh's triangles, three vertex indices each.</param>
    /// <param name="weldTolerance">Vertices closer than this are one point.</param>
    /// <param name="mirrorTolerance">A point's mirror partner must lie this close to its mirror image.</param>
    /// <param name="original">The same mesh before any sculpting (same vertices, in order), for the base lock; null: <paramref name="vertices"/>.</param>
    public MeshSculpt(Vector3[] vertices, int[] triangles, float weldTolerance = 1e-5f, float mirrorTolerance = 1e-4f, Vector3[] original = null)
    {
        if (original != null && original.Length != vertices.Length) throw new ArgumentException("original has another vertex count");
        weld = new int[vertices.Length];
        var unique = new List<Vector3>();
        var grid = new SpatialGrid(weldTolerance);
        for (int i = 0; i < vertices.Length; i++)
        {
            int p = grid.Find(vertices[i], unique);
            if (p < 0) { p = unique.Count; unique.Add(vertices[i]); grid.Add(vertices[i], p); }
            weld[i] = p;
        }
        points = unique.ToArray();
        start = unique.ToArray();
        origin = (Vector3[])vertices.Clone();
        faces = new int[triangles.Length];
        for (int i = 0; i < triangles.Length; i++) faces[i] = weld[triangles[i]];

        var edgeUses = new Dictionary<(int, int), int>();
        for (int f = 0; f < faces.Length; f += 3)
        {
            if (faces[f] == faces[f + 1] || faces[f + 1] == faces[f + 2] || faces[f] == faces[f + 2]) continue;   // collapsed by welding (poles)
            for (int k = 0; k < 3; k++)
            {
                int a = faces[f + k], b = faces[f + (k + 1) % 3];
                var key = a < b ? (a, b) : (b, a);
                edgeUses.TryGetValue(key, out int uses);
                edgeUses[key] = uses + 1;
            }
        }
        Closed = faces.Length > 0;
        foreach (int uses in edgeUses.Values) if (uses != 2) { Closed = false; break; }

        var sets = new HashSet<int>[points.Length];
        for (int p = 0; p < points.Length; p++) sets[p] = new HashSet<int>();
        for (int f = 0; f < faces.Length; f += 3)
            for (int k = 0; k < 3; k++)
            {
                int a = faces[f + k], b = faces[f + (k + 1) % 3];
                if (a != b) { sets[a].Add(b); sets[b].Add(a); }
            }
        neighbours = new int[points.Length][];
        for (int p = 0; p < points.Length; p++) { neighbours[p] = new int[sets[p].Count]; sets[p].CopyTo(neighbours[p]); }
        var byPoint = new List<int>[points.Length];
        for (int p = 0; p < points.Length; p++) byPoint[p] = new List<int>();
        for (int f = 0; f < faces.Length; f += 3)
            for (int k = 0; k < 3; k++) if (!byPoint[faces[f + k]].Contains(f)) byPoint[faces[f + k]].Add(f);
        pointFaces = new int[points.Length][];
        for (int p = 0; p < points.Length; p++) pointFaces[p] = byPoint[p].ToArray();

        mirror = new int[points.Length];
        var mirrorGrid = new SpatialGrid(mirrorTolerance);
        for (int p = 0; p < points.Length; p++) mirrorGrid.Add(points[p], p);
        for (int p = 0; p < points.Length; p++) mirror[p] = mirrorGrid.Find(Reflect(points[p]), points);

        lockHeight = new float[points.Length];
        for (int i = 0; i < weld.Length; i++) lockHeight[weld[i]] = (original ?? vertices)[i].y;
        lowest = float.PositiveInfinity;
        foreach (float y in lockHeight) lowest = Mathf.Min(lowest, y);
        distance = new float[points.Length];
        for (int p = 0; p < points.Length; p++) distance[p] = float.PositiveInfinity;
        outward = !Closed || SignedVolume() < 0.0 ? -1f : 1f;                 // closed: the sign of the volume; open: Unity's winding
    }

    /// <summary>The current vertices, one per vertex of the mesh as given (a new array).</summary>
    public Vector3[] Vertices
    {
        get
        {
            var v = new Vector3[weld.Length];
            for (int i = 0; i < v.Length; i++) v[i] = origin[i] + (points[weld[i]] - start[weld[i]]);
            return v;
        }
    }

    /// <summary>The enclosed volume (divergence theorem over the triangles), positive whatever the winding; meaningful for a closed mesh.</summary>
    public float Volume() => outward * (float)SignedVolume();

    double SignedVolume()
    {
        double v = 0;
        for (int f = 0; f < faces.Length; f += 3) v += Signed(f);
        return v / 6.0;
    }

    /// <summary>
    /// The volume of the cone from <paramref name="apex"/> over the given triangles (index of their first corner). When only points
    /// inside the set move and the set's border stays put, its change is the volume between the old and the new surface whatever the
    /// apex: on a closed mesh, the change of the enclosed volume; on an open one, the volume swept under the stroke.
    /// </summary>
    double SignedVolume(IEnumerable<int> triangles, Vector3 apex)
    {
        double v = 0;
        foreach (int f in triangles)
            v += Vector3.Dot(points[faces[f]] - apex, Vector3.Cross(points[faces[f + 1]] - apex, points[faces[f + 2]] - apex));
        return v / 6.0;
    }

    double Signed(int f) => Vector3.Dot(points[faces[f]], Vector3.Cross(points[faces[f + 1]], points[faces[f + 2]]));

    /// <summary>The nearest triangle the ray meets (either side), with the hit point.</summary>
    public bool Raycast(Ray ray, out Vector3 point, out int triangle)
    {
        float best = float.PositiveInfinity;
        triangle = -1;
        for (int f = 0; f < faces.Length; f += 3)
        {
            Vector3 a = points[faces[f]], e1 = points[faces[f + 1]] - a, e2 = points[faces[f + 2]] - a;   // Möller–Trumbore
            Vector3 h = Vector3.Cross(ray.direction, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) continue;
            Vector3 s = ray.origin - a;
            float u = Vector3.Dot(s, h) / det;
            if (u < 0f || u > 1f) continue;
            Vector3 q = Vector3.Cross(s, e1);
            float w = Vector3.Dot(ray.direction, q) / det;
            if (w < 0f || u + w > 1f) continue;
            float t = Vector3.Dot(e2, q) / det;
            if (t >= 0f && t < best) { best = t; triangle = f / 3; }
        }
        point = triangle >= 0 ? ray.GetPoint(best) : default;
        return triangle >= 0;
    }

    /// <summary>The outward normal of a triangle (zero for a degenerate one).</summary>
    public Vector3 TriangleNormal(int triangle)
    {
        int f = 3 * triangle;
        return outward * Vector3.Cross(points[faces[f + 1]] - points[faces[f]], points[faces[f + 2]] - points[faces[f]]).normalized;
    }

    /// <summary>
    /// Sweepers (Angelidis 2004): the tool moves by <paramref name="move"/> and turns by <paramref name="angle"/> degrees about
    /// <paramref name="axis"/> through its centre (twist); each point follows by the fraction f of that motion, F(P) = [f ⊙ M](P).
    /// The motion is cut into steps with |∇f| · |step| ≤ <see cref="StepLimit"/>, and f is measured again at each step around the
    /// moved tool, so the grabbed surface is dragged along and no face folds over.
    /// </summary>
    /// <param name="centre">The stroke's centre on the surface.</param>
    /// <param name="triangle">The triangle under the centre, or -1 for the nearest point.</param>
    /// <param name="radius">The brush radius, measured along the surface.</param>
    public void Sweep(Vector3 centre, int triangle, float radius, Vector3 move, Vector3 axis, float angle)
    {
        float slope = FalloffSlope / radius;
        float need = Mathf.Max(move.magnitude * slope, Mathf.Abs(angle * Mathf.Deg2Rad) * radius * slope);
        int steps = Mathf.Max(1, Mathf.CeilToInt(need / StepLimit));
        Vector3 step = move / steps, axisN = axis.sqrMagnitude > 0f ? axis.normalized : Vector3.up;
        float turn = angle / steps;
        var seeds = Seeds(centre, triangle);
        var delta = new Dictionary<int, (Vector3 move, float sum, float max)>();
        for (int k = 0; k < steps; k++)
        {
            delta.Clear();
            foreach (var (p, d) in Region(seeds, centre, radius))
            {
                float w = Falloff(d / radius);
                if (w <= 0f) continue;
                if (!Locked(p)) Add(delta, p, w, Moved(points[p], centre, axisN, w * turn, w * step));
                int m = Mirror ? mirror[p] : -1;
                if (m >= 0 && !Locked(m)) Add(delta, m, w, Moved(points[m], Reflect(centre), Reflect(axisN), -w * turn, w * Reflect(step)));
            }
            // a point moved by both the stroke and its mirror (near the plane) takes their sum scaled by max(w) / Σw: on the plane
            // it moves as the stroke does, not twice, and the steps keep their bound
            foreach (var kv in delta) points[kv.Key] += kv.Value.move * (kv.Value.max / kv.Value.sum);
            centre += step;
        }
    }

    /// <summary>
    /// Push (Ferley 2001): the surface goes in by <paramref name="depth"/> × f along its normals within <paramref name="radius"/>
    /// (a negative depth pulls out), then the volume is restored (Dewaele 2004): every point within twice the radius moves out by
    /// δ × f(d / 2r) along its normal, δ = (V0 − V) / Σ f A (A = the point's share of the triangle areas), repeated until the
    /// volume is back. The centre stays in and its surroundings come out: a hole surrounded by a bulge, at constant volume.
    /// </summary>
    public void Dent(Vector3 centre, int triangle, float radius, float depth)
    {
        var region = Region(Seeds(centre, triangle), centre, 2f * radius);
        var push = Field(region, d => d < radius ? Falloff(d / radius) : 0f);
        var restore = Field(region, d => Falloff(d / (2f * radius)));
        // only the triangles around the moved points change the volume: work on those (a dab costs the brush's size, not the mesh's)
        var moved = new List<int>(restore.Keys);
        var touched = new HashSet<int>();
        foreach (int p in moved) foreach (int f in pointFaces[p]) touched.Add(f);
        var normals = PointNormals(moved);
        double before = SignedVolume(touched, centre);
        foreach (var kv in push) points[kv.Key] -= depth * kv.Value * normals[kv.Key];

        var area = PointAreas(moved);
        double pushed = Math.Abs(before - SignedVolume(touched, centre));
        for (int it = 0; it < 4; it++)
        {
            float gap = outward * (float)(before - SignedVolume(touched, centre));
            if (Mathf.Abs(gap) <= 1e-4 * pushed) break;
            float sum = 0f;
            foreach (var kv in restore) sum += kv.Value * area[kv.Key];
            if (sum <= 0f) break;
            float delta = gap / sum;
            foreach (var kv in restore) points[kv.Key] += delta * kv.Value * normals[kv.Key];
        }
    }

    /// <summary>Laplacian smoothing: each point moves towards the mean of its neighbours by <paramref name="strength"/> × f (0 to 1).</summary>
    public void Smooth(Vector3 centre, int triangle, float radius, float strength)
    {
        var weights = Field(Region(Seeds(centre, triangle), centre, radius), d => Falloff(d / radius));
        var moved = new Dictionary<int, Vector3>();
        foreach (var kv in weights)
        {
            var nb = neighbours[kv.Key];
            if (nb.Length == 0) continue;
            Vector3 mean = Vector3.zero;
            foreach (int n in nb) mean += points[n];
            mean /= nb.Length;
            moved[kv.Key] = Mathf.Clamp01(strength) * kv.Value * (mean - points[kv.Key]);
        }
        ApplySymmetric(moved);
    }

    // ---------------------------------------------------------------- falloff over the surface

    static float Falloff(float s) => s >= 1f ? 0f : (1f - s * s) * (1f - s * s);

    static Vector3 Reflect(Vector3 v) => new Vector3(-v.x, v.y, v.z);

    static Vector3 Moved(Vector3 p, Vector3 centre, Vector3 axis, float degrees, Vector3 move) =>
        Quaternion.AngleAxis(degrees, axis) * (p - centre) + centre + move;

    void Add(Dictionary<int, (Vector3 move, float sum, float max)> delta, int p, float w, Vector3 to)
    {
        delta.TryGetValue(p, out var d);
        delta[p] = (d.move + (to - points[p]), d.sum + w, Mathf.Max(d.max, w));
    }

    bool Locked(int p) => BaseLock > 0f && lockHeight[p] < lowest + BaseLock;

    /// <summary>The points the stroke starts from: the corners of the triangle under it, or the nearest point.</summary>
    int[] Seeds(Vector3 centre, int triangle)
    {
        if (triangle >= 0) return new[] { faces[3 * triangle], faces[3 * triangle + 1], faces[3 * triangle + 2] };
        int best = 0;
        for (int p = 1; p < points.Length; p++)
            if ((points[p] - centre).sqrMagnitude < (points[best] - centre).sqrMagnitude) best = p;
        return new[] { best };
    }

    /// <summary>
    /// The points within the radius and their falloff distance: Dijkstra from the seeds (each starting at its distance from the
    /// centre) along the edges, up to <see cref="SurfaceSlack"/> × radius; d = max(|P − c|, surface distance / slack).
    /// </summary>
    List<(int p, float d)> Region(int[] seeds, Vector3 centre, float radius)
    {
        var region = new List<(int, float)>();
        float reach = SurfaceSlack * radius;
        foreach (int s in seeds) Reach(s, (points[s] - centre).magnitude);
        while (heap.Count > 0)
        {
            var (d, p) = heap.Pop();
            if (d > distance[p]) continue;                                    // a stale entry
            float falloff = Mathf.Max((points[p] - centre).magnitude, d / SurfaceSlack);
            if (falloff <= radius) region.Add((p, falloff));
            foreach (int n in neighbours[p])
            {
                float nd = d + (points[n] - points[p]).magnitude;
                if (nd <= reach && nd < distance[n]) Reach(n, nd);
            }
        }
        foreach (int p in touched) distance[p] = float.PositiveInfinity;
        touched.Clear();
        return region;
    }

    void Reach(int p, float d)
    {
        if (float.IsPositiveInfinity(distance[p])) touched.Add(p);
        distance[p] = d;
        heap.Push(d, p);
    }

    /// <summary>A scalar weight per point from its surface distance, mirrored (the larger of a point's and its partner's) and locked.</summary>
    Dictionary<int, float> Field(List<(int p, float d)> region, Func<float, float> profile)
    {
        var w = new Dictionary<int, float>();
        void Put(int p, float v)
        {
            if (v <= 0f || Locked(p)) return;
            if (!w.TryGetValue(p, out var old) || v > old) w[p] = v;
        }
        foreach (var (p, d) in region)
        {
            float v = profile(d);
            Put(p, v);
            if (Mirror && mirror[p] >= 0) Put(mirror[p], v);
        }
        return w;
    }

    /// <summary>The outward, area-weighted normals of the given points (indexed by point; others are zero).</summary>
    Vector3[] PointNormals(List<int> of)
    {
        var n = new Vector3[points.Length];
        foreach (int p in of)
        {
            Vector3 sum = Vector3.zero;
            foreach (int f in pointFaces[p])
                sum += Vector3.Cross(points[faces[f + 1]] - points[faces[f]], points[faces[f + 2]] - points[faces[f]]);
            n[p] = outward * sum.normalized;
        }
        if (Mirror)                                                           // the triangulation need not be symmetric: make the normals so
        {
            var set = new HashSet<int>(of);
            foreach (int p in of)
            {
                int m = mirror[p];
                if (m < 0 || m < p || !set.Contains(m)) continue;              // no partner in the set, or the pair is done
                Vector3 avg = (n[p] + Reflect(n[m])).normalized;
                n[p] = avg; n[m] = Reflect(avg);
            }
        }
        return n;
    }

    /// <summary>
    /// Adds the moves to the points; with <see cref="Mirror"/>, a pair of partners moves by the mean of each one's move and the
    /// mirror of the other's, so tools that read the triangulation (neighbour means) keep a symmetric mesh symmetric.
    /// </summary>
    void ApplySymmetric(Dictionary<int, Vector3> moves)
    {
        if (!Mirror) { foreach (var kv in moves) points[kv.Key] += kv.Value; return; }
        var sym = new Dictionary<int, Vector3>();
        foreach (var kv in moves)
        {
            int p = kv.Key, m = mirror[p];
            if (m < 0) { sym[p] = kv.Value; continue; }
            moves.TryGetValue(m, out var dm);
            Vector3 avg = 0.5f * (kv.Value + Reflect(dm));
            sym[p] = avg; sym[m] = Reflect(avg);
        }
        foreach (var kv in sym) if (!Locked(kv.Key)) points[kv.Key] += kv.Value;
    }

    /// <summary>Each given point's share of its triangles' areas (a third of each).</summary>
    float[] PointAreas(List<int> of)
    {
        var a = new float[points.Length];
        foreach (int p in of)
            foreach (int f in pointFaces[p])
                a[p] += Vector3.Cross(points[faces[f + 1]] - points[faces[f]], points[faces[f + 2]] - points[faces[f]]).magnitude / 6f;
        return a;
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Points hashed by position, for welding and for mirror partners.</summary>
    sealed class SpatialGrid
    {
        readonly float cell;
        readonly Dictionary<Vector3Int, List<int>> cells = new Dictionary<Vector3Int, List<int>>();
        public SpatialGrid(float cell) { this.cell = Mathf.Max(cell, 1e-9f); }

        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));

        public void Add(Vector3 p, int id)
        {
            var k = Key(p);
            if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<int>();
            list.Add(id);
        }

        /// <summary>The nearest id within one cell size of p, or -1.</summary>
        public int Find(Vector3 p, IReadOnlyList<Vector3> positions)
        {
            var k = Key(p);
            int best = -1;
            float bestSq = cell * cell;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                        if (cells.TryGetValue(k + new Vector3Int(x, y, z), out var list))
                            foreach (int id in list)
                            {
                                float sq = (positions[id] - p).sqrMagnitude;
                                if (sq <= bestSq) { bestSq = sq; best = id; }
                            }
            return best;
        }
    }

    /// <summary>A binary min-heap of (distance, point); stale entries are skipped by the caller.</summary>
    sealed class Heap
    {
        readonly List<(float d, int p)> items = new List<(float, int)>();
        public int Count => items.Count;

        public void Push(float d, int p)
        {
            items.Add((d, p));
            for (int i = items.Count - 1; i > 0;)
            {
                int parent = (i - 1) / 2;
                if (items[parent].d <= items[i].d) break;
                (items[parent], items[i]) = (items[i], items[parent]);
                i = parent;
            }
        }

        public (float d, int p) Pop()
        {
            var top = items[0];
            items[0] = items[items.Count - 1];
            items.RemoveAt(items.Count - 1);
            for (int i = 0; ;)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < items.Count && items[l].d < items[m].d) m = l;
                if (r < items.Count && items[r].d < items[m].d) m = r;
                if (m == i) break;
                (items[m], items[i]) = (items[i], items[m]);
                i = m;
            }
            return top;
        }
    }
}
