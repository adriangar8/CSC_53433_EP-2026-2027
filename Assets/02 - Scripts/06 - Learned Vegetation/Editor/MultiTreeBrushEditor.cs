using UnityEditor;
using UnityEngine;

// Inspector of MultiTreeBrush. On the Kingdoms terrain the course's "Use" button cannot work (no painting set-up,
// no Play mode needed), so the settings are always shown, with buttons for the Edit-mode tools.
// Elsewhere it behaves like the other brushes.
[CustomEditor(typeof(MultiTreeBrush), true)]
public class MultiTreeBrushEditor : BrushEditor
{
    public override void OnInspectorGUI()
    {
        if (!((MultiTreeBrush)target).GetComponent<KingdomTerrainShaper>())
        {
            base.OnInspectorGUI();
            return;
        }
        DrawDefaultInspector();
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Paint in Scene view (on / off)"))
                EditorApplication.ExecuteMenuItem("Tools/Kingdoms/Tree Brush");
            if (GUILayout.Button("Plant whole terrain"))
                EditorApplication.ExecuteMenuItem("Tools/Kingdoms/Plant Learned Trees");
            if (GUILayout.Button("Remove learned trees"))
                EditorApplication.ExecuteMenuItem("Tools/Kingdoms/Remove Learned Trees");
        }
    }
}
