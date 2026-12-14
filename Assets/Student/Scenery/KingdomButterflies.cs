using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Scenery butterflies (swallowtails and tigers). Most live at the water: they flutter among the water plants and now
/// and then sit on one. The rest circle the trees. Scenery only: not part of the simulation, and they ignore the camera.
/// The butterflies are made when the component is enabled (from the trees and plants painted on the terrain at that
/// moment) and are not saved in the scene. They move in Play mode. Tools ▸ Kingdoms ▸ Add Butterflies.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class KingdomButterflies : MonoBehaviour
{
    [SerializeField, Tooltip("Swallowtail.json (made by Art/Butterflies/convert.py).")] TextAsset swallowtailMesh;
    [SerializeField, Tooltip("Tiger.json (made by Art/Butterflies/convert.py).")] TextAsset tigerMesh;
    [SerializeField] Texture2D tigerTexture;
    [SerializeField] Shader shader;

    [SerializeField, Range(0, 500)] int count = 80;
    [SerializeField, Range(0f, 1f), Tooltip("Share that lives at the water; the rest circle trees.")] float atWater = 0.6f;
    [SerializeField, Min(0.05f), Tooltip("Metres from wing tip to wing tip (swallowtail; the tiger is a little smaller).")]
    float wingspan = 0.4f;
    [SerializeField, Range(0.1f, 3f), Tooltip("Flying speed.")] float speed = 1f;
    [SerializeField, Tooltip("Another number gives another arrangement.")] int seed = 1;

    static readonly string[] WaterPlantNames = { "cattail", "loosestrife", "lily", "reed" };
    static readonly string[] TreeNames = { "tree", "pine", "willow", "birch", "oak", "spruce", "fir" };
    static readonly int Flap = Shader.PropertyToID("_Flap");

    [Serializable]
    class MeshFile
    {
        public float hinge;
        public float[] positions, normals, uvs, colours;
        public int[] wings, triangles;
    }

    struct Spot
    {
        public Vector3 at;         // where to sit (water plant), or the foot of the tree
        public float height, radius;
        public bool canSit;
    }

    enum State { Flying, Landing, Sitting }

    class Butterfly
    {
        public Transform body;
        public MeshRenderer renderer;
        public Spot home, perch;
        public bool water;
        public State state;
        public Vector3 position, heading = Vector3.forward;
        public float angle, turn, radius, height, pace, beat, phase, timer;
    }

    readonly List<Butterfly> butterflies = new List<Butterfly>();
    readonly List<UnityEngine.Object> made = new List<UnityEngine.Object>();
    readonly List<Spot> plants = new List<Spot>();
    readonly List<Spot> trees = new List<Spot>();
    MaterialPropertyBlock block;
    Terrain terrain;
    Random random;
    bool stale;

    /// <summary>Sets the assets (menu).</summary>
    public void Configure(TextAsset swallowtail, TextAsset tiger, Texture2D tigerColours, Shader butterflyShader)
    {
        swallowtailMesh = swallowtail;
        tigerMesh = tiger;
        tigerTexture = tigerColours;
        shader = butterflyShader;
        Build();
    }

    void OnEnable() => Build();

    void OnDisable() => Clear();

    void OnValidate() => stale = true;

    void Update()
    {
        if (stale) Build();
        if (!Application.isPlaying) return;
        float dt = Mathf.Min(Time.deltaTime, 0.1f);
        foreach (var b in butterflies) Move(b, dt);
    }

    float Between(float a, float b) => a + (float)random.NextDouble() * (b - a);

    [ContextMenu("Rebuild")]
    void Build()
    {
        stale = false;
        Clear();
        if (swallowtailMesh == null || tigerMesh == null || shader == null) return;
        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        terrain = shaper != null ? shaper.GetComponent<Terrain>() : Terrain.activeTerrain;
        if (terrain == null) return;

        random = new Random(seed);
        block = new MaterialPropertyBlock();
        FindSpots();
        if (plants.Count == 0 && trees.Count == 0)
        {
            Debug.LogWarning("Butterflies: no water, water plants or trees found on the terrain.", this);
            return;
        }

        var (swallowtail, swallowtailMaterial) = Species(swallowtailMesh, Texture2D.whiteTexture);
        var (tiger, tigerMaterial) = Species(tigerMesh, tigerTexture != null ? tigerTexture : Texture2D.whiteTexture);
        int wet = plants.Count == 0 ? 0 : trees.Count == 0 ? count : Mathf.RoundToInt(count * atWater);

        for (int i = 0; i < count; i++)
        {
            bool isTiger = i % 2 == 1;
            var b = new Butterfly { water = i < wet };
            var list = b.water ? plants : trees;
            b.home = b.perch = list[random.Next(list.Count)];
            b.turn = random.Next(2) == 0 ? 1f : -1f;
            b.angle = Between(0f, 2f * Mathf.PI);
            b.phase = Between(0f, 100f);
            b.pace = Between(0.8f, 1.4f) * (isTiger ? 1.1f : 1f);
            b.beat = Between(3.5f, 4.5f) * (isTiger ? 1.2f : 1f);
            b.radius = b.water ? Between(0.6f, 2.2f) : b.home.radius + Between(0.3f, 1.5f);
            b.height = b.water ? Between(0.2f, 1.2f) : Mathf.Max(0.8f, b.home.height * Between(0.25f, 0.95f));
            b.timer = Between(1f, 9f);
            b.position = Orbit(b);

            var go = new GameObject(isTiger ? "Tiger butterfly" : "Swallowtail butterfly") { hideFlags = HideFlags.DontSave };
            b.body = go.transform;
            b.body.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = isTiger ? tiger : swallowtail;
            b.renderer = go.AddComponent<MeshRenderer>();
            b.renderer.sharedMaterial = isTiger ? tigerMaterial : swallowtailMaterial;
            b.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            b.body.localScale = Vector3.one * wingspan * (isTiger ? 0.85f : 1f) * Between(0.85f, 1.15f);

            // some water butterflies start out sitting, so a still view shows it too
            if (b.water && b.home.canSit && random.NextDouble() < 0.25)
            {
                b.state = State.Sitting;
                b.position = b.perch.at;
                b.timer = Between(2f, 8f);
            }
            float a = b.angle * b.turn;
            b.heading = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * b.turn;
            butterflies.Add(b);
            Pose(b, b.position, b.state == State.Sitting ? 55f : Between(-20f, 60f));
        }
        if (Application.isPlaying)
            Debug.Log($"Butterflies: {wet} at {plants.Count} water spots, {count - wet} around {trees.Count} trees.", this);
    }

    void Clear()
    {
        foreach (var b in butterflies)
            if (b.body != null) Remove(b.body.gameObject);
        foreach (var o in made)
            if (o != null) Remove(o);
        butterflies.Clear();
        made.Clear();
    }

    static void Remove(UnityEngine.Object o)
    {
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    (Mesh, Material) Species(TextAsset file, Texture texture)
    {
        var data = JsonUtility.FromJson<MeshFile>(file.text);
        int n = data.wings.Length;
        var positions = new Vector3[n];
        var normals = new Vector3[n];
        var uvs = new Vector2[n];
        var wings = new Vector2[n];
        var colours = new Color[n];
        for (int i = 0; i < n; i++)
        {
            positions[i] = new Vector3(data.positions[3 * i], data.positions[3 * i + 1], data.positions[3 * i + 2]);
            normals[i] = new Vector3(data.normals[3 * i], data.normals[3 * i + 1], data.normals[3 * i + 2]);
            uvs[i] = new Vector2(data.uvs[2 * i], data.uvs[2 * i + 1]);
            wings[i] = new Vector2(data.wings[i], 0f);
            colours[i] = new Color(data.colours[4 * i], data.colours[4 * i + 1], data.colours[4 * i + 2], data.colours[4 * i + 3]);
        }
        var mesh = new Mesh { name = file.name, hideFlags = HideFlags.DontSave };
        mesh.vertices = positions;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.uv2 = wings;
        mesh.colors = colours;
        mesh.triangles = data.triangles;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.3f);      // the shader moves the wings

        var material = new Material(shader) { hideFlags = HideFlags.DontSave, enableInstancing = true, mainTexture = texture };
        material.SetFloat("_Hinge", data.hinge);
        made.Add(mesh);
        made.Add(material);
        return (mesh, material);
    }

    // Trees and water plants from the terrain; without water plants, the water's edge
    void FindSpots()
    {
        plants.Clear();
        trees.Clear();
        var data = terrain.terrainData;
        var origin = terrain.GetPosition();
        var prototypes = data.treePrototypes;
        var kinds = new (bool plant, bool tree, Bounds bounds)[prototypes.Length];
        for (int i = 0; i < prototypes.Length; i++)
        {
            var prefab = prototypes[i].prefab;
            if (prefab == null) continue;
            string name = prefab.name.ToLowerInvariant();
            bool plant = Array.Exists(WaterPlantNames, name.Contains);
            bool tree = !plant && !name.Contains("stump") && Array.Exists(TreeNames, name.Contains);
            var filter = prefab.GetComponentInChildren<MeshFilter>();
            var bounds = filter != null && filter.sharedMesh != null
                ? filter.sharedMesh.bounds : new Bounds(Vector3.up, Vector3.one * 2f);
            if (filter != null)
            {
                var s = filter.transform.lossyScale;
                bounds = new Bounds(Vector3.Scale(bounds.center, s), Vector3.Scale(bounds.size, s));
            }
            kinds[i] = (plant, tree, bounds);
        }

        foreach (var t in data.treeInstances)
        {
            var kind = kinds[t.prototypeIndex];
            if (!kind.plant && !kind.tree) continue;
            var foot = origin + Vector3.Scale(t.position, data.size);
            float top = Mathf.Abs(kind.bounds.max.y) * t.heightScale;
            float width = Mathf.Max(kind.bounds.extents.x, kind.bounds.extents.z) * t.widthScale;
            if (kind.tree)
                trees.Add(new Spot { at = foot, height = top, radius = width });
            else
                plants.Add(new Spot { at = foot + Vector3.up * top * 0.92f, canSit = true });
        }
        if (plants.Count == 0) FindWaterEdge(data, origin);
    }

    void FindWaterEdge(TerrainData data, Vector3 origin)
    {
        var river = FindAnyObjectByType<KingdomRiver>();
        var board = FindAnyObjectByType<KingdomBoard>();
        if (river != null && board != null)
        {
            board.SignedDepth(Vector3.zero);                             // draws the layout if needed
            foreach (var p in board.BorderLine)
                plants.Add(new Spot { at = new Vector3(p.x, terrain.SampleHeight(p) + origin.y + river.depth + 0.3f, p.z) });
        }

        var layers = data.terrainLayers;
        int water = Array.FindIndex(layers, l => l != null && l.name.ToLowerInvariant().Contains("water"));
        if (water < 0) return;
        var maps = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
        for (int z = 0; z < data.alphamapHeight; z += 3)
            for (int x = 0; x < data.alphamapWidth; x += 3)
            {
                if (maps[z, x, water] < 0.5f) continue;
                var p = origin + new Vector3((x + 0.5f) / data.alphamapWidth * data.size.x, 0f,
                                             (z + 0.5f) / data.alphamapHeight * data.size.z);
                p.y = origin.y + terrain.SampleHeight(p) + 0.4f;
                plants.Add(new Spot { at = p });
            }
    }

    Vector3 Orbit(Butterfly b)
    {
        float a = b.angle * b.turn;
        float r = b.radius * (1f + 0.25f * Mathf.Sin(b.angle * 2.3f + b.phase));
        var p = b.home.at + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        p.y = b.home.at.y + b.height + Mathf.Sin(b.angle * 1.7f + b.phase) * (b.water ? 0.25f : 0.7f);
        p.y = Mathf.Max(p.y, terrain.GetPosition().y + terrain.SampleHeight(p) + 0.25f);
        return p;
    }

    void Move(Butterfly b, float dt)
    {
        float t = Time.time + b.phase;
        float v = b.pace * speed;
        b.timer -= dt;

        if (b.state == State.Sitting)
        {
            if (b.timer <= 0f)
            {
                b.state = State.Flying;
                b.home = b.perch;
                b.timer = Between(5f, 14f);
                var d = b.position - b.home.at;
                b.angle = Mathf.Atan2(d.z, d.x) * b.turn;
            }
            Pose(b, b.perch.at, 50f + 32f * Mathf.Sin(t * 1.4f));        // wings slowly open and close
            return;
        }

        Vector3 target;
        if (b.state == State.Landing)
        {
            target = b.perch.at;
            float left = Vector3.Distance(b.position, target);
            v *= Mathf.Clamp(left, 0.25f, 1f);
            if (left < 0.03f)
            {
                b.state = State.Sitting;
                b.timer = Between(3f, 10f);
            }
        }
        else
        {
            b.angle += v * 0.8f / Mathf.Max(b.radius, 0.3f) * dt;
            target = Orbit(b);
            if (b.water && b.timer <= 0f)
            {
                b.timer = Between(5f, 14f);
                if (TryFindPerch(b)) b.state = State.Landing;
            }
        }

        var next = Vector3.MoveTowards(b.position, target, v * dt);
        var step = next - b.position;
        b.position = next;
        var flat = new Vector3(step.x, 0f, step.z);
        if (flat.sqrMagnitude > 1e-8f)
            b.heading = Vector3.Slerp(b.heading, flat.normalized, 1f - Mathf.Exp(-6f * dt));

        // the bobbing, fluttering path; it dies away close to the perch so the landing is exact
        float loose = b.state == State.Landing ? Mathf.Clamp01(Vector3.Distance(b.position, b.perch.at) * 2f) : 1f;
        float stroke = t * b.beat * 2f * Mathf.PI;
        var flutter = new Vector3(Mathf.Sin(t * 3.1f) * 0.08f, -Mathf.Cos(stroke) * 0.04f + Mathf.Sin(t * 2.3f) * 0.1f,
                                  Mathf.Cos(t * 2.7f) * 0.08f) * loose;
        Pose(b, b.position + flutter, 15f + 50f * Mathf.Sin(stroke));
    }

    // Another water plant close by (or the same one)
    bool TryFindPerch(Butterfly b)
    {
        for (int i = 0; i < 30; i++)
        {
            var spot = i < 29 ? plants[random.Next(plants.Count)] : b.home;
            if (spot.canSit && (spot.at - b.position).sqrMagnitude < 36f)
            {
                b.perch = spot;
                return true;
            }
        }
        return false;
    }

    void Pose(Butterfly b, Vector3 position, float wingDegrees)
    {
        b.body.SetPositionAndRotation(position, Quaternion.LookRotation(b.heading, Vector3.up) *
                                                Quaternion.Euler(b.state == State.Sitting ? 0f : -15f, 0f, 0f));
        block.SetFloat(Flap, wingDegrees * Mathf.Deg2Rad);
        b.renderer.SetPropertyBlock(block);
    }
}
