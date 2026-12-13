using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// The Kingdoms game board: two territories split by an irregular, medieval-looking border that runs from the ground's
/// top-left corner to its bottom-right corner, with castles and gardens placed by explicit rules. The lower-left kingdom
/// (red) is drawn; the upper-right one (blue) is its exact mirror image, so neither army starts with an advantage.
/// </summary>
/// <remarks>
/// <para><b>Border.</b> Medieval borders followed rivers, ridges and old fiefs: irregular at every scale, like a
/// coastline. Along the diagonal (parameter t from 0 to 1, length L) the border is pushed sideways by
/// o(t) = a · L · sin(πt) · (f(t) − f(1 − t)) / 2, where f is 1-D fractal noise (octave k has frequency b·2^k and
/// weight 2^(−H·k), H the roughness). sin(πt) pins the border to the two corners; f(t) − f(1 − t) makes o odd around the
/// centre (o(1 − t) = −o(t)), so the border is symmetric under the half-turn about the ground's centre and the two
/// territories have exactly the same shape and area.</para>
/// <para><b>Castles</b> (where soldiers are safe). The <i>capital</i> is the point of the territory farthest from the
/// border: the safest refuge, the kingdom's heartland. The other castles minimise the expected squared distance a
/// soldier must run to reach one, weighted by danger ρ(x) = exp(−d(x)/λ), d the distance to the border: a weighted
/// centroidal Voronoi tessellation computed with Lloyd's algorithm (each castle moves to the ρ-weighted centroid of
/// the land closest to it). Optimal quantisation puts castles with density ∝ ρ^(1/2), so they gather towards the front,
/// like the marcher castles of medieval frontiers, while every part of the kingdom stays covered. No castle is closer
/// than <c>castleBorderGap</c> to the border.</para>
/// <para><b>Gardens</b> (where soldiers eat). Von Thünen's model of land use: the most intensive farming lies in a ring
/// around each settlement, where carrying food home costs least. Each castle gets gardens in proportion to the land it
/// serves (its Voronoi cell's area), at a radius drawn uniformly in area between <c>ringInner</c> and
/// <c>ringOuter</c> and at golden-angle steps around it (an even spread, as in phyllotaxis). Food near shelter keeps a
/// meal short; the front castles' gardens lie near the border and become the contested farms worth raiding.</para>
/// <para><b>Newcomers.</b> Founders and floor immigrants appear in their own territory, at least <c>spawnMinDepth</c>
/// from the border (babies stay where they are born).</para>
/// <para>The board is drawn from its own <c>layoutSeed</c>, not from the run seed: it is the same in every run and
/// in Edit mode, so the terrain and the assets of the other labs can be built on top of it.
/// <b>In a scene.</b> One object under the World's <c>Environment</c>, named <c>Kingdom board</c>
/// (Tools ▸ Kingdoms ▸ Apply Board does it).</para>
/// </remarks>
public class KingdomBoard : WorldService
{
    [Header("Kingdoms")]
    [SerializeField, Tooltip("Seed of the board's layout (border, castles, gardens). Fixed: the same board in every run and in Edit mode.")]
    int layoutSeed = 1;
    [SerializeField, Tooltip("Species id of the kingdom in the lower-left half.")]
    string lowerKingdom = "red";
    [SerializeField, Tooltip("Species id of the kingdom in the upper-right half.")]
    string upperKingdom = "blue";

    [Header("Border")]
    [SerializeField, Range(0f, 0.5f), Tooltip("How far the border may wander from the diagonal, as a share of the diagonal's length.")]
    float borderAmplitude = 0.24f;
    [SerializeField, Range(1, 8), Tooltip("Noise octaves: more = finer wiggles.")]
    int borderOctaves = 6;
    [SerializeField, Range(0.3f, 1f), Tooltip("Hurst exponent H: lower = rougher border (each octave weighs 2^-Hk).")]
    float borderRoughness = 0.65f;
    [SerializeField, Range(1, 8), Tooltip("Large bends of the border along the diagonal (frequency of the first octave).")]
    int borderBends = 2;

