using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Buttons of <see cref="KingdomSurroundings"/>: build the mountains from a noise preview, write the model's job, and
/// import the model's result. The model itself (Tools/AITerrain/terrain_diffusion_bridge.py, Terrain Diffusion) runs on a
/// machine with an NVIDIA GPU; the job folder is copied there and back.
/// </summary>
[CustomEditor(typeof(KingdomSurroundings))]
public class KingdomSurroundingsEditor : Editor
{
    const string DataPath = "Assets/Student/Terrain/KingdomsMountainsData.asset";

    // Outside Temp/ (Unity empties it when it restarts) and outside Assets/ (not imported); ignored by git.
    static string JobDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AITerrain", "surroundings"));

    [Serializable] class Job { public int cells; public float strength; public int seed; }
    [Serializable] class Result { public int width; public int height; public float min; public float max; public float seconds; }

    string status = "";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var s = (KingdomSurroundings)target;
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(Application.isPlaying || s.map == null))
        {
            if (GUILayout.Button("Preview without AI (noise relief)", GUILayout.Height(26)))
                Run(s, () => Build(s, s.NoiseRelief(), "noise preview"));
            if (GUILayout.Button("1. Write AI job", GUILayout.Height(26)))
                Run(s, () => WriteJob(s));
            if (GUILayout.Button("2. Import AI result", GUILayout.Height(26)))
                Run(s, () => Import(s));
        }
        EditorGUILayout.HelpBox(
            $"Job folder: {JobDir}\n" +
            "After 1: copy the folder to the GPU machine, run\n" +
            "python terrain_diffusion_bridge.py --job <folder> --repo <terrain-diffusion>\n" +
            "copy the folder back (it now has result.raw and result.json), then press 2.\n" +
            "Edit mode only; Ctrl+Z undoes a build. Save the scene (Ctrl+S) afterwards.", MessageType.Info);
        if (status.Length > 0) EditorGUILayout.HelpBox(status, MessageType.None);
    }

    void Run(KingdomSurroundings s, Func<string> action)
    {
        try { status = action(); Debug.Log("KingdomSurroundings: " + status); }
        catch (Exception e) { status = e.Message; Debug.LogError("KingdomSurroundings: " + e.Message); }
    }

    static string WriteJob(KingdomSurroundings s)
    {
        Directory.CreateDirectory(JobDir);
        foreach (var old in new[] { "result.raw", "result.json", "result.tif" })
            File.Delete(Path.Combine(JobDir, old));
        var sketch = s.Sketch();
        var bytes = new byte[sketch.Length * 4];
        Buffer.BlockCopy(sketch, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(Path.Combine(JobDir, "sketch.raw"), bytes);
        File.WriteAllText(Path.Combine(JobDir, "job.json"),
                          JsonUtility.ToJson(new Job { cells = s.sketchCells, strength = s.noise, seed = s.seed }));
        return $"job written to {JobDir}: a {s.sketchCells} x {s.sketchCells} sketch, the board low ({KingdomSurroundings.Lowland:0} m) " +
               $"and the ring rising to {s.realPeak:0} m, noise {s.noise}, seed {s.seed}.";
    }

    static string Import(KingdomSurroundings s)
    {
        string raw = Path.Combine(JobDir, "result.raw"), json = Path.Combine(JobDir, "result.json");
        if (!File.Exists(raw) || !File.Exists(json))
            throw new Exception($"No result in {JobDir}: run the model on the GPU machine and copy the folder back first.");
        var result = JsonUtility.FromJson<Result>(File.ReadAllText(json));
        byte[] bytes = File.ReadAllBytes(raw);
        if (bytes.Length != result.width * result.height * 4)
            throw new Exception($"result.raw has {bytes.Length} bytes, expected {result.width * result.height * 4}.");
        var metres = new float[result.width * result.height];
        Buffer.BlockCopy(bytes, 0, metres, 0, bytes.Length);

        // Resample to the mountains' resolution (box average: the model's 30 m pixels are many per facet).
        int res = s.resolution;
        var relief = new float[res, res];
        float sy = (float)result.height / res, sx = (float)result.width / res;
        for (int i = 0; i < res; i++)
            for (int j = 0; j < res; j++)
            {
                int y0 = (int)(i * sy), y1 = Math.Min(result.height, Math.Max(y0 + 1, (int)((i + 1) * sy)));
                int x0 = (int)(j * sx), x1 = Math.Min(result.width, Math.Max(x0 + 1, (int)((j + 1) * sx)));
                double sum = 0;
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++)
                        sum += metres[y * result.width + x];
                relief[i, j] = (float)(sum / ((y1 - y0) * (x1 - x0)));
            }

        // The model's big trend is just our sketch (low board, high ring), which Compose already adds with its smoothstep;
        // keep its ridges and valleys: the result minus a broad blur of it (three box blurs ≈ a Gaussian, radius ~ band / 5).
        int radius = Mathf.Max(1, Mathf.RoundToInt(0.2f * s.Band / (s.Total / (res - 1))));
        var trend = relief;
        for (int pass = 0; pass < 3; pass++) trend = BoxBlur(trend, radius);
        for (int i = 0; i < res; i++)
            for (int j = 0; j < res; j++)
                relief[i, j] -= trend[i, j];

        // Keep the shape only: 0 at the band's 2nd percentile, 1 at its 98th.
        var inBand = new System.Collections.Generic.List<float>();
        float cell = s.Total / (res - 1);
        var board = s.BoardSize;
        for (int i = 0; i < res; i++)
            for (int j = 0; j < res; j++)
            {
                float x = j * cell - s.Band, z = i * cell - s.Band;
                if (x < 0f || z < 0f || x > board.x || z > board.y) inBand.Add(relief[i, j]);
            }
        inBand.Sort();
        float lo = inBand[(int)(0.02f * (inBand.Count - 1))], hi = inBand[(int)(0.98f * (inBand.Count - 1))];
        for (int i = 0; i < res; i++)
            for (int j = 0; j < res; j++)
                relief[i, j] = Mathf.Clamp01((relief[i, j] - lo) / Mathf.Max(1e-3f, hi - lo));

        return Build(s, relief, $"Terrain Diffusion result ({result.width} x {result.height} px, {result.min:0}..{result.max:0} m real, " +
                                $"{result.seconds:0} s on the GPU)");
    }

    static float[,] BoxBlur(float[,] a, int r)
    {
        int rows = a.GetLength(0), cols = a.GetLength(1);
        var tmp = new float[rows, cols];
        var result = new float[rows, cols];
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                float sum = 0f; int n = 0;
                for (int k = Math.Max(0, j - r); k <= Math.Min(cols - 1, j + r); k++) { sum += a[i, k]; n++; }
                tmp[i, j] = sum / n;
            }
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                float sum = 0f; int n = 0;
                for (int k = Math.Max(0, i - r); k <= Math.Min(rows - 1, i + r); k++) { sum += tmp[k, j]; n++; }
                result[i, j] = sum / n;
            }
        return result;
    }

    // Creates the Mountains terrain if needed, then shapes, cuts and paints it.
    static string Build(KingdomSurroundings s, float[,] relief, string source)
    {
        var map = s.map;
        var mapData = map.terrainData;
        var mountains = s.transform.Find("Mountains");
        Terrain terrain;
        if (mountains == null)
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(DataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, DataPath);
            }
            var go = Terrain.CreateTerrainGameObject(data);                       // Terrain + TerrainCollider
            go.name = "Mountains";
            UnityEngine.Object.DestroyImmediate(go.GetComponent<TerrainCollider>()); // scenery only: nothing stands on it
            go.transform.SetParent(s.transform, false);
            Undo.RegisterCreatedObjectUndo(go, "Build mountains");
            terrain = go.GetComponent<Terrain>();
        }
        else terrain = mountains.GetComponent<Terrain>();

        var td = terrain.terrainData;
        Undo.RegisterCompleteObjectUndo(td, "Build mountains");
        Undo.RecordObject(terrain.transform, "Build mountains");
        float height = Mathf.Max(mapData.size.y, s.peakHeight + 20f);
        td.heightmapResolution = s.resolution;
        td.alphamapResolution = 512;
        td.size = new Vector3(s.Total, height, s.Total);
        terrain.transform.position = map.transform.position - new Vector3(s.Band, 0f, s.Band);
        terrain.materialTemplate = map.materialTemplate;
        terrain.heightmapPixelError = map.heightmapPixelError;
        terrain.basemapDistance = map.basemapDistance;
        terrain.drawTreesAndFoliage = false;

        td.SetHeights(0, 0, s.Compose(relief, height, out bool[,] solid));
        td.SetHoles(0, 0, solid);
        var layers = s.Layers();
        td.terrainLayers = layers;
        td.SetAlphamaps(0, 0, s.Paint(td, layers));
        EditorUtility.SetDirty(td);
        AssetDatabase.SaveAssetIfDirty(td);                                     // the heights and paint go to disk now
        EditorUtility.SetDirty(terrain);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(s.gameObject.scene);
        return $"mountains built from the {source}: {s.Total:0.0} m square, a {s.Band:0.0} m band, up to {s.peakHeight:0} m above the board's edge.";
    }
}
