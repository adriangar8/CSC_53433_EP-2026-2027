using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// Draws the <see cref="KingdomBoard"/>, in Play mode and in Edit mode: castle walls in each kingdom's colour (the
/// capital's are higher), a fence around every garden, and the border. Placeholder geometry (cubes) until real castle and
/// farm models replace it.
/// </summary>
/// <remarks>
/// <para>In Edit mode it also draws the ground (the two territories in slightly different soil colours, castle floors and
/// garden plots), so the board is visible in the Scene view without pressing Play, for the work of the other labs
/// (terrain, assets). On a terrain, that ground is a mesh lying on the terrain's surface, and the walls, fences and border
/// stand on it, also in Edit mode (the terrain is read directly: the ground's grid exists only in Play mode).
/// In Play mode the ground view of EvoSim draws the ground and the food instead.</para>
/// <para>Nothing it makes is saved with the scene (HideAndDontSave): the scene file never changes because of it.
/// One of the run views: on the scene's <c>Run views</c> object (Tools ▸ Kingdoms ▸ Apply Board puts it there).</para>
/// </remarks>
[ExecuteAlways]
public class KingdomBoardView : MonoBehaviour
{
    [SerializeField, Tooltip("The World drawn; empty = the first World of the scene.")]
    World world;
    [SerializeField] Color lowerColor = new Color(0.75f, 0.15f, 0.12f);   // red kingdom
    [SerializeField] Color upperColor = new Color(0.15f, 0.25f, 0.75f);   // blue kingdom
    [SerializeField] Color fenceColor = new Color(0.45f, 0.3f, 0.15f);
    [SerializeField] Color borderColor = new Color(0.95f, 0.85f, 0.3f);
    [SerializeField, Tooltip("Edit mode only: soil of the lower and upper territories, castle floor, garden plot.")]
    Color lowerSoil = new Color(0.66f, 0.56f, 0.40f), upperSoil = new Color(0.58f, 0.56f, 0.45f),
          castleFloor = new Color(0.1f, 0.32f, 0.12f), gardenPlot = new Color(0.55f, 0.95f, 0.3f);
    [SerializeField, Min(0.1f)] float wallHeight = 2.5f;
    [SerializeField, Min(0.05f)] float wallThickness = 0.6f;
    [SerializeField, Min(0.05f)] float fenceHeight = 0.6f;
    [SerializeField, Min(0.05f)] float borderWidth = 1.2f;

    [Header("What is drawn")]
    [SerializeField, Tooltip("Edit mode: the two territories' soil colours over the ground (untick to see the terrain's own textures).")]
    bool drawTerritories = true;
    [SerializeField, Tooltip("The placeholder castles: dark green floor and walls in the kingdom's colour (untick once buildings stand there).")]
    bool drawCastles = true;
    [SerializeField, Tooltip("The placeholder walls of the two capitals (unticked by Build Capital Castles).")]
    bool drawCapitals = true;
    [SerializeField, Tooltip("The placeholder gardens: light green plot and fence.")]
    bool drawGardens = true;
    [SerializeField, Tooltip("The border line.")]
    bool drawBorder = true;
    [SerializeField, Tooltip("One guardian statue in front of each capital, on the side of the border, facing the other capital (needs the prefab).")]
    bool drawGuardians = true;
    [SerializeField, Tooltip("The statue (its front faces +Z, its feet on y = 0). Empty = none drawn.")]
    GameObject guardianPrefab;
    [SerializeField, Tooltip("The sculpted mesh the upper kingdom's statue wears instead of the prefab's own (empty = the same statue twice).")]
    Mesh upperGuardianMesh;
    [SerializeField, Min(0f), Tooltip("Gap between the capital's wall and the statue, in meters.")]
    float guardianGap = 3f;
    [SerializeField, Min(0.5f), Tooltip("Edit mode on a terrain: spacing of the preview mesh's vertices, in meters.")]
    float previewStep = 2f;
    [SerializeField, Min(0f), Tooltip("Edit mode on a terrain: height of the preview above the terrain, in meters.")]
    float previewLift = 0.05f;

    GameObject root;
    bool builtPlaying;
    Terrain terrain;                // the ground's terrain, if any: read directly, so heights work in Edit mode too
    float terrainSignature;         // edit mode: redraw when the terrain was sculpted
    int builtTick = int.MaxValue, builtVersion = -1;
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    Texture2D groundTexture;
    Material groundMaterial;
    Mesh previewMesh;

    void Update() => Refresh();

