using System.Collections.Generic;
using UnityEngine;

public class MultiPrefabBrush : InstanceBrush
{
    public List<GameObject> prefabs;

    public override void draw(float x, float z)
    {
        if (prefabs == null || prefabs.Count == 0)
        {
            Debug.LogError("MultiPrefabBrush has no prefabs assigned in the Inspector!");
            return;
        }

        GameObject prefab = prefabs[Random.Range(0, prefabs.Count)];
        if (prefab == null) return;

        float randX = x + Random.Range(-terrain.brush_radius, terrain.brush_radius);
        float randZ = z + Random.Range(-terrain.brush_radius, terrain.brush_radius);

        // Ignorer ce qui sort du terrain
        Vector3 grid = terrain.gridSize();
        if (randX < 0 || randZ < 0 || randX > grid.x - 1 || randZ > grid.z - 1)
            return;

        float scale = Random.Range(
            Mathf.Min(terrain.min_scale, terrain.max_scale),
            Mathf.Max(terrain.min_scale, terrain.max_scale));

        int idx = terrain.registerPrefab(prefab);
        terrain.spawnObject(terrain.getInterp3(randX, randZ), scale, idx);
    }
}