    [Header("Castles (per kingdom, the capital included)")]
    [SerializeField, Min(1)] int castlesPerKingdom = 5;
    [SerializeField, Min(2), Tooltip("Side of the capital, in meters.")]
    int capitalSize = 14;
    [SerializeField, Min(2), Tooltip("Side of the other castles, in meters.")]
    int castleSize = 10;
    [SerializeField, Min(1f), Tooltip("λ of the danger weight exp(-d/λ), in meters: smaller = castles packed nearer the front.")]
    float frontWeight = 40f;
    [SerializeField, Min(0f), Tooltip("Smallest distance between a castle's centre and the border, in meters.")]
    float castleBorderGap = 16f;
    [SerializeField, Min(0f), Tooltip("Smallest distance between a castle's centre and the edge of the ground, in meters.")]
    float edgeMargin = 9f;
    [SerializeField, Range(0, 200)] int lloydIterations = 40;

    [Header("Gardens (per kingdom)")]
    [SerializeField, Min(0)] int gardensPerKingdom = 32;
    [SerializeField, Min(1), Tooltip("Side of a garden, in tiles (3 = 3 × 3 tiles).")]
    int gardenSize = 3;
    [SerializeField, Min(1), Tooltip("Side of a garden tile, in meters: must equal the food layer's cell size (Grass).")]
    int gardenTile = 2;
    [SerializeField, Min(0f), Tooltip("Inner radius of the farming ring around a castle, in meters.")]
    float ringInner = 13f;
    [SerializeField, Min(1f), Tooltip("Outer radius of the farming ring around a castle, in meters.")]
    float ringOuter = 32f;
    [SerializeField, Min(0f), Tooltip("Smallest distance between a garden and the border, in meters.")]
    float gardenBorderGap = 4f;
    [SerializeField, Min(0f), Tooltip("Smallest distance between two garden centres, and between a garden and a castle centre, in meters.")]
    float gardenSpacing = 11f;
    [SerializeField, Tooltip("Off = no gardens round the capitals (the capital's share of the gardens is left out; the other gardens do not move).")]
    bool gardensAtCapital = true;

    [Header("Placement on a terrain")]
    [SerializeField, Tooltip("On: castles and gardens only where the terrain is walkable and flat enough (Max Slope below). " +
                             "Off: the original placement, the same as on the flat board, whatever the terrain (the terrain shaper levels the ground under them).")]
    bool followTerrain = true;
    [SerializeField, Range(0f, 90f), Tooltip("A castle's square must be flatter than this on average, in degrees (90 = no limit). Flat ground is not affected.")]
    float castleMaxSlope = 10f;
    [SerializeField, Range(0f, 90f), Tooltip("A garden's square must be flatter than this on average, in degrees (90 = no limit). Flat ground is not affected.")]
    float gardenMaxSlope = 8f;

    [Header("Saved layout")]
    [SerializeField, Tooltip("Use the castles and gardens saved by the terrain shaper (chosen on the land before it was levelled), " +
                             "instead of placing them again. Untick to place them from the settings above.")]
    bool useSavedLayout;
    [SerializeField, HideInInspector] List<RectInt> savedCastles = new List<RectInt>();   // lower kingdom; the upper one is its half-turn image
    [SerializeField, HideInInspector] List<RectInt> savedGardens = new List<RectInt>();

    [Header("Newcomers")]
    [SerializeField, Tooltip("Founders and floor immigrants appear in their own territory (off = anywhere, as in Lab 1).")]
    bool spawnAtHome = true;
    [SerializeField, Min(0f), Tooltip("Closest to the border a newcomer may appear, in meters.")]
    float spawnMinDepth = 30f;

    const int BorderSamples = 512;
    const float SampleStep = 2f;      // meters between the territory samples used by Lloyd's algorithm

    readonly List<RectInt> lowerCastles = new List<RectInt>(), upperCastles = new List<RectInt>();
    readonly List<RectInt> lowerGardens = new List<RectInt>(), upperGardens = new List<RectInt>();
    readonly float[] offsets = new float[BorderSamples];
    bool laidOut;
    Rect bounds;
    Vector2 cornerA, along, normal;   // the border starts at cornerA; along: unit vector to the other corner; normal: towards the lower kingdom
    float length;                     // the diagonal's length
    RandomStream spawnRng;
    Ground editGround;                // the ground found in Edit mode, when the World is not running

    /// <summary>Changes every time the layout is drawn again (the view redraws when it changes).</summary>
    public int LayoutVersion { get; private set; }
    /// <summary>Side of a garden tile, in meters (the food layer's cell size).</summary>
    public int GardenTile => gardenTile;

