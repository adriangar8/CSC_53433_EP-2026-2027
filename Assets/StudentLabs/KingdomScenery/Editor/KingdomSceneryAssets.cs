using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Model, material and terrain-layer helpers of the Kingdoms scenery builder: places a model at a real size, brightens the
/// Quaternius colours (stored linear, this project renders in Gamma) in copies of the materials, bakes tree prefabs.
/// The downloaded files are never changed.
/// </summary>
public class KingdomSceneryAssets
{
    public const string Art = "Assets/Student/Art/";

    readonly string folder;                                   // generated assets of one scene
    readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    public readonly List<string> Missing = new List<string>();

    public KingdomSceneryAssets(string generatedFolder)
    {
        folder = generatedFolder;
        EnsureFolder(folder + "/Materials");
        EnsureFolder(folder + "/Meshes");
        EnsureFolder(folder + "/Prefabs");
        EnsureFolder(folder + "/Layers");
    }

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ---- materials -----------------------------------------------------------------------------------------

    /// <summary>A flat matte material, saved once per name.</summary>
    public Material Flat(string name, Color colour)
    {
        if (materials.TryGetValue(name, out var m)) return m;
        m = new Material(Shader.Find("Standard")) { color = colour, enableInstancing = true };
        m.SetFloat("_Glossiness", 0.05f);
        AssetDatabase.CreateAsset(m, folder + "/Materials/" + name + ".mat");
        materials[name] = m;
        return m;
    }

    /// <summary>
    /// The material to use for a model's material: Quaternius flat colours are converted to gamma; a team colour replaces
    /// the materials that carry the kingdom colour in the castle models.
    /// </summary>
    Material Convert(Material source, string modelPath, Color? team)
    {
        if (source == null) return Flat("Fallback", new Color(0.6f, 0.55f, 0.5f));
        bool quaternius = modelPath.Contains("Quaternius");
        bool teamPart = team.HasValue && (source.name == "Main" || source.name == "Celing" || source.name == "LightRed" || source.name == "Flag");
        string pack = Path.GetFileName(Path.GetDirectoryName(modelPath));
        string key = (pack + "_" + Path.GetFileNameWithoutExtension(modelPath) + "_" + source.name).Replace(' ', '_').Replace('.', '_').Replace('|', '_');
        if (teamPart) key += "_" + ColorUtility.ToHtmlStringRGB(team.Value);
        if (materials.TryGetValue(key, out var m)) return m;

        m = new Material(source) { enableInstancing = true, name = key };
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (m.HasProperty("_Color"))
        {
            Color c = m.color;
            if (quaternius && m.mainTexture == null) c = c.gamma;
            if (source.name.ToLowerInvariant().Contains("skin") && c.maxColorComponent < 0.35f) c = new Color(0.87f, 0.66f, 0.5f);
            if (teamPart) c = team.Value;
            c.a = 1f;
            m.color = c;
        }
        AssetDatabase.CreateAsset(m, folder + "/Materials/" + key + ".mat");
        materials[key] = m;
        return m;
    }

    // ---- placing models -------------------------------------------------------------------------------------

