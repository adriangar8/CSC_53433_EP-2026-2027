using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Adds the scenery butterflies (KingdomButterflies) to the open scene, without rebuilding anything else in it.</summary>
public static class KingdomButterfliesMenu
{
    const string Art = "Assets/Student/Art/Butterflies/";

    [MenuItem("Tools/Kingdoms/Add Butterflies")]
    static void AddButterflies()
    {
        var existing = Object.FindFirstObjectByType<KingdomButterflies>(FindObjectsInactive.Include);
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("The scene has butterflies already: change them in the Inspector.", existing);
            return;
        }

        var swallowtail = AssetDatabase.LoadAssetAtPath<TextAsset>(Art + "Swallowtail.json");
        var tiger = AssetDatabase.LoadAssetAtPath<TextAsset>(Art + "Tiger.json");
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + "Tiger.png");
        var shader = Shader.Find("Kingdoms/Butterfly");
        if (swallowtail == null || tiger == null || texture == null || shader == null)
        {
            Debug.LogError("Butterflies: a file in " + Art + " or the shader Kingdoms/Butterfly is missing.");
            return;
        }

        var go = new GameObject("Butterflies (scenery)");
        go.AddComponent<KingdomButterflies>().Configure(swallowtail, tiger, texture, shader);
        Undo.RegisterCreatedObjectUndo(go, "Add Butterflies");
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }
}
