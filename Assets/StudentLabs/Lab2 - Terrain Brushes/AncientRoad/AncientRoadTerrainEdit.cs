using System.Collections.Generic;
using UnityEngine;

// One road applied to the terrain, with everything needed to take it back: only the samples, texels,
// trees and grass cells the road touched are remembered, so undo leaves other edits alone.
// Heights and textures go through CustomTerrain (which caches them); trees and grass go to TerrainData.
public class AncientRoadTerrainEdit
{
    struct Height { public int x, z; public float value; }
    struct Texel { public int x, z; public float[] weights; }
    struct Grass { public int layer, x, y, value; }

    readonly List<Height> heights = new List<Height>();
    readonly List<Texel> texels = new List<Texel>();
    readonly List<TreeInstance> removedTrees = new List<TreeInstance>();
    readonly List<TreeInstance> movedTrees = new List<TreeInstance>();   // as they were before
    readonly List<Grass> grass = new List<Grass>();

    public int RoadId;
    public int HeightCount => heights.Count;
    public int TexelCount => texels.Count;
    public int TreesRemoved => removedTrees.Count;
    public int GrassCleared => grass.Count;

    // The current heightfield as the road maths wants it
    public static AncientRoadGrid ReadGrid(CustomTerrain terrain)
    {
        Vector3 samples = terrain.gridSize();
        Vector3 size = terrain.terrainSize();
        var grid = new AncientRoadGrid((int)samples.x, (int)samples.z, size.x, size.z, size.y);
        for (int z = 0; z < grid.ResZ; z++)
            for (int x = 0; x < grid.ResX; x++)
                grid.H[z, x] = terrain.get(x, z);
        return grid;
    }

    public static AncientRoadTerrainEdit Apply(CustomTerrain terrain, TerrainData data, AncientRoadPlan plan,
                                               AncientRoadGrid before, AncientRoadHeightResult result,
                                               IList<AncientRoadRecord> existing)
    {
        var edit = new AncientRoadTerrainEdit();

        // Heights
        foreach (int index in result.Changed)
        {
            int x = index % before.ResX, z = index / before.ResX;
            edit.heights.Add(new Height { x = x, z = z, value = before.H[z, x] });
            terrain.set(x, z, result.Heights[z, x]);
        }
        if (edit.heights.Count > 0)
            terrain.save();

        // Textures
        float[,,] alpha = terrain.getTextures();
        if (alpha != null && alpha.GetLength(2) > 0)
        {
            int layers = alpha.GetLength(2);
            int painted = AncientRoadPainter.Paint(plan, alpha, before, existing, (x, z) =>
            {
                var weights = new float[layers];
                for (int l = 0; l < layers; l++)
                    weights[l] = alpha[z, x, l];
                edit.texels.Add(new Texel { x = x, z = z, weights = weights });
            });
            if (painted > 0)
                terrain.saveTextures();
        }

        var after = new AncientRoadGrid(before.ResX, before.ResZ, before.SizeX, before.SizeZ, before.MaxHeight) { H = result.Heights };
        edit.ClearTrees(data, plan, before, after);
        edit.ClearGrass(terrain, data, plan);
        return edit;
    }

    // Removes trees in the corridor; puts the others standing on reshaped ground back onto the surface
    void ClearTrees(TerrainData data, AncientRoadPlan plan, AncientRoadGrid before, AncientRoadGrid after)
    {
        TreeInstance[] trees = data.treeInstances;
        if (trees.Length == 0)
            return;
        var s = plan.Settings;
        float outside = s.shoulderWidth + s.ditchWidth + s.treeClearance;
        float reach = plan.MaxFormationHalfWidth + s.treeClearance;
        Vector2 min = plan.Points[0], max = plan.Points[0];
        foreach (var p in plan.Points)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        var kept = new List<TreeInstance>(trees.Length);
        foreach (var tree in trees)
        {
            // Tree positions are normalised to the terrain (0 to 1 on each axis)
            float x = tree.position.x * before.SizeX, z = tree.position.z * before.SizeZ;
            bool near = x >= min.x - reach && x <= max.x + reach && z >= min.y - reach && z <= max.y + reach;
            if (near && InCorridor(plan, new Vector2(x, z), outside))
            {
                removedTrees.Add(tree);
                continue;
            }
            var result = tree;
            float change = after.Sample(x, z) - before.Sample(x, z);
            if (Mathf.Abs(change) > 0.02f)
            {
                movedTrees.Add(tree);
                result.position.y = Mathf.Clamp01(tree.position.y + change / before.MaxHeight);
            }
            kept.Add(result);
        }
        if (removedTrees.Count > 0 || movedTrees.Count > 0)
            data.SetTreeInstances(kept.ToArray(), false);
    }

