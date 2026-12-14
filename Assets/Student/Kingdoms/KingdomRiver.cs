using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A shallow river along the <see cref="KingdomBoard"/>'s border: carves a channel in the terrain and lays a water
/// ribbon in it. The river follows the land and is shallow, so soldiers can still wade across.
/// </summary>
/// <remarks>Tools ▸ Kingdoms ▸ Build Border River. Run it again after Shape or Level Squares on the terrain.</remarks>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class KingdomRiver : MonoBehaviour
{
    [Min(0.5f), Tooltip("Half width of the flat river bed, in meters.")]
    public float halfWidth = 2f;
    [Min(1f), Tooltip("Width of each bank, from the bed back to the land, in meters.")]
    public float bank = 4f;
    [Min(0.1f), Tooltip("Water depth over the bed, in meters.")]
    public float depth = 0.5f;
    [Tooltip("Speed of the ripples in Play mode.")]
    public float flow = 0.03f;

    Material running;

    void Update()
    {
        if (!Application.isPlaying) return;
        if (running == null) running = GetComponent<MeshRenderer>().material;     // a copy: the asset is not changed
        running.mainTextureOffset = new Vector2(0f, -flow * Time.time);
    }

#if UNITY_EDITOR
    const string MaterialPath = "Assets/Student/Terrain/BorderRiver.mat";
    const string NormalPath = "Assets/Student/Art/GroundTextures/Water/Zookeeper_Waves_Normal_A.png";

    [UnityEditor.MenuItem("Tools/Kingdoms/Build Border River")]
    static void BuildFromMenu()
    {
        var river = FindAnyObjectByType<KingdomRiver>();
        if (river == null)
        {
            var go = new GameObject("Border river") { layer = 4 };               // 4 = Water
            UnityEditor.Undo.RegisterCreatedObjectUndo(go, "Build Border River");
            river = go.AddComponent<KingdomRiver>();
        }
        river.Build();
    }

    [ContextMenu("Build river")]
    public void Build()
    {
        var board = FindAnyObjectByType<KingdomBoard>(FindObjectsInactive.Include);
        var shaper = FindAnyObjectByType<KingdomTerrainShaper>();
        var terrain = shaper != null ? shaper.GetComponent<Terrain>() : Terrain.activeTerrain;
        if (board == null || terrain == null) { Debug.LogWarning("KingdomRiver: the scene needs a KingdomBoard and a terrain."); return; }

        var data = terrain.terrainData;
        var size = data.size;
        Vector3 origin = terrain.GetPosition();
        board.SignedDepth(Vector3.zero);                                            // draws the layout if needed
        var line = new List<Vector3>(board.BorderLine);
        line = Smoothed(line, 6);
        int count = line.Count;
        float reach = halfWidth + bank;

        // Water height along the river: the land just outside both banks (not changed by the carving, so
        // building twice does not dig deeper), a little lowered and smoothed.
        var levels = new List<Vector3>(count);
        var sides = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 along = line[Mathf.Min(i + 1, count - 1)] - line[Mathf.Max(i - 1, 0)];
            along.y = 0f;
            sides[i] = Vector3.Cross(Vector3.up, along.normalized);
            float left = terrain.SampleHeight(line[i] - sides[i] * (reach + 0.5f));
            float right = terrain.SampleHeight(line[i] + sides[i] * (reach + 0.5f));
            levels.Add(new Vector3(0f, 0.5f * (left + right) - 0.4f, 0f));
        }
        levels = Smoothed(levels, 20);

        // Carve: every heightmap point near the river takes the bed height of its nearest river point.
        int n = data.heightmapResolution;
        var heights = data.GetHeights(0, 0, n, n);
        var distance = new float[n, n];
        var bed = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++) distance[z, x] = float.MaxValue;
        float cellX = size.x / (n - 1), cellZ = size.z / (n - 1);
        for (int i = 0; i < count; i++)
        {
            float cx = line[i].x - origin.x, cz = line[i].z - origin.z;
            for (int z = Mathf.Max(0, Mathf.CeilToInt((cz - reach) / cellZ)); z <= Mathf.Min(n - 1, (int)((cz + reach) / cellZ)); z++)
                for (int x = Mathf.Max(0, Mathf.CeilToInt((cx - reach) / cellX)); x <= Mathf.Min(n - 1, (int)((cx + reach) / cellX)); x++)
                {
                    float d = Vector2.Distance(new Vector2(x * cellX, z * cellZ), new Vector2(cx, cz));
                    if (d >= distance[z, x]) continue;
                    distance[z, x] = d;
                    bed[z, x] = levels[i].y - depth;
                }
        }
        var gardens = new List<(RectInt rect, string owner)>(board.Gardens);
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                if (distance[z, x] >= reach || InGarden(gardens, origin.x + x * cellX, origin.z + z * cellZ)) continue;
                float t = Mathf.SmoothStep(0f, 1f, (distance[z, x] - halfWidth) / bank);
                heights[z, x] = Mathf.Clamp01(Mathf.Lerp(bed[z, x] / size.y, heights[z, x], t));
            }
        UnityEditor.Undo.RegisterCompleteObjectUndo(data, "Build Border River");
        data.SetHeights(0, 0, heights);

        // The water: a ribbon at the water height, its edges tucked into the banks.
        float wide = halfWidth + bank * 0.6f;
        var vertices = new Vector3[count * 2];
        var uv = new Vector2[count * 2];
        var triangles = new int[(count - 1) * 6];
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        float length = 0f;
        for (int i = 0; i < count; i++)
        {
            if (i > 0) length += Vector3.Distance(line[i - 1], line[i]);
            var c = new Vector3(line[i].x, origin.y + levels[i].y, line[i].z);
            vertices[2 * i] = c - sides[i] * wide;
            vertices[2 * i + 1] = c + sides[i] * wide;
            uv[2 * i] = new Vector2(0f, length / 8f);
            uv[2 * i + 1] = new Vector2(2f * wide / 8f, length / 8f);
        }
        for (int i = 0, k = 0; i < count - 1; i++)
        {
            int a = 2 * i;
            triangles[k++] = a; triangles[k++] = a + 2; triangles[k++] = a + 1;
            triangles[k++] = a + 1; triangles[k++] = a + 2; triangles[k++] = a + 3;
        }
        var mesh = new Mesh { name = "Border river", vertices = vertices, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        UnityEditor.Undo.RecordObject(GetComponent<MeshFilter>(), "Build Border River");
        GetComponent<MeshFilter>().sharedMesh = mesh;                               // saved with the scene
        var renderer = GetComponent<MeshRenderer>();
        renderer.sharedMaterial = WaterMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        board.Relayout();                                                           // read the new terrain
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"KingdomRiver: river built, {length:F0} m long. Save the scene to keep it.");
    }

    static bool InGarden(List<(RectInt rect, string owner)> gardens, float x, float z)
    {
        foreach (var (r, _) in gardens)
            if (x >= r.xMin - 0.5f && x <= r.xMax + 0.5f && z >= r.yMin - 0.5f && z <= r.yMax + 0.5f) return true;
        return false;
    }

    /// <summary>Moving average over ±window points; the ends keep their place.</summary>
    static List<Vector3> Smoothed(List<Vector3> points, int window)
    {
        var result = new List<Vector3>(points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            int w = Mathf.Min(window, Mathf.Min(i, points.Count - 1 - i));
            Vector3 sum = Vector3.zero;
            for (int k = i - w; k <= i + w; k++) sum += points[k];
            result.Add(sum / (2 * w + 1));
        }
        return result;
    }

    static Material WaterMaterial()
    {
        var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material != null) return material;                                      // keeps colours changed by hand
        material = new Material(Shader.Find("Standard")) { color = new Color(0.16f, 0.45f, 0.6f) };
        material.SetFloat("_Glossiness", 0.8f);
        var importer = UnityEditor.AssetImporter.GetAtPath(NormalPath) as UnityEditor.TextureImporter;
        if (importer != null)
        {
            if (importer.textureType != UnityEditor.TextureImporterType.NormalMap)
            {
                importer.textureType = UnityEditor.TextureImporterType.NormalMap;
                importer.SaveAndReimport();
            }
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_BumpMap", UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath));
            material.SetFloat("_BumpScale", 0.5f);
        }
        UnityEditor.AssetDatabase.CreateAsset(material, MaterialPath);
        return material;
    }
#endif
}
