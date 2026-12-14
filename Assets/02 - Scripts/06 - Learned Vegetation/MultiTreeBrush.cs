using System.Collections.Generic;
using UnityEngine;

// A brush that plants several kinds of trees, with models learned from real land (Lake Louise, Canada).
//
// For each spot it measures seven terrain features (elevation, slope, which way the slope faces, hollow or
// ridge, valley or summit, distance to water) and asks VegetationModel:
//   - how dense the trees are there (0 to 1),
//   - the share of pine, other conifers and broadleaf trees, and the tree height in metres.
// The satellite data says nothing about marsh plants, so the strip along the water is a hand-written rule:
// willows and reeds there. Water is the Kingdoms border river when the scene has one, plus MockWater.
//
// Planting works as in LearnedDensityBrush: one tree at most per square, and each square has fixed random
// numbers, so painting twice over the same place adds nothing.
public class MultiTreeBrush : InstanceBrush {

    [Header("Trees: species learned from data")]
    public List<GameObject> pineTrees = new List<GameObject>();
    public List<GameObject> otherConifers = new List<GameObject>();
    public List<GameObject> broadleafTrees = new List<GameObject>();

    [Header("Marsh: strip along the water (hand-written rule)")]
    public List<GameObject> marshTrees = new List<GameObject>();
    [Tooltip("Reeds and cattails.")]
    public List<GameObject> marshPlants = new List<GameObject>();
    [Tooltip("Width of the marsh strip, in terrain grid cells.")]
    public float marshWidth = 12;
    [Range(0f, 1f)] public float marshTreeDensity = 0.2f;
    [Range(0f, 1f)] public float marshPlantDensity = 0.5f;

    [Header("What real land the terrain stands for")]
    public float lowestPointMetres = 400;
    public float highestPointMetres = 1600;
    [Tooltip("Real metres for one Unity unit. Slopes stay the same; hollows, valleys and water distance are measured at this scale.")]
    public float metresPerUnit = 10;

    [Header("Planting")]
    [Range(1f, 10f)] public float spacing = 3;
    [Range(0f, 3f)] public float densityScale = 1;
    [Tooltip("Predicted height that gives a tree its prefab size. Lower predictions give smaller trees.")]
    public float referenceHeight = 20;
    [Tooltip("Tick this, then click once on the terrain: the whole terrain is planted. It unticks itself.")]
    public bool fillWholeTerrain = false;

    protected readonly float[] x = new float[VegetationFeatures.Count];
    protected readonly float[] density = new float[1];
    protected readonly float[] species = new float[4];
    protected int gridW, gridH;
    protected float cellUnits;             // size of one grid cell in Unity units
    private float minHeight, maxHeight;
    private bool measured = false;
    private HashSet<long> planted;
    private float plantedSpacing;
    private int lastFrame = -10;
    protected MockWater water;
    protected KingdomRiver river;
    private KingdomBoard board;
    protected Vector3 origin;             // the terrain's corner in the world
    protected System.Func<float, float, bool> keepOut;   // world x, z where nothing may grow

    // Unlike the other instance brushes, this one does not need Object_prefab
    public override void callDraw(float worldX, float worldZ) {
        Vector3 grid = terrain.world2grid(worldX, worldZ);
        draw(grid.x, grid.z);
    }

    public override void draw(float cx, float cz) {
        if (!measured || Time.frameCount != lastFrame + 1)
            measureTerrain();
        lastFrame = Time.frameCount;
        if (planted == null || plantedSpacing != spacing)
            findPlantedSquares();

        bool fill = fillWholeTerrain;
        fillWholeTerrain = false;
        float r = radius;
        int sx0 = fill ? 0 : Mathf.FloorToInt((cx - r) / spacing);
        int sx1 = fill ? Mathf.FloorToInt((gridW - 1) / spacing) : Mathf.FloorToInt((cx + r) / spacing);
        int sz0 = fill ? 0 : Mathf.FloorToInt((cz - r) / spacing);
        int sz1 = fill ? Mathf.FloorToInt((gridH - 1) / spacing) : Mathf.FloorToInt((cz + r) / spacing);

        int count = 0;
        for (int sz = sz0; sz <= sz1; sz++) {
            for (int sx = sx0; sx <= sx1; sx++) {
                if (planted.Contains(key(sx, sz)))
                    continue;
                float px = (sx + random01(sx, sz, 1)) * spacing;
                float pz = (sz + random01(sx, sz, 2)) * spacing;
                if (px < 0 || pz < 0 || px > gridW - 1 || pz > gridH - 1)
                    continue;
                if (!fill && (px - cx) * (px - cx) + (pz - cz) * (pz - cz) > r * r)
                    continue;
                if (plant(sx, sz, px, pz)) {
                    planted.Add(key(sx, sz));
                    count++;
                }
            }
        }

        if (terrain.debug) {
            predict(cx, cz);
            terrain.debug.text = "Tree density " + density[0].ToString("0.00")
                + (VegetationModel.HasSpecies
                    ? "  pine " + species[0].ToString("0.00") + "  conifer " + species[1].ToString("0.00")
                      + "  broadleaf " + species[2].ToString("0.00") + "  height " + species[3].ToString("0") + " m"
                    : "")
                + (count > 0 ? "  planted " + count : "");
        }
    }

