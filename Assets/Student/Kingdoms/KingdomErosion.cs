using UnityEngine;

/// <summary>
/// The processes behind the terrain, for <see cref="KingdomTerrainShaper"/>: stream power erosion (the lab's
/// Stream Power Erosion tool, Assets/02 - Scripts/05 - AI Terrain/StreamPowerErosion.cs, same steps and same settings,
/// ported here because the Student assembly cannot see Assembly-CSharp) and where the water goes on the final land.
/// </summary>
/// <remarks>
/// <para>Erosion, each iteration: E = K · A^m · S.
/// 1. Flow routing: every point drains to its steepest lower neighbour (8 neighbours).
/// 2. Drainage area A: from the highest point down, each point passes its area on downstream.
/// 3. Erosion, from the lowest point up: h = (h + F · h_receiver) / (1 + F), F = K · A^m / distance
///    (implicit scheme of Braun and Willett 2013, stable for any K).
/// 4. Hillslope diffusion (soil creep): h += D · laplacian(h).
/// 5. Thermal erosion: above the talus angle, a quarter of the excess slides to the steepest lower neighbour.
/// The edges are outlets. The tiny random bumps are the same at a point and at its half-turn image, so both kingdoms
/// erode alike.</para>
/// <para>Our additions. Rock layers (Peytavie et al. 2009, Galin et al. 2019, on the lab's "ideas" slide): the ground is
/// made of flat layers, strataThickness metres apart and tilted a little by a slow noise; the lower hardShare of each
/// layer is hard rock. Hard rock erodes hardFactor times as fast (K · hardFactor) and stands up to hardTalus degrees
/// before it collapses, so soft layers wash away under hard ledges: stepped slopes and small cliffs. Deposition (in the
/// spirit of Davy and Lague 2009): what step 3 removes is carried downstream, from the highest point down; where the
/// flow can carry less than it brings (capacity · K · A^m · S, so where the slope eases) part of the excess settles,
/// and pits keep all of it: flat valley floors and small fans at the foot of slopes.</para>
/// <para>Water (for painting, nothing flows): priority flood (Barnes et al. 2014). Flood the land from its edges,
/// lowest first; every point is reached from the neighbour that floods it, which is where it drains (so water crosses
/// flats and leaves pits over their lowest rim), and a pit fills up to that rim: a pond. Then the drainage area, as in
/// step 2.</para>
/// </remarks>
public static class KingdomErosion
{
    static readonly int[] DX = { -1, 0, 1, -1, 1, -1, 0, 1 };
    static readonly int[] DZ = { -1, -1, -1, 0, 0, 1, 1, 1 };

    /// <summary>Erodes heights h[z, x] (terrain units, 0..1) in place.</summary>
    /// <param name="cellSize">Distance between two heightmap points, in meters.</param>
    /// <param name="height">The terrain's height (Terrain Height), in meters.</param>
    /// <param name="tilt">Per point (z · res + x), how far the rock layers are raised there, in meters (null = flat layers).</param>
    public static void Erode(float[,] grid, int iterations, float erodibility, float areaExponent, float roughness,
                             float diffusion, float talusAngle, float cellSize, float height, int seed,
                             float[] tilt, float strataThickness, float hardShare, float hardFactor, float hardTalus,
                             float deposition, float capacity)
    {
        int res = grid.GetLength(0);
        int n = res * res;
        var h = new float[n];
        var random = new System.Random(seed);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                int i = z * res + x, mirror = (res - 1 - z) * res + (res - 1 - x);
                if (i > mirror) continue;                                   // a point and its half-turn image: same bump
                float bump = (float)random.NextDouble() * roughness;
                h[i] = grid[z, x] + bump;
                h[mirror] = grid[res - 1 - z, res - 1 - x] + bump;
            }

        var receiver = new int[n];
        var distance = new float[n];
        var area = new float[n];
        var order = new int[n];
        var sortKeys = new float[n];
        var change = new float[n];
        var hard = new float[n];                                               // 1 in hard rock, 0 in soft
        var before = new float[n];
        var load = new float[n];                                               // sediment carried, in terrain units
        float maxDrop = talusAngle >= 90f ? float.MaxValue : Mathf.Tan(talusAngle * Mathf.Deg2Rad) * cellSize / height;
        float hardDrop = hardTalus >= 90f ? float.MaxValue : Mathf.Tan(hardTalus * Mathf.Deg2Rad) * cellSize / height;
        bool layered = strataThickness > 0f && hardShare > 0f;

