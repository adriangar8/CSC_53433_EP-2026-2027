using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// What the last road did to the terrain
public class AncientRoadBuildReport
{
    public int roadId;
    public float length, gradeUsed;
    public AncientRoadHeightResult heights;
    public int bridges, texelsPainted, treesRemoved, grassCleared;
    public List<string> warnings = new List<string>();

    public override string ToString()
    {
        var text = new StringBuilder();
        text.Append("Road #").Append(roadId).Append(": ").Append(length.ToString("0")).Append(" m, grade limit ")
            .Append((100 * gradeUsed).ToString("0")).Append(" %, cut ").Append(heights.CutVolume.ToString("0"))
            .Append(" m3, fill ").Append(heights.FillVolume.ToString("0")).Append(" m3, max slope on the road ")
            .Append(heights.MaxCarriagewaySlope.ToString("0")).Append(" deg, ").Append(bridges).Append(" bridge site(s), ")
            .Append(treesRemoved).Append(" tree(s) cleared.");
        foreach (var warning in warnings)
            text.Append("\n- ").Append(warning);
        return text.ToString();
    }
}

// Ancient road brush. Activate it in Play mode ("Use"), drag a stroke on the terrain and release: the
// stroke becomes a smooth, terrain-following road with a cambered crown, shoulders, ditches, wheel
// ruts, old cobbles and potholes. The maths is in the other AncientRoad*.cs files; see README.md.
public class AncientRoadBrush : TerrainBrush
{
    public AncientRoadSettings settings = new AncientRoadSettings();

    [Header("Water")]
    [Tooltip("Optional: an object marking the water surface. Its height replaces Settings > Water Level.")]
    public Transform waterSurface;

    [Header("Road network (saved centrelines and bridge sites)")]
    [Tooltip("Leave empty to create / reuse an asset next to the TerrainData.")]
    public AncientRoadNetwork network;
    public bool saveNetworkAsset = true;

    [Header("Controls")]
    public KeyCode undoKey = KeyCode.Z;
    public KeyCode cancelKey = KeyCode.Escape;
    [Range(1, 50)] public int undoLimit = 20;
    public bool showStrokePreview = true;
    public bool showRoadGizmos = true;

    const float PointSpacing = 0.25f;

    readonly List<Vector2> stroke = new List<Vector2>();      // world (x, z)
    readonly List<AncientRoadTerrainEdit> history = new List<AncientRoadTerrainEdit>();
    bool cancelled;
    LineRenderer preview;
    Material previewMaterial;

    public AncientRoadBuildReport LastReport { get; private set; }
    public string LastMessage { get; private set; } = "";
    public int UndoCount => history.Count;

    // Called by CustomTerrain every frame while the mouse is held on the terrain: only record the
    // stroke. (TerrainBrush would also save the heightmap each frame, which is not needed here.)
    public override void callDraw(float x, float z)
    {
        if (!cancelled)
            AddStrokePoint(x, z);
    }

    // Grid coordinates, the other entry point of the Brush interface
    public override void draw(int x, int z)
    {
        if (!Prepare())
            return;
        Vector3 world = terrain.grid2world(x, z);
        callDraw(world.x, world.z);
    }

    public void AddStrokePoint(float x, float z)
    {
        var point = new Vector2(x, z);
        if (stroke.Count > 0 && Vector2.Distance(stroke[stroke.Count - 1], point) < PointSpacing)
            return;
        stroke.Add(point);
        UpdatePreview();
    }

    // Brush.Start is private and sets "terrain", so no Start here; this covers calls made before it
    bool Prepare()
    {
        if (terrain == null)
            terrain = GetComponent<CustomTerrain>();
        return terrain != null;
    }

    Terrain UnityTerrain
    {
        get
        {
            var own = GetComponent<Terrain>();
            return own != null ? own : Terrain.activeTerrain;
        }
    }

    void Update()
    {
        bool held = Input.GetMouseButton(0);
        if (cancelled && !held)
            cancelled = false;

        if (stroke.Count > 0)
        {
            if (!isActive())
                CancelStroke();
            else if (Input.GetKeyDown(cancelKey))
            {
                CancelStroke();
                cancelled = held;
                Report("Stroke cancelled.");
            }
            else if (!held)
                ApplyStroke();          // the road is built once, on release
        }
        else if (isActive() && !held && Input.GetKeyDown(undoKey))
        {
            UndoLast();
        }
    }

