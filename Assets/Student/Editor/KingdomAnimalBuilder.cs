using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Places herds on the Kingdoms terrain, after it is shaped. Menu: Tools ▸ Kingdoms ▸ Animals. Species and rules are in
/// <c>Assets/Student/Animals/AnimalCatalog.asset</c> (made on first use). The scene is not saved for you: check, then save.
/// </summary>
/// <remarks>
/// Add Missing Herds only adds herds the scene does not have (key: species/kingdom/number), so hand edits survive.
/// Rebuild removes every animal and places them again.
/// </remarks>
public static class KingdomAnimalBuilder
{
    const string Folder = "Assets/Student/Animals";
    const string CatalogPath = Folder + "/AnimalCatalog.asset";
    const string Art = "Assets/Student/Art/Animals/";
    const string RootName = "Animals";

    class Herd { public AnimalSpecies species; public Vector3 home; public bool lone; }

    [MenuItem("Tools/Kingdoms/Animals/Add Missing Herds")]
    static void AddMissing() => Build(false);

    [MenuItem("Tools/Kingdoms/Animals/Rebuild All Herds")]
    static void Rebuild()
    {
        if (EditorUtility.DisplayDialog("Rebuild animals", "Remove every animal, with its hand edits, and place them again?", "Rebuild", "Cancel"))
            Build(true);
    }

