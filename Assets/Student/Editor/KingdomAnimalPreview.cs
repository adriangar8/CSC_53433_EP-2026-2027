using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// A deer and a bull galloping round a knight in the Scene view, without Play mode. Choose the menu item again to stop.
/// The objects are hidden and never saved.
/// </summary>
public static class KingdomAnimalPreview
{
    const string Menu = "Tools/Kingdoms/Animals/Preview Deer And Bull Running";
    const float Radius = 6f, Speed = 5f;

    class Runner { public Transform holder; public GameObject model; public AnimationClip gallop; public float phase; }

    static readonly List<Runner> runners = new List<Runner>();
    static GameObject root;
    static Terrain terrain;
    static double started;

    [MenuItem(Menu)]
    static void Toggle()
    {
        if (root != null) { Stop(); return; }
        if (Application.isPlaying) { Debug.LogWarning("Animal preview: leave Play mode first."); return; }
        var view = SceneView.lastActiveSceneView;
        if (view == null) { Debug.LogWarning("Animal preview: open a Scene view first."); return; }

        terrain = Object.FindFirstObjectByType<Terrain>();
        var centre = terrain != null ? terrain.transform.position + terrain.terrainData.size * 0.5f : Vector3.zero;
        centre.y = Ground(centre);
        root = new GameObject("Running preview") { hideFlags = HideFlags.HideAndDontSave };
        root.transform.position = centre;

        float soldier = KingdomAnimalBuilder.SoldierHeight();
        var knight = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Student/Soldiers/RedSoldier.prefab");
        if (knight != null) Hide((GameObject)Object.Instantiate(knight, centre, Quaternion.identity, root.transform));
        Add("Deer", 0.85f * soldier, 0f);
        Add("Bull", 1f * soldier, Mathf.PI);

        started = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        AssemblyReloadEvents.beforeAssemblyReload += Stop;
        EditorApplication.playModeStateChanged += OnPlayMode;
        view.Frame(new Bounds(centre, new Vector3(Radius * 2f, soldier, Radius * 2f)), false);
    }

    static void Add(string name, float height, float phase)
    {
        string path = $"Assets/Student/Art/Animals/QuaterniusUltimateAnimals/{name}.fbx";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var gallop = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__") && (c.name == "Gallop" || c.name.EndsWith("|Gallop")));
        if (prefab == null || gallop == null) { Debug.LogError("Animal preview: no model or Gallop clip in " + path); return; }

        var holder = new GameObject(name).transform;
        holder.SetParent(root.transform, false);
        var model = (GameObject)Object.Instantiate(prefab, holder);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(m => KingdomAnimalBuilder.Brighten(m, name)).ToArray();
        var bounds = KingdomAnimalBuilder.Measure(model);
        model.transform.localScale *= height / Mathf.Max(0.001f, bounds.size.y);
        bounds = KingdomAnimalBuilder.Measure(model);
        model.transform.position += holder.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        Hide(holder.gameObject);
        runners.Add(new Runner { holder = holder, model = model, gallop = gallop, phase = phase });
    }

    static void Tick()
    {
        if (root == null) { Stop(); return; }
        float t = (float)(EditorApplication.timeSinceStartup - started);
        foreach (var r in runners)
        {
            float a = r.phase + t * Speed / Radius;
            var p = root.transform.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
            p.y = Ground(p);
            r.gallop.SampleAnimation(r.model, Mathf.Repeat(t, r.gallop.length));
            r.holder.SetPositionAndRotation(p, Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))));
        }
        SceneView.RepaintAll();
    }

    static void Stop()
    {
        EditorApplication.update -= Tick;
        AssemblyReloadEvents.beforeAssemblyReload -= Stop;
        EditorApplication.playModeStateChanged -= OnPlayMode;
        runners.Clear();
        if (root != null) Object.DestroyImmediate(root);
        root = null;
    }

    static void OnPlayMode(PlayModeStateChange _) => Stop();

    static float Ground(Vector3 p) => terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : 0f;

    static void Hide(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.HideAndDontSave;
    }
}
