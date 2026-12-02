using System;
using UnityEngine;

// A heightfield in metres, in terrain-local coordinates: sample (x, z) lies at
// (x * CellX, z * CellZ). Same layout as Unity's heightmap: H[z, x].
public class AncientRoadGrid
{
    public float[,] H;
    public readonly int ResX, ResZ;
    public readonly float SizeX, SizeZ, MaxHeight;
    public readonly float CellX, CellZ;

    public AncientRoadGrid(int resolution, float sizeX, float sizeZ, float maxHeight)
        : this(resolution, resolution, sizeX, sizeZ, maxHeight)
    {
    }

    public AncientRoadGrid(int resX, int resZ, float sizeX, float sizeZ, float maxHeight)
    {
        ResX = Mathf.Max(2, resX);
        ResZ = Mathf.Max(2, resZ);
        SizeX = sizeX;
        SizeZ = sizeZ;
        MaxHeight = maxHeight;
        CellX = sizeX / (ResX - 1);
        CellZ = sizeZ / (ResZ - 1);
        H = new float[ResZ, ResX];
    }

    // The coarser of the two spacings: used to decide which details the heightmap can show
    public float Cell => Mathf.Max(CellX, CellZ);

    public void Fill(Func<float, float, float> height)
    {
        for (int z = 0; z < ResZ; z++)
            for (int x = 0; x < ResX; x++)
                H[z, x] = height(x * CellX, z * CellZ);
    }

    // Bilinear height at a local position; positions outside are clamped to the edge
    public float Sample(float x, float z)
    {
        float gx = Mathf.Clamp(x / CellX, 0, ResX - 1);
        float gz = Mathf.Clamp(z / CellZ, 0, ResZ - 1);
        int x0 = Mathf.Min((int)gx, ResX - 2);
        int z0 = Mathf.Min((int)gz, ResZ - 2);
        float tx = gx - x0, tz = gz - z0;
        float a = H[z0, x0] + (H[z0, x0 + 1] - H[z0, x0]) * tx;
        float b = H[z0 + 1, x0] + (H[z0 + 1, x0 + 1] - H[z0 + 1, x0]) * tx;
        return a + (b - a) * tz;
    }

    // Steepness of the surface "heights" at a sample, from central differences, in degrees
    public float SlopeDegrees(float[,] heights, int x, int z)
    {
        int xa = Mathf.Max(0, x - 1), xb = Mathf.Min(ResX - 1, x + 1);
        int za = Mathf.Max(0, z - 1), zb = Mathf.Min(ResZ - 1, z + 1);
        float dx = (heights[z, xb] - heights[z, xa]) / ((xb - xa) * CellX);
        float dz = (heights[zb, x] - heights[za, x]) / ((zb - za) * CellZ);
        return Mathf.Atan(Mathf.Sqrt(dx * dx + dz * dz)) * Mathf.Rad2Deg;
    }
}
