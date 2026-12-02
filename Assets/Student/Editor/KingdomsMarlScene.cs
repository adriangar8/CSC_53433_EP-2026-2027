using System.Collections.Generic;
using System.IO;
using System.Linq;
using EvoSim;
using EvoSim.Neuro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Builds <c>KingdomsMARL.unity</c> from <c>Kingdoms.unity</c> (the board included): red learns with ML-Agents (MA-POCA,
/// <see cref="MarlBrain"/>), blue keeps evolving with the neural brain (as in KingdomsNeural), so training needs no model
/// servers. Red keeps its Kingdoms actions and senses (eat, hunt, follow, rest, mate, hide; Castle…); its sentence genes
/// are not read and do not mutate.
/// </summary>
/// <remarks>Menu: Tools ▸ Kingdoms ▸ Build MARL Scene. Kingdoms.unity is only copied, never changed.</remarks>
public static class KingdomsMarlScene
{
    public const string SourceScene = "Assets/EvoSim/Scenes/Kingdoms.unity";
    public const string ScenePath = "Assets/Student/Scenes/KingdomsMARL.unity";
    const string Trained = "red", Enemy = "blue";

    [MenuItem("Tools/Kingdoms/Build MARL Scene (red learns, blue evolves)")]
    static void BuildFromMenu()
    {
        string problem = Build();
        if (problem == null) Debug.Log("KingdomsMarlScene: wrote " + ScenePath);
        else Debug.LogError("KingdomsMarlScene: " + problem);
    }

    /// <summary>Copies Kingdoms.unity and sets the two armies up; null when the scene was written.</summary>
    public static string Build()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return "cancelled";
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        AssetDatabase.DeleteAsset(ScenePath);
        if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) return "could not copy " + SourceScene;
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var world = Object.FindFirstObjectByType<World>();
        if (world == null) return "no World";
        var species = world.GetComponentsInChildren<Species>(true).ToList();
        var red = species.FirstOrDefault(s => s.RequestedId == Trained);
        var blue = species.FirstOrDefault(s => s.RequestedId == Enemy);
        if (red == null || blue == null) return "no red or blue species";

        // Blue: a neural army, like KingdomsNeuralScene does (no servers needed).
        var names = new HashSet<string>(species.SelectMany(s => new[] { s.RequestedId, s.DisplayName }));
        var body = blue.GetComponentInChildren<Body>(true);
        Color color = body != null ? body.Color : Color.white;
        var nn = NeuralTemplates.Predator(blue, blue.RequestedId + "-nn", blue.DisplayName + " nn");
        Fit(nn, names);
        var b = nn.GetComponentInChildren<Body>(true);
        if (b != null) b.Configure(b.Prefab, color, b.Size);
        string id = blue.RequestedId, display = blue.DisplayName, goName = blue.gameObject.name;
        nn.transform.SetSiblingIndex(blue.transform.GetSiblingIndex());
        Object.DestroyImmediate(blue.gameObject);
        nn.SetNames(id, display);
        nn.gameObject.name = goName;
        var pairs = world.GetComponentInChildren<MatchedPairs>(true);
        if (pairs != null) Object.DestroyImmediate(pairs.gameObject);
        world.DefaultBrain = NeuralTemplates.BrainOf(world);

        // Red: the ML-Agents brain; no sentence mutation (the policy does not read the genes).
        foreach (var m in red.GetComponentsInChildren<LlmMutation>(true)) Object.DestroyImmediate(m);
        var brains = world.transform.Find("Brains");
        if (brains == null) return "no Brains object";
        var marlGo = new GameObject("MARL");
        marlGo.transform.SetParent(brains, false);
        var marl = marlGo.AddComponent<MarlBrain>();
        var so = new SerializedObject(red);
        so.FindProperty("brain").objectReferenceValue = marl;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Training runs: no tick limit; 2 ticks per FixedUpdate, which keeps running when Unity is not the focused window;
        // Freeze waits for blue's neural answers in place (EvoSim's Fast speed never resumes after a Responsive wait).
        var w = new SerializedObject(world);
        w.FindProperty("tickLimit").intValue = 0;
        w.FindProperty("runSpeed").enumValueIndex = (int)RunSpeed.PerFixedUpdate;
        w.FindProperty("ticksPerFixedUpdate").intValue = 2;
        w.FindProperty("waitMode").enumValueIndex = (int)WaitMode.Freeze;
        w.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        return EditorSceneManager.SaveScene(scene) ? null : "could not save " + ScenePath;
    }

    /// <summary>Same as KingdomsNeuralScene.Fit: rays and contacts follow what the diet eats (a soldier also grazes).</summary>
    static void Fit(Species nn, HashSet<string> speciesNames)
    {
        bool graze = false, strike = false, scavenge = false;
        var diet = nn.GetComponentInChildren<Diet>(true);
        if (diet != null)
            foreach (var e in diet.Entries)
            {
                string t = (e.target ?? "").Trim();
                if (t.StartsWith("carcass:")) scavenge = true;
                else if (speciesNames.Contains(t) || speciesNames.Contains(t.Replace("-nn", ""))) strike = true;
                else graze = true;
            }
        var kinds = new List<RayHitKind>();
        if (strike) kinds.Add(RayHitKind.Prey);
        if (graze) kinds.Add(RayHitKind.Food);
        kinds.Add(RayHitKind.Kin);
        if (scavenge) kinds.Add(RayHitKind.Carcass);
        kinds.Add(RayHitKind.Cover);
        kinds.Add(RayHitKind.Obstacle);
        nn.GetComponentInChildren<RayFanSense>(true).Configure(12, 360f, kinds.ToArray());
        var contacts = (graze ? NeuralContacts.Graze : 0) | (strike ? NeuralContacts.Strike : 0) | (scavenge ? NeuralContacts.Scavenge : 0);
        foreach (var a in nn.GetComponentsInChildren<NeuralAction>(true)) a.SetContacts(contacts);
    }
}
