using System.Collections.Generic;
using UnityEngine;

/// <summary>A Unity heightmap read and written through TerrainData (edit mode, scripts, tests).</summary>
public sealed class WallTerrainDataGrid : IWallHeightGrid
{
    readonly TerrainData data;
    readonly float[,] heights; // [z, x], 0..1
    int minX = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxZ = -1;

    public int ResolutionX { get; }
    public int ResolutionZ { get; }
    public float CellX { get; }
    public float CellZ { get; }
    public Vector3 Origin { get; }
    public float MaxHeight { get; }

    public WallTerrainDataGrid(TerrainData terrainData, Vector3 origin)
    {
        data = terrainData;
        ResolutionX = ResolutionZ = data.heightmapResolution;
        CellX = data.size.x / (ResolutionX - 1);
        CellZ = data.size.z / (ResolutionZ - 1);
        MaxHeight = data.size.y;
        Origin = origin;
        heights = data.GetHeights(0, 0, ResolutionX, ResolutionZ);
    }

    public float Get(int x, int z) => heights[z, x] * MaxHeight;

    public void Set(int x, int z, float height)
    {
        heights[z, x] = height / MaxHeight;
        minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
        minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
    }

    /// <summary>Writes the changed rectangle to the TerrainData.</summary>
    public void Apply()
    {
        if (maxX < 0) return;
        var block = new float[maxZ - minZ + 1, maxX - minX + 1];
        for (int z = minZ; z <= maxZ; z++)
            for (int x = minX; x <= maxX; x++) block[z - minZ, x - minX] = heights[z, x];
        data.SetHeights(minX, minZ, block);
        minX = minZ = int.MaxValue;
        maxX = maxZ = -1;
    }
}

/// <summary>The heightmap behind CustomTerrain, so that walls and the other brushes share one copy in Play mode.</summary>
public sealed class WallCustomTerrainGrid : IWallHeightGrid
{
    readonly CustomTerrain terrain;
    public int ResolutionX { get; }
    public int ResolutionZ { get; }
    public float CellX { get; }
    public float CellZ { get; }
    public Vector3 Origin { get; }
    public float MaxHeight { get; }

    public WallCustomTerrainGrid(CustomTerrain terrain, Vector3 origin)
    {
        this.terrain = terrain;
        Vector3 grid = terrain.gridSize(), size = terrain.terrainSize();
        ResolutionX = (int)grid.x;
        ResolutionZ = (int)grid.z;
        CellX = size.x / (ResolutionX - 1);
        CellZ = size.z / (ResolutionZ - 1);
        MaxHeight = size.y;
        Origin = origin;
    }

    // CustomTerrain wraps indices around the edges: refuse to do that.
    void Require(int x, int z)
    {
        if (x < 0 || z < 0 || x >= ResolutionX || z >= ResolutionZ)
            throw new System.ArgumentOutOfRangeException(nameof(x), "node (" + x + ", " + z + ") is outside the terrain");
    }

    public float Get(int x, int z) { Require(x, z); return terrain.get(x, z); }
    public void Set(int x, int z, float height) { Require(x, z); terrain.set(x, z, height); }
    public void Apply() => terrain.save();
}

/// <summary>Turns blueprints into wall GameObjects. Usable from the brush, the inspector or your own scripts.</summary>
public static class CastleWallFactory
{
    static readonly Dictionary<Color, Material> runtimeMaterials = new Dictionary<Color, Material>();

    /// <summary>Builds a new wall and shapes the terrain under it.</summary>
    /// <param name="data">The terrain's data (for trees and later rebuilds), or null.</param>
    public static CastleWallStructure Create(WallBlueprint blueprint, WallSettings settings, WallStyle style,
                                             IWallHeightGrid grid, TerrainData data, bool saveAssets)
    {
        var go = new GameObject("Castle Wall");
        var wall = go.AddComponent<CastleWallStructure>();
        wall.blueprint = blueprint;
        wall.settings = settings.Clone();
        wall.style = style.Clone();
        wall.terrainData = data;
        wall.terrainOrigin = grid.Origin;
        Vector2 centre = Vector2.zero;
        foreach (var p in blueprint.points) centre += p / blueprint.points.Count;
        wall.anchor = new Vector3(Mathf.Round(centre.x), grid.Origin.y, Mathf.Round(centre.y));
        Build(wall, grid, saveAssets);
        return wall;
    }

    /// <summary>Takes the wall's earthworks back and builds it again from its blueprint and settings.</summary>
    public static void Rebuild(CastleWallStructure wall, IWallHeightGrid grid, bool saveAssets)
    {
        Remove(wall, grid);
        Build(wall, grid, saveAssets);
    }