    // Decide what grows in one square, and plant it
    protected virtual bool plant(int sx, int sz, float px, float pz) {
        if (keepOut != null) {
            Vector3 world = origin + terrain.grid2world(px, pz);
            if (keepOut(world.x, world.z))
                return false;
        }
        float toWater = waterCells(px, pz);
        if (toWater <= 0)
            return false;   // nothing grows in open water

        float roll = random01(sx, sz, 3);
        float size = 1;
        List<GameObject> list;
        if (toWater <= marshWidth) {
            if (roll < marshTreeDensity) list = marshTrees;
            else if (roll < marshTreeDensity + marshPlantDensity) list = marshPlants;
            else return false;
        } else {
            predict(px, pz);
            if (roll >= density[0] * densityScale)
                return false;
            list = pickSpecies(random01(sx, sz, 4));
            if (VegetationModel.HasSpecies)
                size = Mathf.Clamp(species[3] / referenceHeight, 0.4f, 1.6f);
        }

        if (list == null || list.Count == 0)
            return false;
        GameObject prefab = list[(int)(random01(sx, sz, 5) * list.Count)];
        if (prefab == null)
            return false;
        float scale = Mathf.Lerp(terrain.min_scale, terrain.max_scale, random01(sx, sz, 6));
        terrain.spawnObject(terrain.getInterp3(px, pz), scale * size, terrain.registerPrefab(prefab));
        return true;
    }

    // Draw one of the three groups with the predicted shares; equal shares if there is no species model
    protected virtual List<GameObject> pickSpecies(float roll) {
        float pine = 1, conifer = 1, broadleaf = 1;
        if (VegetationModel.HasSpecies) {
            pine = Mathf.Max(species[0], 0);
            conifer = Mathf.Max(species[1], 0);
            broadleaf = Mathf.Max(species[2], 0);
        }
        float t = roll * (pine + conifer + broadleaf);
        if (t < pine) return pineTrees;
        return t < pine + conifer ? otherConifers : broadleafTrees;
    }

    // Fill density and species for one point of the terrain (grid coordinates)
    protected virtual void predict(float px, float pz) {
        measureFeatures(px, pz);
        float t = (terrain.getInterp(px, pz) - minHeight) / Mathf.Max(maxHeight - minHeight, 1e-4f);
        x[0] = Mathf.Lerp(lowestPointMetres, highestPointMetres, t);
        VegetationModel.Density(x, density);
        density[0] = Mathf.Clamp01(density[0]);
        VegetationModel.Species(x, species);
    }

    // The inputs that both models share: everything but the elevation x[0]
    protected void measureFeatures(float px, float pz) {
        float unitsToGrid = 1 / (metresPerUnit * cellUnits);
        float centre = terrain.getInterp(px, pz);
        VegetationFeatures.Shape(
            (east, north) => (terrain.getInterp(px + east * unitsToGrid, pz + north * unitsToGrid) - centre) * metresPerUnit, x);
        x[6] = Mathf.Min(waterCells(px, pz) * cellUnits * metresPerUnit, VegetationFeatures.MaxWater);
    }

    protected virtual float waterCells(float px, float pz) {
        float distance = water ? water.DistanceTo(px, pz) : float.PositiveInfinity;
        if (river && board) {
            float fromBorder = Mathf.Abs(board.SignedDepth(origin + terrain.grid2world(px, pz)));
            float edge = river.halfWidth + 0.5f * river.bank;     // where the water meets the bank
            distance = Mathf.Min(distance, Mathf.Max(fromBorder - edge, 0) / cellUnits);
        }
        return distance;
    }

    protected virtual void measureTerrain() {
        Vector3 grid = terrain.gridSize();
        gridW = (int)grid.x;
        gridH = (int)grid.z;
        cellUnits = terrain.grid2world(1f, 0f, 1f).x;
        water = GetComponent<MockWater>();
        river = FindAnyObjectByType<KingdomRiver>();
        board = FindAnyObjectByType<KingdomBoard>();
        origin = GetComponent<Terrain>().GetPosition();
        minHeight = float.MaxValue;
        maxHeight = float.MinValue;
        for (int z = 0; z < gridH; z++) {
            for (int i = 0; i < gridW; i++) {
                float h = terrain.get(i, z);
                minHeight = Mathf.Min(minHeight, h);
                maxHeight = Mathf.Max(maxHeight, h);
            }
        }
        measured = true;
    }

