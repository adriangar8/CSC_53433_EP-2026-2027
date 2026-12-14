using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Adds the drifting clouds (KingdomClouds) to the open scene, without rebuilding anything else in it.</summary>
public static class KingdomCloudsMenu
{
    const string MaterialPath = "Assets/Student/Scenery/KingdomCloud.mat";

    [MenuItem("Tools/Kingdoms/Add Clouds")]
    static void AddClouds()
    {
        var existing = Object.FindFirstObjectByType<KingdomClouds>(FindObjectsInactive.Include);
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("The scene has clouds already: change them in the Inspector.", existing);
            return;
        }

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            var shader = Shader.Find("Kingdoms/Cloud");
            if (shader == null)
            {
                Debug.LogError("Shader Kingdoms/Cloud was not found.");
                return;
            }
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, MaterialPath);
        }

        var origin = Vector2.zero;
        var size = new Vector2(384f, 384f);
        var terrain = Terrain.activeTerrain;
        if (terrain != null)
        {
            origin = new Vector2(terrain.transform.position.x, terrain.transform.position.z);
            size = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z);
        }

        var go = new GameObject("Clouds (scenery)");
        go.AddComponent<KingdomClouds>().Configure(material, origin, size);
        Undo.RegisterCreatedObjectUndo(go, "Add Clouds");
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }
}