    static bool InCorridor(AncientRoadPlan plan, Vector2 q, float outside)
    {
        for (int i = 0; i + 1 < plan.Points.Length; i++)
        {
            Vector2 a = plan.Points[i], ab = plan.Points[i + 1] - a;
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0;
            float reach = Mathf.Max(plan.HalfLeft[i], plan.HalfRight[i]) + outside;
            if ((q - a - ab * t).sqrMagnitude <= reach * reach)
                return true;
        }
        return false;
    }

    // Clears the grass (detail) cells of every detail layer inside the corridor
    void ClearGrass(CustomTerrain terrain, TerrainData data, AncientRoadPlan plan)
    {
        int layers = data.detailPrototypes.Length;
        int width = data.detailWidth, height = data.detailHeight;
        if (layers == 0 || width < 1 || height < 1)
            return;
        var s = plan.Settings;
        float cellX = data.size.x / width, cellZ = data.size.z / height;
        float outside = s.shoulderWidth + s.ditchWidth + s.detailClearance;
        float reach = plan.MaxFormationHalfWidth + s.detailClearance + Mathf.Max(cellX, cellZ);
        // detail cell (x, y) is centred at (x + 0.5) cells
        var field = new AncientRoadField(plan, width, height, cellX, cellZ, 0.5f, reach, true);
        if (field.CountX == 0 || field.CountZ == 0)
            return;
        int[,] cached = terrain.getDetails();      // CustomTerrain's copy of layer 0

        for (int layer = 0; layer < layers; layer++)
        {
            int[,] map = data.GetDetailLayer(field.X0, field.Z0, field.CountX, field.CountZ, layer);
            bool changed = false;
            for (int j = 0; j < field.CountZ; j++)
            {
                for (int i = 0; i < field.CountX; i++)
                {
                    int x = field.X0 + i, y = field.Z0 + j;
                    if (map[j, i] == 0 || !field.TryGet(x, y, out var p) || p.distance > p.halfWidth + outside)
                        continue;
                    grass.Add(new Grass { layer = layer, x = x, y = y, value = map[j, i] });
                    map[j, i] = 0;
                    changed = true;
                    if (layer == 0)
                        Mirror(cached, x, y, 0);
                }
            }
            if (changed)
                data.SetDetailLayer(field.X0, field.Z0, layer, map);
        }
    }

    static void Mirror(int[,] cached, int x, int y, int value)
    {
        if (cached != null && y < cached.GetLength(0) && x < cached.GetLength(1))
            cached[y, x] = value;
    }

    // Puts back everything this road changed
    public void Revert(CustomTerrain terrain, TerrainData data)
    {
        foreach (var h in heights)
            terrain.set(h.x, h.z, h.value);
        if (heights.Count > 0)
            terrain.save();

        float[,,] alpha = terrain.getTextures();
        if (texels.Count > 0 && alpha != null)
        {
            foreach (var t in texels)
                for (int l = 0; l < t.weights.Length && l < alpha.GetLength(2); l++)
                    alpha[t.z, t.x, l] = t.weights[l];
            terrain.saveTextures();
        }

        if (removedTrees.Count > 0 || movedTrees.Count > 0)
        {
            var trees = new List<TreeInstance>(data.treeInstances);
            foreach (var old in movedTrees)
            {
                for (int i = 0; i < trees.Count; i++)
                {
                    if (trees[i].prototypeIndex == old.prototypeIndex
                        && Mathf.Abs(trees[i].position.x - old.position.x) < 1e-5f
                        && Mathf.Abs(trees[i].position.z - old.position.z) < 1e-5f)
                    {
                        trees[i] = old;
                        break;
                    }
                }
            }
            trees.AddRange(removedTrees);
            data.SetTreeInstances(trees.ToArray(), false);
        }

        int[,] cached = terrain.getDetails();
        var cell = new int[1, 1];
        foreach (var g in grass)
        {
            cell[0, 0] = g.value;
            data.SetDetailLayer(g.x, g.y, g.layer, cell);
            if (g.layer == 0)
                Mirror(cached, g.x, g.y, g.value);
        }
    }
}
