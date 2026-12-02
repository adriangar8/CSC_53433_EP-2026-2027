using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// End-to-end check of the ancient road brush inside Unity, on temporary in-memory TerrainData only:
// no project asset or scene is read or changed. Menu: Tools > Ancient Road > Self Test, or
//   Unity -batchmode -projectPath <project> -executeMethod AncientRoadSelfTest.Run -logFile <log>
// In batch mode the editor exits with code 0 (all checks passed) or 1.
public static class AncientRoadSelfTest
{
    const string Tag = "[AncientRoadSelfTest] ";
    const float Water = 8f, Size = 192f, MaxHeight = 40f;

    static int passed, failed;

    [MenuItem("Tools/Ancient Road/Self Test")]
    public static void Run()
    {
        passed = failed = 0;
        var garbage = new List<UnityEngine.Object>();
        try
        {
            RoadScenario(garbage);
            NoLayerScenario(garbage);
        }
        catch (Exception e)
        {
            failed++;
            Debug.LogError(Tag + "FAIL exception: " + e);
        }
        finally
        {
            // destroy in reverse order of creation (game objects before the data they use)
            for (int i = garbage.Count - 1; i >= 0; i--)
                if (garbage[i] != null)
                    UnityEngine.Object.DestroyImmediate(garbage[i]);
        }
        Debug.Log(Tag + (failed == 0 ? "SUCCESS" : "FAILURE") + ": " + passed + " passed, " + failed + " failed.");
        if (Application.isBatchMode)
            EditorApplication.Exit(failed == 0 ? 0 : 1);
    }

    static void Check(string name, bool ok, string detail = "")
    {
        string line = Tag + (ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  [" + detail + "]" : "");
        if (ok)
        {
            passed++;
            Debug.Log(line);
        }
        else
        {
            failed++;
            Debug.LogError(line);
        }
    }

    static T Keep<T>(List<UnityEngine.Object> garbage, T o) where T : UnityEngine.Object
    {
        o.hideFlags = HideFlags.HideAndDontSave;
        garbage.Add(o);
        return o;
    }

    // Hills with a river running along z at x = 96 (bed 5 m, water 8 m, banks 11 m)
    static float Ground(float x, float z)
    {
        float t = Mathf.Clamp01((Mathf.Abs(x - 96f) - 5f) / 10f);
        float land = 11f + 1.5f * Mathf.Sin(x / 13f) * Mathf.Cos(z / 17f);
        return Mathf.Lerp(5f, land, t * t * (3f - 2f * t));
    }

    static TerrainData MakeData(List<UnityEngine.Object> garbage, int resolution, int layers)
    {
        var data = Keep(garbage, new TerrainData());
        data.heightmapResolution = resolution;
        data.size = new Vector3(Size, MaxHeight, Size);
        var heights = new float[resolution, resolution];
        for (int z = 0; z < resolution; z++)
            for (int x = 0; x < resolution; x++)
                heights[z, x] = Ground(x * Size / (resolution - 1), z * Size / (resolution - 1)) / MaxHeight;
        data.SetHeights(0, 0, heights);

        data.alphamapResolution = 256;
        if (layers > 0)
        {
            var terrainLayers = new TerrainLayer[layers];
            for (int i = 0; i < layers; i++)
            {
                terrainLayers[i] = Keep(garbage, new TerrainLayer());
                terrainLayers[i].diffuseTexture = Keep(garbage, new Texture2D(4, 4));
            }
            data.terrainLayers = terrainLayers;
            var alpha = new float[256, 256, layers];
            for (int z = 0; z < 256; z++)
                for (int x = 0; x < 256; x++)
                    alpha[z, x, Mathf.Min(1, layers - 1)] = 1f;
            data.SetAlphamaps(0, 0, alpha);
        }
        return data;
    }

    static void AddVegetation(List<UnityEngine.Object> garbage, TerrainData data)
    {
        var tree = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Keep(garbage, tree);
        data.treePrototypes = new[] { new TreePrototype { prefab = tree } };
        data.RefreshPrototypes();
        var trees = new List<TreeInstance>();
        for (float z = 4; z < Size; z += 4)
            for (float x = 4; x < Size; x += 4)
                trees.Add(new TreeInstance
                {
                    position = new Vector3(x / Size, Ground(x, z) / MaxHeight, z / Size),
                    prototypeIndex = 0, widthScale = 1, heightScale = 1, color = Color.white, lightmapColor = Color.white,
                });
        data.SetTreeInstances(trees.ToArray(), false);

        data.SetDetailResolution(256, 16);
        data.detailPrototypes = new[]
        {
            new DetailPrototype
            {
                prototypeTexture = Keep(garbage, new Texture2D(4, 4)),
                renderMode = DetailRenderMode.GrassBillboard,
                usePrototypeMesh = false,
            }
        };
        var grass = new int[data.detailHeight, data.detailWidth];
        for (int y = 0; y < data.detailHeight; y++)
            for (int x = 0; x < data.detailWidth; x++)
                grass[y, x] = 1;
        data.SetDetailLayer(0, 0, 0, grass);
    }

    static void SetField(Type type, object target, string name, object value)
    {
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null)
            throw new MissingFieldException(type.Name, name);
        field.SetValue(target, value);
    }

