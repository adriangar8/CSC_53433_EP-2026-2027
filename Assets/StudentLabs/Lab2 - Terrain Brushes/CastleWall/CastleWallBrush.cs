using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Drag on the terrain to draw a castle wall; it is built when the mouse is released.
/// Shift-drag over a wall to deform it further (fractal), Ctrl-drag to straighten it.
/// Keys: G gate (Shift+G removes), R new fractal seed, [ and ] amplitude, Z undo.
/// </summary>
public class CastleWallBrush : Brush
{
    public WallSettings wall = new WallSettings();
    public WallStyle style = new WallStyle();

    [Header("Persistence (editor)")]
    [Tooltip("Save meshes, materials and a prefab under Assets/Student/Generated/CastleWalls")]
    public bool saveAssets = true;
    [Tooltip("After leaving Play mode, put the new walls into the scene (save the scene to keep them)")]
    public bool placeInSceneAfterPlay = true;

    [Header("Brush")]
    [Tooltip("Metres of fractal amplitude added per second while Shift-dragging")]
    public float deformRate = 3f;
    public bool showPreview = true;
    public KeyCode undoKey = KeyCode.Z;
    public KeyCode gateKey = KeyCode.G;
    public KeyCode reseedKey = KeyCode.R;
    public KeyCode straighterKey = KeyCode.LeftBracket;
    public KeyCode rougherKey = KeyCode.RightBracket;

    readonly List<Vector2> stroke = new List<Vector2>();
    readonly List<Vector2> strokeGates = new List<Vector2>();
    readonly List<CastleWallStructure> history = new List<CastleWallStructure>();
    readonly HashSet<CastleWallStructure> deformed = new HashSet<CastleWallStructure>();
    readonly List<LineRenderer> lines = new List<LineRenderer>();
    Material lineMaterial;
    float nextPreview;

    static bool Shift => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    static bool Control => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

    public override void callDraw(float x, float z)
    {
        var p = new Vector2(x, z);
        if (stroke.Count == 0 && (deformed.Count > 0 || Shift || Control)) Deform(p);
        else if (stroke.Count == 0 || (stroke[stroke.Count - 1] - p).magnitude >= 0.3f) stroke.Add(p);
    }

    public override void draw(float x, float z) => callDraw(x, z);

    public override void draw(int x, int z)
    {
        Vector3 world = terrain.grid2world(x, z);
        callDraw(world.x, world.z);
    }

    void Update()
    {
        if (terrain == null || !isActive())
        {
            Cancel();
            return;
        }
        if (!Input.GetMouseButton(0))
        {
            if (stroke.Count > 0) FinishStroke();
            if (deformed.Count > 0) FinishDeform();
        }
        if (Input.GetKeyDown(gateKey)) Gate(Shift);
        if (stroke.Count == 0 && deformed.Count == 0)
        {
            if (Input.GetKeyDown(undoKey)) Undo();
            if (Input.GetKeyDown(reseedKey)) Change(w => w.settings.seed++, "new seed");
            if (Input.GetKeyDown(rougherKey)) Change(w => w.settings.amplitude += 0.5f, "more fractal");
            if (Input.GetKeyDown(straighterKey)) Change(w => w.settings.amplitude = Mathf.Max(0f, w.settings.amplitude - 0.5f), "straighter");
        }
        if (showPreview && Time.unscaledTime >= nextPreview)
        {
            nextPreview = Time.unscaledTime + 0.15f;
            Preview();
        }
    }

    void OnDisable() => Cancel();

    void Cancel()
    {
        if (stroke.Count > 0 || lines.Count > 0)
        {
            stroke.Clear();
            strokeGates.Clear();
            HideLines(0);
        }
        deformed.Clear();
    }

    // ------------------------------------------------------------------ terrain

    static Terrain UnityTerrain => Terrain.activeTerrain; // the one CustomTerrain edits

    IWallHeightGrid Grid() => new WallCustomTerrainGrid(terrain, UnityTerrain.GetPosition());

