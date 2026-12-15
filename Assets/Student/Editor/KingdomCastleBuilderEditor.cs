using System.Collections.Generic;
using EvoSim;
using UnityEditor;
using UnityEngine;

/// <summary>The "Place buildings" button of <see cref="KingdomCastleBuilder"/> (Edit mode, undoable).</summary>
[CustomEditor(typeof(KingdomCastleBuilder))]
public class KingdomCastleBuilderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var builder = (KingdomCastleBuilder)target;
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Place buildings", GUILayout.Height(28))) Debug.Log("KingdomCastleBuilder: " + Place(builder));
            if (GUILayout.Button("Remove buildings")) Debug.Log("KingdomCastleBuilder: removed " + Clear(builder) + " objects");
        }
        EditorGUILayout.HelpBox("Every press of Place deletes this object's children and places the buildings again from the " +
                                "board. Ctrl+Z undoes a press. Place again after the board or the terrain changed.", MessageType.Info);
    }

    static int Clear(KingdomCastleBuilder builder)
    {
        int n = 0;
        for (int i = builder.transform.childCount - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(builder.transform.GetChild(i).gameObject);
            n++;
        }
        return n;
    }

    static string Place(KingdomCastleBuilder b)
    {
        var world = b.GetComponentInParent<World>(true);
        var board = world != null ? world.GetComponentInChildren<KingdomBoard>(true) : null;
        var terrain = world != null ? world.GetComponentInChildren<Terrain>(true) : null;
        if (board == null) return "FAILED: put this component on an object under the World (no KingdomBoard found)";
        if ((b.capitals && b.keep == null) || b.tower == null) return "FAILED: set the Keep and Tower models";

        Undo.SetCurrentGroupName("Place buildings");
        int group = Undo.GetCurrentGroup();
        Clear(b);

        var bounds = BoundsOfGround(board, terrain);
        var middle = bounds.center;
        var red = Group(b.transform, "Red");
        var blue = Group(b.transform, "Blue");
        var gardens = new List<RectInt>();
        foreach (var (r, _) in board.Gardens) gardens.Add(r);

        int keeps = 0, towers = 0, houses = 0;
        string previous = null;
        foreach (var (rect, owner) in board.Castles)
        {
            bool capital = owner != previous;                                   // each kingdom's first castle is its capital
            previous = owner;
            bool lower = owner == board.LowerKingdom;
            var parent = lower ? red : blue;
            var material = lower ? b.lowerKingdom : b.upperKingdom;
            Vector2 centre = rect.center;
            float side = Mathf.Min(rect.width, rect.height);
            float facing = Yaw(middle - centre) + b.doorYaw;

            if (capital && !b.capitals)
                continue;                                                       // the capital has its own walled castle
            if (capital)
            {
                Put(b.keep, parent, centre, facing, b.keepFill * side, terrain, b.teamSlot, material, (lower ? "Red" : "Blue") + " keep");
                keeps++;
                if (b.houses != null && b.houses.Length > 0)
                {
                    // Candidate spots on two rings round the square, every 15°, nearest the middle of the map first; a spot
                    // is kept when it is on the map, on gentle ground, off the gardens and clear of the houses already put.
                    float inner = 0.5f * Mathf.Sqrt(2f) * side + b.houseGap;
                    float start = Mathf.Atan2(middle.y - centre.y, middle.x - centre.x);
                    var taken = new List<Vector2>();
                    int placed = 0;
                    for (int ring = 0; ring < 2 && placed < b.housesPerCapital; ring++)
                        for (int k = 0; k < 24 && placed < b.housesPerCapital; k++)
                        {
                            int step = (k + 1) / 2 * (k % 2 == 0 ? 1 : -1);             // 0, -1, +1, -2, +2 ... around the front
                            float a = start + step * Mathf.PI / 12f + ring * Mathf.PI / 24f;
                            var at = centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (inner + ring * (b.houseSize + 1.5f));
                            if (!Inside(bounds, at, b.houseSize) || OnGarden(at, b.houseSize * 0.6f, gardens) || Steep(terrain, at, 20f)) continue;
                            if (taken.Exists(t => Vector2.Distance(t, at) < b.houseSize * 1.2f)) continue;
                            var model = b.houses[placed % b.houses.Length];
                            if (model == null) { placed++; continue; }
                            Put(model, parent, at, Yaw(centre - at) + b.doorYaw, b.houseSize, terrain, b.teamSlot, material, model.name);
                            taken.Add(at);
                            placed++;
                            houses++;
                        }
                }
            }
            else
            {
                Put(b.tower, parent, centre, facing, b.towerFill * side, terrain, b.teamSlot, material, (lower ? "Red" : "Blue") + " tower");
                towers++;
            }
        }
        Undo.CollapseUndoOperations(group);
        return $"{keeps} keeps, {towers} towers, {houses} houses placed on the board's castles";
    }

    static Transform Group(Transform parent, string name)
    {
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Place buildings");
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    /// <summary>A model scaled so its footprint's longer side is <paramref name="size"/>, centred at the point, on the ground.</summary>
    static void Put(GameObject model, Transform parent, Vector2 at, float yaw, float size, Terrain terrain, string slot, Material material, string name)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
        Undo.RegisterCreatedObjectUndo(go, "Place buildings");
        go.name = name;
        go.transform.SetParent(parent, false);
        // The model's own root rotation and scale stay (FBX files made Z-up carry a -90° turn about X): only a turn
        // about the vertical and a uniform factor are added on top.
        var baseRotation = model.transform.localRotation;
        var baseScale = model.transform.localScale;
        go.transform.SetPositionAndRotation(Vector3.zero, baseRotation);
        go.transform.localScale = baseScale;

        var box = Measure(go);                                                  // at the origin, upright, unscaled
        float longest = Mathf.Max(box.size.x, box.size.z);
        float scale = longest > 1e-6f ? size / longest : 1f;
        var turn = Quaternion.Euler(0f, yaw, 0f);
        var offset = turn * new Vector3(box.center.x, 0f, box.center.z) * scale; // the footprint's centre, from the pivot
        float ground = terrain != null ? terrain.SampleHeight(new Vector3(at.x, 0f, at.y)) + terrain.transform.position.y : 0f;
        go.transform.localScale = baseScale * scale;
        go.transform.SetPositionAndRotation(new Vector3(at.x - offset.x, ground - box.min.y * scale, at.y - offset.z), turn * baseRotation);

        if (material == null || string.IsNullOrEmpty(slot)) return;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            var materials = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null && materials[i].name.Contains(slot)) { materials[i] = material; changed = true; }
            if (changed) r.sharedMaterials = materials;
        }
    }

    static Bounds Measure(GameObject go)
    {
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
        var box = renderers[0].bounds;
        foreach (var r in renderers) box.Encapsulate(r.bounds);
        return box;
    }

    /// <summary>Yaw (degrees, Unity's: 0 = +Z, 90 = +X) of a direction on the ground plane (x, z).</summary>
    static float Yaw(Vector2 direction) => Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;

    static bool Inside(Rect r, Vector2 p, float margin) =>
        p.x > r.xMin + margin && p.y > r.yMin + margin && p.x < r.xMax - margin && p.y < r.yMax - margin;

    static bool Steep(Terrain terrain, Vector2 p, float degrees)
    {
        if (terrain == null || terrain.terrainData == null) return false;
        var o = terrain.transform.position;
        var s = terrain.terrainData.size;
        return terrain.terrainData.GetSteepness((p.x - o.x) / s.x, (p.y - o.z) / s.z) > degrees;
    }

    static bool OnGarden(Vector2 p, float radius, List<RectInt> gardens)
    {
        foreach (var r in gardens)
            if (p.x > r.xMin - radius && p.x < r.xMax + radius && p.y > r.yMin - radius && p.y < r.yMax + radius) return true;
        return false;
    }

    static Rect BoundsOfGround(KingdomBoard board, Terrain terrain)
    {
        if (terrain != null && terrain.terrainData != null)
        {
            var o = terrain.transform.position;
            var s = terrain.terrainData.size;
            return new Rect(o.x, o.z, s.x, s.z);
        }
        var ground = board.GetComponentInParent<World>(true).GetComponentInChildren<Ground>(true);
        return ground != null ? ground.Bounds : new Rect(0, 0, 192, 192);
    }
}