    public static Bounds Measure(GameObject go)
    {
        var bounds = new Bounds(go.transform.position, Vector3.zero);
        bool first = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            if (r is SkinnedMeshRenderer skin && skin.sharedMesh != null)
            {
                var baked = new Mesh();
                skin.BakeMesh(baked, true);
                var v = baked.vertices;
                if (v.Length > 0)
                {
                    b = new Bounds(skin.transform.TransformPoint(v[0]), Vector3.zero);
                    foreach (var p in v) b.Encapsulate(skin.transform.TransformPoint(p));
                }
                Object.DestroyImmediate(baked);
            }
            if (first) { bounds = b; first = false; }
            else bounds.Encapsulate(b);
        }
        return bounds;
    }

    /// <summary>
    /// Instantiates a model so that its height (or, with <paramref name="width"/>, its larger horizontal side) has the
    /// given size in meters, standing with the middle of its foot on <paramref name="position"/>. Returns the holder object.
    /// </summary>
    public GameObject Place(string path, Transform parent, Vector3 position, float yaw, float height = 0f, float width = 0f, Color? team = null)
    {
        string full = path.StartsWith("Assets/") ? path : Art + path;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(full);
        if (prefab == null)
        {
            if (!Missing.Contains(full)) Missing.Add(full);
            return null;
        }
        var holder = new GameObject(prefab.name);
        holder.transform.SetParent(parent, false);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder.transform);
        foreach (var c in model.GetComponentsInChildren<Camera>(true)) c.enabled = false;
        foreach (var l in model.GetComponentsInChildren<Light>(true)) l.enabled = false;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            r.sharedMaterials = r.sharedMaterials.Select(m => Convert(m, full, team)).ToArray();

        var b = Measure(model);
        float scale = 1f;
        if (width > 0f) scale = width / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.z));
        else if (height > 0f) scale = height / Mathf.Max(0.001f, b.size.y);
        model.transform.localScale *= scale;
        b = Measure(model);
        model.transform.position += holder.transform.position - new Vector3(b.center.x, b.min.y, b.center.z);
        holder.transform.position = position;
        holder.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return holder;
    }

    // ---- terrain trees ---------------------------------------------------------------------------------------

    /// <summary>
    /// A tree prefab for the terrain: one mesh (the model's meshes combined, upright, at the given height, foot at the
    /// origin) with converted materials. Terrain trees ignore a model's own transforms, so they are baked in.
    /// </summary>
    public GameObject TreePrefab(string path, float height)
    {
        string full = Art + path;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(full);
        if (prefab == null) { Missing.Add(full); return null; }
        var go = (GameObject)Object.Instantiate(prefab);
        go.transform.position = Vector3.zero;
        var b = Measure(go);
        float scale = height / Mathf.Max(0.001f, b.size.y);
        var fix = Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-new Vector3(b.center.x, b.min.y, b.center.z));

        var parts = new Dictionary<Material, List<CombineInstance>>();
        foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null || filter.sharedMesh == null) continue;
            for (int s = 0; s < filter.sharedMesh.subMeshCount; s++)
            {
                var material = Convert(renderer.sharedMaterials[Mathf.Min(s, renderer.sharedMaterials.Length - 1)], full, null);
                if (!parts.TryGetValue(material, out var list)) parts[material] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = s, transform = fix * filter.transform.localToWorldMatrix });
            }
        }
        Object.DestroyImmediate(go);

        var subMeshes = parts.Values.Select(list =>
        {
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(list.ToArray(), true, true);
            return new CombineInstance { mesh = m, transform = Matrix4x4.identity };
        }).ToArray();
        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = prefab.name };
        mesh.CombineMeshes(subMeshes, false, false);
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, folder + "/Meshes/" + prefab.name + ".asset");

        var tree = new GameObject(prefab.name);
        tree.AddComponent<MeshFilter>().sharedMesh = mesh;
        tree.AddComponent<MeshRenderer>().sharedMaterials = parts.Keys.ToArray();
        var saved = PrefabUtility.SaveAsPrefabAsset(tree, folder + "/Prefabs/" + prefab.name + ".prefab");
        Object.DestroyImmediate(tree);
        return saved;
    }

    // ---- terrain layers --------------------------------------------------------------------------------------

    /// <summary>A terrain layer from a texture file, or from a flat colour when the file is not on this machine.</summary>
    public TerrainLayer Layer(string name, string texturePath, string normalPath, float tile, Color fallback, Color tint)
    {
        var texture = texturePath == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Art + texturePath);
        var normal = normalPath == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Art + normalPath);
        if (texture == null)
        {
            if (texturePath != null) Missing.Add(Art + texturePath);
            texture = new Texture2D(4, 4) { name = name + "_Colour" };
            texture.SetPixels(Enumerable.Repeat(fallback, 16).ToArray());
            texture.Apply();
            AssetDatabase.CreateAsset(texture, folder + "/Layers/" + name + "_Colour.asset");
        }
        if (normal != null)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(Art + normalPath);
            if (importer != null && importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.SaveAndReimport();
                normal = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + normalPath);
            }
        }
        var layer = new TerrainLayer
        {
            diffuseTexture = texture, normalMapTexture = normal, tileSize = new Vector2(tile, tile),
            metallic = 0f, smoothness = 0f, diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f),
        };
        AssetDatabase.CreateAsset(layer, folder + "/Layers/" + name + ".terrainlayer");
        return layer;
    }
}
