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
/// (terrain, assets). In Play mode the ground view of EvoSim draws the ground and the food instead.</para>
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

    GameObject root;
    bool builtPlaying;
    int builtTick = int.MaxValue, builtVersion = -1;
    readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
    Texture2D groundTexture;
    Material groundMaterial;

    void Update() => Refresh();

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

        string previous = null;
        foreach (var (r, owner) in board.Castles)
        {
            bool capital = owner != previous;                                  // each kingdom's first castle is its capital
            previous = owner;
            Walls(r, owner == board.LowerKingdom ? lowerColor : upperColor, capital ? wallHeight * 1.6f : wallHeight, wallThickness, ground);
        }
        foreach (var (r, _) in board.Gardens)
            Walls(r, fenceColor, fenceHeight, 0.15f, ground);
        Border(board, ground);
        if (!playing && ground != null) GroundPreview(board, ground);
        builtVersion = board.LayoutVersion;
    }

    /// <summary>Edit mode: a quad the size of the ground with one pixel per meter (territories, castles, gardens).</summary>
    void GroundPreview(KingdomBoard board, Ground ground)
    {
        var b = ground.Bounds;
        int w = Mathf.Max(1, Mathf.CeilToInt(b.width)), h = Mathf.Max(1, Mathf.CeilToInt(b.height));
        var pixels = new Color32[w * h];
        Color32 low = lowerSoil, up = upperSoil;
        for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
                pixels[z * w + x] = board.SignedDepth(new Vector3(b.xMin + x + 0.5f, 0f, b.yMin + z + 0.5f)) > 0f ? low : up;
        Paint(pixels, w, h, b, board.Castles, castleFloor);
        Paint(pixels, w, h, b, board.Gardens, gardenPlot);
        groundTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        groundTexture.SetPixels32(pixels);
        groundTexture.Apply(false);

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Ground (edit preview)";
        quad.hideFlags = HideFlags.HideAndDontSave;
        DestroyImmediate(quad.GetComponent<Collider>());
        quad.layer = ViewPool.IgnoreRaycastLayer;
        quad.transform.SetParent(root.transform, false);
        quad.transform.SetPositionAndRotation(new Vector3(b.center.x, -0.01f, b.center.y), Quaternion.Euler(90f, 0f, 0f));
        quad.transform.localScale = new Vector3(b.width, b.height, 1f);
        groundMaterial = new Material(Shader.Find("Standard")) { mainTexture = groundTexture, color = Color.white, hideFlags = HideFlags.HideAndDontSave };
        if (groundMaterial.HasProperty("_Glossiness")) groundMaterial.SetFloat("_Glossiness", 0f);
        var r = quad.GetComponent<Renderer>();
        r.sharedMaterial = groundMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
            q.y = (ground != null ? ground.Height(p) : 0f) + 0.08f;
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
        if (ground != null) p.y += ground.Height(position);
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
