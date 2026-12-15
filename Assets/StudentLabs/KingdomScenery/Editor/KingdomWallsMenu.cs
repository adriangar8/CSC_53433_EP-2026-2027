using System.Collections.Generic;
using EvoSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools ▸ Kingdoms ▸ Walls Into Simulation: makes the capitals' walls (Build Capital Castles) block the soldiers. The
/// World's ground becomes a <see cref="KingdomGround"/> and each army's locomotion a <see cref="KingdomLocomotion"/>
/// (their settings kept), and the walls' shape and gates are copied into the ground. Run it again after the castles are
/// rebuilt. It changes the open scene and leaves it unsaved.
/// </summary>
public static class KingdomWallsMenu
{
    [MenuItem("Tools/Kingdoms/Walls Into Simulation")]
    static void FromMenu() => Debug.Log("[Walls] " + Apply());

    /// <summary>Does it on the open scene; returns what was done.</summary>
    public static string Apply()
    {
        if (Application.isPlaying) return "FAILED: not in Play mode";
        var world = Object.FindFirstObjectByType<World>();
        if (world == null) return "FAILED: no World in the open scene";
        var ground = world.GetComponentInChildren<Ground>(true);
        if (!(ground is TerrainGround)) return "FAILED: the World's ground is not a TerrainGround";

        if (!(ground is KingdomGround)) ground = (Ground)Swap(ground, typeof(KingdomGround));
        int locomotions = 0;
        foreach (var species in world.GetComponentsInChildren<Species>(true))
        {
            var l = species.GetComponentInChildren<Locomotion>(true);
            if (l != null && l.GetType() == typeof(KinematicLocomotion)) Swap(l, typeof(KingdomLocomotion));
            if (species.GetComponentInChildren<Locomotion>(true) is KingdomLocomotion) locomotions++;
        }

        var kg = (KingdomGround)ground;
        var list = new List<KingdomGround.Enclosure>();
        foreach (var wall in Object.FindObjectsByType<CastleWallStructure>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
        {
            if (!wall.closed || wall.Gates.Count == 0) continue;
            var t = wall.transform;
            var e = new KingdomGround.Enclosure { name = wall.name, halfWidth = wall.Footprint.halfWidth };
            var line = wall.Centreline();
            e.outline = new Vector2[line.Length];
            for (int i = 0; i < line.Length; i++) e.outline[i] = new Vector2(line[i].x, line[i].z);
            Vector2 World2(Vector2 local) { var p = t.TransformPoint(new Vector3(local.x, 0f, local.y)); return new Vector2(p.x, p.z); }
            Vector2 Dir(Vector2 local) { var d = t.TransformDirection(new Vector3(local.x, 0f, local.y)); return new Vector2(d.x, d.z).normalized; }
            float min = float.MaxValue;
            var box = new Rect();
            void Grow(Vector2 p, float r)
            {
                var b = new Rect(p.x - r, p.y - r, 2f * r, 2f * r);
                if (min == float.MaxValue) { box = b; min = 0f; }
                else box = Rect.MinMaxRect(Mathf.Min(box.xMin, b.xMin), Mathf.Min(box.yMin, b.yMin), Mathf.Max(box.xMax, b.xMax), Mathf.Max(box.yMax, b.yMax));
            }
            float pad = e.halfWidth + kg.Clearance + 0.5f;
            foreach (var s in wall.Footprint.segments)
            {
                var a = World2(new Vector2(s.x, s.y));
                var b = World2(new Vector2(s.z, s.w));
                e.segments.Add(new Vector4(a.x, a.y, b.x, b.y));
                Grow(a, pad);
                Grow(b, pad);
            }
            foreach (var d in wall.Footprint.discs)
            {
                var c = World2(new Vector2(d.x, d.y));
                e.discs.Add(new Vector3(c.x, c.y, d.z));
                Grow(c, d.z + kg.Clearance + 0.5f);
            }
            foreach (var p in e.outline) Grow(p, pad);
            foreach (var g in wall.Gates)
                e.gates.Add(new KingdomGround.Gate { centre = World2(g.centre), outward = Dir(g.outward), tangent = Dir(g.tangent), width = g.width });
            e.box = box;
            list.Add(e);
        }
        Undo.RecordObject(kg, "Walls Into Simulation");
        kg.SetEnclosures(list);
        EditorUtility.SetDirty(kg);
        EditorSceneManager.MarkSceneDirty(kg.gameObject.scene);
        int gates = 0;
        foreach (var e in list) gates += e.gates.Count;
        return $"{list.Count} walled capitals ({gates} gates) copied into the ground; {locomotions} armies use KingdomLocomotion (scene not saved)";
    }

    // Changes a component's script to a subclass, keeping its settings and every reference to it.
    static Component Swap(Component c, System.Type type)
    {
        MonoScript script = null;
        foreach (var guid in AssetDatabase.FindAssets(type.Name + " t:MonoScript"))
        {
            var s = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guid));
            if (s != null && s.GetClass() == type) { script = s; break; }
        }
        if (script == null) throw new System.InvalidOperationException("no script for " + type.Name);
        var go = c.gameObject;                                   // the old object is gone once its script changes
        var so = new SerializedObject(c);
        so.FindProperty("m_Script").objectReferenceValue = script;
        so.ApplyModifiedProperties();
        return go.GetComponent(type);
    }
}
