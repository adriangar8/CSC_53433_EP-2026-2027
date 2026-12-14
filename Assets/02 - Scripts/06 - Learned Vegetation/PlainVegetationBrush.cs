using System.Collections.Generic;
using UnityEngine;

// The vegetation brush for flat land with small bumps. Same painting and menus as MultiTreeBrush, but:
//   - its model (PlainVegetationModel) learned from two lowland forests, Fontainebleau and Bialowieza,
//     with ground heights that have the trees removed. Height above sea level is not an input.
//   - a small terrain gets one kind of tree and a large one two: those the model finds most common on it.
//   - along the water it plants a mix of two water plants (a hand-written rule: satellite maps do not record reeds).
// Water is what is painted on the ground with the water layer (the terrain shaper's streams and ponds), plus the
// border river and MockWater when the scene has them.
// Nothing grows on or right beside road paint (layers named Paving or Cobble).
// After planting, whatever landed on rock or stone paint (layers named Rock or Stone) is removed again.
// The marsh settings inherited from MultiTreeBrush are not used.
public class PlainVegetationBrush : MultiTreeBrush {

    [Header("Kinds of tree, by terrain size")]
    [Tooltip("A terrain with its longer side at least this long (metres) gets two kinds of tree, a shorter one gets one.")]
    public float twoKindsFrom = 150;

    [Header("Water's edge: a mix of two plants")]
    public List<GameObject> firstWaterPlant = new List<GameObject>();
    public List<GameObject> secondWaterPlant = new List<GameObject>();
    [Tooltip("How far from the water's edge they grow, in metres. Trees start beyond it.")]
    public float waterBand = 4;
    [Tooltip("At most one water plant per square of this side, in metres.")]
    [Min(0.5f)] public float waterSpacing = 1.5f;
    [Range(0f, 1f)] public float waterDensity = 0.6f;

    [Header("Roads: nothing grows on them")]
    [Tooltip("Trees and plants stay this far from road paint (Paving or Cobble), in metres.")]
    [Min(0f)] public float roadClearance = 2.5f;

    private float[] painted;                         // per grid cell: distance in cells to painted water; null = none
    private float[] roads;                           // the same for road paint
    private float[] rocks;                           // the same for rock and stone paint
    private readonly bool[] chosen = new bool[3];    // pine, other conifer, broadleaf

    public override void draw(float cx, float cz) {
        bool fill = fillWholeTerrain;
        base.draw(cx, cz);                           // the trees
        plantWaterEdge(cx, cz, fill);
        clearRocks(fill);                            // last: the model plants everywhere first
    }

    // Postprocessing: take this brush's trees and plants off the ground painted as rock or stone
    private void clearRocks(bool fill) {
        if (rocks == null)
            return;
        var kinds = new HashSet<GameObject>();
        foreach (var list in Lists())
            kinds.UnionWith(list);

        TerrainData data = GetComponent<Terrain>().terrainData;
        TreePrototype[] prototypes = data.treePrototypes;
        var kept = new List<TreeInstance>();
        foreach (TreeInstance tree in data.treeInstances) {
            bool onRock = at(rocks, tree.position.x * (gridW - 1), tree.position.z * (gridH - 1)) <= 0;
            if (!onRock || !kinds.Contains(prototypes[tree.prototypeIndex].prefab))
                kept.Add(tree);
        }
        int removed = data.treeInstanceCount - kept.Count;
        if (removed > 0)
            data.SetTreeInstances(kept.ToArray(), false);
        if (fill)
            Debug.Log("Plain brush: removed " + removed + " trees and plants from rock and stone.");
    }

    protected override void predict(float px, float pz) {
        measureFeatures(px, pz);
        x[0] = 0;
        PlainVegetationModel.Density(x, density);
        density[0] = Mathf.Clamp01(density[0]);
        PlainVegetationModel.Species(x, species);
    }

    protected override void measureTerrain() {
        base.measureTerrain();
        painted = distanceToPaint("water");
        roads = distanceToPaint("paving", "cobble");
        rocks = distanceToPaint("rock", "stone");
        chooseKinds();
    }

    protected override float waterCells(float px, float pz) {
        float distance = base.waterCells(px, pz);
        return painted == null ? distance : Mathf.Min(distance, at(painted, px, pz));
    }

    private bool nearRoad(float px, float pz) {
        return roads != null && at(roads, px, pz) * cellUnits <= roadClearance;
    }

    private float at(float[] grid, float px, float pz) {
        int i = Mathf.Clamp(Mathf.RoundToInt(px), 0, gridW - 1), j = Mathf.Clamp(Mathf.RoundToInt(pz), 0, gridH - 1);
        return grid[j * gridW + i];
    }

