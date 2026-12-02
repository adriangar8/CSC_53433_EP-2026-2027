using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Inspector of the brush: settings are always editable, "Use" works in Play mode.</summary>
[CustomEditor(typeof(CastleWallBrush))]
public class CastleWallBrushEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var brush = (CastleWallBrush)target;
        EditorGUILayout.HelpBox("Play mode, press Use, then drag on the terrain; release to build. End near the start to close the loop.\n" +
                                "Shift-drag: deform more. Ctrl-drag: straighten (brush radius in metres).\n" +
                                "G: gate (while drawing or on a wall), Shift+G: remove gate. R: new seed. [ ]: amplitude. Z: undo.",
                                MessageType.Info);
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Toggle(brush.isActive(), "Use", "Button") != brush.isActive()) brush.toggle();
            if (GUILayout.Button("Undo last wall")) brush.Undo();
        }
        DrawDefaultInspector();
    }
}

/// <summary>Inspector of a built wall: rebuild or delete it in edit mode.</summary>
[CustomEditor(typeof(CastleWallStructure))]
public class CastleWallStructureEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var wall = (CastleWallStructure)target;
        if (EditorUtility.IsPersistent(wall)) return;
        if (wall.terrainData == null) { EditorGUILayout.HelpBox("No terrain data: this wall cannot be rebuilt.", MessageType.Warning); return; }
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Rebuild with these settings")) Rebuild(wall);
            if (GUILayout.Button("New fractal seed")) { wall.settings.seed++; Rebuild(wall); }
            if (GUILayout.Button("Delete wall and restore terrain") &&
                EditorUtility.DisplayDialog("Castle wall", "Delete this wall, its saved assets and its earthworks?", "Delete", "Cancel"))
            {
                CastleWallFactory.Remove(wall, new WallTerrainDataGrid(wall.terrainData, wall.terrainOrigin));
                CastleWallAssets.SaveTerrain(wall.terrainData);
                CastleWallAssets.Delete(wall.assetName);
                var scene = wall.gameObject.scene;
                DestroyImmediate(wall.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
                GUIUtility.ExitGUI();
            }
        }
    }

    static void Rebuild(CastleWallStructure wall)
    {
        var go = wall.gameObject;
        // Children of a prefab instance cannot be replaced: unpack, rebuild, reconnect.
        if (PrefabUtility.IsPartOfPrefabInstance(go))
            PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(go), PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
        bool save = !string.IsNullOrEmpty(wall.assetName);
        CastleWallFactory.Rebuild(wall, new WallTerrainDataGrid(wall.terrainData, wall.terrainOrigin), save);
        if (save)
        {
            CastleWallAssets.Save(wall);
            PrefabUtility.SaveAsPrefabAssetAndConnect(go, CastleWallAssets.PrefabPath(wall.assetName), InteractionMode.AutomatedAction);
        }
        else CastleWallAssets.SaveTerrain(wall.terrainData);
        EditorUtility.SetDirty(wall);
        EditorSceneManager.MarkSceneDirty(go.scene);
    }
}

/// <summary>Puts the walls drawn in Play mode into their scene once Play mode ends.</summary>
[InitializeOnLoad]
public static class CastleWallScenePlacer
{
    static CastleWallScenePlacer()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) PlacePending();
        };
    }

    [MenuItem("Medieval Times/Castle Walls/Place pending walls in scene")]
    public static void PlacePending()
    {
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var entry in CastleWallAssets.Pending)
        {
            var parts = entry.Split('|');
            if (parts.Length != 2 || parts[0] != scene.path) continue;
            Place(parts[1]);
            CastleWallAssets.Unqueue(parts[1]);
        }
    }

    /// <summary>Adds the selected wall prefabs to the open scene (e.g. after the pending list was lost).</summary>
    [MenuItem("Medieval Times/Castle Walls/Place selected wall prefabs")]
    public static void PlaceSelected()
    {
        foreach (var o in Selection.objects)
            if (o is GameObject go && go.GetComponent<CastleWallStructure>() != null && EditorUtility.IsPersistent(go))
                Place(AssetDatabase.GetAssetPath(go));
    }

    static void Place(string prefabPath)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) return;
        foreach (var w in Object.FindObjectsByType<CastleWallStructure>(FindObjectsSortMode.None))
            if (w.assetName == prefab.name) return; // already there
        var root = GameObject.Find("Castle Walls");
        if (root == null)
        {
            root = new GameObject("Castle Walls");
            Undo.RegisterCreatedObjectUndo(root, "Place castle walls");
        }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.SetParent(root.transform, true);
        Undo.RegisterCreatedObjectUndo(instance, "Place castle walls");
        EditorSceneManager.MarkSceneDirty(instance.scene);
        Debug.Log("[CastleWall] " + prefab.name + " placed in the scene. Save the scene to keep it.", instance);
    }
}
