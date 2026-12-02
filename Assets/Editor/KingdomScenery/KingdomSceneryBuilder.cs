using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EvoSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds <c>Kingdoms.unity</c>, the main scene, from the flat board scene <c>KingdomsFlat.unity</c>: 384 m, a Unity
/// Terrain used by the simulation (<see cref="KingdomTerrainGround"/>: castle walls block soldiers, gates are open), the
/// lab brush rig, castle walls made by the castle wall brush, roads made by the ancient road brush, and animated scenery
/// animals, townspeople and eagles.
/// </summary>
/// <remarks>
/// Pipeline: Tools ▸ Kingdoms ▸ Apply Board (on KingdomsFlat), then Tools ▸ Kingdoms ▸ Build Scenery (writes
/// Kingdoms.unity), then the neural and MARL scene builders (they copy Kingdoms.unity).
/// Batch: <c>-executeMethod KingdomSceneryBuilder.RunCommandLine</c>. Rebuilding overwrites Kingdoms.unity (keeping its
/// file id) and its generated assets; the same seed gives the same map. KingdomsFlat.unity is only copied. Everything is
/// placed from the board's own castle and garden squares, so what you see matches the simulation. Kingdoms.unity keeps
/// the brains of KingdomsFlat (JEV and the mutator); only <c>randomBrain</c> configs switch to the random brain.
/// </remarks>
public static class KingdomSceneryBuilder
{
    public const string Source = "Assets/Student/Scenes/KingdomsFlat.unity";
    public const string SceneFolder = "Assets/Student/Scenes/";
    public const string GeneratedFolder = "Assets/Student/Scenery/Generated/";
    const string HighlightMaterialGuid = "f5ea8e3ac2fc54ceaa5c34f207ad28e0";   // the lab's cursor highlight

    public static readonly Config[] Scenes =
    {
        new Config
        {
            name = "Kingdoms", path = "Assets/EvoSim/Scenes/Kingdoms.unity", randomBrain = false, size = 384, heightRes = 1025, alphaRes = 1024, seed = 23,
            river = false, hillHeight = 5f, rimWidth = 46f, rimHeight = 34f,
            wallRadius = 52f, capitalSize = 54, edgeMargin = 62f, borderGap = 62f, castleSize = 10, gardens = 40,
            ringInner = 66f, ringOuter = 106f, gardenSpacing = 14f, spawnDepth = 50f,
            trees = 3200, props = 500, herd = 3, townsfolk = 0,
        },
    };

    [Serializable]
    public class Config
    {
        public string name;
        public string path;              // the scene written; empty = Assets/Student/Scenes/<name>.unity
        public bool randomBrain;         // random brain and no mutation (Play without model servers)
        public int size, heightRes, alphaRes, seed;
        public bool river;
        public float hillHeight, rimWidth, rimHeight;
        public float wallRadius;
        public int capitalSize;
        public float edgeMargin, borderGap;
        public int castleSize, gardens;
        public float ringInner, ringOuter, gardenSpacing, spawnDepth;
        public int trees, props, herd, townsfolk;
        public string ScenePath => string.IsNullOrEmpty(path) ? SceneFolder + name + ".unity" : path;
    }

    // Heights, in meters above the terrain's base (the terrain stands at y = 0, as the lab brushes expect).
    const float Base = 12f, Water = 10.4f, Bed = 8f, MaxHeight = 80f;
    const float RiverHalfBed = 5f, RiverBank = 11f, BridgeHalfWidth = 5f;
    const int Grass = 0, Soil = 1, Cobble = 2, Dirt = 3, Rock = 4, Sand = 5;
    static readonly Color Red = new Color(0.78f, 0.16f, 0.12f), Blue = new Color(0.14f, 0.28f, 0.78f);