    [MenuItem("Tools/Kingdoms/Animals/Apply Species Settings To Placed Animals")]
    static void ApplySettings()
    {
        var herds = Object.FindFirstObjectByType<AnimalHerds>();
        if (herds == null || herds.catalog == null) { Debug.LogWarning("Animals: none placed in this scene."); return; }
        int n = 0;
        foreach (var a in herds.GetComponentsInChildren<KingdomAnimal>(true))
        {
            var s = herds.catalog.Find(a.species);
            if (s == null || a.customTraits) continue;
            Undo.RecordObject(a, "Apply species settings");
            a.traits = s.traits.Clone();
            EditorUtility.SetDirty(a);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(herds.gameObject.scene);
        Debug.Log($"Animals: species settings applied to {n} animals.");
    }

    [MenuItem("Tools/Kingdoms/Animals/Remove All")]
    static void Remove()
    {
        var herds = Object.FindFirstObjectByType<AnimalHerds>();
        if (herds == null) return;
        var scene = herds.gameObject.scene;
        Undo.DestroyObjectImmediate(herds.gameObject);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    static void Build(bool fresh)
    {
        if (Application.isPlaying) { Debug.LogError("Animals: leave Play mode first."); return; }
        if (EditorSceneManager.GetActiveScene().path != KingdomsBoardScene.ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(KingdomsBoardScene.ScenePath, OpenSceneMode.Single);
        }
        var board = Object.FindFirstObjectByType<KingdomBoard>();
        var shaper = Object.FindFirstObjectByType<KingdomTerrainShaper>();
        var terrain = shaper != null ? shaper.GetComponent<Terrain>() : Object.FindFirstObjectByType<Terrain>();
        if (board == null || terrain == null) { Debug.LogError("Animals: the scene needs a Kingdom board and a terrain."); return; }
        board.Relayout();   // the terrain may have been reshaped

        var catalog = LoadCatalog();
        var existing = Object.FindFirstObjectByType<AnimalHerds>();
        if (fresh && existing != null) { Undo.DestroyObjectImmediate(existing.gameObject); existing = null; }
        if (existing == null)
        {
            var go = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(go, "Animals");
            existing = go.AddComponent<AnimalHerds>();
        }
        var herds = existing;
        herds.catalog = catalog;
        herds.terrain = terrain;
        var castles = board.Castles.ToList();
        herds.blocked = Blocked(board, terrain, herds.transform);

        // Herds already there count for the spacing rules.
        var placed = new List<Herd>();
        foreach (Transform child in herds.transform)
        {
            var s = catalog.Find(child.name.Split(' ')[0]);
            var a = child.GetComponentInChildren<KingdomAnimal>();
            if (s != null && a != null && !Flies(s)) placed.Add(new Herd { species = s, home = a.home, lone = child.name.Contains(" lone") });
        }

        float soldier = SoldierHeight();
        int animals = 0;
        var problems = new List<string>();
        var owners = new[] { board.LowerKingdom, board.UpperKingdom };
        foreach (var species in catalog.species)
            foreach (var owner in owners)
                for (int i = 0; i < species.herdsPerKingdom + species.loners + species.inlandHerds; i++)
                {
                    bool inland = i >= species.herdsPerKingdom + species.loners;
                    bool lone = !inland && i >= species.herdsPerKingdom;
                    string key = inland ? $"{species.name}/{owner}/inland{i - species.herdsPerKingdom - species.loners + 1}"
                               : lone ? $"{species.name}/{owner}/lone{i - species.herdsPerKingdom + 1}" : $"{species.name}/{owner}/{i + 1}";
                    if (herds.transform.Find(Escape(key)) != null) continue;
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(Art + species.model);
                    if (model == null) { problems.Add("missing model " + species.model); continue; }
                    var rng = new System.Random(Hash(catalog.seed, key));
                    if (!FindHome(herds, board, castles, species, owner, lone, inland, placed, rng, out var home))
                    {
                        problems.Add("no room for " + key);
                        continue;
                    }
                    var herd = new GameObject(Escape(key));
                    Undo.RegisterCreatedObjectUndo(herd, "Animals");
                    herd.transform.SetParent(herds.transform, false);
                    int size = lone ? 1 : rng.Next(species.herdMin, Mathf.Max(species.herdMin, species.herdMax) + 1), done = 0;
                    var spots = new List<Vector3>();
                    for (int attempt = 0; attempt < 200 && done < size; attempt++)
                    {
                        var p = lone ? home : home + new Vector3(Range(rng, -1f, 1f), 0f, Range(rng, -1f, 1f)) * catalog.herdSpread;
                        if ((!Flies(species) && !herds.Walkable(p)) || spots.Any(q => (q - p).sqrMagnitude < 2.5f * 2.5f)) continue;
                        spots.Add(p);
                        bool young = done == size - 1 && size > 2;
                        Place(herds, herd.transform, species, model, key, home, p, young, inland, soldier, rng);
                        done++;
                    }
                    if (done < size) problems.Add($"{key}: only {done} of {size} fit");
                    animals += done;
                    if (!Flies(species)) placed.Add(new Herd { species = species, home = home, lone = lone });
                }

        EditorUtility.SetDirty(herds);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(herds.gameObject.scene);
        Debug.Log($"Animals: placed {animals}, sized against a {soldier:F2} m soldier. Save the scene to keep them." + (problems.Count > 0 ? "\n" + string.Join("\n", problems) : ""));
    }

    static bool Flies(AnimalSpecies s) => s.traits.Can(AnimalAbility.Fly);

    // GameObject.Find and Transform.Find read '/' as a path, so herd objects use another separator.
    static string Escape(string key) => key.Replace('/', ' ');

    static bool FindHome(AnimalHerds herds, KingdomBoard board, List<(RectInt rect, string owner)> castles, AnimalSpecies species,
        string owner, bool lone, bool inland, List<Herd> placed, System.Random rng, out Vector3 home)
    {
        var catalog = herds.catalog;
        var terrain = herds.terrain;
        var origin = terrain.transform.position;
        var size = terrain.terrainData.size;
        if (Flies(species))   // birds start anywhere over the map: no ground rules
        {
            float e = catalog.edge;
            home = new Vector3(origin.x + Range(rng, e, size.x - e), 0f, origin.z + Range(rng, e, size.z - e));
            home.y = herds.Height(home);
            return true;
        }
        // Where there is no room with the full spacing (the wolves come after the grazers), it is tightened step by step
        // rather than leave the animals out. They stay on the outskirts either way.
        foreach (float room in new[] { 1f, 0.6f, 0.35f })
        for (int attempt = 0; attempt < 6000; attempt++)
        {
            home = new Vector3(origin.x + Range(rng, 0f, size.x), 0f, origin.z + Range(rng, 0f, size.z));

            // The outskirts strip first; only when it is full, a bit further in. Mainland herds: inside both.
            float depth = herds.EdgeDistance(home);
            if (inland ? depth <= catalog.outskirtMaxWidth : depth > (attempt < 3000 ? catalog.outskirtWidth : catalog.outskirtMaxWidth)) continue;
            if (!herds.Walkable(home) || board.OwnerAt(home) != owner) continue;
            var flat = new Vector2(home.x, home.z);
            if (castles.Any(c => Vector2.Distance(c.rect.center, flat) < catalog.castleDistance * Mathf.Max(0.6f, room))) continue;
            var h = home;
            if (placed.Any(o =>
            {
                bool hunts = species.prey.Contains(o.species.name) || o.species.prey.Contains(species.name);
                float d = new Vector2(o.home.x - h.x, o.home.z - h.z).magnitude;
                return d < room * (hunts ? catalog.predatorSpacing : lone || o.lone ? catalog.loneSpacing : catalog.herdSpacing);
            })) continue;
            home.y = herds.Height(home);
            return true;
        }
        home = default;
        return false;
    }

    static void Place(AnimalHerds herds, Transform parent, AnimalSpecies species, GameObject prefab, string key, Vector3 home,
        Vector3 position, bool young, bool inland, float soldier, System.Random rng)
    {
        var holder = new GameObject(species.name);
        holder.transform.SetParent(parent, false);
        var facing = new GameObject("Facing").transform;
        facing.SetParent(holder.transform, false);
        facing.localRotation = Quaternion.Euler(0f, species.modelTurn, 0f);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, facing);
        foreach (var c in model.GetComponentsInChildren<Camera>(true)) c.enabled = false;
        foreach (var l in model.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(m => Brighten(m, species.name)).ToArray();

        var clips = AssetDatabase.LoadAllAssetsAtPath(Art + species.model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToList();
        AnimationClip Clip(params string[] names)
        {
            foreach (var n in names)
            {
                var clip = clips.FirstOrDefault(c => c.name == n) ?? clips.FirstOrDefault(c => c.name.EndsWith("|" + n));
                if (clip != null) return clip;
            }
            return null;
        }

        var animal = holder.AddComponent<KingdomAnimal>();
        animal.species = species.name;
        animal.herd = key;
        animal.home = home;
        animal.inland = inland;
        animal.idleClip = Clip("Idle", "Flying");
        animal.walkClip = Clip("Walk", "Flying");
        animal.runClip = Clip("Gallop", "Flying");
        animal.eatClip = Clip("Eating", "Idle");
        animal.deathClip = Clip("Death", "Idle");
        animal.traits = species.traits.Clone();
        animal.startAge = young ? 0f : species.traits.maturity + Range(rng, 0f, species.traits.lifespan * 0.3f);
        if (model.GetComponent<Animator>() == null) model.AddComponent<Animator>();
        if (animal.idleClip != null) animal.idleClip.SampleAnimation(model, 0f);   // a natural pose in Edit mode

        // Stand on the holder's origin, sized against the soldier.
        var bounds = Measure(model);
        float measured = species.byWingspan ? Mathf.Max(bounds.size.x, bounds.size.z) : bounds.size.y;
        model.transform.localScale *= species.relativeHeight * soldier / Mathf.Max(0.001f, measured);
        bounds = Measure(model);
        model.transform.position += holder.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        position.y = herds.Height(position);
        if (Flies(species)) position.y += Range(rng, herds.catalog.flightMinHeight, herds.catalog.flightMaxHeight);
        holder.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Range(rng, 0f, 360f), 0f));
        holder.transform.localScale = Vector3.one * (young ? 0.6f : 1f);
    }

    /// <summary>The height of the knight as the soldier prefab has it (in meters).</summary>
    internal static float SoldierHeight()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Student/Soldiers/RedSoldier.prefab");
        if (prefab == null) return 1.8f;
        var go = (GameObject)Object.Instantiate(prefab);
        var knight = go.transform.Find("KnightCharacter");
        float height = Measure(knight != null ? knight.gameObject : go).size.y;
        Object.DestroyImmediate(go);
        return Mathf.Clamp(height, 1f, 6f);
    }

