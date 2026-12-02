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
            if (GUILayout.Button("Shape terrain (heights)", GUILayout.Height(28)))
            {
                Undo.RegisterCompleteObjectUndo(data, "Shape terrain");
                Debug.Log("KingdomTerrainShaper: " + shaper.Shape());
                EditorUtility.SetDirty(data);
            }
            if (GUILayout.Button("Paint terrain (textures)", GUILayout.Height(28)))
            {
                Undo.RegisterCompleteObjectUndo(data, "Paint terrain");
                Debug.Log("KingdomTerrainShaper: " + shaper.Paint());
                EditorUtility.SetDirty(data);
            }
        }
        EditorGUILayout.HelpBox("Edit mode only. Ctrl+Z undoes a button. Shape first, then touch up by hand, then Paint " +
                                "(painting again overwrites hand-painted textures). Flat-colour layers: Tools > Kingdoms > " +
                                "Create Low-Poly Terrain Layers.", MessageType.Info);
    }
}