    [MenuItem("Tools/Kingdoms/Build Scenery (KingdomsFlat to Kingdoms)")]
    static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!Application.isBatchMode && !EditorUtility.DisplayDialog("Build scenery", "This overwrites Kingdoms.unity, including any brush work in it.", "Build", "Cancel")) return;
        foreach (var c in Scenes) Debug.Log("[Scenery] " + Build(c));
    }

    public static void RunCommandLine()
    {
        int code = 0;
        foreach (var c in Scenes)
        {
            try { Debug.Log("[Scenery] " + Build(c)); }
            catch (Exception e) { Debug.LogException(e); Debug.Log("[Scenery] FAILED " + c.name + ": " + e.Message); code = 1; }
        }
        EditorApplication.Exit(code);
    }

    // ================================================================================================ the build

    class Build_
    {
        public Config c;
        public KingdomSceneryAssets art;
        public World world;
        public KingdomBoard board;
        public TerrainGround ground;
        public Terrain terrain;
        public TerrainData data;
        public System.Random rng;
        public float soldier;                                   // a soldier's height, in meters
        public Vector2[] border;                                // the board's border line (x, z)
        public List<float> bridges = new List<float>();         // their positions along the border, 0..1
        public List<(RectInt rect, string owner)> castles, gardens;
        public List<Vector4> keepClear = new List<Vector4>();   // x, z, radius: no tree or loose prop
        public List<Vector2> roadPoints = new List<Vector2>();
        public Transform scenery;
        public List<string> log = new List<string>();

        public float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        public Vector3 At(Vector2 p) => new Vector3(p.x, terrain.SampleHeight(new Vector3(p.x, 0f, p.y)), p.y);
        public float Slope(Vector2 p) => data.GetSteepness(p.x / c.size, p.y / c.size);
        public bool Inside(Vector2 p, float margin) => p.x > margin && p.y > margin && p.x < c.size - margin && p.y < c.size - margin;
        public Vector2 Centre => new Vector2(c.size * 0.5f, c.size * 0.5f);

        public Transform Group(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : scenery, false);
            return go.transform;
        }

        public bool Clear(Vector2 p, float radius)
        {
            foreach (var k in keepClear)
                if ((new Vector2(k.x, k.y) - p).sqrMagnitude < (k.z + radius) * (k.z + radius)) return false;
            return true;
        }

        public float BorderDistance(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < border.Length; i++)
            {
                var a = border[i];
                var d = border[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / Mathf.Max(1e-6f, d.sqrMagnitude));
                best = Mathf.Min(best, (p - a - d * t).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>A bridge's middle and the unit direction across the river there (towards the upper kingdom).</summary>
        public (Vector2 middle, Vector2 across) Bridge(float t)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(t * (border.Length - 1)), 6, border.Length - 7);
            var along = (border[i + 6] - border[i - 6]).normalized;
            var across = new Vector2(-along.y, along.x);
            if (Vector2.Dot(across, Vector2.one) < 0f) across = -across;
            return (border[i], across);
        }
    }

    public static string Build(Config c)
    {
        var b = new Build_ { c = c, rng = new System.Random(c.seed) };

        // 1. The copy.
        string folder = GeneratedFolder + c.name;
        if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
        b.art = new KingdomSceneryAssets(folder);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // release the target if it is open
        if (!File.Exists(Source)) throw new InvalidOperationException(Source + " is missing: run Tools > Kingdoms > Apply Board first.");
        Directory.CreateDirectory(Path.GetDirectoryName(c.ScenePath));
        File.Copy(Source, c.ScenePath, true);
        AssetDatabase.ImportAsset(c.ScenePath, ImportAssetOptions.ForceUpdate);
        var scene = EditorSceneManager.OpenScene(c.ScenePath, OpenSceneMode.Single);

        b.world = Object.FindFirstObjectByType<World>();
        b.board = Object.FindFirstObjectByType<KingdomBoard>();
        if (b.world == null || b.board == null) throw new InvalidOperationException("The source scene has no World or KingdomBoard.");
        b.soldier = SoldierHeight();

        // 2. Terrain in place of the flat ground, board settings at this scale.
        CreateTerrain(b);
        var flat = b.world.GetComponentInChildren<FlatGround>(true);
        var groundObject = flat.gameObject;
        Object.DestroyImmediate(flat, true);
        b.ground = groundObject.AddComponent<KingdomTerrainGround>();
        groundObject.transform.position = Vector3.zero;
        b.terrain.transform.SetParent(groundObject.transform, true);
        b.ground.Configure(b.terrain, c.river ? Water : 0f, 35f, 0f);   // trees do not block: planting them must not move the board's gardens
        ConfigureBoard(b);

        // 3. Shape the land until the board's castles stop moving on it, then plant it.
        SettleLayout(b);

        // 4. The brush rig, then walls, castles and roads with the lab brushes.
        b.scenery = new GameObject("Scenery").transform;
        var rig = BuildBrushRig(b);
        PaintGround(b);
        var walls = new List<(CastleWallStructure wall, Vector2 gate, Vector2 outward, string owner)>();
        BuildCastles(b, walls);
        BuildTowers(b);
        BuildRoads(b, rig, walls);
        if (c.river) BuildRiver(b);
        BuildFarms(b, walls);
        PlantTrees(b);
        ScatterProps(b);
        PlaceAnimals(b);
        BuildBirds(b);
        BuildBackdrop(b);
        foreach (var t in b.scenery.GetComponentsInChildren<Transform>(true))
            if (t.GetComponentInParent<KingdomScenicAnimator>() == null) t.gameObject.isStatic = true;

        SetWallObstacles(b);
        b.log.Add("capitals at " + string.Join(" and ", b.castles.Where((x, i) => IsCapital(b.castles, i)).Select(x => x.rect.center.ToString("F0"))));
        var used = (castles: b.castles, gardens: b.gardens);
        ReadLayout(b);
        bool same = used.castles.SequenceEqual(b.castles) && used.gardens.SequenceEqual(b.gardens);
        b.log.Add(same ? "scenery matches the board" : "WARNING: the finished terrain moves the board's castles or gardens");

        // 5. Views, brain, camera, light.
        ConfigureViews(b);
        if (c.randomBrain) ConfigureBrain(b);
        ConfigureLighting(b);

        b.terrain.Flush();
        EditorUtility.SetDirty(b.data);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + c.ScenePath);
        string missing = b.art.Missing.Count > 0 ? " MISSING: " + string.Join(", ", b.art.Missing.Distinct()) : "";
        return $"{c.ScenePath} built; soldier {b.soldier:F2} m; {string.Join("; ", b.log)}{missing}";
    }

    public static float SoldierHeight()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Student/Soldiers/RedSoldier.prefab");
        var go = (GameObject)Object.Instantiate(prefab);
        var knight = go.transform.Find("KnightCharacter");
        float h = KingdomSceneryAssets.Measure(knight != null ? knight.gameObject : go).size.y;
        Object.DestroyImmediate(go);
        return Mathf.Clamp(h, 1f, 6f);
    }

    // ---- terrain --------------------------------------------------------------------------------------------

    static void CreateTerrain(Build_ b)
    {
        var c = b.c;
        var data = new TerrainData { heightmapResolution = c.heightRes };
        data.size = new Vector3(c.size, MaxHeight, c.size);
        data.alphamapResolution = c.alphaRes;
        data.baseMapResolution = 1024;
        data.SetDetailResolution(256, 16);
        string folder = GeneratedFolder + c.name;
        AssetDatabase.CreateAsset(data, folder + "/" + c.name + "_Terrain.asset");

        const string local = "LocalOnly/FreeStylized/";
        data.terrainLayers = new[]
        {
            b.art.Layer("0_Grass", local + "Grass/Grass_grass_01_Albedo.png", local + "Grass/Grass_grass_01_Normal.png", 9f, new Color(0.36f, 0.52f, 0.2f), Color.white),
            b.art.Layer("1_PloughedSoil", "GroundTextures/PloughedSoil/Bumbadida_PlowedField_Albedo.png", null, 4f, new Color(0.36f, 0.25f, 0.15f), Color.white),
            b.art.Layer("2_Cobblestone", local + "Cobblestone/Cobblestone_cobblestone_01_Albedo.png", local + "Cobblestone/Cobblestone_cobblestone_01_Normal.png", 4f, new Color(0.5f, 0.48f, 0.43f), Color.white),
            b.art.Layer("3_PackedDirt", local + "PackedDirt/PackedDirt_ground_02_Albedo.png", local + "PackedDirt/PackedDirt_ground_02_Normal.png", 6f, new Color(0.55f, 0.43f, 0.28f), Color.white),
            b.art.Layer("4_Rock", local + "Rock/Rock_cliff_rocks_05_Albedo.png", local + "Rock/Rock_cliff_rocks_05_Normal.png", 14f, new Color(0.45f, 0.43f, 0.4f), Color.white),
            b.art.Layer("5_Sand", local + "Sand/Sand_sand_01_Albedo.png", local + "Sand/Sand_sand_01_Normal.png", 5f, new Color(0.76f, 0.66f, 0.45f), Color.white),
        };

        // One grass detail layer, empty: the lab's CustomTerrain reads detail layer 0 when Play starts.
        var tuft = new Texture2D(8, 16, TextureFormat.RGBA32, false) { name = "GrassTuft" };
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 8; x++)
                tuft.SetPixel(x, y, Mathf.Abs(x - 3.5f) < 3.5f * (1f - y / 16f) ? Color.white : new Color(1, 1, 1, 0));
        tuft.Apply();
        AssetDatabase.CreateAsset(tuft, folder + "/Layers/GrassTuft.asset");
        data.detailPrototypes = new[]
        {
            new DetailPrototype
            {
                prototypeTexture = tuft, renderMode = DetailRenderMode.GrassBillboard, usePrototypeMesh = false,
                healthyColor = new Color(0.45f, 0.65f, 0.25f), dryColor = new Color(0.65f, 0.6f, 0.3f),
                minHeight = 0.4f, maxHeight = 0.8f, minWidth = 0.3f, maxWidth = 0.7f,
            }
        };

        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Landscape";
        go.tag = "Ground";
        b.data = data;
        b.terrain = go.GetComponent<Terrain>();
        var template = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Terrain-Standard.mat");
        var material = new Material(Shader.Find("Nature/Terrain/Standard"));
        AssetDatabase.CreateAsset(material, folder + "/Materials/Terrain.mat");
        b.terrain.materialTemplate = material;
        b.terrain.heightmapPixelError = 3f;
        b.terrain.basemapDistance = 2000f;
        b.terrain.treeDistance = 3000f;
        b.terrain.treeBillboardDistance = 3000f;
        b.terrain.treeMaximumFullLODCount = 10000;
        b.terrain.drawInstanced = true;
    }

    static void ConfigureBoard(Build_ b)
    {
        var c = b.c;
        var so = new SerializedObject(b.board);
        void Int(string n, int v) => so.FindProperty(n).intValue = v;
        void Float(string n, float v) => so.FindProperty(n).floatValue = v;
        Int("capitalSize", c.capitalSize);
        Int("castleSize", c.castleSize);
        Float("edgeMargin", c.edgeMargin);
        Float("castleBorderGap", c.borderGap);
        Float("frontWeight", 40f * c.size / 192f);
        Int("gardensPerKingdom", c.gardens);
        Float("ringInner", c.ringInner);
        Float("ringOuter", c.ringOuter);
        Float("gardenSpacing", c.gardenSpacing);
        Float("gardenBorderGap", c.river ? RiverBank + 3f : 4f);
        Float("spawnMinDepth", c.spawnDepth);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ReadLayout(Build_ b)
    {
        b.ground.Initialize();
        b.board.Initialize();                                   // forget the old layout
        b.castles = b.board.Castles.ToList();
        b.gardens = b.board.Gardens.ToList();
        b.border = b.board.BorderLine.Select(p => new Vector2(p.x, p.z)).ToArray();
    }

    static void SettleLayout(Build_ b)
    {
        var c = b.c;
        if (c.river) b.bridges.AddRange(new[] { 0.5f, 0.22f, 0.78f });
        // The border depends only on the ground's rectangle: read it on the flat terrain. A seed that is good there can
        // still put a garden inside a castle once the land has been shaped, so the candidates are tried until one stays good.
        Flatten(b.data, Base / MaxHeight);
        var candidates = ChooseLayoutSeeds(b);
        var so = new SerializedObject(b.board);
        int tried = 0, bestInside = int.MaxValue, bestSeed = 0;
        float bestFront = 0f;
        foreach (var (seed, front, score) in candidates)
        {
            tried++;
            so.Update();
            so.FindProperty("layoutSeed").intValue = seed;
            so.FindProperty("frontWeight").floatValue = front;
            so.ApplyModifiedPropertiesWithoutUndo();
            Flatten(b.data, Base / MaxHeight);
            ReadLayout(b);
            var previous = b.castles;
            for (int pass = 1; pass <= 6; pass++)
            {
                Shape(b, previous);
                ReadLayout(b);
                bool moved = b.castles.Count != previous.Count ||
                             b.castles.Where((x, i) => Vector2.Distance(x.rect.center, previous[i].rect.center) > 1.5f).Any();
                if (!moved) break;
                previous = b.castles;
                if (pass == 6) { Shape(b, previous); ReadLayout(b); }
            }
            if (b.castles.Count == 0) continue;
            int inside = GardensInsideCapitals(b);
            if (inside < bestInside) { bestInside = inside; bestSeed = seed; bestFront = front; }
            if (inside == 0) break;
        }
        if (b.castles.Count == 0) throw new InvalidOperationException("The board placed no castle.");
        if (bestInside > 0)
        {
            // Rebuild the best layout seen.
            so.Update();
            so.FindProperty("layoutSeed").intValue = bestSeed;
            so.FindProperty("frontWeight").floatValue = bestFront;
            so.ApplyModifiedPropertiesWithoutUndo();
            Flatten(b.data, Base / MaxHeight);
            ReadLayout(b);
            var previous = b.castles;
            for (int pass = 1; pass <= 6; pass++)
            {
                Shape(b, previous);
                ReadLayout(b);
                if (!(b.castles.Count != previous.Count || b.castles.Where((x, i) => Vector2.Distance(x.rect.center, previous[i].rect.center) > 1.5f).Any())) break;
                previous = b.castles;
            }
            b.log.Add($"WARNING: {bestInside} garden(s) inside a capital's walls in the best of {tried} layouts");
        }
        b.log.Add($"board layout seed {(bestInside > 0 ? bestSeed : so.FindProperty("layoutSeed").intValue)}, layouts tried {tried}");
    }

    static int GardensInsideCapitals(Build_ b)
    {
        var capitals = b.castles.Where((x, i) => IsCapital(b.castles, i)).ToList();
        return b.gardens.Count(g => capitals.Any(k => Vector2.Distance(k.rect.center, g.rect.center) < b.c.wallRadius + 7f));
    }

    /// <summary>
    /// Board seeds (the border and the gardens come from them) that put each capital in its corner, best first: no garden
    /// inside a capital's walls and every garden placed, on the flat ground.
    /// </summary>
    static List<(int seed, float front, int score)> ChooseLayoutSeeds(Build_ b)
    {
        var so = new SerializedObject(b.board);
        var seed = so.FindProperty("layoutSeed");
        var front = so.FindProperty("frontWeight");
        float baseFront = front.floatValue;
        var found = new List<(int seed, float front, int score)>();
        // A smaller front weight gathers the watchtowers nearer the border, away from the capitals.
        foreach (float weight in new[] { 1f, 0.5f, 0.28f, 0.16f })
            for (int candidate = 1; candidate <= 80; candidate++)
            {
                so.Update();
                seed.intValue = candidate;
                front.floatValue = baseFront * weight;
                so.ApplyModifiedPropertiesWithoutUndo();
                ReadLayout(b);
                var capitals = b.castles.Where((x, i) => IsCapital(b.castles, i)).ToList();
                int away = capitals.Count(k =>
                {
                    float low = b.c.edgeMargin, high = b.c.size - b.c.edgeMargin;
                    var corner = k.owner == b.board.LowerKingdom ? new Vector2(low, low) : new Vector2(high, high);
                    return Vector2.Distance(k.rect.center, corner) > 6f;
                });
                int score = away * 10000 + GardensInsideCapitals(b) * 10 + (2 * b.c.gardens - b.gardens.Count);
                if (score < 10000) found.Add((candidate, baseFront * weight, score));
            }
        found = found.OrderBy(x => x.score).Take(40).ToList();
        if (found.Count == 0) found.Add((1, baseFront, 99999));
        return found;
    }

    static void Flatten(TerrainData data, float h)
    {
        int n = data.heightmapResolution;
        var heights = new float[n, n];
        for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) heights[z, x] = h;
        data.SetHeights(0, 0, heights);
    }

    static bool IsCapital(List<(RectInt rect, string owner)> castles, int i) => i == 0 || castles[i].owner != castles[i - 1].owner;

    /// <summary>Hills, mountains on the rim, level ground under castles and gardens, the river and its crossings.</summary>
    static void Shape(Build_ b, List<(RectInt rect, string owner)> castles)
    {
        var c = b.c;
        int n = c.heightRes;
        var heights = new float[n, n];
        var gardens = b.gardens;
        float cell = c.size / (float)(n - 1);

        // Distance to the border on a coarse grid (the river is smooth at this scale).
        float[,] river = null;
        const float coarse = 2f;
        if (c.river)
        {
            int m = Mathf.CeilToInt(c.size / coarse) + 2;
            river = new float[m, m];
            for (int z = 0; z < m; z++)
                for (int x = 0; x < m; x++) river[z, x] = b.BorderDistance(new Vector2(x * coarse, z * coarse));
        }

        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(x * cell, z * cell);
                // Point-symmetric noise, so that neither kingdom gets the better land.
                float noise = 0.5f * (Fbm(p, c.seed) + Fbm(new Vector2(c.size, c.size) - p, c.seed));
                float h = Base + (noise - 0.5f) * 2f * c.hillHeight;

                float edge = Mathf.Min(p.x, p.y, Mathf.Min(c.size - p.x, c.size - p.y));
                if (edge < c.rimWidth)
                {
                    float rough = 0.5f * (Fbm(p * 2.7f, c.seed + 5) + Fbm((new Vector2(c.size, c.size) - p) * 2.7f, c.seed + 5));
                    h += c.rimHeight * Smooth(1f - edge / c.rimWidth) * (0.45f + 1.1f * rough);
                }

                for (int i = 0; i < castles.Count; i++)
                {
                    float flat = IsCapital(castles, i) ? c.wallRadius + 10f : c.castleSize;
                    float blend = IsCapital(castles, i) ? 20f : 10f;
                    float d = Vector2.Distance(p, castles[i].rect.center);
                    if (d < flat + blend) h = Mathf.Lerp(h, Base, Smooth(1f - Mathf.Clamp01((d - flat) / blend)));
                }
                if (gardens != null)
                    foreach (var (r, _) in gardens)
                    {
                        float d = Vector2.Distance(p, r.center);
                        if (d < 13f) h = Mathf.Lerp(h, Base, Smooth(1f - Mathf.Clamp01((d - 6f) / 7f)));
                    }

                if (c.river)
                {
                    h = Mathf.Max(h, Base - 0.8f);                       // no pond outside the river
                    float d = Bilinear(river, p.x / coarse, p.y / coarse);
                    if (d < RiverBank + 3f)
                        h = Mathf.Min(h, Mathf.Lerp(Base + Mathf.Max(0f, h - Base) * Mathf.Clamp01((d - RiverBank) / 3f), h, Mathf.Clamp01((d - RiverBank) / 3f)));
                    if (d < RiverBank) h = Mathf.Lerp(Bed, Mathf.Min(h, Base), Smooth(Mathf.Clamp01((d - RiverHalfBed) / (RiverBank - RiverHalfBed))));
                    // Causeways under the bridges: level, above the water, walkable.
                    foreach (float t in b.bridges)
                    {
                        var (middle, across) = b.Bridge(t);
                        var along = new Vector2(-across.y, across.x);
                        float u = Mathf.Abs(Vector2.Dot(p - middle, across)), v = Mathf.Abs(Vector2.Dot(p - middle, along));
                        if (u > RiverBank + 8f || v > BridgeHalfWidth + 2f) continue;
                        float w = (1f - Mathf.Clamp01((v - BridgeHalfWidth) / 1.2f)) * (1f - Mathf.Clamp01((u - RiverBank - 3f) / 5f));
                        h = Mathf.Lerp(h, Base, w);
                    }
                }
                heights[z, x] = Mathf.Clamp(h, 0.5f, MaxHeight - 1f) / MaxHeight;
            }
        b.data.SetHeights(0, 0, heights);
    }

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    static float Fbm(Vector2 p, int seed)
    {
        float v = 0f, a = 0.5f, f = 1f / 55f;
        for (int k = 0; k < 4; k++)
        {
            v += a * Mathf.PerlinNoise(p.x * f + seed * 13.17f + k * 7.3f, p.y * f + seed * 5.71f + k * 3.1f);
            a *= 0.5f; f *= 2.1f;
        }
        return Mathf.Clamp01(v / 0.9375f);
    }

    static float Bilinear(float[,] g, float x, float z)
    {
        int i = Mathf.Clamp((int)x, 0, g.GetLength(1) - 2), j = Mathf.Clamp((int)z, 0, g.GetLength(0) - 2);
        float fx = Mathf.Clamp01(x - i), fz = Mathf.Clamp01(z - j);
        return Mathf.Lerp(Mathf.Lerp(g[j, i], g[j, i + 1], fx), Mathf.Lerp(g[j + 1, i], g[j + 1, i + 1], fx), fz);
    }

    // ---- ground textures -------------------------------------------------------------------------------------

    static void PaintGround(Build_ b)
    {
        var c = b.c;
        int n = b.data.alphamapResolution;
        var maps = new float[n, n, 6];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2((x + 0.5f) * c.size / n, (z + 0.5f) * c.size / n);
                var w = new float[6];
                w[Grass] = 1f;
                float patch = Fbm(p * 3f, c.seed + 9);
                Blend(w, Dirt, Mathf.Clamp01((patch - 0.64f) * 3f) * 0.6f);
                Blend(w, Rock, Mathf.Clamp01((b.Slope(p) - 33f) / 12f));
                float d = b.BorderDistance(p);
                if (c.river) Blend(w, Sand, Mathf.Clamp01((RiverBank + 1.5f - d) / 2.5f) * (OnBridge(b, p) ? 0f : 1f));
                else Blend(w, Dirt, Mathf.Clamp01((4f + 5f * patch - d) / 3f) * 0.85f);      // the trampled battlefield
                if (c.river && OnBridge(b, p)) Blend(w, Cobble, 1f);

                for (int i = 0; i < b.castles.Count; i++)
                {
                    float r = Vector2.Distance(p, b.castles[i].rect.center);
                    if (IsCapital(b.castles, i))
                    {
                        Blend(w, Dirt, Mathf.Clamp01((c.wallRadius + 3f - r) / 4f));
                        Blend(w, Cobble, Mathf.Clamp01((c.wallRadius * 0.42f + 4f * patch - 2f - r) / 2.5f));
                    }
                    else Blend(w, Dirt, Mathf.Clamp01((c.castleSize * 0.8f - r) / 2f));
                }
                foreach (var (rect, _) in b.gardens)
                    if (p.x >= rect.xMin - 1f && p.x <= rect.xMax + 1f && p.y >= rect.yMin - 1f && p.y <= rect.yMax + 1f) Blend(w, Soil, 1f);
                for (int k = 0; k < 6; k++) maps[z, x, k] = w[k];
            }
        b.data.SetAlphamaps(0, 0, maps);
    }

    static void Blend(float[] w, int layer, float amount)
    {
        amount = Mathf.Clamp01(amount);
        for (int i = 0; i < w.Length; i++) w[i] *= 1f - amount;
        w[layer] += amount;
    }

    static bool OnBridge(Build_ b, Vector2 p)
    {
        foreach (float t in b.bridges)
        {
            var (middle, across) = b.Bridge(t);
            var along = new Vector2(-across.y, across.x);
            if (Mathf.Abs(Vector2.Dot(p - middle, across)) < RiverBank + 3f && Mathf.Abs(Vector2.Dot(p - middle, along)) < BridgeHalfWidth) return true;
        }
        return false;
    }

    // ---- the lab brush rig -----------------------------------------------------------------------------------

    static (CustomTerrain custom, AncientRoadBrush road, CastleWallBrush wall) BuildBrushRig(Build_ b)
    {
        var c = b.c;
        var rigRoot = new GameObject("Brush rig").transform;

        var canvas = new GameObject("Brush canvas", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
        canvas.transform.SetParent(rigRoot, false);
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var textObject = new GameObject("Brush text", typeof(UnityEngine.UI.Text));
        textObject.transform.SetParent(canvas.transform, false);
        var text = textObject.GetComponent<UnityEngine.UI.Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 16;
        text.color = Color.white;
        text.raycastTarget = false;
        text.text = "Select Landscape, press Use on a brush, then drag with the left mouse button.";
        var rt = text.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 10f);
        rt.sizeDelta = new Vector2(760f, 90f);
        text.alignment = TextAnchor.LowerCenter;

        var highlight = new GameObject("Cursor Highlight");
        highlight.transform.SetParent(rigRoot, false);
        highlight.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        highlight.transform.position = new Vector3(-10f, -10f, -10f);
        var projector = highlight.AddComponent<Projector>();
        projector.orthographic = true;
        projector.orthographicSize = 0f;
        projector.nearClipPlane = 0.1f;
        projector.farClipPlane = 300f;
        projector.material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(HighlightMaterialGuid));

        var main = Camera.main;
        if (main == null) main = Object.FindFirstObjectByType<Camera>();
        var ray = new GameObject("Brush ray camera") { tag = "SecondCamera" };
        ray.transform.SetParent(main.transform, false);
        var rayCamera = ray.AddComponent<Camera>();
        rayCamera.CopyFrom(main);
        rayCamera.enabled = false;                                  // only used to turn the mouse into a ray

        var host = b.terrain.gameObject;
        var custom = host.AddComponent<CustomTerrain>();
        custom.debug = text;
        custom.brush_radius = 6;
        custom.object_prefab = null;

        host.AddComponent<HillBrush>().strength = 6f;
        var multi = host.AddComponent<MultiPrefabBrush>();
        var road = host.AddComponent<AncientRoadBrush>();
        road.settings.useWaterLevel = c.river;
        road.settings.waterLevel = Water;
        road.settings.width = c.river ? 4.5f : 4f;
        road.settings.maxEarthwork = 3f;
        road.settings.seed = c.seed;
        road.settings.vergeLayer = -1;          // grass is already the ground; no green stripe over the dirt yards
        road.showRoadGizmos = false;
        var wall = host.AddComponent<CastleWallBrush>();
        wall.wall = WallSettingsFor(b, RealmOf(b, b.board.LowerKingdom));
        wall.style = StyleFor(Red);
        custom.min_scale = 0.8f;
        custom.max_scale = 1.3f;
        multi.prefabs = new List<GameObject>();
        return (custom, road, wall);
    }

    static void Call(object target, string method)
    {
        var m = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        m?.Invoke(target, null);
    }

    // ---- castles ---------------------------------------------------------------------------------------------

    /// <summary>
    /// What one kingdom's capital is like. The two are not alike on purpose: one is a fortress (huge walls, a second
    /// wall round the keep, big towers, siege engines, a small garrison town), the other a market town (modest walls, a
    /// crowded village inside them and another outside, many people).
    /// </summary>
    class Realm
    {
        public string name;
        public float wall, height, thickness, towerGap, towerRadius, towerUp, roof, gate;
        public int sides, innerHouses, outerHouses, people;
        public bool fortress;
    }

    static Realm RealmOf(Build_ b, string owner)
    {
        float s = b.soldier;
        return owner == b.board.LowerKingdom
            ? new Realm
            {
                name = "Fortress", wall = b.c.wallRadius, height = s * 3.8f, thickness = s * 1.3f, towerGap = 34f, towerRadius = s * 2f,
                towerUp = s * 2.3f, roof = s * 2.4f, gate = s * 3.2f, sides = 14, innerHouses = 5, outerHouses = 0, people = 14, fortress = true,
            }
            : new Realm
            {
                name = "Market town", wall = b.c.wallRadius * 0.7f, height = s * 2.4f, thickness = s * 0.85f, towerGap = 26f, towerRadius = s * 1.3f,
                towerUp = s * 1.1f, roof = s * 1.5f, gate = s * 2.6f, sides = 9, innerHouses = 24, outerHouses = 26, people = 46, fortress = false,
            };
    }

    static WallSettings WallSettingsFor(Build_ b, Realm r)
    {
        float s = b.soldier;
        return new WallSettings
        {
            seed = b.c.seed, amplitude = r.wall * 0.05f, roughness = 0.35f, depth = 2, minSegment = 5f,
            height = r.height, thickness = r.thickness, batter = 0.4f, panelLength = 3f, facetSize = 1.6f,
            parapetHeight = s * 0.3f, merlonWidth = 1.2f, merlonGap = 0.9f, merlonHeight = s * 0.35f,
            weathering = 0.06f, damage = 0.05f,
            towerRadius = r.towerRadius, towerExtraHeight = r.towerUp, towerSides = 8, towerSpacing = r.towerGap, roofHeight = r.roof, roofStyle = WallRoofStyle.Roofed,
            autoGates = 1, gateWidth = r.gate, gateHeight = r.height * 0.7f, gatesFaceTarget = true, gateTarget = b.Centre,
            foundationHalfWidth = 4f, foundationBlend = 5f, moat = false,
            waterLevel = b.c.river ? Water : -1f,
        };
    }

    static WallStyle StyleFor(Color team) => new WallStyle
    {
        stone = new Color(0.74f, 0.70f, 0.62f), stoneShade = new Color(0.62f, 0.58f, 0.52f), walkway = new Color(0.48f, 0.44f, 0.39f),
        roof = team, wood = new Color(0.36f, 0.23f, 0.13f),
    };

    /// <summary>Points in a ring-shaped area, at least <paramref name="gap"/> apart, for which <paramref name="ok"/> holds.</summary>
    static List<Vector2> Scatter(Build_ b, Vector2 centre, float rMin, float rMax, int count, float gap, Func<Vector2, bool> ok)
    {
        var found = new List<Vector2>();
        for (int attempt = 0; attempt < count * 80 && found.Count < count; attempt++)
        {
            float a = b.Range(0f, Mathf.PI * 2f), r = Mathf.Sqrt(b.Range(rMin * rMin, rMax * rMax));
            var p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (!ok(p) || found.Any(q => (q - p).sqrMagnitude < gap * gap)) continue;
            found.Add(p);
        }
        return found;
    }

    static void BuildCastles(Build_ b, List<(CastleWallStructure, Vector2, Vector2, string)> walls)
    {
        var c = b.c;
        const string rts = "Castle/Quaternius_UltimateFantasyRTS/";
        const string village = "Town/Quaternius_MedievalVillage/";
        const string props = "Castle/Quaternius_PolyPizzaProps/";
        const string kenney = "Castle/Kenney_CastleKit/";
        const string fantasy = "Town/Kenney_FantasyTownKit/";
        float s = b.soldier;

        for (int i = 0; i < b.castles.Count; i++)
        {
            if (!IsCapital(b.castles, i)) continue;
            var (rect, owner) = b.castles[i];
            var realm = RealmOf(b, owner);
            Color team = owner == b.board.LowerKingdom ? Red : Blue;
            string label = owner == b.board.LowerKingdom ? "Red" : "Blue";
            Vector2 centre = rect.center;
            var group = b.Group(label + " castle");

            // Walls: a ring of straight stretches, deformed by the castle wall brush's fractal, one gate facing the enemy.
            float radius = realm.wall;
            float toward = Mathf.Atan2(b.Centre.y - centre.y, b.Centre.x - centre.x);
            var blueprint = new WallBlueprint { closed = true };
            for (int k = 0; k < realm.sides; k++)
            {
                float a = toward + Mathf.PI * 2f * (k + 0.5f) / realm.sides;
                float r = radius * (k % 2 == 0 ? 1.03f : 0.97f);
                var p = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                p.x = Mathf.Clamp(p.x, 4f, c.size - 4f);
                p.y = Mathf.Clamp(p.y, 4f, c.size - 4f);
                blueprint.points.Add(p);
            }
            var grid = new WallTerrainDataGrid(b.data, b.terrain.transform.position);
            var wall = CastleWallFactory.Create(blueprint, WallSettingsFor(b, realm), StyleFor(team), grid, b.data, true);
            grid.Apply();
            wall.name = label + " walls (castle wall brush)";
            wall.transform.SetParent(group, true);
            var mesh = wall.GetComponent<MeshFilter>().sharedMesh;
            if (!AssetDatabase.Contains(mesh)) AssetDatabase.CreateAsset(mesh, GeneratedFolder + c.name + "/Meshes/Walls_" + owner + ".asset");
            if (wall.Gates.Count == 0) throw new InvalidOperationException("The " + owner + " wall has no gate: " + string.Join("; ", wall.warnings));
            var gate = wall.Gates[0];
            var gateAt = new Vector2(wall.anchor.x, wall.anchor.z) + gate.centre;
            var outward = gate.outward.normalized;
            walls.Add((wall, gateAt, outward, owner));
            if (wall.warnings.Count > 0) b.log.Add(owner + " wall: " + string.Join(" / ", wall.warnings.Distinct()));
            b.keepClear.Add(new Vector4(centre.x, centre.y, c.wallRadius + 9f, 0f));

            var inward = -outward;
            var side = new Vector2(-inward.y, inward.x);
            float Yaw(Vector2 dir) => Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            GameObject Put(string path, Vector2 at, Vector2 facing, float height = 0f, float width = 0f, Color? tint = null, Transform parent = null) =>
                b.art.Place(path, parent != null ? parent : group, b.At(at), Yaw(facing), height, width, tint);

            // The keep. The fortress has a second wall round it.
            var keepAt = centre + inward * radius * (realm.fortress ? 0.40f : 0.5f);
            if (realm.fortress)
            {
                float cr = radius * 0.4f, ca = Mathf.Atan2(outward.y, outward.x);
                var ring = new WallBlueprint { closed = true };
                for (int k = 0; k < 8; k++)
                {
                    float a = ca + Mathf.PI * 2f * (k + 0.5f) / 8f;
                    ring.points.Add(keepAt + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * cr);
                }
                var inner = WallSettingsFor(b, realm);
                inner.seed += 7;
                inner.height = realm.height * 0.85f;
                inner.towerSpacing = 26f;
                inner.gateWidth = s * 2.2f;
                inner.gateHeight = s * 1.7f;
                inner.amplitude = cr * 0.04f;
                var innerGrid = new WallTerrainDataGrid(b.data, b.terrain.transform.position);
                var citadel = CastleWallFactory.Create(ring, inner, StyleFor(team), innerGrid, b.data, true);
                innerGrid.Apply();
                citadel.name = label + " citadel walls (castle wall brush)";
                citadel.transform.SetParent(group, true);
                var citadelMesh = citadel.GetComponent<MeshFilter>().sharedMesh;
                if (!AssetDatabase.Contains(citadelMesh)) AssetDatabase.CreateAsset(citadelMesh, GeneratedFolder + c.name + "/Meshes/Citadel_" + owner + ".asset");
                if (citadel.Gates.Count == 0) b.log.Add(owner + " citadel has no gate: " + string.Join("; ", citadel.warnings));
            }
            Put(rts + (realm.fortress ? "Wonder_SecondAge_Level3.fbx" : "Wonder_SecondAge_Level2.fbx"), keepAt, outward,
                width: radius * (realm.fortress ? 0.5f : 0.62f), tint: team);

            float gateAngle = Mathf.Atan2(outward.y, outward.x);
            var square = centre + outward * radius * 0.14f;
            Func<Vector2, bool> inGateLane = p => Vector2.Dot(p - centre, outward) > -radius * 0.2f && Mathf.Abs(Vector2.Dot(p - centre, side)) < s * 2.6f;
            var spots = new List<Vector2>();

            if (realm.fortress)
            {
                // A small garrison town: inn, smithy, stables, barracks round the yard.
                string[] garrison = { "Inn", "Blacksmith", "Stable", "House_4", "House_3" };
                float[] offsets = { 52, -52, 84, -84, 118 };
                for (int k = 0; k < realm.innerHouses; k++)
                {
                    float a = gateAngle + offsets[k] * Mathf.Deg2Rad;
                    var at = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius * 0.7f;
                    string house = garrison[k];
                    var h = Put(village + "Buildings/" + house + ".fbx", at, centre - at, height: house == "Inn" ? s * 3f : s * 2.5f);
                    if (h != null) FitFootprint(h, radius * 0.3f);
                    spots.Add(at);
                }

                // Big towers flanking the gate, siege engines behind the wall.
                foreach (float sign in new[] { -1f, 1f })
                {
                    var along2 = new Vector2(-outward.y, outward.x);
                    Put(rts + "WatchTower_SecondAge_Level3.fbx", gateAt + along2 * sign * (gate.width * 0.5f + 5.5f) - outward * 1.5f, outward, width: 8f, tint: team);
                }
                string[] engines = { "siege-trebuchet.fbx", "siege-catapult.fbx", "siege-ballista.fbx", "siege-trebuchet.fbx", "siege-ballista.fbx" };
                float[] engineAngles = { 108, -108, 138, -138, 160 };
                float[] engineHeight = { 4.4f, 2.6f, 2.1f, 4.4f, 2.1f };
                for (int k = 0; k < engines.Length; k++)
                {
                    float a = gateAngle + engineAngles[k] * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Put(kenney + engines[k], centre + dir * radius * 0.82f, dir, height: s * engineHeight[k]);
                }
            }
            else
            {
                // A crowded town: streets of houses inside the walls, round a square, and a second village outside them.
                float keepRadius = radius * 0.31f + 3f;
                var inside = Scatter(b, centre, radius * 0.3f, radius * 0.86f, realm.innerHouses, 9f,
                    p => !inGateLane(p) && Vector2.Distance(p, keepAt) > keepRadius && Vector2.Distance(p, square) > radius * 0.42f);
                string[] kinds = { "Bell_Tower", "Inn", "Blacksmith", "House_1", "House_2", "House_3", "House_4", "Stable", "House_1", "House_3", "House_2" };
                for (int k = 0; k < inside.Count; k++)
                {
                    string house = kinds[k < 3 ? k : 3 + (k - 3) % (kinds.Length - 3)];
                    float height = house == "Bell_Tower" ? s * 4.6f : house == "Inn" ? s * 3f : s * 2.5f;
                    var at = inside[k];
                    var h = Put(village + "Buildings/" + house + ".fbx", at, centre - at, height: height);
                    if (h != null) FitFootprint(h, 7.5f);
                    spots.Add(at);
                }

                var outside = Scatter(b, centre, radius + 6f, c.wallRadius + 4f, realm.outerHouses, 9f,
                    p => b.Inside(p, 10f) && b.Slope(p) < 14f && !(Vector2.Dot(p - centre, outward) > 0f && Mathf.Abs(Vector2.Dot(p - centre, side)) < 9f));
                string[] sheds = { "Barrel", "Hay", "Crate", "Cart", "Bench_1", "Bags", "Hay" };
                for (int k = 0; k < outside.Count; k++)
                {
                    string house = k % 9 == 4 ? "Stable" : "House_" + (1 + (k * 3 + 1) % 4);
                    var at = outside[k];
                    var face = centre - at + new Vector2(b.Range(-12f, 12f), b.Range(-12f, 12f));
                    var h = Put(village + "Buildings/" + house + ".fbx", at, face, height: s * 2.4f);
                    if (h != null) FitFootprint(h, 7f);
                    b.keepClear.Add(new Vector4(at.x, at.y, 4.5f, 0f));
                    if (k % 2 == 0) Put(village + "Props/" + sheds[k % sheds.Length] + ".fbx", at + new Vector2(b.Range(-4.5f, 4.5f), b.Range(-4.5f, 4.5f)), face, height: s * 0.6f);
                    spots.Add(at);
                }
                b.log.Add($"{label}: {inside.Count} houses inside, {outside.Count} outside");
            }

            // The square: a well or fountain, market stands, a cart, a fire, and loose goods.
            if (realm.fortress) Put(village + "Props/Well.fbx", square, outward, height: s * 1.4f);
            else Put(fantasy + "fountain-round-detail.fbx", square, outward, width: 9f);
            Put(village + "Props/MarketStand_1.fbx", square + side * radius * 0.26f, -side, height: s * 1.35f);
            Put(village + "Props/MarketStand_2.fbx", square - side * radius * 0.26f, side, height: s * 1.35f);
            Put(village + "Props/Cart.fbx", square + side * radius * 0.2f + outward * radius * 0.22f, outward + side, height: s * 0.9f);
            Put(village + "Props/Bonfire_Lit.fbx", square - side * radius * 0.2f + outward * radius * 0.24f, outward, height: s * 0.45f);
            string[] clutter = { "Barrel", "Crate", "Bag", "Hay", "Bench_1", "Package_1", "Barrel", "Bags" };
            float[] size = { 0.65f, 0.55f, 0.45f, 0.3f, 0.45f, 0.5f, 0.65f, 0.55f };
            for (int k = 0; k < 24; k++)
            {
                var at = square + side * b.Range(-0.45f, 0.45f) * radius + outward * b.Range(-0.1f, 0.42f) * radius;
                if (Mathf.Abs(Vector2.Dot(at - centre, side)) < s * 1.8f || Vector2.Distance(at, centre) > radius * 0.5f) continue;
                if (spots.Any(q => (q - at).sqrMagnitude < 36f)) continue;
                int j = k % clutter.Length;
                Put(village + "Props/" + clutter[j] + ".fbx", at, new Vector2(b.Range(-1f, 1f), b.Range(-1f, 1f)), height: s * size[j]);
            }

            // Gate dressing: banners and flags in the kingdom's colour.
            var along = new Vector2(-outward.y, outward.x);
            foreach (float sign in new[] { -1f, 1f })
            {
                Put(props + "Banner.fbx", gateAt + along * sign * (gate.width * 0.5f + s * 1.9f) + outward * s * 1.5f, outward, height: s * 1.9f, tint: team);
                Put(props + "Flag.fbx", gateAt + outward * s * 4f + along * sign * s * 4.6f, outward, height: s * 1.7f, tint: team);
            }

            // Townspeople: in the yard, and for the market town also out among the houses.
            var folk = b.Group("Townspeople", group);
            string[] people = { "Casual_Male", "Casual_Female", "Chef_Female", "Chef_Male", "Cowboy_Male", "Cowboy_Female", "Viking_Male", "Casual2_Female", "Casual3_Male", "Witch", "Wizard", "Casual_Bald" };
            for (int k = 0; k < realm.people; k++)
            {
                Vector2 at;
                if (!realm.fortress && k % 2 == 1 && spots.Count > 0) at = spots[(k * 7) % spots.Count] + new Vector2(b.Range(-5.5f, 5.5f), b.Range(-5.5f, 5.5f));
                else at = square + side * b.Range(-0.4f, 0.4f) * radius + outward * b.Range(-0.15f, 0.45f) * radius;
                if (Vector2.Distance(at, square) < s * 1.2f) at += side * s * 2f;
                if (spots.Any(q => (q - at).sqrMagnitude < 16f) || !b.Inside(at, 4f)) continue;
                var person = Put("Townsfolk/Quaternius_AnimatedCharacters/" + people[(k * 5 + i) % people.Length] + ".fbx", at,
                                 new Vector2(b.Range(-1f, 1f), b.Range(-1f, 1f)), height: s * 0.95f, parent: folk);
                Animate(person, new[] { "Idle", "PickUp", "Victory" }, b.rng.Next());
            }
        }
        b.log.Add(walls.Count + " walled capitals");
    }

    static void FitFootprint(GameObject holder, float widest)
    {
        var bounds = KingdomSceneryAssets.Measure(holder);
        // Rotated bounds overstate the footprint; shrink only clearly oversized buildings.
        float w = Mathf.Max(bounds.size.x, bounds.size.z);
        if (w > widest * 1.25f) holder.transform.localScale *= widest * 1.25f / w;
    }

    static void BuildTowers(Build_ b)
    {
        const string rts = "Castle/Quaternius_UltimateFantasyRTS/";
        var group = b.Group("Watchtowers");
        float s = b.soldier;
        for (int i = 0; i < b.castles.Count; i++)
        {
            if (IsCapital(b.castles, i)) continue;
            var (rect, owner) = b.castles[i];
            Color team = owner == b.board.LowerKingdom ? Red : Blue;
            Vector2 centre = rect.center;
            if (b.castles.Where((x, k) => IsCapital(b.castles, k)).Any(x => Vector2.Distance(x.rect.center, centre) < b.c.wallRadius + b.c.castleSize)) continue;
            var dir = b.Centre - centre;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            b.art.Place(rts + "WatchTower_SecondAge_Level3.fbx", group, b.At(centre), yaw, width: b.c.castleSize * 0.85f, team: team);
            for (int k = 0; k < 2; k++)
            {
                float a = (yaw + (k == 0 ? 130f : 230f)) * Mathf.Deg2Rad;
                var at = centre + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * b.c.castleSize * 0.62f;
                b.art.Place("Castle/Quaternius_PolyPizzaProps/Flag.fbx", group, b.At(at), yaw, height: s * 1.6f, team: team);
            }
            b.keepClear.Add(new Vector4(centre.x, centre.y, b.c.castleSize + 3f, 0f));
        }
    }

    // ---- roads -----------------------------------------------------------------------------------------------

    static void BuildRoads(Build_ b, (CustomTerrain custom, AncientRoadBrush road, CastleWallBrush wall) rig,
                           List<(CastleWallStructure wall, Vector2 gate, Vector2 outward, string owner)> walls)
    {
        Call(rig.custom, "Awake");
        Call(rig.custom, "Start");                       // the brush reads the terrain through CustomTerrain
        int built = 0, refused = 0;

        void Road(params Vector2[] corners)
        {
            var points = new List<Vector2>();
            for (int i = 0; i + 1 < corners.Length; i++)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(corners[i], corners[i + 1])));
                // A gentle bend, so that the roads don't look ruled.
                var d = corners[i + 1] - corners[i];
                var normal = new Vector2(-d.y, d.x).normalized;
                float bend = (i % 2 == 0 ? 1f : -1f) * Mathf.Min(7f, d.magnitude * 0.07f);
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps;
                    points.Add(Vector2.Lerp(corners[i], corners[i + 1], t) + normal * bend * Mathf.Sin(Mathf.PI * t));
                }
            }
            points.Add(corners[corners.Length - 1]);
            if (rig.road.BuildRoad(points)) { built++; b.roadPoints.AddRange(points); }
            else { refused++; b.log.Add("road refused: " + rig.road.LastMessage); }
        }

        foreach (var (_, gate, outward, owner) in walls)
        {
            bool lower = owner == b.board.LowerKingdom;
            var yard = gate - outward * b.c.wallRadius * 0.55f;
            var outside = gate + outward * 16f;
            Road(yard, gate, outside);
            if (b.c.river)
                foreach (float t in b.bridges)
                {
                    var (middle, across) = b.Bridge(t);
                    Road(outside, middle + across * (lower ? -1f : 1f) * (RiverBank + 6f));
                }
            else Road(outside, b.Centre);

            // Lanes from the capital to the nearest two watchtowers.
            foreach (var tower in b.castles.Where((x, i) => x.owner == owner && !IsCapital(b.castles, i))
                                           .OrderBy(x => Vector2.Distance(x.rect.center, outside)).Take(b.c.river ? 3 : 2))
            {
                Vector2 end = tower.rect.center;
                end -= (end - outside).normalized * (b.c.castleSize * 0.6f);
                Road(outside, end);
            }
        }
        b.roadPoints = rig.road.network.Roads.SelectMany(r => r.points).Select(q => new Vector2(q.x, q.z)).ToList();
        foreach (var p in b.roadPoints.Where((_, i) => i % 4 == 0)) b.keepClear.Add(new Vector4(p.x, p.y, 3.5f, 0f));
        b.log.Add($"{built} roads from the ancient road brush" + (refused > 0 ? $", {refused} refused" : ""));
    }

    // ---- river and bridges -----------------------------------------------------------------------------------

    static void BuildRiver(Build_ b)
    {
        var c = b.c;
        var group = b.Group("River and bridges");

        var water = GameObject.CreatePrimitive(PrimitiveType.Quad);
        water.name = "Water";
        Object.DestroyImmediate(water.GetComponent<Collider>());
        water.layer = 4;
        water.transform.SetParent(group, false);
        water.transform.SetPositionAndRotation(new Vector3(c.size * 0.5f, Water, c.size * 0.5f), Quaternion.Euler(90f, 0f, 0f));
        water.transform.localScale = new Vector3(c.size * 2.5f, c.size * 2.5f, 1f);
        var material = new Material(Shader.Find("Standard")) { color = new Color(0.16f, 0.42f, 0.55f, 0.82f) };
        material.SetFloat("_Mode", 3f);                                       // transparent
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        material.renderQueue = 3000;
        material.SetFloat("_Glossiness", 0.82f);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(KingdomSceneryAssets.Art + "GroundTextures/Water/Zookeeper_Waves_Normal_A.png");
        if (normal != null)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(normal));
            if (importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
                normal = AssetDatabase.LoadAssetAtPath<Texture2D>(importer.assetPath);
            }
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_BumpMap", normal);
            material.SetTextureScale("_MainTex", Vector2.one * c.size * 2.5f / 24f);
            material.SetFloat("_BumpScale", 0.5f);
        }
        AssetDatabase.CreateAsset(material, GeneratedFolder + c.name + "/Materials/Water.mat");
        var renderer = water.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var stone = b.art.Flat("BridgeStone", new Color(0.66f, 0.62f, 0.55f));
        var shade = b.art.Flat("BridgeShade", new Color(0.5f, 0.47f, 0.42f));
        var dark = b.art.Flat("BridgeArch", new Color(0.09f, 0.1f, 0.12f));
        foreach (float t in b.bridges)
        {
            var (middle, across) = b.Bridge(t);
            var bridge = b.Group("Stone bridge", group);
            bridge.position = new Vector3(middle.x, 0f, middle.y);
            bridge.rotation = Quaternion.LookRotation(new Vector3(across.x, 0f, across.y));
            float length = RiverBank * 2f + 6f;

            GameObject Part(PrimitiveType type, string name, Vector3 local, Vector3 scale, Material m, Vector3 euler = default)
            {
                var g = GameObject.CreatePrimitive(type);
                g.name = name;
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(bridge, false);
                g.transform.localPosition = local;
                g.transform.localRotation = Quaternion.Euler(euler);
                g.transform.localScale = scale;
                g.GetComponent<Renderer>().sharedMaterial = m;
                return g;
            }

            // The deck is the terrain causeway itself (soldiers walk on it); stone faces, arches and parapets dress it.
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (BridgeHalfWidth + 0.55f);
                Part(PrimitiveType.Cube, "Face", new Vector3(x, (Bed + Base) * 0.5f, 0f), new Vector3(1.1f, Base - Bed, length), stone);
                Part(PrimitiveType.Cube, "Cornice", new Vector3(x, Base + 0.08f, 0f), new Vector3(1.4f, 0.28f, length + 0.6f), shade);
                for (float z = -length * 0.5f + 0.6f; z <= length * 0.5f; z += 2.1f)
                    Part(PrimitiveType.Cube, "Merlon", new Vector3(x, Base + 0.75f, z), new Vector3(0.7f, 1.05f, 1.05f), stone);
                Part(PrimitiveType.Cube, "Rail", new Vector3(x, Base + 0.45f, 0f), new Vector3(0.55f, 0.55f, length), shade);
                foreach (float z in new[] { -6.2f, 0f, 6.2f })
                {
                    Part(PrimitiveType.Cylinder, "Arch", new Vector3(x + side * 0.52f, Water - 0.15f, z), new Vector3(3.9f, 0.06f, 3.9f), dark, new Vector3(0f, 0f, 90f));
                    Part(PrimitiveType.Cube, "Pier", new Vector3(x + side * 0.55f, (Bed + Base) * 0.5f, z + 3.1f), new Vector3(0.9f, Base - Bed, 1.2f), shade);
                }
                foreach (float end in new[] { -1f, 1f })
                {
                    var post = new Vector3(x, Base + 1f, end * length * 0.5f);
                    Part(PrimitiveType.Cube, "Post", post, new Vector3(1.2f, 2f, 1.2f), shade);
                }
            }
            b.keepClear.Add(new Vector4(middle.x, middle.y, RiverBank + 8f, 0f));
        }

        // Reeds, lily pads and rocks along the banks.
        string[] bank = { "Nature/QuaterniusUltimateNature/Grass_2.fbx", "Nature/QuaterniusUltimateNature/Plant_1.fbx", "Nature/QuaterniusUltimateNature/Rock_2.fbx", "Nature/QuaterniusUltimateNature/Grass_2.fbx" };
        var plants = b.Group("River banks", group);
        for (int k = 0; k < 420; k++)
        {
            int i = b.rng.Next(4, b.border.Length - 4);
            var tangent = (b.border[i + 3] - b.border[i - 3]).normalized;
            var normalDir = new Vector2(-tangent.y, tangent.x) * (k % 2 == 0 ? 1f : -1f);
            var p = b.border[i] + normalDir * b.Range(RiverHalfBed + 1.5f, RiverBank + 2f);
            if (!b.Inside(p, 2f) || OnBridge(b, p) || !b.Clear(p, 0f)) continue;
            int j = k % bank.Length;
            var at = b.At(p);
            if (at.y < Water - 0.5f) continue;
            b.art.Place(bank[j], plants, at, b.Range(0f, 360f), height: j == 2 ? b.Range(0.5f, 1.4f) : b.Range(0.8f, 1.5f));
        }
        for (int k = 0; k < 60; k++)
        {
            int i = b.rng.Next(4, b.border.Length - 4);
            var p = b.border[i] + new Vector2(b.Range(-3f, 3f), b.Range(-3f, 3f));
            if (!b.Inside(p, 2f) || OnBridge(b, p) || b.At(p).y > Water - 0.5f) continue;
            b.art.Place("Nature/QuaterniusUltimateNature/Lilypad.fbx", plants, new Vector3(p.x, Water + 0.02f, p.y), b.Range(0f, 360f), width: b.Range(0.7f, 1.4f));
        }
    }

    // ---- farms -----------------------------------------------------------------------------------------------

    static void BuildFarms(Build_ b, List<(CastleWallStructure wall, Vector2 gate, Vector2 outward, string owner)> walls)
    {
        var c = b.c;
        var group = b.Group("Farmland");
        float s = b.soldier;
        string[] crops = { "Wheat_4", "Lettuce_4", "Carrot_4", "Pumpkin_4", "Beet_4" };
        float[] cropHeight = { 0.6f, 0.15f, 0.25f, 0.26f, 0.22f };
        var capitals = b.castles.Where((x, i) => IsCapital(b.castles, i)).ToList();
        var perOwner = new Dictionary<string, int>();
        int shown = 0;
        float halfRoad = b.terrain.GetComponent<AncientRoadBrush>().settings.width * 0.5f + 1f;
        bool OnRoad(Vector2 p) => b.roadPoints.Any(q => (q - p).sqrMagnitude < halfRoad * halfRoad);
        foreach (var (rect, owner) in b.gardens)
        {
            if (capitals.Any(k => Vector2.Distance(k.rect.center, rect.center) < c.wallRadius + 6f))
            {
                var built = b.scenery.GetComponentsInChildren<Renderer>()
                    .Where(r => r.GetComponent<CastleWallStructure>() == null && r.GetComponentInParent<KingdomScenicAnimator>() == null)
                    .Select(r => r.bounds).ToList();
                var kitchen = b.Group("Kitchen garden", group);
                for (int z = 0; z < 4; z++)
                    for (int x = 0; x < 4; x++)
                    {
                        var p = new Vector2(rect.xMin + (x + 0.5f) * rect.width / 4f, rect.yMin + (z + 0.5f) * rect.height / 4f);
                        var at = b.At(p);
                        bool taken = built.Any(r => p.x > r.min.x - 0.3f && p.x < r.max.x + 0.3f && p.y > r.min.z - 0.3f && p.y < r.max.z + 0.3f);
                        bool inWall = walls.Any(w => w.wall.Blocks(at, 0.8f));
                        if (!taken && !inWall) b.art.Place("Farm/QuaterniusCrops/Lettuce_4.fbx", kitchen, at, (x * 37 + z * 91) % 360, height: s * 0.13f);
                    }
                continue;
            }
            perOwner.TryGetValue(owner, out int index);
            perOwner[owner] = index + 1;
            int kind = index % crops.Length;
            var field = b.Group(crops[kind].Split('_')[0] + " field", group);
            for (int z = 0; z < 4; z++)
                for (int x = 0; x < 4; x++)
                {
                    var p = new Vector2(rect.xMin + (x + 0.5f) * rect.width / 4f, rect.yMin + (z + 0.5f) * rect.height / 4f);
                    {
                        if (OnRoad(p)) continue;
                        // The carrot model reaches below its origin: sink the root into the soil.
                        var plant = b.art.Place("Farm/QuaterniusCrops/" + crops[kind] + ".fbx", field, b.At(p), (x * 37 + z * 91) % 360, height: s * cropHeight[kind] * (kind == 2 ? 1.8f : 1f));
                        if (plant != null && kind == 2) plant.transform.position += Vector3.down * s * cropHeight[kind] * 0.8f;
                    }
                }
            // A low fence with an opening on the side facing its castle.
            var owners = b.castles.Where(k => k.owner == owner).OrderBy(k => Vector2.Distance(k.rect.center, rect.center)).First();
            var to = owners.rect.center - rect.center;
            int open = Mathf.Abs(to.x) > Mathf.Abs(to.y) ? (to.x > 0 ? 1 : 3) : (to.y > 0 ? 0 : 2);
            Vector2[] corners = { new Vector2(rect.xMin - 0.6f, rect.yMax + 0.6f), new Vector2(rect.xMax + 0.6f, rect.yMax + 0.6f), new Vector2(rect.xMax + 0.6f, rect.yMin - 0.6f), new Vector2(rect.xMin - 0.6f, rect.yMin - 0.6f) };
            for (int side = 0; side < 4; side++)
            {
                var from = corners[side];
                var toCorner = corners[(side + 1) % 4];
                var dir = toCorner - from;
                float yaw = -Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                for (int k = 0; k < 3; k++)
                {
                    if (side == open && k == 1) continue;
                    if (OnRoad(from + dir * ((k + 0.5f) / 3f))) continue;
                    var fence = b.art.Place("Farm/QuaterniusFarmBuildings/Fence.fbx", field, b.At(from + dir * ((k + 0.5f) / 3f)), 0f, width: dir.magnitude / 3f);
                    if (fence == null) continue;
                    var size = KingdomSceneryAssets.Measure(fence).size;
                    fence.transform.rotation = Quaternion.Euler(0f, size.x >= size.z ? yaw : yaw + 90f, 0f);
                }
            }
            b.keepClear.Add(new Vector4(rect.center.x, rect.center.y, rect.width * 0.9f, 0f));
            shown++;
        }

        // A farmstead by each capital and some towers: barn, windmill, hay.
        var farms = b.Group("Farmsteads", group);
        var anchors = capitals.Concat(b.castles.Where((x, i) => c.river && !IsCapital(b.castles, i) && i % 2 == 0)).ToList();
        string[] buildings = { "Farm/QuaterniusFarmBuildings/TowerWindmill.fbx", "Farm/QuaterniusFarmBuildings/Barn.fbx", "Town/Quaternius_MedievalVillage/Buildings/House_2.fbx", "Farm/QuaterniusFarmBuildings/ChickenCoop.fbx", "Town/Quaternius_MedievalVillage/Buildings/Mill.fbx" };
        float[] heights = { 5f, 2.6f, 2.4f, 1.3f, 3.4f };
        foreach (var (rect, owner) in anchors)
        {
            bool capital = capitals.Any(k => k.rect.Equals(rect));
            float distance = capital ? c.wallRadius + 18f : c.castleSize + 9f;
            int wanted = capital ? 4 : 2, done = 0;
            int first = capital ? 0 : 1;                       // a windmill by each capital, barns and houses elsewhere
            for (int attempt = 0; attempt < 120 && done < wanted; attempt++)
            {
                float a = b.Range(0f, Mathf.PI * 2f);
                var p = rect.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (distance + b.Range(0f, 14f));
                if (!b.Inside(p, c.rimWidth * 0.6f) || !b.Clear(p, 6f) || b.Slope(p) > 12f || (c.river && b.BorderDistance(p) < RiverBank + 9f)) continue;
                int j = (first + done) % buildings.Length;
                var look = rect.center - p;
                b.art.Place(buildings[j], farms, b.At(p), Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg, height: s * heights[j]);
                b.keepClear.Add(new Vector4(p.x, p.y, 7f, 0f));
                for (int h = 0; h < 3; h++)
                {
                    var q = p + new Vector2(b.Range(-7f, 7f), b.Range(-7f, 7f));
                    if (b.Clear(q, 0f)) b.art.Place("Town/Quaternius_MedievalVillage/Props/Hay.fbx", farms, b.At(q), b.Range(0f, 360f), height: s * 0.35f);
                }
                done++;
            }
        }
        b.log.Add(shown + " fenced fields");
    }

    // ---- forests, rocks, animals ------------------------------------------------------------------------------

    static void PlantTrees(Build_ b)
    {
        var c = b.c;
        const string nature = "Nature/QuaterniusUltimateNature/";
        string[] names = { "CommonTree_1", "CommonTree_2", "CommonTree_3", "PineTree_1", "PineTree_2", "PineTree_3", "BirchTree_1", "Willow_1" };
        float s = b.soldier;
        var prefabs = names.Select(n => b.art.TreePrefab(nature + n + ".fbx", s * (n.StartsWith("Pine") ? 3.6f : n.StartsWith("Willow") ? 2.8f : 3.1f))).Where(p => p != null).ToList();
        b.data.treePrototypes = prefabs.Select(p => new TreePrototype { prefab = p }).ToArray();
        b.data.RefreshPrototypes();
        var multi = b.terrain.GetComponent<MultiPrefabBrush>();
        if (multi != null) multi.prefabs = prefabs.ToList();
        var custom = b.terrain.GetComponent<CustomTerrain>();
        if (custom != null && prefabs.Count > 0) custom.object_prefab = prefabs[0];

        var trees = new List<TreeInstance>();
        for (int attempt = 0; attempt < c.trees * 40 && trees.Count < c.trees; attempt++)
        {
            var p = new Vector2(b.Range(1.5f, c.size - 1.5f), b.Range(1.5f, c.size - 1.5f));
            float edge = Mathf.Min(p.x, p.y, Mathf.Min(c.size - p.x, c.size - p.y));
            float forest = Fbm(p * 1.6f, c.seed + 31);
            float chance = edge < c.rimWidth ? 0.9f : forest > 0.56f ? 0.8f : 0.035f;
            if (b.rng.NextDouble() > chance || !b.Clear(p, 2.5f) || b.Slope(p) > 38f) continue;
            if (c.river && b.BorderDistance(p) < RiverBank + 2f) continue;
            if (!c.river && b.BorderDistance(p) < 11f) continue;
            if (c.river && b.At(p).y < Water + 0.4f) continue;
            bool pine = edge < c.rimWidth * 1.2f || forest > 0.68f;
            bool wet = c.river && b.BorderDistance(p) < RiverBank + 9f;
            if (wet && b.rng.NextDouble() < 0.45) continue;
            int kind = wet && b.rng.Next(3) == 0 ? 7 : pine ? 3 + b.rng.Next(3) : b.rng.Next(10) < 8 ? b.rng.Next(3) : 6;
            kind = Mathf.Min(kind, prefabs.Count - 1);
            float scale = b.Range(0.75f, 1.3f);
            trees.Add(new TreeInstance
            {
                prototypeIndex = kind, widthScale = scale, heightScale = scale, rotation = b.Range(0f, Mathf.PI * 2f),
                color = Color.white, lightmapColor = Color.white,
                position = new Vector3(p.x / c.size, 0f, p.y / c.size),
            });
        }
        b.data.SetTreeInstances(trees.ToArray(), true);
        b.log.Add(trees.Count + " trees");
    }

    static void ScatterProps(Build_ b)
    {
        var c = b.c;
        const string nature = "Nature/QuaterniusUltimateNature/";
        string[] names = { "Bush_1", "Bush_2", "Rock_1", "Rock_Moss_2", "Grass", "Flowers", "TreeStump", "Rock_4", "Grass", "Plant_2" };
        float[] heights = { 0.55f, 0.5f, 0.45f, 0.7f, 0.25f, 0.2f, 0.25f, 0.9f, 0.22f, 0.35f };
        var group = b.Group("Bushes and rocks");
        int placed = 0;
        for (int attempt = 0; attempt < c.props * 20 && placed < c.props; attempt++)
        {
            var p = new Vector2(b.Range(2f, c.size - 2f), b.Range(2f, c.size - 2f));
            if (!b.Clear(p, 1.5f) || (c.river && b.BorderDistance(p) < RiverBank + 2f)) continue;
            int j = b.rng.Next(names.Length);
            if (b.art.Place(nature + names[j] + ".fbx", group, b.At(p), b.Range(0f, 360f), height: b.soldier * heights[j] * b.Range(0.8f, 1.3f)) != null) placed++;
        }
    }

    static void Animate(GameObject holder, string[] wanted, int seed)
    {
        if (holder == null || holder.transform.childCount == 0) return;
        var model = holder.transform.GetChild(0).gameObject;
        var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(model);
        var all = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(x => !x.name.StartsWith("__")).ToList();
        var clips = new List<AnimationClip>();
        foreach (var name in wanted)
        {
            var clip = all.FirstOrDefault(x => x.name == name) ?? all.FirstOrDefault(x => x.name.EndsWith("|" + name));
            if (clip != null) clips.Add(clip);
        }
        if (clips.Count == 0) return;
        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        holder.AddComponent<KingdomScenicAnimator>().Configure(animator, clips.ToArray(), seed);
        clips[0].SampleAnimation(model, 0f);                                    // a natural pose in Edit mode
    }

    static void PlaceAnimals(Build_ b)
    {
        var c = b.c;
        var group = b.Group("Animals (scenery)");
        float s = b.soldier;
        const string path = "Animals/QuaterniusUltimateAnimals/";
        var herds = new (string name, int count, float height, bool nearCastle)[]
        {
            ("Cow", 4, 0.82f, true), ("Horse", 3, 1.05f, true), ("Donkey", 2, 0.75f, true), ("Husky", 2, 0.45f, true),
            ("Deer", 4, 0.78f, false), ("Stag", 2, 1.1f, false), ("Wolf", 3, 0.52f, false), ("Fox", 2, 0.34f, false),
        };
        var capitals = b.castles.Where((x, i) => IsCapital(b.castles, i)).ToList();
        int total = 0;
        foreach (var herd in herds)
            for (int copy = 0; copy < (herd.nearCastle ? Mathf.Min(c.herd, 2) : c.herd); copy++)
                foreach (var (rect, owner) in capitals)
                {
                    Vector2 home = Vector2.zero;
                    bool found = false;
                    for (int attempt = 0; attempt < 300 && !found; attempt++)
                    {
                        if (herd.nearCastle)
                        {
                            float a = b.Range(0f, Mathf.PI * 2f);
                            home = rect.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (c.wallRadius + b.Range(12f, 34f));
                        }
                        else home = new Vector2(b.Range(0f, c.size), b.Range(0f, c.size));
                        found = b.Inside(home, c.rimWidth * 0.75f) && b.Clear(home, 4f) && b.Slope(home) < 20f &&
                                (!c.river || b.BorderDistance(home) > RiverBank + 6f) && b.board.OwnerAt(new Vector3(home.x, 0f, home.y)) == owner;
                    }
                    if (!found) continue;
                    var flock = b.Group(herd.name + " group", group);
                    for (int k = 0; k < herd.count; k++)
                    {
                        var p = home + new Vector2(b.Range(-5f, 5f), b.Range(-5f, 5f));
                        if (!b.Inside(p, 3f) || !b.Clear(p, 1f)) continue;
                        float young = k == herd.count - 1 && herd.count > 2 ? 0.6f : 1f;
                        var animal = b.art.Place(path + herd.name + ".fbx", flock, b.At(p), b.Range(0f, 360f), height: s * herd.height * young);
                        Animate(animal, new[] { "Idle", "Eating", "Idle_2", "Idle" }, b.rng.Next());
                        total++;
                    }
                }
        b.log.Add(total + " scenery animals");
    }

    // ---- the sky -----------------------------------------------------------------------------------------------

    /// <summary>Eagles gliding in wide circles high over the land (KingdomBirdFlight moves them in Play mode).</summary>
    static void BuildBirds(Build_ b)
    {
        var c = b.c;
        var group = b.Group("Birds (scenery)");
        float s = b.soldier;
        int total = 0;
        for (int flock = 0; flock < 4; flock++)
        {
            var centre = new Vector2(b.Range(0.15f, 0.85f) * c.size, b.Range(0.15f, 0.85f) * c.size);
            float radius = b.Range(35f, 95f), height = b.Range(70f, 110f), speed = b.Range(8f, 12f);
            int turn = flock % 2 == 0 ? 1 : -1;
            int count = 2 + b.rng.Next(3);
            for (int k = 0; k < count; k++)
            {
                var bird = b.art.Place("Animals/QuaterniusAnimalPack2/Eagle.fbx", group, new Vector3(centre.x, height, centre.y), 0f, width: s * 4.5f);
                if (bird == null) continue;
                Animate(bird, new[] { "Flying" }, b.rng.Next());
                bird.AddComponent<KingdomBirdFlight>().Configure(centre, radius + k * 9f, height + b.Range(-8f, 8f), speed, k * 0.5f + flock, turn, 180f);
                total++;
            }
        }
        b.log.Add(total + " birds");
    }

    // ---- the land beyond the map -------------------------------------------------------------------------------

    /// <summary>
    /// Scenery around the playable terrain, so the world does not stop at its edge: hills that start at the terrain's
    /// edge heights, the river running on, and more forest. Nothing walks there and the brushes do not touch it.
    /// </summary>
    static void BuildBackdrop(Build_ b)
    {
        var c = b.c;
        const int inner = 128, outer = 96;                              // cells across the map, and beyond each edge
        float step = c.size / (float)inner, reach = outer * step;
        int n = inner + outer * 2 + 1;
        float Height(Vector2 p)
        {
            var q = new Vector2(Mathf.Clamp(p.x, 0f, c.size), Mathf.Clamp(p.y, 0f, c.size));
            float edge = b.terrain.SampleHeight(new Vector3(q.x, 0f, q.y));
            float away = Vector2.Distance(p, q);
            if (away <= 0f) return edge;
            float hills = Base + (Fbm(p * 0.8f, c.seed + 71) - 0.25f) * (c.rimHeight > 20f ? 52f : 24f);
            float h = Mathf.Lerp(edge, Mathf.Max(Base - 0.5f, hills), Smooth(away / (c.size * 0.2f)));
            if (c.river)
            {
                // Past the two corners the river runs on along the diagonal x + z = size.
                float d = Mathf.Abs(p.x + p.y - c.size) / Mathf.Sqrt(2f);
                h = Mathf.Lerp(Bed, h, Smooth(Mathf.Clamp01((d - RiverHalfBed) / (RiverBank * 1.6f))));
            }
            return h;
        }

        var vertices = new Vector3[n * n];
        var uvs = new Vector2[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2((x - outer) * step, (z - outer) * step);
                vertices[z * n + x] = new Vector3(p.x, Height(p), p.y);
                uvs[z * n + x] = p / 9f;
            }
        var grass = new List<int>();
        var rock = new List<int>();
        void Triangle(int i, int j, int k)
        {
            var normal = Vector3.Cross(vertices[j] - vertices[i], vertices[k] - vertices[i]).normalized;
            (normal.y < 0.66f ? rock : grass).AddRange(new[] { i, j, k });
        }
        for (int z = 0; z + 1 < n; z++)
            for (int x = 0; x + 1 < n; x++)
            {
                if (x >= outer && x < outer + inner && z >= outer && z < outer + inner) continue;   // the terrain is there
                int i = z * n + x;
                Triangle(i, i + n, i + 1);
                Triangle(i + 1, i + n, i + n + 1);
            }
        var mesh = new Mesh { name = "Backdrop", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = vertices;
        mesh.uv = uvs;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(grass, 0);
        mesh.SetTriangles(rock, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, GeneratedFolder + c.name + "/Meshes/Backdrop.asset");

        Material Surface(string name, int layer, Color colour)
        {
            var material = b.art.Flat(name, colour);
            var texture = b.data.terrainLayers[layer].diffuseTexture as Texture2D;
            if (texture != null && !texture.name.EndsWith("_Colour")) { material.mainTexture = texture; material.color = Color.white; }
            return material;
        }
        var land = new GameObject("Backdrop", typeof(MeshFilter), typeof(MeshRenderer));
        land.transform.SetParent(b.scenery, false);
        land.layer = 2;                                                  // Ignore Raycast
        land.GetComponent<MeshFilter>().sharedMesh = mesh;
        land.GetComponent<MeshRenderer>().sharedMaterials = new[]
        {
            Surface("BackdropGrass", Grass, new Color(0.36f, 0.52f, 0.2f)), Surface("BackdropRock", Rock, new Color(0.45f, 0.43f, 0.4f)),
        };

        var forest = b.Group("Backdrop forest");
        var trees = b.data.treePrototypes;
        int wanted = c.river ? 2200 : 1100, placed = 0;
        for (int attempt = 0; attempt < wanted * 20 && placed < wanted && trees.Length > 5; attempt++)
        {
            float margin = reach * 0.62f;
            var p = new Vector2(b.Range(-margin, c.size + margin), b.Range(-margin, c.size + margin));
            if (p.x > -2f && p.x < c.size + 2f && p.y > -2f && p.y < c.size + 2f) continue;
            if (Fbm(p * 1.3f, c.seed + 91) < 0.45f) continue;
            if (c.river && Mathf.Abs(p.x + p.y - c.size) / Mathf.Sqrt(2f) < RiverBank * 2f) continue;
            var tree = (GameObject)PrefabUtility.InstantiatePrefab(trees[3 + b.rng.Next(3)].prefab, forest);
            tree.transform.position = new Vector3(p.x, Height(p) - 0.3f, p.y);
            tree.transform.rotation = Quaternion.Euler(0f, b.Range(0f, 360f), 0f);
            tree.transform.localScale = Vector3.one * b.Range(0.8f, 1.5f);
            tree.layer = 2;
            placed++;
        }
    }

    // ---- views, brain, light ----------------------------------------------------------------------------------

    /// <summary>
    /// Copies the footprint of every castle wall (segments and tower discs, in world space) into the ground, so that the
    /// walls block the soldiers; gates stay open. The board ignores walls, so its castles and gardens do not move.
    /// </summary>
    static void SetWallObstacles(Build_ b)
    {
        var segments = new List<Vector4>();
        var discs = new List<Vector3>();
        float halfWidth = 0f;
        foreach (var wall in Object.FindObjectsByType<CastleWallStructure>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var f = wall.Footprint;
            if (f == null) continue;
            var t = wall.transform;
            Vector2 W(float x, float z) { var p = t.TransformPoint(new Vector3(x, 0f, z)); return new Vector2(p.x, p.z); }
            foreach (var s in f.segments)
            {
                var a = W(s.x, s.y);
                var e = W(s.z, s.w);
                segments.Add(new Vector4(a.x, a.y, e.x, e.y));
            }
            foreach (var d in f.discs)
            {
                var c = W(d.x, d.y);
                discs.Add(new Vector3(c.x, c.y, d.z * t.lossyScale.x));
            }
            halfWidth = Mathf.Max(halfWidth, f.halfWidth * t.lossyScale.x);
        }
        var ground = (KingdomTerrainGround)b.ground;
        ground.SetWalls(segments, discs, halfWidth);
        ground.Initialize();
        EditorUtility.SetDirty(ground);
        b.log.Add($"walls block {ground.BlockedCells} cells ({segments.Count} segments, {discs.Count} towers)");
    }

    static void ConfigureViews(Build_ b)
    {
        foreach (var v in Object.FindObjectsByType<KingdomBoardView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Object.DestroyImmediate(v);
        foreach (var v in Object.FindObjectsByType<GroundView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var host = v.gameObject;
            Object.DestroyImmediate(v);
            if (host.GetComponent<TerrainFoodView>() == null) host.AddComponent<TerrainFoodView>();
        }
    }

    /// <summary>The random brain and no mutation, so that Play works without the model servers.</summary>
    static void ConfigureBrain(Build_ b)
    {
        var random = b.world.GetComponentInChildren<RandomBrain>(true);
        if (random == null)
        {
            var go = new GameObject("Random brain (no servers)");
            go.transform.SetParent(b.world.transform, false);
            random = go.AddComponent<RandomBrain>();
        }
        b.world.DefaultBrain = random;
        b.world.NoMutation = true;      // gene mutation asks a model server; evolution comes later
        EditorUtility.SetDirty(b.world);
    }

    static void ConfigureLighting(Build_ b)
    {
        var c = b.c;
        var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        if (sun != null)
        {
            sun.transform.rotation = Quaternion.Euler(46f, c.river ? 155f : 150f, 0f);
            sun.color = new Color(1f, 0.94f, 0.82f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            RenderSettings.sun = sun;
        }
        var sky = new Material(Shader.Find("Skybox/Procedural"));
        sky.SetFloat("_AtmosphereThickness", 0.85f);
        sky.SetFloat("_Exposure", 1.15f);
        sky.SetColor("_GroundColor", new Color(0.45f, 0.5f, 0.45f));
        AssetDatabase.CreateAsset(sky, GeneratedFolder + c.name + "/Materials/Sky.mat");
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
        RenderSettings.ambientEquatorColor = new Color(0.52f, 0.52f, 0.5f);
        RenderSettings.ambientGroundColor = new Color(0.28f, 0.27f, 0.22f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.72f, 0.8f, 0.87f);
        RenderSettings.fogStartDistance = c.size * 0.9f;
        RenderSettings.fogEndDistance = c.size * 3.2f;
        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            cam.farClipPlane = 3000f;
            cam.clearFlags = CameraClearFlags.Skybox;
        }
    }
}
