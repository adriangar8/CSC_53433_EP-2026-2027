using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Kingdoms ▸ Build Guardian: makes Guardian_Stone.mat and Guardian.prefab from the decimated Meshy model in
/// Assets/Student/Art/Guardian/ (feet on y = 0, centred, scaled to <see cref="Height"/> meters, no collider). Run again to rebuild.
/// </summary>
public static class GuardianBuilder
{
    const string Folder = "Assets/Student/Art/Guardian";
    const float Height = 4f;                  // about two knights tall

    [MenuItem("Tools/Kingdoms/Build Guardian")]
    static void Build()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Guardian_30k.obj");
        if (mesh == null) { Debug.LogError("GuardianBuilder: " + Folder + "/Guardian_30k.obj not found."); return; }
        var stone = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Guardian_Stone.mat");
        if (stone == null)
        {
            stone = new Material(Shader.Find("Standard")) { color = new Color(0.72f, 0.72f, 0.70f) };
            stone.SetFloat("_Glossiness", 0.05f);
            AssetDatabase.CreateAsset(stone, Folder + "/Guardian_Stone.mat");
        }
        var b = mesh.bounds;
        float s = Height / b.size.y;
        var root = new GameObject("Guardian");
        var body = new GameObject("Statue");
        body.transform.SetParent(root.transform, false);
        body.transform.localScale = Vector3.one * s;
        body.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z) * s;
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = stone;
        PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Guardian.prefab");
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("GuardianBuilder: Guardian.prefab, scale " + s);
    }

    /// <summary>
    /// Tools ▸ Kingdoms ▸ Sculpt Guardian Variant: the same strokes one would make with the brush, scripted so they can be
    /// replayed: Smooth on the mane, a 30° Sweep twist of the head, three Dent scars. Mirror off, the plinth locked. Writes
    /// Guardian_30k_sculpted.asset (the source stays untouched). Coordinates are the OBJ's own (centimetres, y up, the lion faces +z).
    /// </summary>
    [MenuItem("Tools/Kingdoms/Sculpt Guardian Variant")]
    static void Sculpt()
    {
        var source = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Guardian_30k.obj");
        if (source == null) { Debug.LogError("GuardianBuilder: Guardian_30k.obj not found."); return; }
        var core = new MeshSculpt(source.vertices, source.triangles) { Mirror = false, BaseLock = 50f };   // the plinth (y < -45) stays put

        Vector3 Hit(Vector3 from, Vector3 to)
        {
            if (!core.Raycast(new Ray(from, (to - from).normalized), out var point, out _)) Debug.LogWarning("GuardianBuilder: a stroke missed " + to);
            return point;
        }
        void Smooth(Vector3 from, Vector3 to)
        {
            var q = Hit(from, to);
            core.Smooth(q, -1, 15f, 0.6f);
        }
        void Dent(Vector3 from, Vector3 to, float radius, float depth)
        {
            core.Raycast(new Ray(from, (to - from).normalized), out var q, out int t);
            if (t >= 0) core.Dent(q, t, radius, depth);
        }

        // 1. clean the noisy mane
        for (int i = 0; i < 3; i++)
        {
            Smooth(new Vector3(-30, 100, 70), new Vector3(-15, 80, 25));
            Smooth(new Vector3(30, 100, 70), new Vector3(15, 80, 25));
            Smooth(new Vector3(0, 130, 10), new Vector3(0, 90, 15));
        }
        // 2. head turned about 30 degrees about the vertical axis through the neck
        core.Sweep(new Vector3(0f, 72f, 30f), -1, 45f, Vector3.zero, Vector3.up, 30f);
        // 3. battle scars: mane, shoulder, shield on the plinth
        Dent(new Vector3(-80, 85, 20), new Vector3(-30, 75, 20), 9f, 3.5f);
        Dent(new Vector3(60, 60, 60), new Vector3(20, 40, 15), 8f, 3f);
        Dent(new Vector3(0, -70, 120), new Vector3(0, -70, 0), 10f, 3f);

        var copy = Object.Instantiate(source);
        copy.name = source.name + "_sculpted";
        copy.vertices = core.Vertices;
        copy.RecalculateNormals();
        copy.RecalculateBounds();
        AssetDatabase.CreateAsset(copy, Folder + "/Guardian_30k_sculpted.asset");
        AssetDatabase.SaveAssets();
        Debug.Log("GuardianBuilder: Guardian_30k_sculpted.asset written");
    }
}
