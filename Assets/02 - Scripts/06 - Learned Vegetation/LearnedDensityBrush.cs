using System.Collections.Generic;
using UnityEngine;

// A brush that plants trees where a model learned from real land predicts forest.
//
// You paint where to look; the model decides how dense the trees are there.
// For each spot, two terrain parameters are measured (elevation and slope) and given to
// VegetationDensityTree.Predict, a decision tree trained on a real piece of the Canadian Rockies.
// It answers with a density between 0 (bare) and 1 (full forest).
// What it learned: dense forest on low, gentle ground; fewer trees on steep slopes; none above the treeline.
//
// Planting: the terrain is divided into small squares ("spacing" wide). Each square can hold one
// tree, and has its own fixed random number between 0 and 1. A tree is planted if that number is
// below the predicted density. So painting twice over the same place adds nothing, and a density
// of 0.3 fills about 30% of the squares.
//
// Uses the tree set in "Object_prefab" on Custom Terrain, like SimpleInstanceBrush.
public class LearnedDensityBrush : InstanceBrush {

    [Header("What real land the terrain stands for")]
    [Tooltip("Real-world height, in metres, of the lowest point of your terrain. The model was trained on land between 1490 m and 3520 m.")]
    public float lowestPointMetres = 1600;
    [Tooltip("Real-world height, in metres, of the highest point of your terrain. The model puts the treeline near 2400 m: " +
             "set this below 2000 to get forest up to the summits.")]
    public float highestPointMetres = 3000;

    [Header("Planting")]
    [Tooltip("Size of one planting square, in terrain grid cells. Smaller = more trees.")]
    [Range(1f, 10f)]
    public float spacing = 3;
    [Tooltip("Multiplies the predicted density. 1 = as predicted, 2 = twice as many trees, 0 = none.")]
    [Range(0f, 3f)]
    public float densityScale = 1;
    [Tooltip("Tick this, then click once on the terrain: the whole terrain is planted, not just under the brush. " +
             "It unticks itself. May freeze for a few seconds.")]
    public bool fillWholeTerrain = false;

    private int gridW, gridH;
    private float minHeight, maxHeight;   // lowest and highest point of the terrain, in Unity units
    private bool measured = false;
    private HashSet<long> planted;        // planting squares that already hold a tree
    private float plantedSpacing;
    private int lastFrame = -10;

    public override void draw(float x, float z) {
        // A new stroke starts when draw was not called on the previous frame:
        // measure the terrain again, in case it was edited in between.
        if (!measured || Time.frameCount != lastFrame + 1)
            measureTerrain();
        lastFrame = Time.frameCount;
        if (planted == null || plantedSpacing != spacing)
            findPlantedSquares();

        bool fill = fillWholeTerrain;
        fillWholeTerrain = false;
        float r = radius;
        int sx0 = fill ? 0 : Mathf.FloorToInt((x - r) / spacing);
        int sx1 = fill ? Mathf.FloorToInt((gridW - 1) / spacing) : Mathf.FloorToInt((x + r) / spacing);
        int sz0 = fill ? 0 : Mathf.FloorToInt((z - r) / spacing);
        int sz1 = fill ? Mathf.FloorToInt((gridH - 1) / spacing) : Mathf.FloorToInt((z + r) / spacing);

        int count = 0;
        for (int sz = sz0; sz <= sz1; sz++) {
            for (int sx = sx0; sx <= sx1; sx++) {
                if (planted.Contains(key(sx, sz)))
                    continue;
                // The spot inside this square where its tree would stand
                float px = (sx + random01(sx, sz, 1)) * spacing;
                float pz = (sz + random01(sx, sz, 2)) * spacing;
                if (px < 0 || pz < 0 || px > gridW - 1 || pz > gridH - 1)
                    continue;
                if (!fill && (px - x) * (px - x) + (pz - z) * (pz - z) > r * r)
                    continue;
                if (random01(sx, sz, 3) < density(px, pz) * densityScale) {
                    spawnObject(px, pz);
                    planted.Add(key(sx, sz));
                    count++;
                }
            }
        }

        if (terrain.debug)
            terrain.debug.text = "Predicted tree density here: " + density(x, z).ToString("0.00")
                + "  (elevation " + elevation(x, z).ToString("0") + " m, slope " + terrain.getSteepness(x, z).ToString("0") + " deg)"
                + (count > 0 ? "  planted " + count : "");
    }

    // The model's answer for one point of the terrain (grid coordinates): 0 = bare, 1 = full forest
    public float density(float x, float z) {
        float slope = terrain.getSteepness(x, z);   // degrees, 0 = flat
        return Mathf.Clamp01(VegetationDensityTree.Predict(elevation(x, z), slope));
    }

    // Real-world height in metres: the terrain's lowest point is lowestPointMetres, its highest is highestPointMetres
    private float elevation(float x, float z) {
        float t = (terrain.getInterp(x, z) - minHeight) / Mathf.Max(maxHeight - minHeight, 1e-4f);
        return Mathf.Lerp(lowestPointMetres, highestPointMetres, t);
    }

    // Find the lowest and highest point of the terrain
    private void measureTerrain() {
        Vector3 grid = terrain.gridSize();
        gridW = (int)grid.x;
        gridH = (int)grid.z;
        minHeight = float.MaxValue;
        maxHeight = float.MinValue;
        for (int z = 0; z < gridH; z++) {
            for (int x = 0; x < gridW; x++) {
                float h = terrain.get(x, z);
                minHeight = Mathf.Min(minHeight, h);
                maxHeight = Mathf.Max(maxHeight, h);
            }
        }
        measured = true;
    }

    // Squares that already hold a tree (from this brush or any other) are not planted again
    private void findPlantedSquares() {
        planted = new HashSet<long>();
        plantedSpacing = spacing;
        int n = terrain.getObjectCount();
        for (int i = 0; i < n; i++) {
            Vector3 loc = terrain.getObjectLoc(i);
            planted.Add(key(Mathf.FloorToInt(loc.x / spacing), Mathf.FloorToInt(loc.z / spacing)));
        }
    }

    private static long key(int sx, int sz) {
        return ((long)sx << 32) | (uint)sz;
    }

    // A fixed random number in [0, 1) for a square: the same square always gets the same number
    private static float random01(int sx, int sz, int salt) {
        unchecked {
            uint h = (uint)(sx * 73856093) ^ (uint)(sz * 19349663) ^ (uint)(salt * 83492791);
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            h *= 0x27d4eb2du;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }
}
