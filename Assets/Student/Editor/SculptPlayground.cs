using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tools ▸ Kingdoms ▸ Sculpt Playground: a scene to try the sculpt brush (<see cref="MeshSculptBrush"/>), with two dense meshes
/// (a clay ball and a clay pillar on the ground, both symmetric about their x = 0 plane), matte clay and raking light. The meshes,
/// material and scene go to Assets/Student/Sculpt/Playground/; building again replaces them. The scene is added next to the open
/// ones and made active (nothing open is closed or lost); close the others from the Hierarchy when you like.
/// </summary>
public static class SculptPlayground
{
    const string Folder = "Assets/Student/Sculpt/Playground";
    const string ScenePath = Folder + "/SculptPlayground.unity";

    [MenuItem("Tools/Kingdoms/Sculpt Playground")]
    static void Build()
    {
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (string.IsNullOrEmpty(SceneManager.GetSceneAt(i).path) && SceneManager.GetSceneAt(i).isDirty)
            {
                Debug.LogError("SculptPlayground: an untitled scene has unsaved changes: save it or open another scene first.");
                return;
            }
        var active = SceneManager.GetActiveScene();
        bool alone = SceneManager.sceneCount == 1 && ((string.IsNullOrEmpty(active.path) && !active.isDirty) || active.path == ScenePath);
        var old = SceneManager.GetSceneByPath(ScenePath);
        if (!alone && old.isLoaded) EditorSceneManager.CloseScene(old, true);
        Directory.CreateDirectory(Folder);
        // a blank untitled scene or the playground itself is replaced; any other open scene stays, the playground is added next to it
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, alone ? NewSceneMode.Single : NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        var clay = new Material(Shader.Find("Standard")) { name = "Clay", color = new Color(0.78f, 0.62f, 0.5f) };
        clay.SetFloat("_Glossiness", 0.15f);
        AssetDatabase.CreateAsset(clay, Folder + "/Clay.mat");

        var ball = Place("Clay Ball", Save(Ball(0.5f, 64, 128), "ClayBall"), clay, new Vector3(-0.9f, 0.5f, 0f));
        var ballBrush = ball.AddComponent<MeshSculptBrush>();
        ballBrush.radius = 0.15f;

        var pillar = Place("Clay Pillar", Save(Pillar(0.3f, 1.2f, 96, 64, 12), "ClayPillar"), clay, new Vector3(0.9f, 0.002f, 0f));   // 2 mm up: no flicker with the ground
        var pillarBrush = pillar.AddComponent<MeshSculptBrush>();
        pillarBrush.radius = 0.15f;
        pillarBrush.baseLock = 0.15f;                                         // the bottom 15 cm stays flat on the ground

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
        var grey = new Material(Shader.Find("Standard")) { name = "Ground", color = new Color(0.35f, 0.36f, 0.38f) };
        AssetDatabase.CreateAsset(grey, Folder + "/Ground.mat");
        ground.GetComponent<MeshRenderer>().sharedMaterial = grey;

        var key = new GameObject("Key light").AddComponent<Light>();
        key.type = LightType.Directional;
        key.transform.SetPositionAndRotation(new Vector3(-2.5f, 3f, -1.5f), Quaternion.Euler(40f, 35f, 0f));   // icons out of the way              // from the upper left, behind the viewer: dents cast shading
        key.shadows = LightShadows.Soft;
        var fill = new GameObject("Fill light").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.transform.SetPositionAndRotation(new Vector3(2.5f, 3f, 1.5f), Quaternion.Euler(20f, -140f, 0f));
        fill.intensity = 0.3f;
        fill.shadows = LightShadows.None;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);