    private void findPlantedSquares() {
        planted = new HashSet<long>();
        plantedSpacing = spacing;
        int n = terrain.getObjectCount();
        for (int i = 0; i < n; i++) {
            Vector3 loc = terrain.getObjectLoc(i);
            planted.Add(key(Mathf.FloorToInt(loc.x / spacing), Mathf.FloorToInt(loc.z / spacing)));
        }
    }

    private static long key(int sx, int sz) {
        return ((long)sx << 32) | (uint)sz;
    }

    // A fixed random number in [0, 1) for a square
    protected static float random01(int sx, int sz, int salt) {
        unchecked {
            uint h = (uint)(sx * 73856093) ^ (uint)(sz * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            h *= 0x27d4eb2du;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

#if UNITY_EDITOR
    // Fill empty lists with the trees already in the project (also from the component's menu)
    [ContextMenu("Assign project trees")]
    protected virtual void Reset() {
        const string built = "Assets/Student/Scenery/Generated/Kingdoms_scaled_update/Prefabs/";
        assign(pineTrees, built, "PineTree_1.prefab", "PineTree_2.prefab");
        assign(otherConifers, built, "PineTree_3.prefab");
        assign(broadleafTrees, built, "CommonTree_1.prefab", "CommonTree_2.prefab", "CommonTree_3.prefab", "BirchTree_1.prefab");
        assign(marshTrees, built, "Willow_1.prefab");
        Terrain ground = GetComponent<Terrain>();
        if (ground && GetComponent<KingdomTerrainShaper>()) {
            float cell = ground.terrainData.heightmapScale.x;           // metres per grid cell
            spacing = 4f / cell;                                        // one tree at most every 4 m
            marshWidth = 4f / cell;                                     // willows within 4 m of the water
        }
    }

    protected static void assign(List<GameObject> list, string folder, params string[] files) {
        if (list.Count > 0) return;
        foreach (string file in files) {
            GameObject go = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + file);
            if (go) list.Add(go);
        }
    }

    // ---- Edit mode on the Kingdoms terrain: no Play mode and none of the course's painting set-up ----

    private bool addedCustom, addedBrush;

    // The brush on the Kingdoms terrain: the component you added in the Inspector, with its settings, or else a
    // temporary one. Call Close when done. Null if the scene is not ready.
    private static MultiTreeBrush Open() {
        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        var kingdoms = FindAnyObjectByType<KingdomBoard>();
        if (Application.isPlaying || !shaper || !kingdoms) {
            Debug.LogWarning("Learned trees: open the Kingdoms scene and leave Play mode.");
            return null;
        }
        GameObject ground = shaper.gameObject;
        bool added = !ground.GetComponent<CustomTerrain>();
        CustomTerrain custom = added ? ground.AddComponent<CustomTerrain>() : ground.GetComponent<CustomTerrain>();
        custom.LoadData();
        MultiTreeBrush brush = ground.GetComponent<MultiTreeBrush>();
        bool addedOne = !brush;
        if (addedOne) brush = ground.AddComponent<MultiTreeBrush>();    // Reset fills the lists and the spacing
        brush.addedCustom = added;
        brush.addedBrush = addedOne;
        brush.planted = null;                                           // trees may have changed since last time
        brush.measured = false;
        brush.activate();

        kingdoms.SignedDepth(Vector3.zero);                             // draws the board if needed
        var clear = new List<Rect>();                                   // castles (with their houses) and gardens
        foreach (var (r, _) in kingdoms.Castles) clear.Add(new Rect(r.xMin - 10, r.yMin - 10, r.width + 20, r.height + 20));
        foreach (var (r, _) in kingdoms.Gardens) clear.Add(new Rect(r.xMin - 2, r.yMin - 2, r.width + 4, r.height + 4));
        brush.keepOut = (x, z) => clear.Exists(r => r.Contains(new Vector2(x, z)));
        return brush;
    }

    private void Close() {
        CustomTerrain custom = terrain;
        bool added = addedCustom;
        deactivate();
        keepOut = null;
        if (addedBrush) DestroyImmediate(this);
        if (added) DestroyImmediate(custom);
    }

    [UnityEditor.MenuItem("Tools/Kingdoms/Plant Learned Trees")]
    private static void PlantKingdoms() {
        MultiTreeBrush brush = Open();
        if (!brush) return;
        TerrainData data = brush.GetComponent<Terrain>().terrainData;
        UnityEditor.Undo.RegisterCompleteObjectUndo(data, "Plant Learned Trees");
        int before = data.treeInstanceCount;
        brush.fillWholeTerrain = true;
        brush.draw(0f, 0f);
        brush.Close();
        Debug.Log("Plant Learned Trees: " + (data.treeInstanceCount - before) + " trees planted. Ctrl+Z undoes it.");
    }

    protected virtual IEnumerable<List<GameObject>> Lists() {
        return new[] { pineTrees, otherConifers, broadleafTrees, marshTrees, marshPlants };
    }

    // Remove every tree of the kinds this brush plants; all of them, or only those within a radius (metres)
    private static int RemoveTrees(Terrain ground, Vector3 centre, float within) {
        MultiTreeBrush lists = Open();
        if (!lists) return 0;
        var kinds = new HashSet<GameObject>();
        foreach (var list in lists.Lists())
            kinds.UnionWith(list);
        lists.Close();

        TerrainData data = ground.terrainData;
        TreePrototype[] prototypes = data.treePrototypes;
        var kept = new List<TreeInstance>();
        foreach (TreeInstance tree in data.treeInstances) {
            Vector3 world = ground.GetPosition() + Vector3.Scale(tree.position, data.size);
            bool inside = new Vector2(world.x - centre.x, world.z - centre.z).magnitude <= within;
            if (!inside || !kinds.Contains(prototypes[tree.prototypeIndex].prefab))
                kept.Add(tree);
        }
        int removed = data.treeInstanceCount - kept.Count;
        if (removed > 0) data.SetTreeInstances(kept.ToArray(), false);
        return removed;
    }

    [UnityEditor.MenuItem("Tools/Kingdoms/Remove Learned Trees")]
    private static void RemoveAll() {
        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        if (Application.isPlaying || !shaper) {
            Debug.LogWarning("Learned trees: open the Kingdoms scene and leave Play mode.");
            return;
        }
        Terrain ground = shaper.GetComponent<Terrain>();
        UnityEditor.Undo.RegisterCompleteObjectUndo(ground.terrainData, "Remove Learned Trees");
        Debug.Log("Remove Learned Trees: " + RemoveTrees(ground, Vector3.zero, float.PositiveInfinity) + " trees removed. Ctrl+Z undoes it.");
    }

    // ---- painting with the mouse in the Scene view ----

    private const string PaintMenu = "Tools/Kingdoms/Tree Brush";
    private static bool painting;
    private static float paintRadius = 8;   // metres

    [UnityEditor.MenuItem(PaintMenu)]
    private static void TogglePaint() {
        painting = !painting;
        UnityEditor.SceneView.duringSceneGui -= Paint;
        if (painting) UnityEditor.SceneView.duringSceneGui += Paint;
        UnityEditor.Menu.SetChecked(PaintMenu, painting);
        UnityEditor.SceneView.RepaintAll();
    }

    private static void Paint(UnityEditor.SceneView view) {
        Event e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { TogglePaint(); e.Use(); return; }
        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.LeftBracket || e.keyCode == KeyCode.RightBracket)) {
            paintRadius = Mathf.Clamp(paintRadius * (e.keyCode == KeyCode.RightBracket ? 1.25f : 0.8f), 2f, 60f);
            e.Use();
        }
        UnityEditor.Handles.BeginGUI();
        GUI.Box(new Rect(10, 10, 430, 24), "Tree Brush: drag to plant, Shift+drag to erase, [ ] size, Esc to stop");
        UnityEditor.Handles.EndGUI();

        int control = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) UnityEditor.HandleUtility.AddDefaultControl(control);   // clicks do not select

        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        if (Application.isPlaying || !shaper) return;
        Terrain ground = shaper.GetComponent<Terrain>();
        Ray ray = UnityEditor.HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!ground.GetComponent<TerrainCollider>().Raycast(ray, out RaycastHit hit, 5000f)) return;

        UnityEditor.Handles.color = e.shift ? Color.red : Color.green;
        UnityEditor.Handles.DrawWireDisc(hit.point, Vector3.up, paintRadius);
        if (e.type == EventType.MouseMove) view.Repaint();

        if ((e.type != EventType.MouseDown && e.type != EventType.MouseDrag) || e.button != 0 || e.alt) return;
        if (e.type == EventType.MouseDown)
            UnityEditor.Undo.RegisterCompleteObjectUndo(ground.terrainData, e.shift ? "Erase trees" : "Paint trees");
        if (e.shift) {
            RemoveTrees(ground, hit.point, paintRadius);
        } else {
            MultiTreeBrush brush = Open();
            if (!brush) return;
            CustomTerrain custom = brush.terrain;
            Vector3 grid = custom.world2grid(hit.point - ground.GetPosition());
            custom.brush_radius = Mathf.Max(1, Mathf.RoundToInt(paintRadius / custom.grid2world(1f, 0f, 1f).x));
            brush.draw(grid.x, grid.z);
            brush.Close();
        }
        e.Use();
    }
#endif
}