    // Distance in cells to the ground painted with a layer whose name holds one of these words; null = none painted
    private float[] distanceToPaint(params string[] words) {
        TerrainData data = GetComponent<Terrain>().terrainData;
        TerrainLayer[] layers = data.terrainLayers;
        var wanted = new List<int>();
        for (int k = 0; k < layers.Length; k++)
            if (layers[k] && System.Array.Exists(words, w => layers[k].name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0))
                wanted.Add(k);
        if (wanted.Count == 0)
            return null;
        float[,,] map = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        var d = new float[gridW * gridH];
        bool any = false;
        for (int j = 0; j < gridH; j++) {
            for (int i = 0; i < gridW; i++) {
                int u = i * (data.alphamapWidth - 1) / (gridW - 1), v = j * (data.alphamapHeight - 1) / (gridH - 1);
                float weight = 0;
                foreach (int k in wanted)
                    weight += map[v, u, k];
                bool on = weight > 0.25f;                      // faintly painted patches count too
                any |= on;
                d[j * gridW + i] = on ? 0 : float.MaxValue;
            }
        }
        if (!any)
            return null;
        sweep(d, 1);
        sweep(d, -1);
        return d;
    }

    private void sweep(float[] d, int dir) {
        const float Diagonal = 1.41421356f;
        for (int b = 0; b < gridH; b++) {
            int j = dir > 0 ? b : gridH - 1 - b;
            for (int a = 0; a < gridW; a++) {
                int i = dir > 0 ? a : gridW - 1 - a;
                int c = j * gridW + i, pi = i - dir, pj = j - dir;
                if (pi >= 0 && pi < gridW)
                    d[c] = Mathf.Min(d[c], d[c - dir] + 1);
                if (pj < 0 || pj >= gridH)
                    continue;
                int up = pj * gridW + i;
                d[c] = Mathf.Min(d[c], d[up] + 1);
                if (i > 0)
                    d[c] = Mathf.Min(d[c], d[up - 1] + Diagonal);
                if (i < gridW - 1)
                    d[c] = Mathf.Min(d[c], d[up + 1] + Diagonal);
            }
        }
    }

    // Average the predicted shares over the terrain and keep the one or two largest
    private void chooseKinds() {
        const int Samples = 32;
        var total = new float[3];
        for (int i = 0; i < Samples; i++) {
            for (int j = 0; j < Samples; j++) {
                predict((i + 0.5f) / Samples * (gridW - 1), (j + 0.5f) / Samples * (gridH - 1));
                for (int k = 0; k < 3; k++)
                    total[k] += Mathf.Max(species[k], 0) * density[0];
            }
        }
        Vector3 size = terrain.terrainSize();
        int kinds = Mathf.Max(size.x, size.z) >= twoKindsFrom ? 2 : 1;
        System.Array.Clear(chosen, 0, 3);
        for (int n = 0; n < kinds; n++) {
            int best = -1;
            for (int k = 0; k < 3; k++)
                if (!chosen[k] && (best < 0 || total[k] > total[best]))
                    best = k;
            chosen[best] = true;
        }
    }

    protected override List<GameObject> pickSpecies(float roll) {
        float pine = chosen[0] ? Mathf.Max(species[0], 0) : 0;
        float conifer = chosen[1] ? Mathf.Max(species[1], 0) : 0;
        float broadleaf = chosen[2] ? Mathf.Max(species[2], 0) : 0;
        float sum = pine + conifer + broadleaf;
        if (sum <= 0)                                // no share predicted here: the terrain's first kind
            return chosen[2] ? broadleafTrees : chosen[0] ? pineTrees : otherConifers;
        float t = roll * sum;
        if (t < pine) return pineTrees;
        return t < pine + conifer ? otherConifers : broadleafTrees;
    }

    protected override bool plant(int sx, int sz, float px, float pz) {
        if (nearRoad(px, pz) || waterCells(px, pz) * cellUnits <= waterBand)
            return false;                            // roads, and the water plants' strip
        return base.plant(sx, sz, px, pz);
    }