        var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        cam.transform.position = new Vector3(0f, 1.6f, -4.2f);
        cam.transform.LookAt(new Vector3(0f, 0.55f, 0f));

        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = ball;
        var view = SceneView.lastActiveSceneView;
        if (view != null) view.LookAt(new Vector3(0f, 0.55f, 0f), Quaternion.Euler(12f, 0f, 0f), 2.4f);
        Debug.Log("SculptPlayground: built " + ScenePath);
    }

    static GameObject Place(string name, Mesh mesh, Material material, Vector3 position)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        go.transform.position = position;
        return go;
    }

    static Mesh Save(Mesh mesh, string name)
    {
        mesh.name = name;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        string path = $"{Folder}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    /// <summary>A sphere with one vertex per point (no seam, single poles), so it shades smoothly.</summary>
    static Mesh Ball(float radius, int rings, int segments)
    {
        var v = new List<Vector3> { new Vector3(0f, radius, 0f) };
        for (int i = 1; i < rings; i++)
            for (int j = 0; j < segments; j++)
            {
                float th = Mathf.PI * i / rings, ph = 2f * Mathf.PI * j / segments;
                v.Add(radius * new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph)));
            }
        v.Add(new Vector3(0f, -radius, 0f));
        int Ring(int i, int j) => 1 + (i - 1) * segments + (j % segments);
        var t = new List<int>();
        for (int j = 0; j < segments; j++) t.AddRange(new[] { 0, Ring(1, j), Ring(1, j + 1) });
        for (int i = 1; i < rings - 1; i++)
            for (int j = 0; j < segments; j++)
            {
                int a = Ring(i, j), b = Ring(i, j + 1), c = Ring(i + 1, j), d = Ring(i + 1, j + 1);
                t.AddRange(new[] { a, c, b, b, c, d });
            }
        int bottom = v.Count - 1;
        for (int j = 0; j < segments; j++) t.AddRange(new[] { bottom, Ring(rings - 1, j + 1), Ring(rings - 1, j) });
        return Make(v, t);
    }

    /// <summary>A capped cylinder standing on y = 0: side rows, then each cap as rings down to its centre (hard edge at the rims).</summary>
    static Mesh Pillar(float radius, float height, int segments, int rows, int capRings)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        Vector3 At(float r, int j, float y) { float ph = 2f * Mathf.PI * j / segments; return new Vector3(r * Mathf.Cos(ph), y, r * Mathf.Sin(ph)); }
        int side = v.Count;
        for (int i = 0; i <= rows; i++)
            for (int j = 0; j < segments; j++) v.Add(At(radius, j, height * i / rows));
        int S(int i, int j) => side + i * segments + (j % segments);
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < segments; j++)
            {
                int a = S(i, j), b = S(i, j + 1), c = S(i + 1, j), d = S(i + 1, j + 1);
                t.AddRange(new[] { a, b, c, b, d, c });
            }
        foreach (bool top in new[] { true, false })
        {
            float y = top ? height : 0f;
            int first = v.Count;
            for (int k = 0; k < capRings; k++)
                for (int j = 0; j < segments; j++) v.Add(At(radius * (capRings - k) / capRings, j, y));
            int centre = v.Count;
            v.Add(new Vector3(0f, y, 0f));
            int C(int k, int j) => first + k * segments + (j % segments);
            for (int k = 0; k < capRings - 1; k++)
                for (int j = 0; j < segments; j++)
                {
                    int a = C(k, j), b = C(k, j + 1), c = C(k + 1, j), d = C(k + 1, j + 1);
                    if (top) t.AddRange(new[] { a, b, c, b, d, c }); else t.AddRange(new[] { a, c, b, b, c, d });
                }
            for (int j = 0; j < segments; j++)
                if (top) t.AddRange(new[] { centre, C(capRings - 1, j), C(capRings - 1, j + 1) });
                else t.AddRange(new[] { centre, C(capRings - 1, j + 1), C(capRings - 1, j) });
        }
        return Make(v, t);
    }

    /// <summary>The mesh, wound clockwise seen from outside (Unity's front faces): a positive right-handed volume means it is not.</summary>
    static Mesh Make(List<Vector3> v, List<int> t)
    {
        double volume = 0;
        for (int f = 0; f < t.Count; f += 3) volume += Vector3.Dot(v[t[f]], Vector3.Cross(v[t[f + 1]], v[t[f + 2]]));
        if (volume > 0)
        {
            Debug.LogWarning("SculptPlayground: a mesh was wound the other way; flipped");
            for (int f = 0; f < t.Count; f += 3) (t[f + 1], t[f + 2]) = (t[f + 2], t[f + 1]);
        }
        var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        return m;
    }
}