    internal static Bounds Measure(GameObject go)
    {
        var bounds = new Bounds(go.transform.position, Vector3.zero);
        bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var b = r.bounds;
            if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                var v = baked.vertices;
                if (v.Length > 0)
                {
                    b = new Bounds(skin.transform.TransformPoint(v[0]), Vector3.zero);
                    foreach (var p in v) b.Encapsulate(skin.transform.TransformPoint(p));
                }
                Object.DestroyImmediate(baked);
            }
            if (first) { bounds = b; first = false; }
            else bounds.Encapsulate(b);
        }
        return bounds;
    }

    /// <summary>The Quaternius models store linear colours and the project is in Gamma space: a brighter copy.</summary>
    internal static Material Brighten(Material source, string species)
    {
        if (source == null || source.mainTexture != null || !source.HasProperty("_Color")) return source;
        if (!AssetDatabase.IsValidFolder(Folder + "/Materials")) AssetDatabase.CreateFolder(Folder, "Materials");
        string path = $"{Folder}/Materials/{species}_{source.name.Replace('|', '_').Replace('.', '_')}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(source) { enableInstancing = true };
        var colour = source.color.gamma;
        colour.a = 1f;
        material.color = colour;
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.05f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    /// <summary>Ground the animals keep out of: castles (with the capitals' houses), gardens, small scene objects and trees.</summary>
    static List<Rect> Blocked(KingdomBoard board, Terrain terrain, Transform animals)
    {
        var list = new List<Rect>();
        Rect Grow(Rect r, float m) => new Rect(r.xMin - m, r.yMin - m, r.width + 2f * m, r.height + 2f * m);

        var builder = Object.FindFirstObjectByType<KingdomCastleBuilder>();
        float houses = builder != null ? builder.houseGap + builder.houseSize : 8f;
        string last = null;
        foreach (var (rect, owner) in board.Castles)   // each kingdom's capital comes first
        {
            list.Add(Grow(new Rect(rect.xMin, rect.yMin, rect.width, rect.height), owner != last ? houses : 2f));
            last = owner;
        }
        foreach (var (rect, _) in board.Gardens)
            list.Add(Grow(new Rect(rect.xMin, rect.yMin, rect.width, rect.height), 1f));

        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            var b = r.bounds;
            // Large renderers (the border line, backdrops) would block whole areas; flat ones are only decals.
            if (r.transform.IsChildOf(animals) || b.size.x > 30f || b.size.z > 30f || b.size.y < 0.2f) continue;
            list.Add(Grow(new Rect(b.min.x, b.min.z, b.size.x, b.size.z), 0.5f));
        }

        var data = terrain.terrainData;
        foreach (var tree in data.treeInstances)
        {
            var p = Vector3.Scale(tree.position, data.size) + terrain.transform.position;
            list.Add(new Rect(p.x - 1f, p.z - 1f, 2f, 2f));
        }
        return list;
    }

    static AnimalCatalog LoadCatalog()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<AnimalCatalog>(CatalogPath);
        if (catalog != null) return catalog;
        catalog = ScriptableObject.CreateInstance<AnimalCatalog>();
        catalog.species = AnimalCatalog.Defaults();
        AssetDatabase.CreateAsset(catalog, CatalogPath);
        return catalog;
    }

    static float Range(System.Random rng, float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    static int Hash(int seed, string key)
    {
        unchecked
        {
            int h = seed * 486187739;
            foreach (var c in key) h = h * 31 + c;
            return h;
        }
    }
}
