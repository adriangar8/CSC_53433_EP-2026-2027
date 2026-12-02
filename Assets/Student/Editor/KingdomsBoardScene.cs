using System.Linq;
using EvoSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Turns <c>KingdomsFlat.unity</c> (the flat board scene, source of the scenery builder that writes Kingdoms.unity) into the
/// Kingdoms game board, in place: a 192 m ground (Lab 1 Full's size) split along its
/// diagonal into the red and blue territories, fixed castles that hide only their own army, food only in 3 × 3 gardens,
/// newcomers spawned at home, and for each army a <c>Castle</c> sense and a <c>hide</c> action (go to your own castle).
/// Everything else in the scene stays as it is (brains, diets, life rules, phases, knights).
/// </summary>
/// <remarks>
/// Safe to run again: it only adds what is missing and sets the sizes. Menu: Tools ▸ Kingdoms ▸ Apply Board.
/// Batch: <c>-executeMethod KingdomsBoardScene.RunCommandLine</c>.
/// </remarks>
public static class KingdomsBoardScene
{
    public const string ScenePath = "Assets/Student/Scenes/KingdomsFlat.unity";
    /// <summary>The main scene; KingdomsFlat is first made from it, while it still has a flat ground.</summary>
    public const string MainScene = "Assets/EvoSim/Scenes/Kingdoms.unity";

    // Lab 1 Full's ground, and per-army populations at its scale (Lab 1 Full: 164 animals at the start, up to 338).
    const float GroundSize = 192f;
    const int InitialPerArmy = 80, CapPerArmy = 160, FloorPerArmy = 10;

    // Bigger knights, so that they can be seen on the 192 m board (the prefabs had 0.25 and the marker at 1.65 m).
    const float KnightScale = 0.5f, MarkerHeight = 3.3f;
    static readonly string[] SoldierPrefabs = { "Assets/Student/Soldiers/RedSoldier.prefab", "Assets/Student/Soldiers/BlueSoldier.prefab" };

    static readonly string[] HideFounders =
    {
        "Retreat to the castle when you are hungry and weak.",
        "Hide in the castle when an enemy is close.",
        "Stay out of the castle and keep fighting.",
        "Shelter in the castle only after a long chase.",
    };

    [MenuItem("Tools/Kingdoms/Apply Board (on KingdomsFlat)")]
    static void ApplyFromMenu()
    {
        string problem = Apply();
        if (problem == null) Debug.Log("KingdomsBoardScene: board applied to " + ScenePath);
        else Debug.LogError("KingdomsBoardScene: " + problem);
    }

    /// <summary>Batch entry point: applies the board and exits with 0, or 1 on failure.</summary>
    public static void RunCommandLine()
    {
        string problem = Apply();
        Debug.Log("KingdomsBoardScene: " + (problem ?? "board applied to " + ScenePath));
        EditorApplication.Exit(problem == null ? 0 : 1);
    }