    /// <summary>Restores the terrain heights and trees the wall changed. The object itself is kept.</summary>
    public static void Remove(CastleWallStructure wall, IWallHeightGrid grid)
    {
        bool reshaped = wall.patch.cells.Length > 0;
        if (WallEarthworks.Restore(grid, wall.patch) < 0)
            Debug.LogWarning("[CastleWall] The terrain resolution changed: heights cannot be restored.");
        wall.patch = new WallTerrainPatch();
        RestoreTrees(wall, reshaped);
    }

    static void Build(CastleWallStructure wall, IWallHeightGrid grid, bool saveAssets)
    {
        var result = WallPlanner.Build(wall.blueprint, wall.settings, grid);
        var settings = result.layout.settings;
        wall.patch = result.patch;
        wall.reachableShare = result.reachableShare;
        wall.Store(result.plan);
        wall.transform.SetPositionAndRotation(wall.anchor, Quaternion.identity);
        wall.transform.localScale = Vector3.one;

        bool towerPrefab = wall.style.towerPrefab != null, gatePrefab = wall.style.gatePrefab != null;
        var data = WallMeshBuilder.Build(result.plan, settings, wall.anchor, !towerPrefab, !gatePrefab);

        var filter = wall.GetComponent<MeshFilter>();
        if (filter == null) filter = wall.gameObject.AddComponent<MeshFilter>();
        var renderer = wall.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = wall.gameObject.AddComponent<MeshRenderer>();
        var mesh = filter.sharedMesh != null ? filter.sharedMesh : new Mesh();
        Fill(mesh, data);
        mesh.name = "CastleWallMesh";
        filter.sharedMesh = mesh;
        renderer.sharedMaterials = Materials(wall.style, saveAssets);

        var collider = wall.GetComponent<MeshCollider>();
        if (wall.style.addCollider)
        {
            if (collider == null) collider = wall.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = null; // forces PhysX to cook the new shape
            collider.sharedMesh = mesh;
        }
        else if (collider != null) Dispose(collider);

        for (int i = wall.transform.childCount - 1; i >= 0; i--) Dispose(wall.transform.GetChild(i).gameObject);
        if (towerPrefab) PlaceTowers(wall, result.plan);
        if (gatePrefab) PlaceGates(wall, result.plan);

        if (settings.clearTrees && wall.terrainData != null) ClearTrees(wall, settings, grid);
    }

    static void Dispose(Object o)
    {
        if (Application.isPlaying)
        {
            if (o is GameObject go) go.transform.SetParent(null);
            Object.Destroy(o);
        }
        else Object.DestroyImmediate(o);
    }

    public static void Fill(Mesh mesh, WallMeshData data)
    {
        mesh.Clear();
        mesh.indexFormat = data.vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(data.vertices);
        mesh.SetNormals(data.normals);
        mesh.subMeshCount = WallMeshData.SubmeshCount;
        for (int i = 0; i < WallMeshData.SubmeshCount; i++) mesh.SetTriangles(data.triangles[i], i);
        mesh.RecalculateBounds();
    }

    /// <summary>A flat, matte Standard material.</summary>
    public static Material NewMaterial(Color colour)
    {
        var shader = Shader.Find("Standard");
        var material = new Material(shader != null ? shader : Shader.Find("Diffuse")) { color = colour };
        material.SetFloat("_Glossiness", 0.05f);
        material.SetFloat("_Metallic", 0f);
        return material;
    }

    static Material[] Materials(WallStyle style, bool saveAssets)
    {
        var result = new Material[WallMeshData.SubmeshCount];
        for (int i = 0; i < result.Length; i++)
        {
            var surface = (WallSurface)i;
            result[i] = style.Override(surface);
            if (result[i] != null) continue;
#if UNITY_EDITOR
            if (saveAssets) { result[i] = CastleWallAssets.Material(surface, style.ColourOf(surface)); continue; }
#endif
            Color colour = style.ColourOf(surface);
            if (!runtimeMaterials.TryGetValue(colour, out var material) || material == null)
                runtimeMaterials[colour] = material = NewMaterial(colour);
            result[i] = material;
        }
        return result;
    }