        for (int it = 0; it < iterations; it++)
        {
            // 1. Flow routing: steepest lower neighbour
            for (int z = 0; z < res; z++)
                for (int x = 0; x < res; x++)
                {
                    int i = z * res + x;
                    receiver[i] = i;
                    distance[i] = 1f;
                    if (x == 0 || z == 0 || x == res - 1 || z == res - 1) continue;   // edges are outlets
                    float steepest = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        int j = (z + DZ[k]) * res + (x + DX[k]);
                        float d = (DX[k] != 0 && DZ[k] != 0) ? 1.41421f : 1f;
                        float slope = (h[i] - h[j]) / d;
                        if (slope > steepest) { steepest = slope; receiver[i] = j; distance[i] = d; }
                    }
                }

            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                sortKeys[i] = h[i];
                hard[i] = layered ? Hardness(h[i] * height + (tilt != null ? tilt[i] : 0f), strataThickness, hardShare) : 0f;
                before[i] = h[i];
            }
            System.Array.Sort(sortKeys, order);                                // lowest to highest

            // 2. Drainage area
            for (int i = 0; i < n; i++) area[i] = 1f;
            for (int k = n - 1; k >= 0; k--)
            {
                int i = order[k];
                if (receiver[i] != i) area[receiver[i]] += area[i];
            }

            // 3. Erosion (implicit), from the lowest point up
            for (int k = 0; k < n; k++)
            {
                int i = order[k], r = receiver[i];
                if (r == i) continue;
                float f = erodibility * Mathf.Lerp(1f, hardFactor, hard[i]) * Mathf.Pow(area[i], areaExponent) / distance[i];
                h[i] = (h[i] + f * h[r]) / (1f + f);
            }

            // 3b. Deposition, from the highest point down: carry what was removed, drop the excess where the flow slows
            if (deposition > 0f)
            {
                System.Array.Clear(load, 0, n);
                for (int k = n - 1; k >= 0; k--)
                {
                    int i = order[k], r = receiver[i];
                    load[i] += Mathf.Max(0f, before[i] - h[i]);
                    if (r == i)
                    {
                        int z = i / res, x = i % res;
                        if (x > 0 && z > 0 && x < res - 1 && z < res - 1) h[i] += load[i];   // a pit keeps it all
                        continue;                                                          // the edges lose it
                    }
                    float slope = Mathf.Max(0f, h[i] - h[r]) / distance[i];
                    float carry = capacity * erodibility * Mathf.Pow(area[i], areaExponent) * slope;
                    if (load[i] > carry)
                    {
                        float settle = deposition * (load[i] - carry);
                        h[i] += settle;
                        load[i] -= settle;
                    }
                    load[r] += load[i];
                }
            }

            // 4. Hillslope diffusion
            if (diffusion > 0f)
            {
                for (int z = 1; z < res - 1; z++)
                    for (int x = 1; x < res - 1; x++)
                    {
                        int i = z * res + x;
                        change[i] = diffusion * (h[i - 1] + h[i + 1] + h[i - res] + h[i + res] - 4f * h[i]);
                    }
                Apply(h, change);
            }

            // 5. Thermal erosion
            if (talusAngle < 90f || hardTalus < 90f)
            {
                for (int z = 1; z < res - 1; z++)
                    for (int x = 1; x < res - 1; x++)
                    {
                        int i = z * res + x, target = i;
                        float largest = 0f;
                        float drop = Mathf.Lerp(maxDrop, hardDrop, hard[i]);           // hard rock stands steeper
                        for (int k = 0; k < 8; k++)
                        {
                            int j = (z + DZ[k]) * res + (x + DX[k]);
                            float d = (DX[k] != 0 && DZ[k] != 0) ? 1.41421f : 1f;
                            float excess = h[i] - h[j] - drop * d;
                            if (excess > largest) { largest = excess; target = j; }
                        }
                        float moved = largest / 4f;
                        change[i] -= moved;
                        change[target] += moved;
                    }
                Apply(h, change);
            }
        }

        for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
                grid[z, x] = Mathf.Clamp01(h[z * res + x]);
    }

    /// <summary>
    /// How hard the rock is at a height (meters, plus the layers' tilt there): 1 in the lower hardShare of every layer of
    /// thickness <paramref name="thickness"/>, 0 in the rest, with a soft 5 % edge.
    /// </summary>
    public static float Hardness(float heightMeters, float thickness, float hardShare)
    {
        if (thickness <= 0f || hardShare <= 0f) return 0f;
        float band = heightMeters / thickness;
        band -= Mathf.Floor(band);                                             // 0..1 within its layer
        float away = Mathf.Abs(band - 0.5f * hardShare);
        away = Mathf.Min(away, 1f - away);                                     // the layers repeat
        return Mathf.Clamp01((0.5f * hardShare - away) / 0.05f + 0.5f);
    }

    static void Apply(float[] h, float[] change)
    {
        for (int i = 0; i < h.Length; i++) { h[i] += change[i]; change[i] = 0f; }
    }

    /// <summary>
    /// Where the water goes on heights h[z, x] (meters): <paramref name="depth"/>, how deep a pond stands there (meters,
    /// 0 where the water runs off), <paramref name="area"/>, how many points drain through each point (≥ 1), and
    /// <paramref name="sediment"/>, where sediment would settle: the flow picks up A^m · S at every point, carries it
    /// downstream and drops the excess over capacity · A^m · S, so where the slope eases (same rule as the deposition
    /// in <see cref="Erode"/>, on the final land).
    /// </summary>
    public static void Water(float[,] h, float cellSize, float areaExponent, float capacity,
                             out float[,] depth, out float[,] area, out float[,] sediment)
    {
        int res = h.GetLength(0), cols = h.GetLength(1), n = res * cols;
        var level = new float[n];
        var receiver = new int[n];
        var done = new bool[n];
        var popped = new int[n];
        int count = 0;
        var heap = new MinHeap(n);
        for (int z = 0; z < res; z++)
            for (int x = 0; x < cols; x++)
                if (x == 0 || z == 0 || x == cols - 1 || z == res - 1)
                {
                    int i = z * cols + x;
                    level[i] = h[z, x];
                    receiver[i] = i;                                            // the edges are where the water leaves
                    done[i] = true;
                    heap.Push(level[i], i);
                }
        while (heap.Count > 0)
        {
            int c = heap.Pop();
            popped[count++] = c;
            int cz = c / cols, cx = c % cols;
            for (int k = 0; k < 8; k++)
            {
                int z = cz + DZ[k], x = cx + DX[k];
                if (z < 0 || x < 0 || z >= res || x >= cols) continue;
                int j = z * cols + x;
                if (done[j]) continue;
                done[j] = true;
                level[j] = Mathf.Max(h[z, x], level[c] + 1e-5f);              // a pit fills up to its rim
                receiver[j] = c;                                                // and drains the way it was reached
                heap.Push(level[j], j);
            }
        }
        var a = new float[n];
        for (int i = 0; i < n; i++) a[i] = 1f;
        for (int k = count - 1; k >= 0; k--)
        {
            int i = popped[k];
            if (receiver[i] != i) a[receiver[i]] += a[i];
        }
        var load = new float[n];
        var settled = new float[n];
        for (int k = count - 1; k >= 0; k--)                                    // from the highest point down
        {
            int i = popped[k], r = receiver[i];
            if (r == i) continue;
            int iz = i / cols, ix = i % cols, rz = r / cols, rx = r % cols;
            float run = (iz != rz && ix != rx ? 1.41421f : 1f) * cellSize;
            float flow = Mathf.Pow(a[i], areaExponent) * Mathf.Max(0f, h[iz, ix] - h[rz, rx]) / run;
            load[i] += flow;
            float carry = capacity * flow;
            if (load[i] > carry)
            {
                settled[i] = 0.5f * (load[i] - carry);
                load[i] -= settled[i];
            }
            load[r] += load[i];
        }
        depth = new float[res, cols];
        area = new float[res, cols];
        sediment = new float[res, cols];
        for (int z = 0; z < res; z++)
            for (int x = 0; x < cols; x++)
            {
                int i = z * cols + x;
                depth[z, x] = level[i] - h[z, x];
                area[z, x] = a[i];
                sediment[z, x] = settled[i];
            }
    }

    /// <summary>Binary min-heap of (key, index).</summary>
    sealed class MinHeap
    {
        readonly float[] keys;
        readonly int[] items;
        public int Count;

        public MinHeap(int capacity) { keys = new float[capacity]; items = new int[capacity]; }

        public void Push(float key, int item)
        {
            int i = Count++;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (keys[parent] <= key) break;
                keys[i] = keys[parent];
                items[i] = items[parent];
                i = parent;
            }
            keys[i] = key;
            items[i] = item;
        }

        public int Pop()
        {
            int top = items[0];
            float key = keys[--Count];
            int item = items[Count];
            int i = 0;
            while (true)
            {
                int child = 2 * i + 1;
                if (child >= Count) break;
                if (child + 1 < Count && keys[child + 1] < keys[child]) child++;
                if (keys[child] >= key) break;
                keys[i] = keys[child];
                items[i] = items[child];
                i = child;
            }
            keys[i] = key;
            items[i] = item;
            return top;
        }
    }
}