    /// <summary>Species id of the kingdom in the lower-left half.</summary>
    public string LowerKingdom => lowerKingdom;
    /// <summary>Species id of the kingdom in the upper-right half.</summary>
    public string UpperKingdom => upperKingdom;

    /// <summary>Every castle with the id of its kingdom (lower kingdom first; each kingdom's capital first).</summary>
    public IEnumerable<(RectInt rect, string owner)> Castles
    {
        get
        {
            EnsureLayout();
            foreach (var r in lowerCastles) yield return (r, lowerKingdom);
            foreach (var r in upperCastles) yield return (r, upperKingdom);
        }
    }

    /// <summary>Every garden with the id of the kingdom whose territory holds it (lower kingdom first).</summary>
    public IEnumerable<(RectInt rect, string owner)> Gardens
    {
        get
        {
            EnsureLayout();
            foreach (var r in lowerGardens) yield return (r, lowerKingdom);
            foreach (var r in upperGardens) yield return (r, upperKingdom);
        }
    }

    /// <summary>The border as a polyline on the ground, from the top-left to the bottom-right corner (for the views).</summary>
    public IEnumerable<Vector3> BorderLine
    {
        get
        {
            EnsureLayout();
            for (int i = 0; i < BorderSamples; i++)
            {
                float t = i / (float)(BorderSamples - 1);
                var p = cornerA + along * (t * length) + normal * offsets[i];
                yield return new Vector3(p.x, 0f, p.y);
            }
        }
    }

