using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// Shows the food of the gardens as crops: one plant on every garden food cell, one crop per garden, each kingdom cycling
/// through <see cref="crops"/>. A cell with food shows the ripe plant; an eaten one shows the harvested plant, or, for a
/// crop without one (the carrot), the plant sinks into the soil; food that comes back grows through the four stages.
/// With timed regrowth (<see cref="KingdomGardens.Cycles"/>) the stages show the simulation's own growth, before the food
/// can be eaten.
/// </summary>
/// <remarks>
/// A run view like <see cref="TerrainFoodView"/>: it only reads the World (no collider, the Ignore Raycast layer, no
/// random numbers), so it cannot change a run. The plants are made at the start of Play from the board's gardens, so they
/// follow the board and the terrain, and are never saved with the scene. In Edit mode, <see cref="showInEditMode"/>
/// shows every garden ripe, to look at the field without pressing Play. With random regrowth food is edible from the tick
/// it appears, and the growth is only the picture catching up.
/// Add it with Tools ▸ Kingdoms ▸ Add Crop View.
/// </remarks>
[DisallowMultipleComponent, ExecuteAlways]
public class KingdomCropView : MonoBehaviour
{
    const float SinkSeconds = 0.4f;
    const int Harvested = 4;                                    // index of the harvested model, after the four stages

    [System.Serializable]
    public class Crop
    {
        public string name;
        [Tooltip("Growth models, sprout to ripe.")]
        public GameObject[] stages = new GameObject[4];
        [Tooltip("The plant without its food; empty = the whole plant sinks into the soil when eaten.")]
        public GameObject harvested;
        [Min(0.01f), Tooltip("Height of the ripe plant above the soil, in meters.")]
        public float height = 1f;
    }

    public class Plant
    {
        public int Cell { get; internal set; }
        public string Crop { get; internal set; }
        public Transform Root { get; internal set; }

        internal Crop kind;
        internal float scale, soil;
        internal GameObject[] models = new GameObject[5];       // made when first shown
        internal int shown = -1;
        internal bool food;
        internal float since;                                   // seconds since the food last appeared or went
    }

    [SerializeField, Tooltip("The World drawn; empty = the first World of the scene.")]
    World world;
    public Crop[] crops;
    [Min(0f), Tooltip("Time food that comes back takes to grow from sprout to ripe, in seconds. Only the picture.")]
    public float growSeconds = 1.2f;
    [Tooltip("Show the ripe crops in the gardens while editing (a picture only, never saved).")]
    public bool showInEditMode = true;

    readonly List<Plant> plants = new List<Plant>();
    readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
    KingdomGardens food;
    GameObject holder;
    bool preview;                                               // the holder shows the Edit mode picture

    public World World { get => world; set => world = value; }
    public IReadOnlyList<Plant> Plants => plants;

    void LateUpdate()
    {
        if (!Application.isPlaying) { UpdatePreview(); return; }
        if (preview) Remove();
        if (holder == null)
        {
            if (world == null) world = FindAnyObjectByType<World>();
            if (world == null || !world.IsInitialized) return;
            Build();
        }
        Refresh(Time.deltaTime);
    }

    /// <summary>Makes the plants on the gardens' food cells, as the food is now. The World must be initialised.</summary>
    public void Build()
    {
        Remove();
        food = world.Service<KingdomGardens>();
        var board = world.Service<KingdomBoard>();
        if (food == null || board == null || crops == null || crops.Length == 0) return;

        holder = new GameObject("Crops (runtime)") { hideFlags = HideFlags.DontSave };
        holder.transform.SetParent(transform, false);
        var scales = new float[crops.Length];
        for (int k = 0; k < crops.Length; k++) scales[k] = ScaleOf(crops[k]);

        var perOwner = new Dictionary<string, int>();
        var seen = new HashSet<int>();
        foreach (var (rect, owner) in board.Gardens)
        {
            perOwner.TryGetValue(owner, out int index);
            perOwner[owner] = index + 1;
            int k = index % crops.Length;
            for (int z = rect.yMin; z < rect.yMax; z++)
                for (int x = rect.xMin; x < rect.xMax; x++)
                {
                    int cell = food.Grid.CellOf(new Vector3(x + 0.5f, 0f, z + 0.5f));
                    if (cell >= 0 && seen.Add(cell)) Add(cell, crops[k], scales[k]);
                }
        }
    }

    /// <summary>Brings every plant up to date with its cell's food, and moves the growing and sinking ones on.</summary>
    /// <param name="seconds">Time since the last call.</param>
    public void Refresh(float seconds)
    {
        if (holder == null || preview) return;
        foreach (var p in plants)
        {
            bool has = food.HasItem(p.Cell);
            if (has != p.food) { p.food = has; p.since = seconds; }
            else p.since += seconds;
            Show(p);
        }
    }

#if UNITY_EDITOR
    void OnEnable()
    {
        if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += UpdatePreview;
    }

    void OnValidate()
    {
        if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += UpdatePreview;
    }
#endif

    void OnDisable()
    {
        if (preview) Remove();
    }

    void UpdatePreview()
    {
        if (this == null || Application.isPlaying || !isActiveAndEnabled) return;
        if (!showInEditMode) { if (preview) Remove(); return; }
        if (holder == null) Preview();
    }

