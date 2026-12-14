using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Scenery clouds drifting with the wind above the eagles: big low-poly banks of squashed balls, no colliders, no shadows.
/// The clouds are made when the component runs and are not saved in the scene. The material's shader fades them out when
/// the camera rises to their height, so that the view from above still shows the land.
/// </summary>
[ExecuteAlways, DisallowMultipleComponent]
public class KingdomClouds : MonoBehaviour
{
    const string ChildName = "Cloud";

    [SerializeField, Tooltip("The cloud material (shader Kingdoms/Cloud).")] Material material;
    [SerializeField, Tooltip("The land below: its low corner (x, z).")] Vector2 origin;
    [SerializeField, Tooltip("The land below: its width and depth, in metres.")] Vector2 size = new Vector2(384f, 384f);
    [SerializeField, Range(0, 80)] int count = 9;
    [SerializeField, Tooltip("Height above the world's y = 0. The eagles fly up to about 122 m.")] float height = 165f;
    [SerializeField, Min(0f), Tooltip("How far the clouds' heights differ, in metres.")] float heightSpread = 12f;
    [SerializeField, Min(1f), Tooltip("Typical length of a cloud bank, in metres.")] float cloudWidth = 150f;
    [SerializeField, Tooltip("Metres per second along x and z.")] Vector2 wind = new Vector2(2.5f, 1f);
    [SerializeField, Range(0f, 1f), Tooltip("Opacity seen from below.")] float opacity = 0.85f;
    [SerializeField, Range(0f, 1f), Tooltip("Opacity when the camera is above the clouds. 0 = gone.")] float opacityFromAbove = 0.05f;
    [SerializeField] int seed = 7;

    struct Cloud
    {
        public Transform transform;
        public Vector3 start;
    }

    readonly List<Cloud> clouds = new List<Cloud>();
    bool stale = true;

    /// <summary>Sets the material and the land the clouds cover (menu).</summary>
    public void Configure(Material cloudMaterial, Vector2 landOrigin, Vector2 landSize)
    {
        material = cloudMaterial;
        origin = landOrigin;
        size = landSize;
        stale = true;
    }

    void OnEnable() => stale = true;
    void OnValidate() => stale = true;

    void OnDisable()
    {
        foreach (var cloud in clouds)
            if (cloud.transform != null) cloud.transform.GetComponent<MeshRenderer>().enabled = false;
    }

    void OnDestroy() => Clear();

    void Update()
    {
        if (stale) Build();
        Drift(Application.isPlaying ? Time.time : 0f);
    }

