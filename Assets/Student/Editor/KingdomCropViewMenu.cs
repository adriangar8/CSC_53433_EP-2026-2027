using System.Linq;
using EvoSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Tools ▸ Kingdoms ▸ Add Crop View: puts a <see cref="KingdomCropView"/> with the crop models in the open scene.</summary>
public static class KingdomCropViewMenu
{
    const string Models = "Assets/Student/Art/Farm/QuaterniusCrops/";

    [MenuItem("Tools/Kingdoms/Add Crop View")]
    public static void Add()
    {
        var world = Object.FindAnyObjectByType<World>();
        if (world == null) { Debug.LogError("Add Crop View: open a Kingdoms scene first."); return; }
        var view = Object.FindAnyObjectByType<KingdomCropView>();
        if (view == null)
        {
            var host = GameObject.Find("Run views");
            if (host == null) host = new GameObject("Run views");
            view = Undo.AddComponent<KingdomCropView>(host);
        }
        var gardens = Object.FindAnyObjectByType<KingdomGardens>();
        if (gardens == null) { Debug.LogError("Add Crop View: the scene has no KingdomGardens."); return; }
        Undo.RecordObject(gardens, "Add Crop View");
        // In the order of the crops below. Seconds at the watching speed of 5 ticks per second.
        gardens.Cycles = new[] { Cycle("Carrot", 15, 5), Cycle("Pumpkin", 18, 8), Cycle("Apple", 20, 10), Cycle("BushBerries", 16, 6) };
        EditorUtility.SetDirty(gardens);
        view.World = world;
        view.crops = new[] { Crop("Carrot", 0.6f), Crop("Pumpkin", 0.6f), Crop("Apple", 1.6f), Crop("BushBerries", 0.8f) };
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(view.gameObject.scene);
        Debug.Log("Add Crop View: done. Save the scene, then press Play.", view);
    }

    static KingdomGardens.CropCycle Cycle(string crop, int everySeconds, int growSeconds) =>
        new KingdomGardens.CropCycle { crop = crop, everyTicks = everySeconds * 5, growTicks = growSeconds * 5 };

    static KingdomCropView.Crop Crop(string name, float height) => new KingdomCropView.Crop
    {
        name = name,
        height = height,
        stages = Enumerable.Range(1, 4).Select(i => Load(name + "_" + i)).ToArray(),
        harvested = name == "Carrot" ? null : Load(name + "_Harvested"),
    };

    static GameObject Load(string name)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Models + name + ".fbx");
        if (model == null) Debug.LogError($"Add Crop View: {Models}{name}.fbx is missing.");
        return model;
    }
}
