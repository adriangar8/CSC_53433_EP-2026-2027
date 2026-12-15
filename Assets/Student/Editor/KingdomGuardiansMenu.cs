using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Kingdoms ▸ Add Guardians: puts <see cref="KingdomGuardians"/> on the scene's "Run views" object with the guardian
/// prefab and the sculpted mesh from Assets/Student/Art/Guardian/. It changes the open scene (it is left unsaved: save it yourself,
/// and tell whoever else edits that scene first).
/// </summary>
public static class KingdomGuardiansMenu
{
    const string Folder = "Assets/Student/Art/Guardian/";

    [MenuItem("Tools/Kingdoms/Add Guardians")]
    static void Add()
    {
        var host = GameObject.Find("Run views");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Guardian.prefab");
        if (host == null || prefab == null) { Debug.LogError("Add Guardians: needs a 'Run views' object in the scene and " + Folder + "Guardian.prefab."); return; }
        var view = host.GetComponent<KingdomGuardians>();
        if (view == null) view = Undo.AddComponent<KingdomGuardians>(host);
        var so = new SerializedObject(view);
        so.FindProperty("prefab").objectReferenceValue = prefab;
        so.FindProperty("upperMesh").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "Guardian_30k_sculpted.asset");
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(host.scene);
        Debug.Log("Add Guardians: done on '" + host.scene.name + "' (not saved).");
    }
}
