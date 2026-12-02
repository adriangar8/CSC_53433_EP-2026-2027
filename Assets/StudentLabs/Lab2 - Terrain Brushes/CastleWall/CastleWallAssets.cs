#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-only persistence: meshes, materials and a prefab per wall under <see cref="Root"/>, and the list of
/// walls drawn in Play mode that still have to be placed into their scene.
/// </summary>
public static class CastleWallAssets
{
    public const string Root = "Assets/Student/Generated/CastleWalls";
    const string PendingKey = "CastleWall.Pending";

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    public static string PrefabPath(string assetName) => Root + "/" + assetName + ".prefab";
    static string MeshPath(string assetName) => Root + "/Meshes/" + assetName + "_Mesh.asset";

    /// <summary>The shared material of a surface and colour, created on first use.</summary>
    public static Material Material(WallSurface surface, Color colour)
    {
        EnsureFolder(Root + "/Materials");
        string path = Root + "/Materials/Wall_" + surface + "_" + ColorUtility.ToHtmlStringRGB(colour) + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = CastleWallFactory.NewMaterial(colour);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    /// <summary>Saves (or updates) the mesh and the prefab of a wall.</summary>
    public static void Save(CastleWallStructure wall)
    {
        EnsureFolder(Root + "/Meshes");
        if (string.IsNullOrEmpty(wall.assetName))
        {
            int n = 1;
            while (File.Exists(PrefabPath(Name(n))) || File.Exists(MeshPath(Name(n)))) n++;
            wall.assetName = Name(n);
        }
        wall.gameObject.name = wall.assetName;
        var mesh = wall.GetComponent<MeshFilter>().sharedMesh;
        if (!AssetDatabase.Contains(mesh))
        {
            mesh.name = wall.assetName + "_Mesh";
            AssetDatabase.DeleteAsset(MeshPath(wall.assetName));
            AssetDatabase.CreateAsset(mesh, MeshPath(wall.assetName));
        }
        else
        {
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
        }
        // A fresh copy, so that a scene prefab instance never turns into a prefab variant.
        var copy = Object.Instantiate(wall.gameObject);
        copy.name = wall.assetName;
        PrefabUtility.SaveAsPrefabAsset(copy, PrefabPath(wall.assetName));
        Object.DestroyImmediate(copy);
        SaveTerrain(wall.terrainData);
    }

    static string Name(int n) => "Wall_" + n.ToString("000");

    /// <summary>Writes changed heights and trees to disk.</summary>
    public static void SaveTerrain(TerrainData data)
    {
        if (data == null || !AssetDatabase.Contains(data)) return;
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssetIfDirty(data);
    }

    public static void Delete(string assetName)
    {
        if (string.IsNullOrEmpty(assetName)) return;
        Unqueue(PrefabPath(assetName));
        AssetDatabase.DeleteAsset(PrefabPath(assetName));
        AssetDatabase.DeleteAsset(MeshPath(assetName));
    }

    /// <summary>Entries "scene path|prefab path", surviving the end of Play mode.</summary>
    public static string[] Pending
    {
        get => SessionState.GetString(PendingKey, "").Split(new[] { '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
        set => SessionState.SetString(PendingKey, string.Join("\n", value));
    }

    public static void Queue(string assetName)
    {
        Unqueue(PrefabPath(assetName));
        var list = new System.Collections.Generic.List<string>(Pending) { SceneManager.GetActiveScene().path + "|" + PrefabPath(assetName) };
        Pending = list.ToArray();
    }

    public static void Unqueue(string prefabPath)
    {
        var list = new System.Collections.Generic.List<string>(Pending);
        list.RemoveAll(e => e.EndsWith("|" + prefabPath));
        Pending = list.ToArray();
    }
}
#endif