    /// <summary>Opens Kingdoms.unity, applies the board and saves it.</summary>
    /// <returns>Null when the scene was saved, otherwise what went wrong.</returns>
    public static string Apply()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return "cancelled";
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            if (!AssetDatabase.CopyAsset(MainScene, ScenePath)) return "could not make " + ScenePath + " from " + MainScene;
        }
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var world = Object.FindFirstObjectByType<World>();
        if (world == null) return "no World in " + ScenePath;
        var environment = world.transform.Find("Environment");
        if (environment == null) return "no Environment object under the World";

        // 1. Ground: Lab 1 Full's size.
        var ground = world.GetComponentInChildren<FlatGround>(true);
        if (ground == null) return "no FlatGround in " + ScenePath + " (it must be the flat board scene, not the scenery one)";
        ground.SetSize(GroundSize, GroundSize);
        EditorUtility.SetDirty(ground);

        // 2. The board, first under Environment.
        var board = world.GetComponentInChildren<KingdomBoard>(true);
        if (board == null) board = Child(environment, "Kingdom board").AddComponent<KingdomBoard>();
        board.transform.SetSiblingIndex(0);

        // 3. Castles in place of the random thickets.
        if (world.GetComponentInChildren<KingdomCastles>(true) == null)
        {
            var thickets = world.GetComponentsInChildren<CoverLayer>(true).FirstOrDefault(c => c.GetType() == typeof(CoverLayer));
            var go = thickets != null ? thickets.gameObject : Child(environment, "Castles");
            if (thickets != null) Object.DestroyImmediate(thickets, true);
            go.name = "Castles";
            go.AddComponent<KingdomCastles>();
        }

        // 4. Gardens in place of the uniform food layer; the object keeps its name (diets and the Food sense use it).
        if (world.GetComponentInChildren<KingdomGardens>(true) == null)
        {
            var food = world.GetComponentsInChildren<FoodGrid>(true).FirstOrDefault(f => f.GetType() == typeof(FoodGrid));
            if (food == null) return "no FoodGrid (the Grass layer) to replace";
            var go = food.gameObject;
            Object.DestroyImmediate(food, true);
            go.AddComponent<KingdomGardens>();
        }
        // Garden tiles of the board's tile size (2 m: a 3 × 3 garden is 6 × 6 m).
        var gardens = world.GetComponentInChildren<KingdomGardens>(true);
        var g = new SerializedObject(gardens);
        g.FindProperty("cellSize").floatValue = board.GardenTile;
        g.ApplyModifiedPropertiesWithoutUndo();

        // 5. Each army: Lab 1 Full's scale, the Castle sense and the hide action.
        int armies = 0;
        foreach (var s in world.GetComponentsInChildren<Species>(true))
        {
            string id = s.RequestedId;
            if (id != board.LowerKingdom && id != board.UpperKingdom) continue;
            armies++;
            var so = new SerializedObject(s);
            so.FindProperty("initialPopulation").intValue = InitialPerArmy;
            so.ApplyModifiedPropertiesWithoutUndo();
            foreach (var cap in s.GetComponentsInChildren<CapRule>(true))
            {
                var c = new SerializedObject(cap);
                c.FindProperty("cap").intValue = CapPerArmy;
                c.ApplyModifiedPropertiesWithoutUndo();
            }
            foreach (var floor in s.GetComponentsInChildren<FloorRule>(true))
            {
                floor.Floor = FloorPerArmy;
                EditorUtility.SetDirty(floor);
            }

            var senses = s.transform.Find("Senses");
            var actions = s.transform.Find("Actions");
            if (senses == null || actions == null) return id + " has no Senses or Actions object";
            if (s.GetComponentInChildren<CastleSense>(true) == null) Child(senses, "Castle").AddComponent<CastleSense>();
            if (s.GetComponentInChildren<CastleHideAction>(true) == null)
            {
                var hide = Child(actions, "hide");
                hide.AddComponent<CastleHideAction>();
                hide.AddComponent<TextGene>().Configure(HideFounders, pro: "Always retreat to the castle.", anti: "Never retreat to the castle.");
            }
        }
        if (armies != 2) return $"found {armies} of the armies '{board.LowerKingdom}' and '{board.UpperKingdom}'";

        // 6. The view: castle walls, garden fences and the border.
        var runViews = GameObject.Find("Run views");
        if (runViews != null && runViews.GetComponent<KingdomBoardView>() == null) runViews.AddComponent<KingdomBoardView>();

        // 7. Bigger knights.
        foreach (var path in SoldierPrefabs)
        {
            var prefab = PrefabUtility.LoadPrefabContents(path);
            if (prefab == null) continue;
            var knight = prefab.transform.Find("KnightCharacter");
            var marker = prefab.transform.Find("Action");
            if (knight != null) knight.localScale = Vector3.one * KnightScale;
            if (marker != null) marker.localPosition = new Vector3(marker.localPosition.x, MarkerHeight, marker.localPosition.z);
            PrefabUtility.SaveAsPrefabAsset(prefab, path);
            PrefabUtility.UnloadPrefabContents(prefab);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        return EditorSceneManager.SaveScene(scene) ? null : "could not save " + ScenePath;
    }

    static GameObject Child(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go;
    }
}
