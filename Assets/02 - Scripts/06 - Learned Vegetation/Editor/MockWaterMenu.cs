using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Kingdoms > Add Mock Water: puts MockWater on the open scene's terrain, ponds in low ground away from
// every castle and garden. Running it again places them again (undo works).
public static class MockWaterMenu
{
    const float Margin = 3f;   // metres kept free around castles and gardens

    [MenuItem("Tools/Kingdoms/Add Mock Water")]
    public static void Add()
    {
        var shaper = Object.FindFirstObjectByType<KingdomTerrainShaper>();
        var terrain = shaper != null ? shaper.GetComponent<Terrain>() : Object.FindFirstObjectByType<Terrain>();
        var board = Object.FindFirstObjectByType<KingdomBoard>();
        if (terrain == null || board == null) { Debug.LogError("Add Mock Water: open the Kingdoms scene first."); return; }

        var water = terrain.GetComponent<MockWater>();
        if (water == null) water = Undo.AddComponent<MockWater>(terrain.gameObject);
        Undo.RecordObject(water, "Add Mock Water");

        var squares = board.Castles.Select(c => c.rect).Concat(board.Gardens.Select(g => g.rect)).ToList();
        Vector3 size = terrain.terrainData.size, origin = terrain.transform.position;
        float cells = terrain.terrainData.heightmapResolution;
        water.PlaceInLowGround((centre, radius) =>
        {
            var p = new Vector2(origin.x + centre.x / cells * size.x, origin.z + centre.y / cells * size.z);
            float reach = radius / cells * size.x + Margin;
            return squares.Any(r => p.x > r.xMin - reach && p.x < r.xMax + reach && p.y > r.yMin - reach && p.y < r.yMax + reach);
        });

        EditorUtility.SetDirty(water);
        EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        Selection.activeGameObject = terrain.gameObject;
        Debug.Log($"Add Mock Water: {water.water.Count} ponds. Save the scene to keep them.", water);
    }
}
