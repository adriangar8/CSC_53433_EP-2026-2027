using UnityEditor;
using UnityEngine;

/// <summary>The two buttons of <see cref="KingdomTerrainShaper"/>: Shape terrain and Paint terrain (Edit mode, undoable).</summary>
[CustomEditor(typeof(KingdomTerrainShaper))]
public class KingdomTerrainShaperEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var shaper = (KingdomTerrainShaper)target;
        var data = shaper.GetComponent<Terrain>().terrainData;
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(Application.isPlaying || data == null))
        {
            if (GUILayout.Button("Shape terrain (heights, erosion)", GUILayout.Height(28)))
            {
                Undo.RegisterCompleteObjectUndo(data, "Shape terrain");
                if (shaper.Board != null) Undo.RecordObject(shaper.Board, "Shape terrain");
                EditorUtility.DisplayProgressBar("Kingdom terrain", $"Shaping and eroding ({shaper.erosionIterations} steps)...", 0.5f);
                try { Debug.Log("KingdomTerrainShaper: " + shaper.Shape()); }
                finally { EditorUtility.ClearProgressBar(); }
                EditorUtility.SetDirty(data);
                if (shaper.Board != null) EditorUtility.SetDirty(shaper.Board);
            }
            if (GUILayout.Button("Level squares (after hand edits)", GUILayout.Height(28)))
            {
                Undo.RegisterCompleteObjectUndo(data, "Level squares");
                if (shaper.Board != null) Undo.RecordObject(shaper.Board, "Level squares");
                Debug.Log("KingdomTerrainShaper: " + shaper.LevelSquares());
                EditorUtility.SetDirty(data);
            }
            if (GUILayout.Button("Paint terrain (textures)", GUILayout.Height(28)))
            {
                Undo.RegisterCompleteObjectUndo(data, "Paint terrain");
                Debug.Log("KingdomTerrainShaper: " + shaper.Paint());
                EditorUtility.SetDirty(data);
            }
        }
        EditorGUILayout.HelpBox("Edit mode only. Ctrl+Z undoes a button. Order: Shape (land, erosion, then the squares levelled on " +
                                "it), hand edits if any and then Level squares, then Paint (water where it collects; painting again " +
                                "overwrites hand-painted textures). Shape again throws away hand edits. " +
                                "Flat-colour layers: Tools > Kingdoms > Create Low-Poly Terrain Layers.", MessageType.Info);
    }
}