    bool CursorHit(out Vector3 hit)
    {
        hit = default;
        var tagged = GameObject.FindGameObjectWithTag("SecondCamera");
        var view = tagged != null ? tagged.GetComponent<Camera>() : Camera.main;
        if (view == null || UnityTerrain == null) return false;
        var collider = UnityTerrain.GetComponent<Collider>();
        if (collider == null || !collider.Raycast(view.ScreenPointToRay(Input.mousePosition), out var info, Mathf.Infinity)) return false;
        hit = info.point;
        return true;
    }

    void Say(string message)
    {
        if (terrain.debug != null) terrain.debug.text = message;
        Debug.Log("[CastleWall] " + message);
    }

    // ------------------------------------------------------------------ actions

    void FinishStroke()
    {
        var path = WallStroke.Process(stroke, wall);
        stroke.Clear();
        HideLines(0);
        if (path == null)
        {
            strokeGates.Clear();
            Say("Stroke too short for a wall: hold the mouse and drag.");
            return;
        }
        var blueprint = WallBlueprint.From(path);
        foreach (var g in strokeGates)
            if (!blueprint.AddGate(g, wall)) Debug.LogWarning("[CastleWall] No room for the gate marked at " + g);
        strokeGates.Clear();
        var built = CastleWallFactory.Create(blueprint, wall, style, Grid(), UnityTerrain.terrainData, saveAssets);
        history.Add(built);
        Persist(built, true);
        Report(built, "built");
    }

    void Deform(Vector2 p)
    {
        float sign = Control ? -1f : Shift ? 1f : 0f;
        if (sign == 0f) return;
        float radius = Mathf.Max(2f, terrain.brush_radius);
        var world = new Vector3(p.x, 0f, p.y);
        foreach (var w in FindObjectsByType<CastleWallStructure>(FindObjectsSortMode.None))
        {
            if (w.terrainData != UnityTerrain.terrainData || w.DistanceTo(world) > radius) continue;
            w.blueprint.AddDab(p, radius, sign * deformRate * Time.deltaTime, -w.settings.amplitude, 20f);
            deformed.Add(w);
        }
    }

    void FinishDeform()
    {
        foreach (var w in deformed)
        {
            if (w == null) continue;
            CastleWallFactory.Rebuild(w, Grid(), saveAssets);
            Persist(w, false);
            Report(w, "deformed");
        }
        deformed.Clear();
        HideLines(0);
    }

    CastleWallStructure Nearest(Vector3 p, float reach)
    {
        CastleWallStructure best = null;
        foreach (var w in FindObjectsByType<CastleWallStructure>(FindObjectsSortMode.None))
        {
            if (w.terrainData != UnityTerrain.terrainData) continue;
            float d = w.DistanceTo(p);
            if (d < reach) { reach = d; best = w; }
        }
        return best;
    }

    /// <summary>The wall under the cursor, otherwise the last one drawn.</summary>
    CastleWallStructure Target()
    {
        if (CursorHit(out var p))
        {
            var near = Nearest(p, 15f);
            if (near != null) return near;
        }
        history.RemoveAll(w => w == null);
        return history.Count > 0 ? history[history.Count - 1] : null;
    }

    void Change(System.Action<CastleWallStructure> change, string what)
    {
        var w = Target();
        if (w == null) { Say("No wall to change."); return; }
        change(w);
        CastleWallFactory.Rebuild(w, Grid(), saveAssets);
        Persist(w, false);
        Report(w, what);
    }

    void Gate(bool remove)
    {
        if (!CursorHit(out var p)) return;
        var at = new Vector2(p.x, p.z);
        if (stroke.Count > 0)
        {
            strokeGates.Add(at);
            Say("Gate marked here.");
            return;
        }
        var w = Nearest(p, 15f);
        if (w == null) { Say("Point at a wall to add or remove a gate."); return; }
        bool done = remove ? w.blueprint.RemoveGate(at, w.settings, 30f) : w.blueprint.AddGate(at, w.settings);
        if (!done) { Say(remove ? "No gate removed (a closed town keeps at least one)." : "No room for a gate here."); return; }
        CastleWallFactory.Rebuild(w, Grid(), saveAssets);
        Persist(w, false);
        Report(w, remove ? "gate removed" : "gate added");
    }

