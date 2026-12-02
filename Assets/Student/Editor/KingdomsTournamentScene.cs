using System.IO;
using EvoSim;
using EvoSim.Neuro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the tournament scene (T5) from the current neural Kingdoms scene (so the board probe comes along): the neural genome
/// of every army becomes an <see cref="ArmyGenomeGene"/> with the same settings and an empty army file (the standard founder
/// pool). A scenario sets the file and the origin label per variant (paths <c>red/Brain/ArmyGenomeGene/armyFile</c> and
/// <c>.../originLabel</c>). Head count, floor, cap and length are the scenario's (K07). Also adds <see cref="ContactStart"/>, off (T6b).
/// </summary>
public static class KingdomsTournamentScene
{
    public const string DefaultSource = "Assets/Student/Scenes/KingdomsNeural.unity";
    public const string DefaultOut = "Assets/Student/Scenes/KingdomsTournament.unity";

    [MenuItem("Tools/Kingdoms/Build Tournament Scene")]
    static void BuildFromMenu() => Debug.Log("KingdomsTournamentScene: " + Build());

    /// <summary>Copies <paramref name="sourceScene"/> to <paramref name="outScene"/> (overwritten) and swaps the genes.</summary>
    /// <returns>One line, or a line starting with FAILED.</returns>
    public static string Build(string sourceScene = DefaultSource, string outScene = DefaultOut)
    {
        if (SceneManager.GetSceneByPath(sourceScene).isLoaded || SceneManager.GetSceneByPath(outScene).isLoaded)
            return "FAILED: " + sourceScene + " or " + outScene + " is open in the editor: close it first";
        Directory.CreateDirectory(Path.GetDirectoryName(outScene));
        File.Copy(sourceScene, outScene, true);
        AssetDatabase.ImportAsset(outScene, ImportAssetOptions.ForceUpdate);
        var scene = EditorSceneManager.OpenScene(outScene, OpenSceneMode.Additive);
        try
        {
            World world = null;
            foreach (var root in scene.GetRootGameObjects())
                if ((world = root.GetComponentInChildren<World>(true)) != null) break;
            if (world == null) return "FAILED: no World in " + sourceScene;
            int swapped = 0;
            foreach (var old in world.GetComponentsInChildren<NeuralGenomeGene>(true))
            {
                if (old is ArmyGenomeGene) continue;
                var army = old.gameObject.AddComponent<ArmyGenomeGene>();
                var from = new SerializedObject(old);
                var to = new SerializedObject(army);
                var p = from.GetIterator();
                for (bool enter = true; p.NextVisible(enter); enter = false)
                    if (p.name != "m_Script") to.CopyFromSerializedProperty(p);
                to.ApplyModifiedPropertiesWithoutUndo();
                Object.DestroyImmediate(old);
                swapped++;
            }
            AddContactStart(world);
            EditorSceneManager.SaveScene(scene, outScene);
            return $"{outScene} built from {sourceScene}; {swapped} genes are army genes";
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
        }
    }

    /// <summary>Adds <see cref="ContactStart"/> (width 0 = off) as the first child of Phases; a scenario sets <c>ContactStart/width</c>.</summary>
    static void AddContactStart(World world)
    {
        if (world.GetComponentInChildren<ContactStart>(true) != null) return;
        var first = world.GetComponentInChildren<TickPhase>(true);
        if (first == null) return;
        var go = new GameObject("Contact start");
        go.transform.SetParent(first.transform.parent, false);
        go.AddComponent<ContactStart>();
        go.transform.SetSiblingIndex(0);
    }

    /// <summary>Command line: <c>-executeMethod KingdomsTournamentScene.RunCommandLine [-out path]</c>; builds, then validates the scene.</summary>
    public static void RunCommandLine()
    {
        var args = System.Environment.GetCommandLineArgs();
        string outScene = DefaultOut;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-out") outScene = args[i + 1];
        string built = Build(DefaultSource, outScene);
        Debug.Log("KingdomsTournamentScene: " + built);
        string v = built.StartsWith("FAILED") ? "skipped" : KingdomsNeuralScene.Validate(outScene);
        Debug.Log("KingdomsTournamentScene validate: " + v);
        if (Application.isBatchMode) EditorApplication.Exit(built.StartsWith("FAILED") || v.StartsWith("FAILED") ? 1 : 0);
    }
}
