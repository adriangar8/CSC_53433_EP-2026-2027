using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Scene view side of <see cref="MeshSculptBrush"/>: mouse strokes on the mesh, a disc under the cursor (and its mirror), one
/// Undo step per stroke, and the Save / Revert buttons. Alt+drag still orbits the view.
/// </summary>
[CustomEditor(typeof(MeshSculptBrush))]
public class MeshSculptBrushEditor : Editor
{
    /// <summary>Dabs of a drag are this far apart, in brush radii.</summary>
    const float DabSpacing = 0.15f;
    /// <summary>A dragged dab's share of a clicked one: about 1 / DabSpacing dabs overlap each point, so a groove is about one dent deep.</summary>
    const float DragShare = DabSpacing;
    const string SavedFolder = "Assets/Student/Sculpt/Meshes";      // for sources that are not project assets (built-in primitives)

    static bool sculpting = true;

    bool dragging;
    Vector3 centre;            // the stroke's centre, in the mesh's space
    int triangle;
    Plane dragPlane;           // Sweep: the plane the cursor moves on, through the grabbed point, facing the camera (world)
    Vector3 lastWorld;
    int undoGroup;

    MeshSculptBrush Brush => (MeshSculptBrush)target;

    void OnEnable() => Undo.undoRedoPerformed += Forget;
    void OnDisable() => Undo.undoRedoPerformed -= Forget;
    void Forget() { if (target != null) Brush.Forget(); }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        sculpting = EditorGUILayout.Toggle(new GUIContent("Sculpt in Scene view", "Off: the Scene view selects and moves objects as usual."), sculpting);
        EditorGUILayout.HelpBox("Left drag on the mesh. Sweep: drag the surface along, Shift+drag twists. Dent: Shift pulls out. "
                                + "Ctrl+Z undoes a whole stroke. The source mesh is never changed.", MessageType.None);
        var filter = Brush.GetComponent<MeshFilter>();
        using (new EditorGUI.DisabledScope(filter.sharedMesh == null || Brush.Source == null))
        {
            if (GUILayout.Button("Save sculpted mesh")) Debug.Log("MeshSculptBrush: saved " + Save(Brush, filter));
            if (GUILayout.Button("Revert to source"))
            {
                Undo.RecordObject(filter, "Revert sculpt");
                filter.sharedMesh = Brush.Source;
                Brush.Forget();
            }
        }
    }

    void OnSceneGUI()
    {
        var brush = Brush;
        var filter = brush.GetComponent<MeshFilter>();
        if (!sculpting || filter.sharedMesh == null) return;
        Event e = Event.current;
        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.alt) return;                                                   // Alt+drag orbits

        var toLocal = brush.transform.worldToLocalMatrix;
        Ray world = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        Ray local = new Ray(toLocal.MultiplyPoint3x4(world.origin), toLocal.MultiplyVector(world.direction));
        var core = brush.Core(filter.sharedMesh);
        float r = brush.ToLocal(brush.radius);
        bool hit = core.Raycast(local, out var point, out int tri);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when e.button == 0 && hit:
                core = BeginStroke(brush, filter);
                dragging = true;
                centre = point;
                triangle = tri;
                lastWorld = brush.transform.TransformPoint(point);
                dragPlane = new Plane(-SceneView.currentDrawingSceneView.camera.transform.forward, lastWorld);
                if (brush.tool != SculptTool.Sweep) Dab(brush, filter, core, point, tri, r, e.shift, 1f);
                GUIUtility.hotControl = id;
                e.Use();
                break;
            case EventType.MouseDown when e.button == 0:                     // off the mesh: select what is under the cursor, as usual
                Selection.activeGameObject = HandleUtility.PickGameObject(e.mousePosition, false);
                e.Use();
                break;
            case EventType.MouseDrag when dragging:
                if (brush.tool == SculptTool.Sweep) Sweep(brush, filter, core, world, r, e);
                else if (hit && (point - centre).magnitude > DabSpacing * r) { centre = point; Dab(brush, filter, core, point, tri, r, e.shift, DragShare); }
                e.Use();
                break;
            case EventType.MouseUp when dragging:
                dragging = false;
                GUIUtility.hotControl = 0;
                Undo.CollapseUndoOperations(undoGroup);
                e.Use();
                break;
            case EventType.MouseMove:
                HandleUtility.Repaint();
                break;
            case EventType.Repaint:
                if (hit || dragging) DrawDiscs(brush, core, dragging ? centre : point, dragging ? triangle : tri, r);
                break;
        }
    }

    /// <summary>One Undo group per stroke; the first stroke swaps the mesh for a copy, so the asset is never written.</summary>
    MeshSculpt BeginStroke(MeshSculptBrush brush, MeshFilter filter)
    {
        Undo.IncrementCurrentGroup();
        undoGroup = Undo.GetCurrentGroup();
        var mesh = filter.sharedMesh;
        if (mesh == brush.Source || AssetDatabase.Contains(mesh))
        {
            if (brush.Source == null) { Undo.RecordObject(brush, "Sculpt"); brush.Source = mesh; }
            var copy = Instantiate(mesh);
            copy.name = mesh.name;
            Undo.RegisterCreatedObjectUndo(copy, "Sculpt");
            Undo.RecordObject(filter, "Sculpt");
            filter.sharedMesh = copy;
        }
        Undo.SetCurrentGroupName("Sculpt stroke");
        Undo.RegisterCompleteObjectUndo(filter.sharedMesh, "Sculpt stroke");   // one copy of the mesh per stroke, not one per dab
        return brush.Core(filter.sharedMesh);
    }

    /// <summary>One Dent or Smooth dab; <paramref name="share"/> is 1 for a click, less for the dabs of a drag.</summary>
    void Dab(MeshSculptBrush brush, MeshFilter filter, MeshSculpt core, Vector3 at, int tri, float r, bool shift, float share)
    {
        if (brush.tool == SculptTool.Dent) core.Dent(at, tri, r, (shift ? -0.6f : 0.6f) * share * brush.strength * r);
        else core.Smooth(at, tri, r, share * brush.strength);
        Write(filter, core);
    }

    void Sweep(MeshSculptBrush brush, MeshFilter filter, MeshSculpt core, Ray world, float r, Event e)
    {
        if (e.shift)
            core.Sweep(centre, triangle, r, Vector3.zero, core.TriangleNormal(triangle), e.delta.x * 2f * brush.strength);
        else
        {
            if (!dragPlane.Raycast(world, out float t)) return;
            Vector3 now = world.GetPoint(t);
            Vector3 move = brush.transform.InverseTransformVector(now - lastWorld);
            lastWorld = now;
            core.Sweep(centre, triangle, r, move, Vector3.up, 0f);
            centre += move;
        }
        Write(filter, core);
    }

    static void Write(MeshFilter filter, MeshSculpt core)
    {
        var mesh = filter.sharedMesh;
        mesh.vertices = core.Vertices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var collider = filter.GetComponent<MeshCollider>();
        if (collider != null && collider.sharedMesh == mesh) { collider.sharedMesh = null; collider.sharedMesh = mesh; }
    }

    static void DrawDiscs(MeshSculptBrush brush, MeshSculpt core, Vector3 point, int tri, float r)
    {
        var tr = brush.transform;
        Vector3 n = core.TriangleNormal(tri);
        Handles.color = brush.tool == SculptTool.Sweep ? Color.cyan : brush.tool == SculptTool.Dent ? new Color(1f, 0.6f, 0.2f) : Color.green;
        Handles.DrawWireDisc(tr.TransformPoint(point), tr.TransformDirection(n), brush.radius);
        if (!brush.mirror) return;
        Handles.color *= new Color(1f, 1f, 1f, 0.5f);
        Handles.DrawWireDisc(tr.TransformPoint(new Vector3(-point.x, point.y, point.z)), tr.TransformDirection(new Vector3(-n.x, n.y, n.z)), brush.radius);
    }

    /// <summary>Writes the mesh as &lt;source name&gt;_sculpted.asset next to the source asset (overwriting an earlier save) and uses it.</summary>
    static string Save(MeshSculptBrush brush, MeshFilter filter)
    {
        var source = brush.Source;
        string sourcePath = AssetDatabase.GetAssetPath(source);
        string folder = sourcePath.StartsWith("Assets/") ? Path.GetDirectoryName(sourcePath).Replace('\\', '/') : SavedFolder;
        if (!AssetDatabase.IsValidFolder(folder))
        {
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
        }
        string path = $"{folder}/{source.name}_sculpted.asset";
        var copy = Instantiate(filter.sharedMesh);
        copy.name = source.name + "_sculpted";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        Mesh saved;
        if (existing != null) { EditorUtility.CopySerialized(copy, existing); DestroyImmediate(copy); saved = existing; }
        else { AssetDatabase.CreateAsset(copy, path); saved = copy; }
        AssetDatabase.SaveAssets();
        Undo.RecordObject(filter, "Use sculpted mesh");
        filter.sharedMesh = saved;
        brush.Forget();
        return path;
    }
}