    /// <summary>Undoes the last wall drawn in this session.</summary>
    public void Undo()
    {
        history.RemoveAll(w => w == null);
        if (history.Count == 0) { Say("Nothing to undo (older walls: use their inspector)."); return; }
        var last = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        CastleWallFactory.Remove(last, Grid());
#if UNITY_EDITOR
        CastleWallAssets.Delete(last.assetName);
        CastleWallAssets.SaveTerrain(UnityTerrain.terrainData);
#endif
        last.gameObject.SetActive(false);
        Destroy(last.gameObject);
        Say("Last wall undone.");
    }

    void Persist(CastleWallStructure built, bool isNew)
    {
#if UNITY_EDITOR
        if (!saveAssets) { CastleWallAssets.SaveTerrain(built.terrainData); return; }
        CastleWallAssets.Save(built);
        if (isNew && placeInSceneAfterPlay) CastleWallAssets.Queue(built.assetName);
#endif
    }

    void Report(CastleWallStructure w, string what)
    {
        string text = "Wall " + what + ": " + (w.closed ? "closed, " : "open, ") + w.length.ToString("0") + " m, " +
                      w.towerCount + " towers, " + w.Gates.Count + " gate(s)";
        if (w.closed) text += ", inside reachable " + (w.reachableShare * 100f).ToString("0") + " %";
        if (w.warnings.Count > 0) text += ". " + w.warnings[0];
        Say(text);
        foreach (var warning in w.warnings) Debug.LogWarning("[CastleWall] " + warning, w);
    }

    // ------------------------------------------------------------------ preview

    void Preview()
    {
        int used = 0;
        if (stroke.Count > 1)
        {
            var path = WallStroke.Process(stroke, wall);
            if (path != null)
            {
                var grid = Grid();
                var layout = WallPlanner.Layout(WallBlueprint.From(path), wall, p => WallGridUtil.Sample(grid, p));
                Draw(used++, layout.line.points, layout.line.closed, path.Closed ? Color.green : Color.yellow, grid);
                foreach (var g in layout.line.gates) used = DrawGate(used, g, grid);
            }
        }
        else if (deformed.Count > 0)
        {
            var grid = Grid();
            foreach (var w in deformed)
            {
                if (w == null) continue;
                var layout = WallPlanner.Layout(w.blueprint.Clone(), w.settings, null);
                Draw(used++, layout.line.points, layout.line.closed, Color.cyan, grid);
            }
        }
        HideLines(used);
    }

    int DrawGate(int used, WallGate g, IWallHeightGrid grid)
    {
        Vector2 half = g.tangent * (g.width * 0.5f);
        Draw(used, new[] { g.centre - half, g.centre + half }, false, Color.red, grid, 1.2f);
        return used + 1;
    }

    void Draw(int index, Vector2[] points, bool closed, Color colour, IWallHeightGrid grid, float lift = 0.8f)
    {
        while (lines.Count <= index)
        {
            var go = new GameObject("Castle wall preview") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            lines.Add(go.AddComponent<LineRenderer>());
        }
        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));
        // Follow the ground between the corners.
        var path = new WallPolyline(points, closed);
        int samples = Mathf.Max(2, Mathf.CeilToInt(path.Length) + 1);
        var world = new Vector3[samples];
        for (int i = 0; i < samples; i++)
        {
            Vector2 p = path.PointAt(path.Length * i / (samples - (path.Closed ? 0 : 1)));
            world[i] = new Vector3(p.x, WallGridUtil.Sample(grid, p) + lift, p.y);
        }
        var line = lines[index];
        line.enabled = true;
        line.sharedMaterial = lineMaterial;
        line.useWorldSpace = true;
        line.loop = path.Closed;
        line.widthMultiplier = 0.5f;
        line.startColor = line.endColor = colour;
        line.positionCount = samples;
        line.SetPositions(world);
    }

    void HideLines(int from)
    {
        for (int i = from; i < lines.Count; i++)
            if (lines[i] != null) lines[i].enabled = false;
    }
}