    /// <summary>A setting changed in the inspector: draw again.</summary>
    void OnValidate() => builtVersion = -1;

    void OnEnable()
    {
        if (Application.isPlaying) return;
        Refresh();                                                              // Edit mode: draw at once, without waiting for a scene change
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += EditorTick;
#endif
    }

#if UNITY_EDITOR
    int editorFrames;

    /// <summary>Edit mode: every 30 editor updates, redraws if the board's settings changed.</summary>
    void EditorTick()
    {
        if (this == null || Application.isPlaying) return;
        if (++editorFrames % 30 == 0) Refresh();
    }
#endif

    void Refresh()
    {
        if (world == null) world = FindAnyObjectByType<World>();
        if (world == null) { Clear(); return; }
        var board = world.GetComponentInChildren<KingdomBoard>(true);
        if (board == null) { Clear(); return; }

        if (Application.isPlaying)
        {
            if (!world.IsInitialized) return;
            bool newRun = world.Tick < builtTick;                               // a new run started
            builtTick = world.Tick;
            if (root != null && builtPlaying && !newRun && board.LayoutVersion == builtVersion) return;
            Build(board, playing: true);
        }
        else
        {
            if (root != null && !builtPlaying && TerrainSignature() != terrainSignature) board.Relayout();   // sculpted: walkable cells changed
            board.SignedDepth(Vector3.zero);                                    // draws the layout if needed
            if (root != null && !builtPlaying && board.LayoutVersion == builtVersion) return;
            Build(board, playing: false);
        }
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
#endif
        Clear();
    }

    void OnDestroy()
    {
        Clear();
        foreach (var m in materials.Values) if (m != null) Kill(m);
        materials.Clear();
    }

    void Clear()
    {
        if (root != null) Kill(root);
        root = null;
        if (groundTexture != null) Kill(groundTexture);
        groundTexture = null;
        if (groundMaterial != null) Kill(groundMaterial);
        groundMaterial = null;
        if (previewMesh != null) Kill(previewMesh);
        previewMesh = null;
    }

