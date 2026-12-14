using System;

// The shape features of one point, measured exactly like Tools/LearnedVegetation/features_multi.py.
// Order of x: elevation, slope, eastness, northness, curvature, relative_elevation, water_distance.
public static class VegetationFeatures
{
    public const int Count = 7;
    public const float Step = 30f;       // metres between the samples of a difference
    public const float Ring = 150f;      // radius of the neighbourhood for relative_elevation
    public const int RingPoints = 16;
    public const float MaxWater = 1000f;

    // height(east, north): height in metres of the ground "east, north" metres away from the point.
    // Fills x[1] to x[5]; the caller sets x[0] (elevation) and x[6] (water distance).
    public static void Shape(Func<float, float, float> height, float[] x)
    {
        float h = height(0, 0);
        float e = height(Step, 0), w = height(-Step, 0), n = height(0, Step), s = height(0, -Step);
        float dx = (e - w) / (2 * Step), dz = (n - s) / (2 * Step);
        float norm = (float)Math.Sqrt(1 + dx * dx + dz * dz);
        float ring = 0;
        for (int k = 0; k < RingPoints; k++)
        {
            double a = 2 * Math.PI * k / RingPoints;
            ring += height((float)(Ring * Math.Cos(a)), (float)(Ring * Math.Sin(a)));
        }
        x[1] = (float)(Math.Atan(Math.Sqrt(dx * dx + dz * dz)) * 180 / Math.PI);
        x[2] = -dx / norm;
        x[3] = -dz / norm;
        x[4] = 100 * (e + w + n + s - 4 * h) / (Step * Step);
        x[5] = h - ring / RingPoints;
    }
}