    void OnDisable()
    {
        CancelStroke();
    }

    void OnDestroy()
    {
        if (preview != null)
            Discard(preview.gameObject);
        if (previewMaterial != null)
            Discard(previewMaterial);
    }

    static void Discard(Object o)
    {
        if (Application.isPlaying)
            Destroy(o);
        else
            DestroyImmediate(o);
    }

    public void CancelStroke()
    {
        stroke.Clear();
        if (preview != null)
            preview.positionCount = 0;
    }

    public bool ApplyStroke()
    {
        var points = new List<Vector2>(stroke);
        CancelStroke();
        return BuildRoad(points);
    }

    // Builds a road along a path of world (x, z) points. Returns false (with LastMessage) if refused.
    public bool BuildRoad(IList<Vector2> worldPoints)
    {
        if (!Prepare() || UnityTerrain == null)
        {
            Report("The ancient road brush must be on the terrain object, next to CustomTerrain.");
            return false;
        }
        Terrain unityTerrain = UnityTerrain;
        TerrainData data = unityTerrain.terrainData;
        // CustomTerrain assumes the terrain is at the origin; stay correct if it is not
        Vector3 origin = unityTerrain.transform.position;

        var local = new List<Vector2>(worldPoints.Count);
        foreach (var p in worldPoints)
            local.Add(new Vector2(p.x - origin.x, p.y - origin.z));

        var used = settings.Sanitized();
        float water = waterSurface != null ? waterSurface.position.y : used.waterLevel;
        used.waterLevel = water - origin.y;

        AncientRoadNetwork roads = ResolveNetwork(data);
        List<AncientRoadRecord> existing = ToLocal(roads.Roads, origin);
        AncientRoadGrid grid = AncientRoadTerrainEdit.ReadGrid(terrain);
        AncientRoadPlan plan = AncientRoadPlanner.Plan(local, used, grid, existing);
        if (!plan.IsValid)
        {
            Report(plan.Error);
            return false;
        }

        AncientRoadHeightResult result = AncientRoadStamp.Apply(plan, grid, existing);
#if UNITY_EDITOR
        EditorUtility.SetDirty(data);
#endif
        AncientRoadTerrainEdit edit = AncientRoadTerrainEdit.Apply(terrain, data, plan, grid, result, existing);
        unityTerrain.Flush();

        edit.RoadId = roads.Add(plan.ToRecord(0, origin));
        roads.Persist();
        history.Add(edit);
        while (history.Count > Mathf.Max(1, undoLimit))
            history.RemoveAt(0);

        var report = new AncientRoadBuildReport
        {
            roadId = edit.RoadId,
            length = plan.Length,
            gradeUsed = plan.GradeLimit,
            heights = result,
            bridges = plan.Spans.Count,
            texelsPainted = edit.TexelCount,
            treesRemoved = edit.TreesRemoved,
            grassCleared = edit.GrassCleared,
        };
        report.warnings.AddRange(plan.Warnings);
        if (result.SteepCells > 0)
            report.warnings.Add(result.SteepCells + " road samples are steeper than 35 degrees (blocked for the simulation).");
        if (result.TruncatedBanks > 0)
            report.warnings.Add("Some banks could not meet the steep ground within Max Batter Width.");
        if (result.Clipped > 0)
            report.warnings.Add(result.Clipped + " samples hit the terrain's height limit (0 or the maximum): " +
                                "ditches and cuttings need ground above height 0.");
        if (edit.TexelCount == 0)
            report.warnings.Add("No texture painted: check the layer indices and the terrain's layer list.");
        LastReport = report;
        Report(report.ToString() + "\nPress " + undoKey + " to undo.");
        return true;
    }

    // Takes back the most recent road: terrain, textures, trees, grass and its network record
    public bool UndoLast()
    {
        if (!Prepare() || UnityTerrain == null || history.Count == 0)
        {
            Report("No road to undo.");
            return false;
        }
        var edit = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        TerrainData data = UnityTerrain.terrainData;
        edit.Revert(terrain, data);
        UnityTerrain.Flush();
        if (network != null && network.Remove(edit.RoadId))
            network.Persist();
        LastReport = null;
        Report("Road #" + edit.RoadId + " removed.");
        return true;
    }

