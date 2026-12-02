using UnityEditor;
using UnityEngine;

// Inspector of the ancient road brush: the usual "Use" button (Play mode), undo, and the road network.
[CustomEditor(typeof(AncientRoadBrush))]
public class AncientRoadBrushEditor : BrushEditor
{
    public override void OnInspectorGUI()
    {
        var brush = (AncientRoadBrush)target;

        // BrushEditor shows the settings only while the brush is in use; here they are always shown
        if (!Application.isPlaying || !brush.isActive())
            DrawDefaultInspector();

        if (Application.isPlaying)
        {
            base.OnInspectorGUI();
            EditorGUILayout.HelpBox("Drag on the terrain and release to build a road. " + brush.cancelKey +
                                    " cancels a stroke, " + brush.undoKey + " undoes the last road.", MessageType.Info);
            using (new EditorGUI.DisabledScope(brush.UndoCount == 0))
            {
                if (GUILayout.Button("Undo last road (" + brush.UndoCount + ")"))
                    brush.UndoLast();
            }
        }
        else
        {
            EditorGUILayout.HelpBox("Enter Play mode and press Use to draw roads.", MessageType.None);
        }

        if (!brush.settings.useWaterLevel)
            EditorGUILayout.HelpBox("Use Water Level is off: roads carve straight through rivers.", MessageType.Warning);
        if (!string.IsNullOrEmpty(brush.LastMessage))
            EditorGUILayout.HelpBox(brush.LastMessage, MessageType.None);

        EditorGUILayout.Space();
        var network = brush.network;
        if (network == null)
        {
            if (!Application.isPlaying && GUILayout.Button("Create / find road network asset"))
            {
                var terrain = brush.GetComponent<Terrain>();
                if (terrain == null)
                    terrain = Terrain.activeTerrain;
                if (terrain != null)
                {
                    Undo.RecordObject(brush, "Assign road network");
                    brush.ResolveNetwork(terrain.terrainData);
                    EditorUtility.SetDirty(brush);
                }
            }
            return;
        }

        int bridges = 0;
        foreach (var site in network.BridgeSites)
            bridges++;
        EditorGUILayout.LabelField("Saved roads", network.Roads.Count + " (" + bridges + " bridge sites)");
        if (network.Roads.Count > 0 && GUILayout.Button("Clear saved road records") &&
            EditorUtility.DisplayDialog("Clear road records",
                "Forget all centrelines and bridge sites in '" + network.name + "'? The terrain is not changed.",
                "Clear", "Cancel"))
        {
            Undo.RecordObject(network, "Clear road records");
            network.Clear();
            network.Persist();
        }
    }
}