    /// <summary>Edit mode: a ripe plant on every 2 m cell of every garden, without a running World.</summary>
    public void Preview()
    {
        Remove();
        var board = FindAnyObjectByType<KingdomBoard>();
        var terrain = FindAnyObjectByType<KingdomTerrainShaper>() is KingdomTerrainShaper shaper ? shaper.GetComponent<Terrain>() : Terrain.activeTerrain;
        if (board == null || terrain == null || crops == null || crops.Length == 0) return;

        holder = new GameObject("Crops (preview)") { hideFlags = HideFlags.DontSave };
        holder.transform.SetParent(transform, false);
        preview = true;
        var perOwner = new Dictionary<string, int>();
        int cell = 0;
        foreach (var (rect, owner) in board.Gardens)
        {
            perOwner.TryGetValue(owner, out int index);
            perOwner[owner] = index + 1;
            var crop = crops[index % crops.Length];
            if (crop.stages[3] == null) continue;
            float scale = ScaleOf(crop);
            for (int z = rect.yMin + 1; z < rect.yMax; z += 2)
                for (int x = rect.xMin + 1; x < rect.xMax; x += 2)
                {
                    var at = new Vector3(x, 0f, z);
                    at.y = terrain.SampleHeight(at) + terrain.transform.position.y;
                    var root = new GameObject(crop.name) { hideFlags = HideFlags.DontSave, layer = ViewPool.IgnoreRaycastLayer }.transform;
                    root.SetParent(holder.transform, false);
                    root.SetPositionAndRotation(at, Quaternion.Euler(0f, cell++ * 137 % 360, 0f));
                    var p = new Plant { Crop = crop.name, Root = root, kind = crop, scale = scale, soil = at.y };
                    plants.Add(p);
                    var model = Make(crop.stages[3], p);
                    foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
                }
        }
    }

    void Add(int cell, Crop crop, float scale)
    {
        var at = food.Grid.Center(cell);
        at.y = world.Ground.Height(at);
        var root = new GameObject(crop.name) { layer = ViewPool.IgnoreRaycastLayer }.transform;
        root.SetParent(holder.transform, false);
        root.SetPositionAndRotation(at, Quaternion.Euler(0f, cell * 137 % 360, 0f));   // turned, without a random draw
        var p = new Plant { Cell = cell, Crop = crop.name, Root = root, kind = crop, scale = scale, soil = at.y };
        p.food = food.HasItem(cell);
        p.since = float.MaxValue;                                                       // settled: ripe or already eaten
        plants.Add(p);
        Show(p);
    }

    /// <summary>The model and height of a plant from whether its cell has food and for how long.</summary>
    void Show(Plant p)
    {
        int model;
        float sunk = 0f;
        float growth = food.Timed && !p.food ? food.Growth(p.Cell) : -1f;
        if (growth >= 0f) model = Mathf.Min(3, (int)(growth * 4f));
        else if (p.food && food.Timed) model = 3;               // it grew before it could be eaten
        else if (p.food) model = growSeconds > 0f && p.since < growSeconds ? (int)(p.since / growSeconds * 4f) : 3;
        else if (p.kind.harvested != null) model = Harvested;
        else if (p.since < SinkSeconds) { model = 3; sunk = p.since / SinkSeconds * p.kind.height; }
        else model = -1;

        var position = p.Root.position;
        position.y = p.soil - sunk;
        p.Root.position = position;
        if (model == p.shown) return;
        if (p.shown >= 0 && p.models[p.shown] != null) p.models[p.shown].SetActive(false);
        p.shown = model;
        if (model < 0) return;
        if (p.models[model] == null) p.models[model] = Make(model == Harvested ? p.kind.harvested : p.kind.stages[model], p);
        if (p.models[model] != null) p.models[model].SetActive(true);
    }

    /// <summary>A copy of a model under a plant, its pivot on the soil, so that roots modelled below it stay buried.</summary>
    GameObject Make(GameObject prefab, Plant p)
    {
        if (prefab == null) return null;
        var model = Instantiate(prefab, p.Root, false);
        model.name = prefab.name;
        model.transform.localPosition = prefab.transform.localPosition * p.scale;
        model.transform.localScale = prefab.transform.localScale * p.scale;
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewPool.IgnoreRaycastLayer;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var list = r.sharedMaterials;
            for (int i = 0; i < list.Length; i++) list[i] = Brightened(list[i]);
            r.sharedMaterials = list;
        }
        return model;
    }

    /// <summary>The factor that gives the ripe model the crop's height above the soil.</summary>
    static float ScaleOf(Crop crop)
    {
        var ripe = crop.stages[3];
        if (ripe == null) return 1f;
        var probe = Instantiate(ripe, Vector3.zero, ripe.transform.rotation);
        probe.SetActive(true);
        float top = 0f;
        foreach (var r in probe.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, r.bounds.max.y);
        DestroyImmediate(probe);
        return top > 0.001f ? crop.height / top : 1f;
    }

    /// <summary>
    /// The Quaternius flat colours are stored linear and this project renders in Gamma, so a brightened copy of each
    /// material is used, as the scenery builder does.
    /// </summary>
    Material Brightened(Material source)
    {
        if (source == null || QualitySettings.activeColorSpace != ColorSpace.Gamma) return source;
        if (materials.TryGetValue(source, out var m)) return m;
        m = new Material(source) { enableInstancing = true, hideFlags = HideFlags.DontSave };
        if (m.HasProperty("_Color") && m.mainTexture == null) { var c = m.color.gamma; c.a = 1f; m.color = c; }
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
        materials[source] = m;
        return m;
    }

    void Remove()
    {
        if (holder != null) DestroyImmediate(holder);
        holder = null;
        preview = false;
        plants.Clear();
    }

    void OnDestroy()
    {
        Remove();
        foreach (var m in materials.Values) DestroyImmediate(m);       // made by this view, never assets
        materials.Clear();
    }
}