    /// <summary>Scales a prefab to a given footprint width and stands it on a point.</summary>
    static void Stand(GameObject prefab, Transform parent, Vector3 ground, float yaw, float width, bool alongX)
    {
        var instance = Object.Instantiate(prefab, ground, Quaternion.identity);
        instance.name = prefab.name;
        var renderers = instance.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float extent = alongX ? bounds.size.x : Mathf.Max(bounds.size.x, bounds.size.z);
            if (extent > 0.01f)
            {
                float scale = width / extent;
                float foot = (bounds.min.y - ground.y) * scale;
                instance.transform.localScale *= scale;
                instance.transform.position = ground - Vector3.up * Mathf.Max(0f, foot);
            }
        }
        instance.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * instance.transform.rotation;
        instance.transform.SetParent(parent, true);
    }

    static void PlaceTowers(CastleWallStructure wall, WallPlan plan)
    {
        foreach (var t in plan.towers)
            Stand(wall.style.towerPrefab, wall.transform, new Vector3(t.centre.x, t.ground, t.centre.y),
                  -t.angle * Mathf.Rad2Deg + wall.style.prefabYaw, 2f * t.radius, false);
    }

    static void PlaceGates(CastleWallStructure wall, WallPlan plan)
    {
        foreach (var g in plan.gates)
        {
            if (g.breach) continue;
            float yaw = -Mathf.Atan2(g.tangent.y, g.tangent.x) * Mathf.Rad2Deg;
            Stand(wall.style.gatePrefab, wall.transform, new Vector3(g.centre.x, g.ground, g.centre.y),
                  yaw + wall.style.prefabYaw, g.width + 4f * g.flankRadius, true);
        }
    }

    /// <summary>Removes the trees under the wall, in the gates and in the moat; keeps the others on the ground.</summary>
    static void ClearTrees(CastleWallStructure wall, WallSettings s, IWallHeightGrid grid)
    {
        var data = wall.terrainData;
        var trees = data.treeInstances;
        if (trees.Length == 0) return;
        var kept = new List<TreeInstance>(trees.Length);
        var removed = new List<WallTreeRecord>();
        var o = new Vector2(wall.anchor.x, wall.anchor.z);
        float band = s.moat ? WallEarthworks.MoatCentre(s) + s.moatBottomWidth * 0.5f + s.moatBankWidth : 0f;
        bool moved = false;
        foreach (var tree in trees)
        {
            var p = new Vector2(grid.Origin.x + tree.position.x * data.size.x, grid.Origin.z + tree.position.z * data.size.z);
            var world = new Vector3(p.x, 0f, p.y);
            float distance = wall.DistanceTo(world);
            bool clear = wall.Footprint.Blocks(p - o, 1f) || (band > 0f && distance < band);
            foreach (var g in wall.Gates)
            {
                Vector2 rel = p - o - g.centre;
                clear |= Mathf.Abs(Vector2.Dot(rel, g.tangent)) < g.width * 0.5f + 1f && Mathf.Abs(Vector2.Dot(rel, g.outward)) < 6f;
            }
            if (clear)
            {
                removed.Add(new WallTreeRecord
                {
                    position = tree.position, widthScale = tree.widthScale, heightScale = tree.heightScale, rotation = tree.rotation,
                    color = tree.color, lightmapColor = tree.lightmapColor, prototypeIndex = tree.prototypeIndex,
                });
                continue;
            }
            var t = tree;
            if (distance < s.foundationHalfWidth + s.foundationBlend + band + s.rampartBankWidth)
            {
                t.position.y = (WallGridUtil.Sample(grid, p) - grid.Origin.y) / data.size.y;
                moved = true;
            }
            kept.Add(t);
        }
        wall.removedTrees = removed;
        if (removed.Count > 0 || moved) data.SetTreeInstances(kept.ToArray(), false);
    }

    /// <summary>Brings the removed trees back and puts every tree on the restored ground.</summary>
    static void RestoreTrees(CastleWallStructure wall, bool reshaped)
    {
        var data = wall.terrainData;
        if (data == null || (wall.removedTrees.Count == 0 && (!reshaped || data.treeInstanceCount == 0))) return;
        var trees = new List<TreeInstance>(data.treeInstances);
        int prototypes = data.treePrototypes.Length;
        foreach (var r in wall.removedTrees)
        {
            if (r.prototypeIndex >= prototypes) continue;
            trees.Add(new TreeInstance
            {
                position = r.position, widthScale = r.widthScale, heightScale = r.heightScale, rotation = r.rotation,
                color = r.color, lightmapColor = r.lightmapColor, prototypeIndex = r.prototypeIndex,
            });
        }
        data.SetTreeInstances(trees.ToArray(), true);
        wall.removedTrees = new List<WallTreeRecord>();
    }
}