    void Clear()
    {
        clouds.Clear();
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var child = transform.GetChild(i);
            if (child.name != ChildName) continue;
            var filter = child.GetComponent<MeshFilter>();
            if (filter != null) Discard(filter.sharedMesh);
            Discard(child.gameObject);
        }
    }

    static void Discard(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else DestroyImmediate(o);
    }

    void Build()
    {
        stale = false;
        Clear();
        if (material == null) return;

        var random = new System.Random(seed);
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        var look = new MaterialPropertyBlock();
        look.SetFloat("_Opacity", opacity);
        look.SetFloat("_OpacityFromAbove", opacityFromAbove);
        look.SetFloat("_FadeStart", height - heightSpread - 30f);
        look.SetFloat("_FadeEnd", height + heightSpread + 15f);

        // A jittered grid, so that the clouds cover the sky without bunching up.
        Vector2 low = Low, span = Span;
        int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
        int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)columns));

        for (int i = 0; i < count; i++)
        {
            var go = new GameObject(ChildName, typeof(MeshFilter), typeof(MeshRenderer))
            {
                hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
                layer = 2,                                          // Ignore Raycast
            };
            go.transform.SetParent(transform, false);

            var mesh = CloudMesh(random, cloudWidth * Range(0.75f, 1.25f));
            mesh.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.SetPropertyBlock(look);

            go.transform.rotation = Quaternion.Euler(0f, Range(0f, 360f), 0f);
            clouds.Add(new Cloud
            {
                transform = go.transform,
                start = new Vector3(low.x + (i % columns + Range(0.1f, 0.9f)) / columns * span.x,
                                    height + Range(-heightSpread, heightSpread),
                                    low.y + (i / columns + Range(0.1f, 0.9f)) / rows * span.y),
            });
        }
    }

    // The clouds cover the land and a quarter of it again on every side.
    Vector2 Low => origin - size * 0.25f;
    Vector2 Span => size * 1.5f;

    void Drift(float t)
    {
        Vector2 low = Low, span = Span;
        foreach (var cloud in clouds)
        {
            if (cloud.transform == null) continue;
            float x = Mathf.Repeat(cloud.start.x + wind.x * t - low.x, span.x);
            float z = Mathf.Repeat(cloud.start.z + wind.y * t - low.y, span.y);
            // Shrink near the edge, so that a cloud does not pop when it wraps round to the other side.
            float edge = Mathf.Min(x, span.x - x, z, span.y - z);
            cloud.transform.position = new Vector3(low.x + x, cloud.start.y, low.y + z);
            cloud.transform.localScale = Vector3.one * Mathf.SmoothStep(0f, 1f, edge / (cloudWidth * 0.5f));
        }
    }

    /// <summary>One cloud bank: a spine of overlapping balls, so that it is one piece, and smaller ones billowing off it.</summary>
    static Mesh CloudMesh(System.Random random, float width)
    {
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        const int spine = 8, billows = 22;
        var centres = new Vector3[spine];
        var radii = new float[spine];
        float bend = Range(-0.14f, 0.14f);
        for (int p = 0; p < spine; p++)
        {
            float along = p / (spine - 1f) - 0.5f;                     // -0.5 .. 0.5
            radii[p] = width * Mathf.Lerp(0.15f, 0.09f, Mathf.Abs(along) * 2f) * Range(0.9f, 1.15f);
            centres[p] = new Vector3(along * width * 0.78f, 0f, (bend * Mathf.Cos(along * Mathf.PI) + Range(-0.04f, 0.04f)) * width);
            AddBall(vertices, normals, centres[p], radii[p]);
        }
        for (int i = 0; i < billows; i++)
        {
            int p = random.Next(spine);
            float angle = Range(0f, 2f * Mathf.PI), radius = radii[p] * Range(0.5f, 0.75f);
            var off = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radii[p] * Range(0.6f, 1.1f));
            AddBall(vertices, normals, centres[p] + off, radius);
        }

        var triangles = new int[vertices.Count];
        for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
        var mesh = new Mesh { name = "Cloud" };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>A faceted ball (an icosahedron split once), squashed, with a flat underside.</summary>
    static void AddBall(List<Vector3> vertices, List<Vector3> normals, Vector3 centre, float radius)
    {
        const float g = 1.618034f;                                   // the golden ratio
        Vector3[] v =
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        int[] faces =
        {
            0, 11, 5,  0, 5, 1,  0, 1, 7,  0, 7, 10,  0, 10, 11,  1, 5, 9,  5, 11, 4,  11, 10, 2,  10, 7, 6,  7, 1, 8,
            3, 9, 4,  3, 4, 2,  3, 2, 6,  3, 6, 8,  3, 8, 9,  4, 9, 5,  2, 4, 11,  6, 2, 10,  8, 6, 7,  9, 8, 1,
        };

        Vector3 Shape(Vector3 direction)
        {
            var q = direction * radius;
            q.y = Mathf.Max(q.y * 0.65f, -radius * 0.2f);
            return centre + q;
        }

        void Triangle(Vector3 a, Vector3 b, Vector3 c)
        {
            var outward = (a + b + c) / 3f;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b);
            Vector3 pa = Shape(a), pb = Shape(b), pc = Shape(c);
            var normal = Vector3.Cross(pb - pa, pc - pa).normalized;
            vertices.Add(pa); vertices.Add(pb); vertices.Add(pc);
            normals.Add(normal); normals.Add(normal); normals.Add(normal);
        }

        for (int f = 0; f < faces.Length; f += 3)
        {
            Vector3 a = v[faces[f]].normalized, b = v[faces[f + 1]].normalized, c = v[faces[f + 2]].normalized;
            Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
            Triangle(a, ab, ca);
            Triangle(ab, b, bc);
            Triangle(ca, bc, c);
            Triangle(ab, bc, ca);
        }
    }
}