    // A finer grid than the trees', only within the strip along the water
    private void plantWaterEdge(float cx, float cz, bool fill) {
        if (painted == null && !water && !river) {
            if (fill) Debug.LogWarning("Plain brush: no water found, so no water plants. Water must be painted with a terrain layer named Water.");
            return;
        }
        float step = waterSpacing / cellUnits;       // in grid cells
        var taken = new HashSet<Vector2Int>();
        for (int i = 0, n = terrain.getObjectCount(); i < n; i++) {
            Vector3 loc = terrain.getObjectLoc(i);
            taken.Add(new Vector2Int(Mathf.FloorToInt(loc.x / step), Mathf.FloorToInt(loc.z / step)));
        }
        float r = radius;
        int sx0 = fill ? 0 : Mathf.FloorToInt((cx - r) / step);
        int sx1 = Mathf.FloorToInt((fill ? gridW - 1 : cx + r) / step);
        int sz0 = fill ? 0 : Mathf.FloorToInt((cz - r) / step);
        int sz1 = Mathf.FloorToInt((fill ? gridH - 1 : cz + r) / step);
        for (int sz = sz0; sz <= sz1; sz++) {
            for (int sx = sx0; sx <= sx1; sx++) {
                float px = (sx + random01(sx, sz, 11)) * step;
                float pz = (sz + random01(sx, sz, 12)) * step;
                if (px < 0 || pz < 0 || px > gridW - 1 || pz > gridH - 1)
                    continue;
                if (!fill && (px - cx) * (px - cx) + (pz - cz) * (pz - cz) > r * r)
                    continue;
                float toWater = waterCells(px, pz) * cellUnits;
                if (toWater <= 0 || toWater > waterBand || random01(sx, sz, 13) >= waterDensity)
                    continue;
                if (nearRoad(px, pz) || taken.Contains(new Vector2Int(sx, sz)))
                    continue;
                if (keepOut != null) {
                    Vector3 world = origin + terrain.grid2world(px, pz);
                    if (keepOut(world.x, world.z))
                        continue;
                }
                List<GameObject> list = random01(sx, sz, 14) < 0.5f ? firstWaterPlant : secondWaterPlant;
                if (list.Count == 0)
                    continue;
                GameObject prefab = list[(int)(random01(sx, sz, 15) * list.Count)];
                if (prefab == null)
                    continue;
                float scale = Mathf.Lerp(terrain.min_scale, terrain.max_scale, random01(sx, sz, 16));
                terrain.spawnObject(terrain.getInterp3(px, pz), scale, terrain.registerPrefab(prefab));
            }
        }
    }

    protected override IEnumerable<List<GameObject>> Lists() {
        return new[] { pineTrees, otherConifers, broadleafTrees, marshTrees, marshPlants, firstWaterPlant, secondWaterPlant };
    }

#if UNITY_EDITOR
    protected override void Reset() {
        const string built = "Assets/Student/Scenery/Generated/Kingdoms_scaled_update/Prefabs/";
        assign(broadleafTrees, built, "CommonTree_1.prefab", "CommonTree_2.prefab", "CommonTree_3.prefab");   // one species
        assign(pineTrees, built, "PineTree_1.prefab", "PineTree_2.prefab");
        base.Reset();                                // fills what is still empty, and the tree spacing
        referenceHeight = 12;                        // the model's constant height: trees keep their prefab size
        densityScale = 0.35f;                        // the learned land is mostly forest; leave room for an army
        if (firstWaterPlant.Count == 0) add(firstWaterPlant, "Cattail");
        if (secondWaterPlant.Count == 0) add(secondWaterPlant, "Loosestrife");
    }

    private static void add(List<GameObject> list, string name) {
        GameObject prefab = waterPrefab(name);
        if (prefab) list.Add(prefab);
    }

    // Terrain trees need one mesh on the prefab's root; an imported OBJ keeps it on children
    private static GameObject waterPrefab(string name) {
        const string folder = "Assets/Student/Art/Nature/WaterPlants";
        string path = folder + "/Prefabs/" + name + ".prefab";
        var saved = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (saved) return saved;
        var model = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/" + name + ".obj");
        if (!model) {
            Debug.LogWarning("Plain brush: missing " + folder + "/" + name + ".obj");
            return null;
        }
        var copy = Instantiate(model);
        copy.transform.position = Vector3.zero;
        var parts = new List<CombineInstance>();
        var materials = new List<Material>();
        foreach (var filter in copy.GetComponentsInChildren<MeshFilter>()) {
            var renderer = filter.GetComponent<MeshRenderer>();
            for (int s = 0; s < filter.sharedMesh.subMeshCount; s++) {
                parts.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = s, transform = filter.transform.localToWorldMatrix });
                materials.Add(renderer.sharedMaterials[Mathf.Min(s, renderer.sharedMaterials.Length - 1)]);
            }
        }
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.CombineMeshes(parts.ToArray(), false, true);
        DestroyImmediate(copy);
        if (!UnityEditor.AssetDatabase.IsValidFolder(folder + "/Prefabs"))
            UnityEditor.AssetDatabase.CreateFolder(folder, "Prefabs");
        UnityEditor.AssetDatabase.CreateAsset(mesh, folder + "/Prefabs/" + name + ".asset");
        var plant = new GameObject(name);
        plant.AddComponent<MeshFilter>().sharedMesh = mesh;
        plant.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
        saved = UnityEditor.PrefabUtility.SaveAsPrefabAsset(plant, path);
        DestroyImmediate(plant);
        return saved;
    }

    // Swap the brush on the Kingdoms terrain for this one; the Tree Brush and Plant menus then use it
    [UnityEditor.MenuItem("Tools/Kingdoms/Use Plain Vegetation Brush")]
    private static void Use() {
        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        if (Application.isPlaying || !shaper) {
            Debug.LogWarning("Plain brush: open the Kingdoms scene and leave Play mode.");
            return;
        }
        foreach (var old in shaper.GetComponents<MultiTreeBrush>())
            UnityEditor.Undo.DestroyObjectImmediate(old);
        UnityEditor.Undo.AddComponent<PlainVegetationBrush>(shaper.gameObject);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(shaper.gameObject.scene);
    }
#endif
}