    // A terrain object with CustomTerrain and the brush. CustomTerrain.Start needs scene objects (cursor,
    // camera), so its private state is filled in here instead.
    static AncientRoadBrush MakeBrush(List<UnityEngine.Object> garbage, TerrainData data)
    {
        var go = new GameObject("AncientRoadSelfTest");
        Keep(garbage, go);
        var unityTerrain = go.AddComponent<Terrain>();
        unityTerrain.terrainData = data;
        var custom = go.AddComponent<CustomTerrain>();
        int res = data.heightmapResolution;
        Type t = typeof(CustomTerrain);
        SetField(t, custom, "terrain", unityTerrain);
        SetField(t, custom, "terrain_data", data);
        SetField(t, custom, "terrain_size", data.size);
        SetField(t, custom, "heightmap_width", res);
        SetField(t, custom, "heightmap_height", res);
        SetField(t, custom, "heightmap_data", data.GetHeights(0, 0, res, res));
        SetField(t, custom, "amap_width", data.alphamapWidth);
        SetField(t, custom, "amap_height", data.alphamapHeight);
        SetField(t, custom, "alphamaps", data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight));
        SetField(t, custom, "detail_width", data.detailWidth);
        SetField(t, custom, "detail_height", data.detailHeight);
        if (data.detailPrototypes.Length > 0)
            SetField(t, custom, "detail_layer", data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 0));

        var brush = go.AddComponent<AncientRoadBrush>();
        SetField(typeof(Brush), brush, "terrain", custom);
        brush.saveNetworkAsset = false;
        brush.showStrokePreview = false;
        brush.settings.useWaterLevel = true;
        brush.settings.waterLevel = Water;
        return brush;
    }

    // Feeds a straight drag to the brush the way CustomTerrain does, then releases
    static bool Drag(AncientRoadBrush brush, Vector2 from, Vector2 to)
    {
        for (int i = 0; i <= 80; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, i / 80f);
            brush.callDraw(p.x, p.y);
        }
        return brush.ApplyStroke();
    }

    static float[,] Heights(TerrainData data)
    {
        return data.GetHeights(0, 0, data.heightmapResolution, data.heightmapResolution);
    }

    // Largest difference between two heightfields, in metres
    static float Difference(float[,] a, float[,] b)
    {
        float max = 0;
        for (int z = 0; z < a.GetLength(0); z++)
            for (int x = 0; x < a.GetLength(1); x++)
                max = Mathf.Max(max, Mathf.Abs(a[z, x] - b[z, x]) * MaxHeight);
        return max;
    }

    static float Difference(float[,,] a, float[,,] b)
    {
        float max = 0;
        for (int z = 0; z < a.GetLength(0); z++)
            for (int x = 0; x < a.GetLength(1); x++)
                for (int l = 0; l < a.GetLength(2); l++)
                    max = Mathf.Max(max, Mathf.Abs(a[z, x, l] - b[z, x, l]));
        return max;
    }

    static float[,,] Alpha(TerrainData data)
    {
        return data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
    }

    static int GrassAt(TerrainData data, float x, float z)
    {
        int i = Mathf.Clamp((int)(x / Size * data.detailWidth), 0, data.detailWidth - 1);
        int j = Mathf.Clamp((int)(z / Size * data.detailHeight), 0, data.detailHeight - 1);
        return data.GetDetailLayer(i, j, 1, 1, 0)[0, 0];
    }

    static int GrassTotal(TerrainData data)
    {
        int total = 0;
        foreach (int v in data.GetDetailLayer(0, 0, data.detailWidth, data.detailHeight, 0))
            total += v;
        return total;
    }

    static void RoadScenario(List<UnityEngine.Object> garbage)
    {
        var data = MakeData(garbage, 513, 4);
        AddVegetation(garbage, data);
        var brush = MakeBrush(garbage, data);
        var custom = brush.GetComponent<CustomTerrain>();

        float[,] originalHeights = Heights(data);
        float[,,] originalAlpha = Alpha(data);
        int originalTrees = data.treeInstanceCount;
        int originalGrass = GrassTotal(data);
        Check("setup: vegetation created", originalTrees > 1000 && originalGrass > 0, originalTrees + " trees, grass " + originalGrass);

        bool built = Drag(brush, new Vector2(30, 70), new Vector2(165, 110));
        Check("stroke across the river builds a road", built, brush.LastMessage);
        if (!built)
            return;
        brush.network.hideFlags = HideFlags.HideAndDontSave;
        garbage.Add(brush.network);

        var road = brush.network.Roads[0];
        float[,] builtHeights = Heights(data);
        Check("heights changed", Difference(originalHeights, builtHeights) > 0.1f, brush.LastReport.heights.Changed.Count + " samples");

        bool bed = true;
        for (int z = 0; z < data.heightmapResolution; z++)
            for (int x = 0; x < data.heightmapResolution; x++)
                if (originalHeights[z, x] * MaxHeight < Water - 0.01f && Mathf.Abs(builtHeights[z, x] - originalHeights[z, x]) > 1e-6f)
                    bed = false;
        Check("river bed untouched", bed);

        var sites = new List<AncientRoadBridgeSite>(brush.network.BridgeSites);
        Check("one complete bridge site saved", sites.Count == 1 && sites[0].complete && sites[0].start.y >= Water + 0.9f,
              sites.Count > 0 ? "length " + sites[0].length.ToString("0.0") + " m" : "none");

        float steepest = 0, heightError = 0;
        for (int i = 0; i < road.points.Length; i++)
        {
            if (sites.Count > 0 && i >= sites[0].startIndex - 2 && i <= sites[0].endIndex + 2)
                continue;
            Vector3 p = road.points[i];
            steepest = Mathf.Max(steepest, data.GetSteepness(p.x / Size, p.z / Size));
            heightError = Mathf.Max(heightError, Mathf.Abs(data.GetInterpolatedHeight(p.x / Size, p.z / Size) - p.y));
        }
        Check("road walkable along the centreline (< 35 deg)", steepest < 35f, steepest.ToString("0.0") + " deg");
        Check("saved centreline lies on the terrain", heightError < 0.35f, "largest gap " + heightError.ToString("0.00") + " m");

        var alpha = Alpha(data);
        bool sums = true;
        for (int z = 0; z < data.alphamapHeight; z++)
            for (int x = 0; x < data.alphamapWidth; x++)
                if (Mathf.Abs(alpha[z, x, 0] + alpha[z, x, 1] + alpha[z, x, 2] + alpha[z, x, 3] - 1f) > 0.03f)
                    sums = false;
        Vector3 mid = road.points[road.points.Length / 5];
        int ax = Mathf.RoundToInt(mid.x / Size * (data.alphamapWidth - 1));
        int az = Mathf.RoundToInt(mid.z / Size * (data.alphamapHeight - 1));
        Check("textures painted, weights sum to 1", sums && alpha[az, ax, 1] < 0.2f, "grass weight on the road " + alpha[az, ax, 1].ToString("0.00"));

        int onRoad = 0;
        foreach (var tree in data.treeInstances)
            if (brush.network.DistanceToRoad(new Vector3(tree.position.x * Size, 0, tree.position.z * Size)) < 1.5f)
                onRoad++;
        Check("trees cleared from the corridor only", onRoad == 0 && data.treeInstanceCount < originalTrees
              && data.treeInstanceCount > originalTrees - 200, (originalTrees - data.treeInstanceCount) + " removed");
        Check("grass cleared on the road only", GrassAt(data, mid.x, mid.z) == 0 && GrassAt(data, 10, 180) > 0);

        float cacheGap = 0;
        for (int i = 0; i < road.points.Length; i += 7)
        {
            Vector3 g = custom.world2grid(road.points[i].x, road.points[i].z);
            cacheGap = Mathf.Max(cacheGap, Mathf.Abs(custom.get((int)g.x, (int)g.z) - data.GetHeight((int)g.x, (int)g.z)));
        }
        Check("CustomTerrain cache matches TerrainData", cacheGap < 0.01f, cacheGap.ToString("0.0000") + " m");

        Check("undo succeeds", brush.UndoLast());
        Check("undo restores heights", Difference(originalHeights, Heights(data)) < 0.005f);
        Check("undo restores textures", Difference(originalAlpha, Alpha(data)) < 0.01f);
        Check("undo restores trees and grass", data.treeInstanceCount == originalTrees && GrassTotal(data) == originalGrass,
              data.treeInstanceCount + " trees, grass " + GrassTotal(data));
        Check("undo removes the network record", brush.network.Roads.Count == 0);

        Drag(brush, new Vector2(30, 70), new Vector2(165, 110));
        Check("same stroke and seed give the same road", Difference(builtHeights, Heights(data)) < 0.005f,
              "difference " + Difference(builtHeights, Heights(data)).ToString("0.0000") + " m");

        var first = brush.network.Roads[0];
        Vector3 join = first.points[first.points.Length / 6];
        bool second = Drag(brush, new Vector2(join.x + 1f, join.z + 1f), new Vector2(60, 170));
        bool joined = second && AncientRoadQueries.TryFindNearest(new[] { first }, brush.network.Roads[1].points[0], out var hit)
                      && hit.distance < 0.1f && Mathf.Abs(hit.point.y - brush.network.Roads[1].points[0].y) < 0.1f;
        Check("second road joins the first at matching height", joined, brush.LastMessage);

        bool edge = Drag(brush, new Vector2(0, 0), new Vector2(0, Size)) && Drag(brush, new Vector2(-20, 191.9f), new Vector2(70, 215));
        Check("strokes on and beyond the terrain edge are safe", edge, brush.LastMessage);

        while (brush.UndoCount > 0)
            brush.UndoLast();
        Check("undoing everything restores the terrain", Difference(originalHeights, Heights(data)) < 0.005f
              && Difference(originalAlpha, Alpha(data)) < 0.01f && data.treeInstanceCount == originalTrees
              && GrassTotal(data) == originalGrass && brush.network.Roads.Count == 0);

        bool refused = !Drag(brush, new Vector2(96, 20), new Vector2(96, 170));
        Check("a stroke along the river bed is refused, nothing changes", refused && Difference(originalHeights, Heights(data)) < 1e-4f, brush.LastMessage);
        Check("a single click is ignored", !Drag(brush, new Vector2(40, 40), new Vector2(40, 40)));
    }

    // A terrain without texture layers, trees or grass
    static void NoLayerScenario(List<UnityEngine.Object> garbage)
    {
        var data = MakeData(garbage, 257, 0);
        var brush = MakeBrush(garbage, data);
        bool built = Drag(brush, new Vector2(20, 30), new Vector2(70, 150));
        Check("terrain without layers, trees or grass still gets the road shape",
              built && brush.LastReport.texelsPainted == 0 && brush.LastReport.heights.Changed.Count > 100, brush.LastMessage);
        if (brush.network != null)
        {
            brush.network.hideFlags = HideFlags.HideAndDontSave;
            garbage.Add(brush.network);
        }
    }
}
