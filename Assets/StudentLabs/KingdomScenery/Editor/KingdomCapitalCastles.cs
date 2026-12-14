using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// A walled castle on each capital of Kingdoms: the style of Kingdoms_scaled_update (castle wall brush, the same keep,
/// towers, banners and team colours), rebuilt at knight scale for the 192 m board. The red capital is the fortress,
/// the blue one the larger walled town.
/// </summary>
/// <remarks>
/// Menu: Tools ▸ Kingdoms ▸ Build Capital Castles (open Kingdoms first; save the scene to keep them). Building again
/// replaces them. The walls are square, around the capital's safe square, pulled inwards where the map edge is close, with
/// a gate where each road arrives. Animals standing inside are moved out.
/// The terrain is not changed (the capitals are already level). Walls are scenery: soldiers walk through them.
/// </remarks>
public static class KingdomCapitalCastles
{
    const string Root = "Capital castles";
    const string Generated = "Assets/Student/Scenery/Generated/";
    const float RedHalf = 9.6f, BlueHalf = 10.8f;   // wall centre line from the castle's centre

    [MenuItem("Tools/Kingdoms/Build Capital Castles")]
    static void BuildFromMenu() => Debug.Log("[Castles] " + Build());

    /// <summary>Batch mode: -executeMethod KingdomCapitalCastles.RunCommandLine.</summary>
    public static void RunCommandLine()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Student/Scenes/Kingdoms.unity");
        Debug.Log("[Castles] " + Build());
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    static string Build()
    {
        var terrain = Object.FindFirstObjectByType<Terrain>();
        var board = Object.FindFirstObjectByType<KingdomBoard>();
        if (terrain == null || board == null) return "FAILED: open the Kingdoms scene first (no terrain or board)";

        var old = GameObject.Find(Root);
        if (old != null) Undo.DestroyObjectImmediate(old);
        var root = new GameObject(Root);
        Undo.RegisterCreatedObjectUndo(root, "Build capital castles");

        board.Relayout();
        // Each scene keeps its own wall meshes and materials: rebuilding one must not break another.
        string scene = root.scene.name;
        string folder = Generated + (scene == "Kingdoms_copy" ? "KingdomsCastles" : "KingdomsCastles_" + scene);
        var art = new KingdomSceneryAssets(folder);
        var size = terrain.terrainData.size;
        var origin = terrain.transform.position;
        var middle = new Vector2(origin.x + size.x / 2f, origin.z + size.z / 2f);
        float knight = KingdomSceneryBuilder.SoldierHeight();

        string previous = null;
        int built = 0;
        foreach (var (rect, owner) in board.Castles.ToList())
        {
            if (owner == previous) continue;                        // each kingdom's first castle is its capital
            previous = owner;
            var area = BuildOne(root.transform, terrain, art, folder, rect.center, middle, knight, owner == board.LowerKingdom);
            ClearAnimals(area);
            built++;
        }

        // The placeholder cube walls of the board view would stand inside the new ones.
        var view = Object.FindFirstObjectByType<KingdomBoardView>();
        if (view != null)
        {
            var so = new SerializedObject(view);
            so.FindProperty("drawCapitals").boolValue = false;
            so.ApplyModifiedProperties();
        }
        EditorSceneManager.MarkSceneDirty(root.scene);
        return built + " capital castles built" + (art.Missing.Count > 0 ? "; MISSING: " + string.Join(", ", art.Missing) : "");
    }

