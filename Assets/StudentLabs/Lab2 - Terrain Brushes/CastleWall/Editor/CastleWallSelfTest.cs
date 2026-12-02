using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Runs the wall checks and builds walls on a temporary TerrainData held only in memory. No asset or scene is
/// touched. Batch mode: -batchmode -executeMethod CastleWallSelfTest.Run (exit code 0 = success, 1 = failure).
/// </summary>
public static class CastleWallSelfTest
{
    static int failures;

    static void Log(string message) => Debug.Log("[CastleWallSelfTest] " + message);

    static void Check(bool condition, string message)
    {
        if (condition) return;
        failures++;
        Debug.LogError("[CastleWallSelfTest] FAIL " + message);
    }

    [MenuItem("Medieval Times/Castle Walls/Run self test")]
    public static void Run()
    {
        failures = 0;
        try
        {
            failures += CastleWallChecks.RunAll(Log);
            UnityChecks();
        }
        catch (Exception e)
        {
            failures++;
            Debug.LogError("[CastleWallSelfTest] exception " + e);
        }
        Log(failures == 0 ? "PASSED" : "FAILED with " + failures + " failure(s)");
        if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
    }

    static void UnityChecks()
    {
        var data = new TerrainData { hideFlags = HideFlags.HideAndDontSave };
        CastleWallStructure wall = null;
        try
        {
            data.heightmapResolution = 257;
            data.size = new Vector3(96f, 30f, 96f);
            var heights = new float[257, 257];
            for (int z = 0; z < 257; z++)
                for (int x = 0; x < 257; x++) heights[z, x] = (6f + 1.5f * Mathf.Sin(x * 0.03f) * Mathf.Cos(z * 0.025f)) / 30f;
            data.SetHeights(0, 0, heights);
            var before = data.GetHeights(0, 0, 257, 257);

            var settings = new WallSettings { amplitude = 2f, moat = true, rampart = true, gateTarget = new Vector2(48f, 0f) };
            var stroke = new System.Collections.Generic.List<Vector2>();
            for (float a = 0f; a <= 355f; a += 3f)
                stroke.Add(new Vector2(48f, 48f) + 28f * new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)));
            var path = WallStroke.Process(stroke, settings);
            Check(path != null && path.Closed, "the circle stroke closes");

            var grid = new WallTerrainDataGrid(data, Vector3.zero);
            wall = CastleWallFactory.Create(WallBlueprint.From(path), settings, new WallStyle(), grid, data, false);
            wall.gameObject.hideFlags = HideFlags.HideAndDontSave;

            var mesh = wall.GetComponent<MeshFilter>().sharedMesh;
            Check(mesh != null && mesh.vertexCount > 1000, "mesh created");
            Check(mesh.subMeshCount == WallMeshData.SubmeshCount, "submeshes");
            Check(mesh.bounds.size.x > 40f && mesh.bounds.size.z > 40f && mesh.bounds.size.y < 25f, "mesh bounds " + mesh.bounds.size);
            Check(wall.GetComponent<MeshRenderer>().sharedMaterials.Length == WallMeshData.SubmeshCount, "materials");
            Check(wall.GetComponent<MeshCollider>() != null, "collider");
            Check(wall.Gates.Count == 1 && wall.reachableShare > 0.9f, "gate and reachability " + wall.reachableShare);
            Check(!wall.Blocks(wall.GatePosition(0), 0.5f), "the gate is open");
            var line = wall.Centreline();
            int blocked = 0;
            foreach (var p in line) if (wall.Blocks(p, 0.5f)) blocked++;
            Check(blocked >= line.Length - 4, "the wall line blocks: " + blocked + " of " + line.Length);
            Check(!wall.Blocks(new Vector3(48f, 0f, 48f), 0.5f), "the town centre is free");

            // The opening must also be open for the physics mesh at walking height.
            var gate = wall.Gates[0];
            Vector3 through = new Vector3(gate.outward.x, 0f, gate.outward.y);
            Vector3 start = wall.GatePosition(0) + Vector3.up * 1.2f - through * 4f;
            Physics.SyncTransforms();
            Check(!wall.GetComponent<MeshCollider>().Raycast(new Ray(start, through), out _, 8f), "a ray passes through the gate");

            var changed = data.GetHeights(0, 0, 257, 257);
            Check(Difference(before, changed) > 0.5f / 30f, "earthworks written to the TerrainData");
            wall.settings.seed++;
            CastleWallFactory.Rebuild(wall, new WallTerrainDataGrid(data, Vector3.zero), false);
            Check(wall.Gates.Count == 1 && wall.GetComponent<MeshFilter>().sharedMesh == mesh, "rebuild keeps the mesh object");
            CastleWallFactory.Remove(wall, new WallTerrainDataGrid(data, Vector3.zero));
            float left = Difference(before, data.GetHeights(0, 0, 257, 257));
            Check(left * 30f < 0.01f, "undo restores the terrain, largest error " + left * 30f + " m");
            Log("Unity checks done");
        }
        finally
        {
            if (wall != null)
            {
                var mesh = wall.GetComponent<MeshFilter>().sharedMesh;
                var materials = wall.GetComponent<MeshRenderer>().sharedMaterials;
                UnityEngine.Object.DestroyImmediate(wall.gameObject);
                if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
                if (Application.isBatchMode)
                    foreach (var m in materials) if (m != null && !EditorUtility.IsPersistent(m)) UnityEngine.Object.DestroyImmediate(m);
            }
            UnityEngine.Object.DestroyImmediate(data);
        }
    }

    static float Difference(float[,] a, float[,] b)
    {
        float max = 0f;
        for (int z = 0; z < a.GetLength(0); z++)
            for (int x = 0; x < a.GetLength(1); x++) max = Mathf.Max(max, Mathf.Abs(a[z, x] - b[z, x]));
        return max;
    }
}