    /// <summary>Forgets the layout; it is drawn again, from the world seed, the first time a module asks for it.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        Invalidate();
        spawnRng = null;
    }

    /// <summary>Settings changed in the inspector: the layout is drawn again (and the view redraws it).</summary>
    void OnValidate() => Invalidate();

    /// <summary>Edit mode: the ground changed (a terrain was sculpted): read it again and draw the layout again.</summary>
    public void Relayout() => Invalidate();

    /// <summary>True when the castles and gardens come from a saved layout (see <see cref="SaveLayout"/>).</summary>
    public bool HasSavedLayout => useSavedLayout && savedCastles.Count > 0;

    /// <summary>
    /// Saves the current castles and gardens, so that they stay where they are whatever the ground becomes (the terrain
    /// shaper chooses them on the natural land, then levels them: placing them again on the levelled land could choose
    /// other spots). Play mode then uses exactly these squares.
    /// </summary>
    public void SaveLayout()
    {
        EnsureLayout();
        savedCastles = new List<RectInt>(lowerCastles);
        savedGardens = new List<RectInt>(lowerGardens);
        useSavedLayout = true;
        Invalidate();
    }

    /// <summary>Forgets the saved layout: the castles and gardens are placed again from the settings and the ground.</summary>
    public void ForgetLayout()
    {
        useSavedLayout = false;
        savedCastles.Clear();
        savedGardens.Clear();
        Invalidate();
    }

    void Invalidate()
    {
        laidOut = false;
        editGround = null;
        lowerCastles.Clear(); upperCastles.Clear(); lowerGardens.Clear(); upperGardens.Clear();
    }

    // ---- territory ------------------------------------------------------------------------------------------

    /// <summary>Signed distance from a point to the border, in meters: positive in the lower kingdom, negative in the upper one.</summary>
    /// <param name="p">A world point.</param>
    public float SignedDepth(Vector3 p)
    {
        EnsureLayout();
        var d = new Vector2(p.x, p.z) - cornerA;
        float t = Vector2.Dot(d, along) / length;
        return Vector2.Dot(d, normal) - Offset(t);
    }

    /// <summary>How deep a point is in its territory, in meters from the border.</summary>
    /// <param name="p">A world point.</param>
    /// <param name="lower">True when the point is in the lower kingdom.</param>
    public float Depth(Vector3 p, out bool lower)
    {
        float s = SignedDepth(p);
        lower = s > 0f;
        return Mathf.Abs(s);
    }

    /// <summary>The species id of the kingdom that owns a point.</summary>
    public string OwnerAt(Vector3 p) => SignedDepth(p) > 0f ? lowerKingdom : upperKingdom;

    /// <summary>Whether a point lies in this species' territory.</summary>
    public bool IsHome(Vector3 p, Species s) => s != null && OwnerAt(p) == s.Id;

    float Offset(float t)
    {
        float x = Mathf.Clamp01(t) * (BorderSamples - 1);
        int i = Mathf.Min((int)x, BorderSamples - 2);
        return Mathf.Lerp(offsets[i], offsets[i + 1], x - i);
    }

    // ---- castles -------------------------------------------------------------------------------------------

    /// <summary>The castle that contains a point, if any.</summary>
    /// <param name="p">A world point.</param>
    /// <param name="owner">The id of the castle's kingdom, or null.</param>
    /// <returns>True when the point is inside a castle.</returns>
    public bool CastleAt(Vector3 p, out string owner)
    {
        foreach (var (r, o) in Castles)
            if (Contains(r, p)) { owner = o; return true; }
        owner = null;
        return false;
    }

    /// <summary>The nearest castle of a kingdom: a point just inside it and the distance to its wall (0 inside).</summary>
    /// <param name="p">The point searched from.</param>
    /// <param name="owner">The kingdom's species id.</param>
    /// <param name="point">A point inside that castle, nearest to <paramref name="p"/>, on the ground.</param>
    /// <param name="distance">The straight distance from <paramref name="p"/> to the castle, in meters (0 inside).</param>
    /// <returns>False when the kingdom has no castle.</returns>
    public bool NearestCastle(Vector3 p, string owner, out Vector3 point, out float distance)
    {
        EnsureLayout();
        var list = owner == lowerKingdom ? lowerCastles : owner == upperKingdom ? upperCastles : null;
        point = p;
        distance = float.PositiveInfinity;
        if (list == null || list.Count == 0) return false;
        foreach (var r in list)
        {
            // The nearest point of the castle, kept half a meter inside its walls so that the soldier ends inside.
            float x = Mathf.Clamp(p.x, r.xMin + 0.5f, r.xMax - 0.5f), z = Mathf.Clamp(p.z, r.yMin + 0.5f, r.yMax - 0.5f);
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.z, 0f, p.z - r.yMax);
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d < distance) { distance = d; point = new Vector3(x, 0f, z); }
        }
        if (TheGround != null) point = TheGround.OnGround(point);
        return true;
    }

    // ---- newcomers -----------------------------------------------------------------------------------------

    /// <summary>Moves founders and floor immigrants into their own territory (babies stay where they are born).</summary>
    /// <inheritdoc/>
    public override void OnBorn(Animal a)
    {
        if (!spawnAtHome || (a.Origin != "founder" && a.Origin != "immigrant")) return;
        bool lowerSide = a.Species.Id == lowerKingdom;
        if (!lowerSide && a.Species.Id != upperKingdom) return;               // another species: left alone
        if (spawnRng == null) spawnRng = World.Random.Get("kingdoms/" + ServiceName + "/spawn");
        var b = GroundBounds();
        for (int i = 0; i < 1000; i++)
        {
            var p = new Vector3(spawnRng.Range(b.xMin, b.xMax), 0f, spawnRng.Range(b.yMin, b.yMax));
            float s = SignedDepth(p);
            if ((s > 0f) != lowerSide || Mathf.Abs(s) < spawnMinDepth) continue;
            if (World.Ground != null && !World.Ground.IsWalkable(p)) continue;
            if (CastleAt(p, out _)) continue;                                   // not born inside the walls
            if (World.Ground != null) p = World.Ground.OnGround(p);
            a.Position = p;
            a.PreviousPosition = p;
            World.Space.Moved(a);
            return;
        }
    }

    // ---- layout --------------------------------------------------------------------------------------------

    /// <summary>The World's ground when it runs; in Edit mode, the ground found under the same World object.</summary>
    Ground TheGround
    {
        get
        {
            if (Application.isPlaying && World != null && World.Ground != null) return World.Ground;
            if (editGround == null)
            {
                var world = GetComponentInParent<World>(true);
                editGround = world != null ? world.GetComponentInChildren<Ground>(true) : null;
            }
            // Edit mode: a terrain ground knows its rectangle and walkable cells only once initialised (the World does it in
            // Play mode), and a script reload keeps its rectangle but loses its grid. Its Initialize only reads the terrain,
            // so the layout drawn here is the one Play mode draws.
            if (editGround is TerrainGround terrainGround ? terrainGround.Grid == null : editGround != null && editGround.Bounds.width <= 0f)
                editGround.Initialize();
            return editGround;
        }
    }

    Rect GroundBounds() => TheGround != null ? TheGround.Bounds : new Rect(0, 0, 1, 1);

    static bool Contains(RectInt r, Vector3 p) => p.x >= r.xMin && p.x < r.xMax && p.z >= r.yMin && p.z < r.yMax;

    /// <summary>Draws the border, then the lower kingdom's castles and gardens; the upper kingdom gets their mirror image.</summary>
    void EnsureLayout()
    {
        if (laidOut) return;
        laidOut = true;
        lowerCastles.Clear(); upperCastles.Clear(); lowerGardens.Clear(); upperGardens.Clear();
        bounds = GroundBounds();
        // A private stream from the world seed: the same board for every run of a world seed, whoever asks first.
        var rng = new RandomStream(layoutSeed, "kingdom-board/layout");
        LayoutVersion++;

        // 1. The border: the diagonal from the top-left to the bottom-right corner, pushed sideways by the odd fractal offset.
        cornerA = new Vector2(bounds.xMin, bounds.yMax);
        var cornerC = new Vector2(bounds.xMax, bounds.yMin);
        length = Vector2.Distance(cornerA, cornerC);
        along = (cornerC - cornerA) / length;
        normal = new Vector2(-along.y, along.x);
        var toLower = new Vector2(bounds.xMin, bounds.yMin) - (cornerA + cornerC) * 0.5f;
        if (Vector2.Dot(normal, toLower) < 0f) normal = -normal;              // the normal points into the lower kingdom
        BuildBorder(rng);

        // 2. Castles, then 3. gardens, for the lower kingdom; the upper one is the half-turn image.
        if (HasSavedLayout)
        {
            lowerCastles.AddRange(savedCastles);
            lowerGardens.AddRange(savedGardens);
        }
        else
        {
            var sites = PlaceCastles(rng, out var cellArea);
            PlaceGardens(rng, sites, cellArea);
        }
        foreach (var r in lowerCastles) upperCastles.Add(Mirror(r));
        foreach (var r in lowerGardens) upperGardens.Add(Mirror(r));
    }

    /// <summary>o(t) = a·L·sin(πt)·(f(t) − f(1 − t))/2 with f a normalised fractal value noise (see the class remarks).</summary>
    void BuildBorder(RandomStream rng)
    {
        int octaves = Mathf.Max(1, borderOctaves);
        var lattice = new float[octaves][];
        var weights = new float[octaves];
        float norm = 0f;
        for (int k = 0; k < octaves; k++)
        {
            lattice[k] = new float[borderBends * (1 << k) + 2];
            for (int i = 0; i < lattice[k].Length; i++) lattice[k][i] = rng.Range(-1f, 1f);
            weights[k] = Mathf.Pow(2f, -borderRoughness * k);
            norm += weights[k];
        }
        for (int i = 0; i < BorderSamples; i++)
        {
            float t = i / (float)(BorderSamples - 1);
            float f = Fractal(lattice, weights, t) - Fractal(lattice, weights, 1f - t);
            offsets[i] = borderAmplitude * length * Mathf.Sin(Mathf.PI * t) * f / (2f * norm);
        }
    }

    /// <summary>The unnormalised fractal value noise at t: the weighted sum of smoothly interpolated lattice values.</summary>
    float Fractal(float[][] lattice, float[] weights, float t)
    {
        float v = 0f;
        for (int k = 0; k < lattice.Length; k++)
        {
            float x = t * borderBends * (1 << k);
            int i = Mathf.Clamp((int)x, 0, lattice[k].Length - 2);
            float fr = Mathf.Clamp01(x - i);
            fr = fr * fr * (3f - 2f * fr);                                      // smooth step between lattice values
            v += weights[k] * Mathf.Lerp(lattice[k][i], lattice[k][i + 1], fr);
        }
        return v;
    }

    /// <summary>The capital at the deepest point, then weighted Lloyd iterations for the other castles. Returns the centres.</summary>
    List<Vector2> PlaceCastles(RandomStream rng, out float[] cellArea)
    {
        // Samples of the lower territory every 2 m, with their depth.
        var samples = new List<Vector2>();
        var depth = new List<float>();
        for (float x = bounds.xMin + SampleStep * 0.5f; x < bounds.xMax; x += SampleStep)
            for (float z = bounds.yMin + SampleStep * 0.5f; z < bounds.yMax; z += SampleStep)
            {
                var p = new Vector3(x, 0f, z);
                float s = SignedDepth(p);
                if (s <= 0f || (followTerrain && TheGround != null && !TheGround.IsWalkable(p))) continue;
                samples.Add(new Vector2(x, z));
                depth.Add(s);
            }
        var allowed = new List<int>();                                       // where a castle centre may stand
        for (int i = 0; i < samples.Count; i++)
            if (depth[i] >= castleBorderGap && InsideMargin(samples[i]) && MeanSlope(samples[i], castleSize) <= castleMaxSlope) allowed.Add(i);

        var sites = new List<Vector2>();
        cellArea = new float[0];
        if (allowed.Count == 0) return sites;

        // The capital: the allowed point farthest from the border, where its larger square is flat enough too (if any is).
        int capital = -1;
        foreach (int i in allowed)
            if ((capital < 0 || depth[i] > depth[capital]) && MeanSlope(samples[i], capitalSize) <= castleMaxSlope) capital = i;
        if (capital < 0)
        {
            capital = allowed[0];
            foreach (int i in allowed) if (depth[i] > depth[capital]) capital = i;
        }
        sites.Add(samples[capital]);

        // Farthest-point start for the others (a little noise breaks ties), then Lloyd with the danger weight.
        while (sites.Count < castlesPerKingdom)
        {
            int best = -1;
            float bestScore = -1f;
            foreach (int i in allowed)
            {
                float score = NearestDistance(samples[i], sites) + rng.Range(0f, 1f);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            sites.Add(samples[best]);
        }
        var weight = new float[samples.Count];
        for (int i = 0; i < samples.Count; i++) weight[i] = Mathf.Exp(-depth[i] / frontWeight);
        for (int it = 0; it < lloydIterations; it++)
        {
            var sum = new Vector2[sites.Count];
            var mass = new float[sites.Count];
            for (int i = 0; i < samples.Count; i++)
            {
                int k = NearestIndex(samples[i], sites);
                sum[k] += samples[i] * weight[i];
                mass[k] += weight[i];
            }
            for (int k = 1; k < sites.Count; k++)                              // the capital (k = 0) stays where it is
            {
                if (mass[k] <= 0f) continue;
                var c = sum[k] / mass[k];
                if (SignedDepth(new Vector3(c.x, 0f, c.y)) < castleBorderGap || !InsideMargin(c) || MeanSlope(c, castleSize) > castleMaxSlope)
                {
                    int nearest = allowed[0];                                  // pulled back to the nearest allowed point
                    foreach (int i in allowed) if ((samples[i] - c).sqrMagnitude < (samples[nearest] - c).sqrMagnitude) nearest = i;
                    c = samples[nearest];
                }
                sites[k] = c;
            }
        }

        // The land each castle serves: the area of its (unweighted) Voronoi cell, in samples.
        cellArea = new float[sites.Count];
        for (int i = 0; i < samples.Count; i++) cellArea[NearestIndex(samples[i], sites)] += 1f;
        for (int k = 0; k < sites.Count; k++)
        {
            int size = k == 0 ? capitalSize : castleSize;
            lowerCastles.Add(new RectInt(Mathf.RoundToInt(sites[k].x - size * 0.5f), Mathf.RoundToInt(sites[k].y - size * 0.5f), size, size));
        }
        return sites;
    }

    /// <summary>Von Thünen rings: gardens per castle in proportion to its land, at golden-angle steps in the farming ring.</summary>
    void PlaceGardens(RandomStream rng, List<Vector2> sites, float[] cellArea)
    {
        if (sites.Count == 0 || gardensPerKingdom == 0) return;
        // Largest-remainder split of the gardens between the castles, in proportion to their land.
        float total = 0f;
        foreach (float a in cellArea) total += a;
        var quota = new int[sites.Count];
        var remainder = new float[sites.Count];
        int given = 0;
        for (int k = 0; k < sites.Count; k++)
        {
            float q = total > 0f ? gardensPerKingdom * cellArea[k] / total : gardensPerKingdom / (float)sites.Count;
            quota[k] = Mathf.FloorToInt(q);
            remainder[k] = q - quota[k];
            given += quota[k];
        }
        for (; given < gardensPerKingdom; given++)
        {
            int best = 0;
            for (int k = 1; k < sites.Count; k++) if (remainder[k] > remainder[best]) best = k;
            quota[best]++;
            remainder[best] = -1f;
        }

        float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
        var centres = new List<Vector2>();
        float inner2 = ringInner * ringInner, outer2 = Mathf.Max(ringOuter * ringOuter, inner2 + 1f);
        for (int k = 0; k < sites.Count; k++)
        {
            int placed = 0;
            for (int j = 1; placed < quota[k] && j < 400; j++)
            {
                float r = Mathf.Sqrt(rng.Range(inner2, outer2));                 // uniform in area within the ring
                float angle = j * golden + rng.Range(-0.3f, 0.3f);
                var c = sites[k] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
                int side = gardenSize * gardenTile;
                // The square snapped to the tile grid, so that a garden is exactly gardenSize × gardenSize food cells.
                int gx = Mathf.RoundToInt((c.x - side * 0.5f - bounds.xMin) / gardenTile) * gardenTile + Mathf.RoundToInt(bounds.xMin);
                int gz = Mathf.RoundToInt((c.y - side * 0.5f - bounds.yMin) / gardenTile) * gardenTile + Mathf.RoundToInt(bounds.yMin);
                var rect = new RectInt(gx, gz, side, side);
                c = rect.center;
                if (rect.xMin < bounds.xMin + 2f || rect.xMax > bounds.xMax - 2f || rect.yMin < bounds.yMin + 2f || rect.yMax > bounds.yMax - 2f) continue;
                if (SignedDepth(new Vector3(c.x, 0f, c.y)) < gardenBorderGap + side) continue;
                if (NearestDistance(c, centres) < gardenSpacing || NearestDistance(c, sites) < gardenSpacing) continue;
                if (MeanSlope(c, side) > gardenMaxSlope) continue;                 // fields are on flat land
                centres.Add(c);
                // Without gardens at the capital (site 0), its gardens are still drawn (same random numbers, same spacing),
                // only not kept: every other garden stays exactly where the original placement puts it.
                if (k != 0 || gardensAtCapital) lowerGardens.Add(rect);
                placed++;
            }
        }
    }

    /// <summary>
    /// Mean steepness of the ground over a square (degrees): 9 samples, at the centre, the corners and the edge middles.
    /// 0 on flat ground; on a terrain, read from the terrain itself.
    /// </summary>
    float MeanSlope(Vector2 centre, float side)
    {
        if (!followTerrain) return 0f;
        var terrain = TheGround is TerrainGround ground ? ground.Terrain : null;
        if (terrain == null || terrain.terrainData == null) return 0f;
        var data = terrain.terrainData;
        var o = terrain.transform.position;
        float sum = 0f;
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                float x = centre.x + i * side * 0.5f, z = centre.y + j * side * 0.5f;
                sum += data.GetSteepness(Mathf.Clamp01((x - o.x) / data.size.x), Mathf.Clamp01((z - o.z) / data.size.z));
            }
        return sum / 9f;
    }

    bool InsideMargin(Vector2 p) =>
        p.x >= bounds.xMin + edgeMargin && p.x <= bounds.xMax - edgeMargin && p.y >= bounds.yMin + edgeMargin && p.y <= bounds.yMax - edgeMargin;

    static float NearestDistance(Vector2 p, List<Vector2> points)
    {
        float best = float.PositiveInfinity;
        foreach (var q in points) best = Mathf.Min(best, Vector2.Distance(p, q));
        return best;
    }

    static int NearestIndex(Vector2 p, List<Vector2> points)
    {
        int best = 0;
        for (int i = 1; i < points.Count; i++) if ((points[i] - p).sqrMagnitude < (points[best] - p).sqrMagnitude) best = i;
        return best;
    }

    /// <summary>Half-turn of a square about the ground's centre (lower kingdom → upper kingdom).</summary>
    RectInt Mirror(RectInt r)
    {
        int x = Mathf.RoundToInt(bounds.xMin + bounds.xMax) - r.xMax, z = Mathf.RoundToInt(bounds.yMin + bounds.yMax) - r.yMax;
        return new RectInt(x, z, r.width, r.height);
    }

    /// <summary>Reports a board with the same species on both sides (V-90).</summary>
    /// <inheritdoc/>
    public override void Validate(ValidationReport report)
    {
        if (lowerKingdom == upperKingdom) report.Error("V-90", this, "The two kingdoms must be different species.");
    }
}