    static void Kill(Object o)
    {
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void Build(KingdomBoard board, bool playing)
    {
        Clear();
        builtPlaying = playing;
        root = new GameObject("Kingdom board (view)") { hideFlags = HideFlags.HideAndDontSave };
        var ground = world.GetComponentInChildren<Ground>(true);
        terrain = ground != null ? ground.GetComponentInChildren<Terrain>(true) : null;
        terrainSignature = TerrainSignature();

        string previous = null;
        if (drawCastles)
            foreach (var (r, owner) in board.Castles)
            {
                bool capital = owner != previous;                              // each kingdom's first castle is its capital
                previous = owner;
                if (capital && !drawCapitals) continue;
                Walls(r, owner == board.LowerKingdom ? lowerColor : upperColor, capital ? wallHeight * 1.6f : wallHeight, wallThickness, ground);
            }
        if (drawGardens)
            foreach (var (r, _) in board.Gardens)
                Walls(r, fenceColor, fenceHeight, 0.15f, ground);
        if (drawBorder) Border(board, ground);
        if (drawGuardians && guardianPrefab != null) Guardians(board, ground);
        if (!playing && drawTerritories && ground != null) GroundPreview(board, ground);
        builtVersion = board.LayoutVersion;
    }

    /// <summary>The ground's height at a point: the terrain's surface when there is one, else the ground's.</summary>
    float HeightAt(Ground ground, Vector3 p)
    {
        if (terrain != null) return terrain.SampleHeight(p) + terrain.transform.position.y;
        return ground != null ? ground.Height(p) : 0f;
    }

    /// <summary>The ground's rectangle (x, z): the terrain's when there is one (known in Edit mode too).</summary>
    Rect BoundsOf(Ground ground)
    {
        if (terrain == null || terrain.terrainData == null) return ground.Bounds;
        var o = terrain.transform.position;
        var size = terrain.terrainData.size;
        return new Rect(o.x, o.z, size.x, size.z);
    }

    /// <summary>A cheap summary of the terrain's heights (a few samples), to notice sculpting in Edit mode.</summary>
    float TerrainSignature()
    {
        if (terrain == null || terrain.terrainData == null) return 0f;
        var d = terrain.terrainData;
        float sum = d.size.x + 7f * d.size.y + 13f * d.size.z;
        for (int i = 1; i < 16; i++)
            for (int j = 1; j < 16; j++)
                sum += (i * 31 + j) * d.GetInterpolatedHeight(i / 16f, j / 16f);
        return sum;
    }

    /// <summary>
    /// Edit mode: the ground drawn with one pixel per meter (territories, castles, gardens): a flat quad on flat ground,
    /// a mesh lying on the terrain's surface on a terrain.
    /// </summary>
    void GroundPreview(KingdomBoard board, Ground ground)
    {
        var b = BoundsOf(ground);
        if (b.width <= 0f || b.height <= 0f) return;
        int w = Mathf.Max(1, Mathf.CeilToInt(b.width)), h = Mathf.Max(1, Mathf.CeilToInt(b.height));
        var pixels = new Color32[w * h];
        Color32 low = lowerSoil, up = upperSoil;
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
                pixels[z * w + x] = board.SignedDepth(new Vector3(b.xMin + x + 0.5f, 0f, b.yMin + z + 0.5f)) > 0f ? low : up;
        if (drawCastles) Paint(pixels, w, h, b, board.Castles, castleFloor);
        if (drawGardens) Paint(pixels, w, h, b, board.Gardens, gardenPlot);
        groundTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        groundTexture.SetPixels32(pixels);
        groundTexture.Apply(false);

        GameObject quad;
        if (terrain != null) quad = DrapedMesh(b, ground);
        else
        {
            quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetPositionAndRotation(new Vector3(b.center.x, -0.01f, b.center.y), Quaternion.Euler(90f, 0f, 0f));
            quad.transform.localScale = new Vector3(b.width, b.height, 1f);
        }
        quad.name = "Ground (edit preview)";
        quad.hideFlags = HideFlags.HideAndDontSave;
        quad.layer = ViewPool.IgnoreRaycastLayer;
        quad.transform.SetParent(root.transform, true);
        groundMaterial = new Material(Shader.Find("Standard")) { mainTexture = groundTexture, color = Color.white, hideFlags = HideFlags.HideAndDontSave };
        if (groundMaterial.HasProperty("_Glossiness")) groundMaterial.SetFloat("_Glossiness", 0f);
        var r = quad.GetComponent<Renderer>();
        r.sharedMaterial = groundMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>A grid mesh over the rectangle, every vertex on the terrain's surface (lifted a little), UVs over the rectangle.</summary>
    GameObject DrapedMesh(Rect b, Ground ground)
    {
        int nx = Mathf.Max(1, Mathf.CeilToInt(b.width / previewStep)), nz = Mathf.Max(1, Mathf.CeilToInt(b.height / previewStep));
        var vertices = new Vector3[(nx + 1) * (nz + 1)];
        var uv = new Vector2[vertices.Length];
        for (int j = 0; j <= nz; j++)
            for (int i = 0; i <= nx; i++)
            {
                float u = (float)i / nx, v = (float)j / nz;
                var p = new Vector3(b.xMin + u * b.width, 0f, b.yMin + v * b.height);
                p.y = HeightAt(ground, p) + previewLift;
                vertices[j * (nx + 1) + i] = p;
                uv[j * (nx + 1) + i] = new Vector2(u, v);
            }
        var triangles = new int[nx * nz * 6];
        int t = 0;
        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                int a = j * (nx + 1) + i, c = a + nx + 1;
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = a + 1;
                triangles[t++] = a + 1; triangles[t++] = c; triangles[t++] = c + 1;
            }
        var mesh = previewMesh = new Mesh { name = "Ground preview", hideFlags = HideFlags.HideAndDontSave };
        mesh.indexFormat = vertices.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var go = new GameObject();
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>();
        return go;
    }

    static void Paint(Color32[] pixels, int w, int h, Rect b, IEnumerable<(RectInt rect, string owner)> squares, Color32 c)
    {
        foreach (var (r, _) in squares)
            for (int z = r.yMin; z < r.yMax; z++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    int px = x - Mathf.RoundToInt(b.xMin), pz = z - Mathf.RoundToInt(b.yMin);
                    if (px >= 0 && pz >= 0 && px < w && pz < h) pixels[pz * w + px] = c;
                }
    }

    /// <summary>
    /// One statue per capital (each kingdom's first castle), just outside its square on the side of the other capital, facing it.
    /// The upper kingdom's is the half-turn image of the lower one's because the castles are. Tinted with the kingdom's colour.
    /// </summary>
    void Guardians(KingdomBoard board, Ground ground)
    {
        var capitals = new List<(RectInt rect, string owner)>();
        string previous = null;
        foreach (var (r, owner) in board.Castles)
        {
            if (owner != previous) capitals.Add((r, owner));
            previous = owner;
        }
        if (capitals.Count != 2) return;
        for (int i = 0; i < 2; i++)
        {
            var r = capitals[i].rect;
            var c = new Vector3(r.center.x, 0f, r.center.y);
            var other = capitals[1 - i].rect;
            var d = new Vector3(other.center.x - c.x, 0f, other.center.y - c.y);
            if (d.sqrMagnitude < 1e-6f) continue;
            d.Normalize();
            float t = Mathf.Min(r.width * 0.5f / Mathf.Max(Mathf.Abs(d.x), 1e-4f), r.height * 0.5f / Mathf.Max(Mathf.Abs(d.z), 1e-4f));
            var p = c + d * (t + guardianGap);
            p.y = HeightAt(ground, p);
            bool lower = capitals[i].owner == board.LowerKingdom;
            var g = Instantiate(guardianPrefab, p, Quaternion.LookRotation(d, Vector3.up), root.transform);
            g.name = "Guardian " + capitals[i].owner;
            var block = new MaterialPropertyBlock();
            var color = Color.Lerp(Color.white, lower ? lowerColor : upperColor, 0.55f);   // tint the stone, keep it stone
            block.SetColor("_Color", color);
            block.SetColor("_BaseColor", color);
            foreach (var t2 in g.GetComponentsInChildren<Transform>(true))
            {
                t2.gameObject.hideFlags = HideFlags.HideAndDontSave;
                t2.gameObject.layer = ViewPool.IgnoreRaycastLayer;
            }
            foreach (var col in g.GetComponentsInChildren<Collider>(true)) Kill(col);
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                if (!lower && upperGuardianMesh != null) mf.sharedMesh = upperGuardianMesh;
            foreach (var rd in g.GetComponentsInChildren<Renderer>(true))
            {
                rd.SetPropertyBlock(block);
                rd.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }
    }

    void Border(KingdomBoard board, Ground ground)
    {
        var line = new GameObject("Border") { hideFlags = HideFlags.HideAndDontSave, layer = ViewPool.IgnoreRaycastLayer };
        line.transform.SetParent(root.transform, false);
        line.transform.rotation = Quaternion.Euler(90f, 0f, 0f);                // with TransformZ alignment the line lies flat
        var lr = line.AddComponent<LineRenderer>();
        var points = new List<Vector3>();
        foreach (var p in board.BorderLine)
        {
            var q = p;
            q.y = HeightAt(ground, p) + previewLift + 0.08f;
            points.Add(q);
        }
        lr.useWorldSpace = true;
        lr.positionCount = points.Count;
        lr.SetPositions(points.ToArray());
        lr.widthMultiplier = borderWidth;
        lr.alignment = LineAlignment.TransformZ;
        lr.sharedMaterial = MaterialFor(borderColor);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void Walls(RectInt r, Color color, float height, float thickness, Ground ground)
    {
        float y = height * 0.5f;
        float x0 = r.xMin, x1 = r.xMax, z0 = r.yMin, z1 = r.yMax, w = r.width + thickness, d = r.height + thickness;
        Box(new Vector3((x0 + x1) * 0.5f, y, z0), new Vector3(w, height, thickness), color, ground);
        Box(new Vector3((x0 + x1) * 0.5f, y, z1), new Vector3(w, height, thickness), color, ground);
        Box(new Vector3(x0, y, (z0 + z1) * 0.5f), new Vector3(thickness, height, d), color, ground);
        Box(new Vector3(x1, y, (z0 + z1) * 0.5f), new Vector3(thickness, height, d), color, ground);
    }

    void Box(Vector3 position, Vector3 size, Color color, Ground ground)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.hideFlags = HideFlags.HideAndDontSave;
        DestroyImmediate(g.GetComponent<Collider>());                           // nothing to hit
        g.layer = ViewPool.IgnoreRaycastLayer;
        g.transform.SetParent(root.transform, false);
        var p = position;
        p.y += HeightAt(ground, position);
        g.transform.position = p;
        g.transform.localScale = size;
        var renderer = g.GetComponent<Renderer>();
        renderer.sharedMaterial = MaterialFor(color);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    Material MaterialFor(Color color)
    {
        if (materials.TryGetValue(color, out var m) && m != null) return m;
        m = new Material(Shader.Find("Standard")) { color = color, hideFlags = HideFlags.HideAndDontSave };
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0f);
        materials[color] = m;
        return m;
    }
}