    /// <summary>Builds one castle and returns the ground it covers.</summary>
    static Rect BuildOne(Transform root, Terrain terrain, KingdomSceneryAssets art, string folder, Vector2 capital, Vector2 middle, float knight, bool red)
    {
        const string rts = "Castle/Quaternius_UltimateFantasyRTS/";
        const string village = "Town/Quaternius_MedievalVillage/";
        const string props = "Castle/Quaternius_PolyPizzaProps/";
        const string kenney = "Castle/Kenney_CastleKit/";
        string label = red ? "Red" : "Blue";
        Color team = red ? new Color(0.78f, 0.16f, 0.12f) : new Color(0.14f, 0.28f, 0.78f);

        float half = red ? RedHalf : BlueHalf, tower = red ? 2f : 1.9f;
        var data = terrain.terrainData;
        var origin = terrain.transform.position;
        float inset = half + tower + 0.5f;                             // the towers stay on the terrain
        var centre = new Vector2(Mathf.Clamp(capital.x, origin.x + inset, origin.x + data.size.x - inset),
                                 Mathf.Clamp(capital.y, origin.z + inset, origin.z + data.size.z - inset));
        var back = new Vector2(centre.x < middle.x ? -1f : 1f, centre.y < middle.y ? -1f : 1f);   // towards the map corner

        var group = new GameObject(label + " castle").transform;
        group.SetParent(root, false);

        var blueprint = new WallBlueprint { closed = true };
        foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) })
            blueprint.points.Add(centre + corner * half);

        var settings = new WallSettings
        {
            seed = 23, amplitude = 0.25f, roughness = 0.35f, depth = 1, minSegment = 5f,
            height = knight * (red ? 1.8f : 1.75f), thickness = red ? 1.5f : 1.4f, batter = 0.2f, panelLength = 2.4f, facetSize = 1.2f,
            parapetHeight = 0.55f, merlonWidth = 0.7f, merlonGap = 0.5f, merlonHeight = 0.6f, weathering = 0.06f, damage = 0.05f,
            towerRadius = tower, towerExtraHeight = red ? 2.8f : 2.6f, towerSides = 8, towerSpacing = 11f,
            roofHeight = red ? 3.2f : 3f, roofStyle = WallRoofStyle.Roofed,
            autoGates = 1, gateWidth = 4.5f, gateHeight = knight * 1.25f, gatesFaceTarget = true, gateTarget = middle,
            moat = false, clearTrees = false, waterLevel = -1f,
        };
        var style = new WallStyle
        {
            stone = new Color(0.74f, 0.70f, 0.62f), stoneShade = new Color(0.62f, 0.58f, 0.52f), walkway = new Color(0.48f, 0.44f, 0.39f),
            roof = team, wood = new Color(0.36f, 0.23f, 0.13f), addCollider = false,
        };

        // A gate in each of the two walls facing the map, where the road crosses it.
        var roads = new[] { new Vector2(centre.x - back.x * half, RoadAt(terrain, true, centre.x - back.x * half, centre.y, half, capital.y)),
                            new Vector2(RoadAt(terrain, false, centre.y - back.y * half, centre.x, half, capital.x), centre.y - back.y * half) };
        foreach (var at in roads)
            if (!blueprint.AddGate(at, settings)) Debug.LogWarning("[Castles] " + label + ": no room for a gate at " + at);
        blueprint.gatesInitialised = true;

        // The grid is never applied: the wall is only built on the ground, the heightmap stays as it is.
        var grid = new WallTerrainDataGrid(data, origin);
        var wall = CastleWallFactory.Create(blueprint, settings, style, grid, data, true);
        wall.name = label + " walls (castle wall brush)";
        wall.transform.SetParent(group, true);
        var filter = wall.GetComponent<MeshFilter>();
        string meshPath = folder + "/Meshes/Walls_" + label + ".asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(filter.sharedMesh, meshPath);
        if (wall.Gates.Count == 0) throw new InvalidOperationException(label + " wall has no gate: " + string.Join("; ", wall.warnings));
        foreach (var w in wall.warnings.Distinct()) Debug.Log("[Castles] " + label + " wall: " + w);

        float Yaw(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
        // (a, b): metres from the castle's centre towards the map edge in x and in z (negative = towards the gates).
        Vector2 At(float a, float b) => centre + new Vector2(a * back.x, b * back.y);
        Vector2 Face(float a, float b) => new Vector2(a * back.x, b * back.y).normalized;
        void Put(string path, Vector2 at, Vector2 facing, float height = 0f, float width = 0f, Color? tint = null)
        {
            var p = new Vector3(at.x, 0f, at.y);
            p.y = terrain.SampleHeight(p) + origin.y;
            art.Place(path, group, p, Yaw(facing), height, width, tint);
        }
        void House(string name, float a, float b, float width, float fa, float fb) =>
            Put(village + "Buildings/" + name + ".fbx", At(a, b), Face(fa, fb), width: width);
        void Prop(string name, float a, float b, float fa, float fb, float height) =>
            Put(village + "Props/" + name + ".fbx", At(a, b), Face(fa, fb), height: knight * height);

        if (red)
        {
            Put(rts + "Wonder_SecondAge_Level3.fbx", At(2.6f, 2.6f), Face(-1, -1), width: 7.5f, tint: team);
            House("Blacksmith", -4.8f, 5.2f, 4f, 0, -1);
            House("Stable", 5.2f, -4.8f, 4f, -1, 0);
            Put(kenney + "siege-catapult.fbx", At(-4.6f, -5.2f), Face(-1, -1), height: knight * 0.9f);
            // The garrison: watchtowers in the side corners, quarters, the siege yard and its stores.
            Put(rts + "WatchTower_SecondAge_Level3.fbx", At(6.6f, -6.6f), Face(-1, 1), width: 3.2f, tint: team);
            Put(rts + "WatchTower_SecondAge_Level3.fbx", At(-6.6f, 6.6f), Face(1, -1), width: 3.2f, tint: team);
            House("House_4", -6.6f, 1.8f, 2.8f, 1, 0);
            House("House_1", 1.8f, -6.5f, 3.2f, 0, 1);
            Put(kenney + "siege-ballista.fbx", At(-1.6f, -5.8f), Face(0, -1), height: knight * 0.55f);
            Prop("Bonfire", -4.4f, -1.6f, 1, 0, 0.3f);
            Prop("Cart", -3f, 2.2f, 1, 0, 0.55f);
            Prop("Crate", 6.8f, -2.2f, -1, 0, 0.35f);
            Prop("Crate", -2.2f, 6.8f, 0, -1, 0.35f);
            Prop("Barrel", -5.8f, -0.4f, 1, 0, 0.45f);
            Prop("Barrel", -0.4f, -7f, 0, 1, 0.45f);
        }
        else
        {
            // The keep with a watchtower in each side corner.
            Put(rts + "Wonder_SecondAge_Level3.fbx", At(3.8f, 3.8f), Face(-1, -1), width: 8.5f, tint: team);
            Put(rts + "WatchTower_SecondAge_Level3.fbx", At(7.4f, -7.4f), Face(-1, 1), width: 3.4f, tint: team);
            Put(rts + "WatchTower_SecondAge_Level3.fbx", At(-7.4f, 7.4f), Face(1, -1), width: 3.4f, tint: team);
            Put(village + "Buildings/Bell_Tower.fbx", At(-7.2f, 1.6f), Face(1, 0), height: knight * 2.4f);
            House("Inn", 6.4f, -2.6f, 4.4f, -1, 0);
            House("House_1", -2.6f, 7.2f, 3.8f, 0, -1);
            House("House_2", 7.4f, 7.9f, 2.8f, -1, -1);
            House("House_3", 2.2f, -7.1f, 3.8f, 0, 1);
            House("House_4", -6.9f, 4.6f, 3f, 1, 0);
            House("Blacksmith", -7.1f, -7.1f, 3.8f, 1, 1);
            // The market square between the gates and the keep.
            Prop("Well", -1f, -1f, -1, 0, 0.9f);
            Prop("MarketStand_1", 1.6f, -3.2f, -1, 0, 0.95f);
            Prop("MarketStand_2", -1.6f, 2.8f, 0, -1, 0.95f);
            Prop("Cart", 0.2f, -5.8f, -1, 0, 0.55f);
            Prop("Bonfire", -6.6f, -1.2f, 1, 0, 0.3f);
            Prop("Bench_1", -6.2f, -2.6f, 1, 0, 0.3f);
            Prop("Hay", 5f, -7.3f, 0, 1, 0.45f);
            Prop("Crate", 3.4f, -1.8f, -1, 0, 0.35f);
            Prop("Barrel", 4.2f, -1.2f, -1, 0, 0.45f);
            Prop("Bags", -0.4f, 4.6f, 0, -1, 0.35f);
        }

        foreach (var gate in wall.Gates)
        {
            var gateAt = new Vector2(wall.anchor.x, wall.anchor.z) + gate.centre;
            var outward = gate.outward.normalized;
            var along = new Vector2(-outward.y, outward.x);
            foreach (float sign in new[] { -1f, 1f })
                Put(props + "Banner.fbx", gateAt + along * sign * (gate.width * 0.5f + 1f) + outward * 1.8f, outward, height: knight * 1.3f, tint: team);
        }
        float reach = half + tower;
        return new Rect(centre.x - reach, centre.y - reach, 2f * reach, 2f * reach);
    }

    /// <summary>
    /// Where the road (the terrain's paving) crosses a wall: the paint's centre along the wall line at
    /// <paramref name="line"/> (x when <paramref name="alongZ"/>, else z); <paramref name="fallback"/> without a road.
    /// </summary>
    static float RoadAt(Terrain terrain, bool alongZ, float line, float middle, float half, float fallback)
    {
        var data = terrain.terrainData;
        int paving = Array.FindIndex(data.terrainLayers, l => l != null && l.name.Contains("Paving"));
        float room = half - 7f, sum = 0f, weight = 0f;
        for (float t = -half; paving >= 0 && t <= half; t += 0.25f)
        {
            float x = alongZ ? line : middle + t, z = alongZ ? middle + t : line;
            int ax = Mathf.Clamp((int)((x - terrain.transform.position.x) / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int az = Mathf.Clamp((int)((z - terrain.transform.position.z) / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            float w = data.GetAlphamaps(ax, az, 1, 1)[0, 0, paving];
            sum += w * t;
            weight += w;
        }
        return middle + Mathf.Clamp(weight > 0.5f ? sum / weight : fallback - middle, -room, room);
    }

    /// <summary>Keeps the animals out of a castle: those inside move to the nearest free ground, their home with them.</summary>
    static void ClearAnimals(Rect area)
    {
        var herds = Object.FindFirstObjectByType<AnimalHerds>();
        if (herds == null) return;
        Undo.RecordObject(herds, "Build capital castles");
        if (!herds.blocked.Contains(area)) herds.blocked.Add(area);
        int moved = 0;
        foreach (var animal in herds.GetComponentsInChildren<KingdomAnimal>())
        {
            var p = animal.transform.position;
            if (!area.Contains(new Vector2(p.x, p.z))) continue;
            bool found = false;
            for (float r = 2f; r <= 40f && !found; r += 2f)
                for (int k = 0; k < 24 && !found; k++)
                {
                    float angle = k * Mathf.PI / 12f;
                    var q = p + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
                    if (!herds.Walkable(q)) continue;
                    q.y = herds.Height(q);
                    Undo.RecordObject(animal.transform, "Build capital castles");
                    Undo.RecordObject(animal, "Build capital castles");
                    animal.transform.position = animal.home = q;
                    EditorUtility.SetDirty(animal);
                    found = true;
                    moved++;
                }
        }
        EditorUtility.SetDirty(herds);
        if (moved > 0) Debug.Log("[Castles] " + moved + " animals moved out of a castle.");
    }
}