    // The assigned network, else the asset next to the TerrainData (created if needed), else one that
    // only lives in memory
    public AncientRoadNetwork ResolveNetwork(TerrainData data)
    {
        if (network != null)
            return network;
#if UNITY_EDITOR
        string terrainPath = AssetDatabase.GetAssetPath(data);
        if (saveNetworkAsset && !string.IsNullOrEmpty(terrainPath))
        {
            string folder = System.IO.Path.GetDirectoryName(terrainPath).Replace('\\', '/');
            string path = folder + "/" + data.name + " AncientRoads.asset";
            network = AssetDatabase.LoadAssetAtPath<AncientRoadNetwork>(path);
            if (network == null)
            {
                network = ScriptableObject.CreateInstance<AncientRoadNetwork>();
                AssetDatabase.CreateAsset(network, path);
                Debug.Log("[AncientRoad] Created road network asset: " + path, network);
            }
            return network;
        }
#endif
        network = ScriptableObject.CreateInstance<AncientRoadNetwork>();
        network.name = "AncientRoads (not saved)";
        return network;
    }

    // Roads in terrain-local coordinates
    static List<AncientRoadRecord> ToLocal(IReadOnlyList<AncientRoadRecord> roads, Vector3 origin)
    {
        var result = new List<AncientRoadRecord>(roads.Count);
        foreach (var road in roads)
        {
            if (origin == Vector3.zero)
            {
                result.Add(road);
                continue;
            }
            var copy = new AncientRoadRecord
            {
                id = road.id, seed = road.seed, crown = road.crown, length = road.length,
                halfWidths = road.halfWidths, bridges = road.bridges,
                points = new Vector3[road.points.Length],
            };
            for (int i = 0; i < road.points.Length; i++)
                copy.points[i] = road.points[i] - origin;
            result.Add(copy);
        }
        return result;
    }

    void Report(string message)
    {
        LastMessage = message;
        Debug.Log("[AncientRoad] " + message, this);
        if (terrain != null && terrain.debug != null)
            terrain.debug.text = message;
    }

    // A line over the terrain showing the stroke while it is being dragged
    void UpdatePreview()
    {
        if (!showStrokePreview || !Application.isPlaying || UnityTerrain == null)
            return;
        if (preview == null)
        {
            var go = new GameObject("Ancient Road Stroke Preview") { hideFlags = HideFlags.DontSave };
            preview = go.AddComponent<LineRenderer>();
            preview.useWorldSpace = true;
            preview.widthMultiplier = 0.4f;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                previewMaterial = new Material(shader);
                preview.sharedMaterial = previewMaterial;
            }
            preview.startColor = preview.endColor = new Color(1f, 0.8f, 0.2f, 0.9f);
        }
        Terrain t = UnityTerrain;
        preview.positionCount = stroke.Count;
        for (int i = 0; i < stroke.Count; i++)
        {
            var p = new Vector3(stroke[i].x, 0, stroke[i].y);
            p.y = t.SampleHeight(p) + t.transform.position.y + 0.5f;
            preview.SetPosition(i, p);
        }
    }

    // Saved roads (yellow) and bridge sites (cyan) in the Scene view, when the terrain is selected
    void OnDrawGizmosSelected()
    {
        if (!showRoadGizmos || network == null)
            return;
        Vector3 lift = Vector3.up * 0.5f;
        foreach (var road in network.Roads)
            for (int i = 0; i + 1 < road.points.Length; i++)
            {
                Gizmos.color = road.IsBridgeSegment(i) ? Color.cyan : Color.yellow;
                Gizmos.DrawLine(road.points[i] + lift, road.points[i + 1] + lift);
            }
        Gizmos.color = Color.cyan;
        foreach (var site in network.BridgeSites)
        {
            Gizmos.DrawWireSphere(site.start + lift, 0.8f);
            Gizmos.DrawWireSphere(site.end + lift, 0.8f);
        }
    }
}
