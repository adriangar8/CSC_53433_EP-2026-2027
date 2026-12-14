using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Where animals on foot can go, and how to get there: a grid over the terrain made in Play mode from what is in the
/// scene now (castles, gardens, houses, fences, trees, steep ground), searched with <see cref="GridPath"/>.
/// </summary>
public sealed class AnimalNavigation
{
    const float Cell = 1.5f;
    const float Clearance = 0.7f;   // half a body: kept between an animal and any obstacle

    readonly AnimalHerds herds;
    readonly Vector3 origin;
    readonly int size;
    readonly GridPath grid;
    readonly bool[] free, edge;
    readonly float[] slope, depth;
    readonly List<int> cells = new List<int>();
    float water;
    bool hasRiver, reported;

    public AnimalNavigation(AnimalHerds herds)
    {
        this.herds = herds;
        origin = herds.terrain.transform.position;
        size = Mathf.FloorToInt(herds.terrain.terrainData.size.x / Cell);
        grid = new GridPath(size);
        free = new bool[size * size];
        edge = new bool[size * size];
        slope = new float[size * size];
        depth = new float[size * size];
    }

    /// <summary>Reads the scene again.</summary>
    public void Bake(KingdomBoard board, KingdomRiver river)
    {
        var catalog = herds.catalog;
        hasRiver = river != null && board != null;
        water = hasRiver ? river.halfWidth + 0.5f * river.bank : 0f;
        for (int c = 0; c < free.Length; c++)
        {
            var p = Centre(c);
            slope[c] = herds.Slope(p);
            depth[c] = hasRiver ? board.SignedDepth(p) : 1f;
            free[c] = herds.Inside(p) && slope[c] <= catalog.maxSlope;
        }
        int obstacles = 0;
        float span = size * Cell;
        foreach (var r in Obstacles(board))
        {
            // Scenery round the map must not count against its edge cells.
            if (r.xMax + Clearance < origin.x || r.xMin - Clearance > origin.x + span ||
                r.yMax + Clearance < origin.z || r.yMin - Clearance > origin.z + span) continue;
            obstacles++;
            int x0 = Index(r.xMin - Clearance - origin.x), x1 = Index(r.xMax + Clearance - origin.x);
            int z0 = Index(r.yMin - Clearance - origin.z), z1 = Index(r.yMax + Clearance - origin.z);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    free[z * size + x] = false;
        }
        // Cells beside something blocked cost more: animals keep to open ground when they can.
        for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
            {
                bool beside = false;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz;
                        beside |= nx < 0 || nz < 0 || nx >= size || nz >= size || !free[nz * size + nx];
                    }
                edge[z * size + x] = beside;
            }
        int open = 0;
        foreach (var f in free) if (f) open++;
        if (reported) return;
        reported = true;
        Debug.Log($"Animals: paths made round {obstacles} obstacles; {100 * open / free.Length}% of the ground is open.");
    }

    IEnumerable<Rect> Obstacles(KingdomBoard board)
    {
        Rect Grow(float x, float z, float w, float h, float m) => new Rect(x - m, z - m, w + 2f * m, h + 2f * m);

        if (board != null)
        {
            // Only where castles are really built (their buildings may be made after this is read).
            var builder = Object.FindAnyObjectByType<KingdomCastleBuilder>();
            if (builder != null)
            {
                string last = null;
                foreach (var (r, owner) in board.Castles)   // each kingdom's capital comes first
                {
                    yield return Grow(r.xMin, r.yMin, r.width, r.height, owner != last ? builder.houseGap + builder.houseSize : 1f);
                    last = owner;
                }
            }
            foreach (var (r, _) in board.Gardens)
                yield return Grow(r.xMin, r.yMin, r.width, r.height, 0.3f);
        }

        var data = herds.terrain.terrainData;
        foreach (var tree in data.treeInstances)
        {
            var p = Vector3.Scale(tree.position, data.size) + origin;
            yield return Grow(p.x, p.z, 0f, 0f, 0.6f);
        }

        // Every solid thing in the scene, views made at run time (hidden from the Hierarchy) included.
        foreach (var r in Resources.FindObjectsOfTypeAll<MeshRenderer>())
        {
            if (!r.gameObject.scene.IsValid() || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (r.transform.IsChildOf(herds.transform) || r.GetComponentInParent<EvoSim.AnimalView>() != null) continue;
            var b = r.bounds;
            if (b.size.x > 30f || b.size.z > 30f || b.size.y < 0.5f) continue;          // land, lines, decals
            if (b.min.y > herds.Height(b.center) + 2f) continue;                       // overhead
            // A tree blocks with its trunk, not with its whole crown.
            if (IsTree(r.transform)) yield return Grow(b.center.x, b.center.z, 0f, 0f, 0.6f);
            else yield return Grow(b.min.x, b.min.z, b.size.x, b.size.z, 0f);
        }
    }

    static bool IsTree(Transform t)
    {
        for (int up = 0; t != null && up < 3; up++, t = t.parent)
        {
            var n = t.name.ToLowerInvariant();
            if (n.Contains("tree") || n.Contains("pine") || n.Contains("oak") || n.Contains("willow") || n.Contains("birch")) return true;
        }
        return false;
    }

    int Index(float along) => Mathf.Clamp(Mathf.FloorToInt(along / Cell), 0, size - 1);
    int CellAt(Vector3 p) => Index(p.z - origin.z) * size + Index(p.x - origin.x);

    Vector3 Centre(int c)
    {
        var p = new Vector3(origin.x + (c % size + 0.5f) * Cell, 0f, origin.z + (c / size + 0.5f) * Cell);
        p.y = herds.Height(p);
        return p;
    }

    public bool Free(Vector3 p) => free[CellAt(p)];

    /// <summary>Whether an animal can walk straight from one point to another.</summary>
    public bool Clear(Vector3 from, Vector3 to) => Straight(from, to, c => free[c]);

    /// <summary>The middle of the cell a point is in.</summary>
    public Vector3 CentreOf(Vector3 p) => Centre(CellAt(p));

    bool Straight(Vector3 from, Vector3 to, System.Func<int, bool> passable)
    {
        float dx = to.x - from.x, dz = to.z - from.z;
        int steps = Mathf.FloorToInt(Mathf.Sqrt(dx * dx + dz * dz) / 0.4f) + 1;
        for (int i = 1; i <= steps; i++)
            if (!passable(CellAt(new Vector3(from.x + dx * i / steps, 0f, from.z + dz * i / steps)))) return false;
        return true;
    }

    /// <summary>The middle of the closest open cell (for an animal that finds itself inside something).</summary>
    public Vector3 NearestFree(Vector3 p)
    {
        int c = CellAt(p), cx = c % size, cz = c / size;
        for (int ring = 1; ring < 20; ring++)
        {
            int found = -1;
            float best = float.MaxValue;
            for (int z = cz - ring; z <= cz + ring; z++)
                for (int x = cx - ring; x <= cx + ring; x++)
                {
                    if (x < 0 || z < 0 || x >= size || z >= size || !free[z * size + x]) continue;
                    float d = (Centre(z * size + x) - p).sqrMagnitude;
                    if (d < best) { best = d; found = z * size + x; }
                }
            if (found >= 0) return Centre(found);
        }
        return p;
    }

    /// <summary>Way points from the animal to a destination, round obstacles; straight stretches are one step.</summary>
    /// <returns>False when the destination cannot be reached (the way then ends as close as it can).</returns>
    public bool FindPath(KingdomAnimal a, Vector3 to, bool fleeing, List<Vector3> way)
    {
        way.Clear();
        var catalog = herds.catalog;
        var here = a.transform.position;
        int start = CellAt(here), goal = CellAt(to);
        var species = catalog.Find(a.species);
        bool small = hasRiver && species != null && species.relativeHeight < herds.tooSmallToCross;

        float steepest = Mathf.Max(catalog.maxFleeSlope, slope[start]);
        bool Passable(int c)
        {
            if (!free[c]) return false;
            if (small && (depth[c] > 0f != depth[start] > 0f || (Mathf.Abs(depth[c]) < water && Mathf.Abs(depth[c]) < Mathf.Abs(depth[start])))) return false;
            // Running from a predator: not onto slopes (unless it already stands on one as steep).
            return !fleeing || slope[c] <= steepest;
        }
        float berth = catalog.soldierAlert + a.Radius;
        bool ByASoldier(int c) => herds.SoldierNear(Centre(c), berth, out _);
        float Price(int c)
        {
            float price = 1f + (edge[c] ? 1.5f : 0f) + slope[c] / 15f;
            // Ways round soldiers, not past them: steering would refuse to walk the other kind.
            var centre = Centre(c);
            if (herds.SoldierNear(centre, berth, out var soldier))
            {
                float dx = centre.x - soldier.x, dz = centre.z - soldier.z;
                price += 12f * (1f - Mathf.Sqrt(dx * dx + dz * dz) / berth) + 2f;
            }
            if (!a.inland && herds.EdgeDistance(Centre(c)) > catalog.outskirtMaxWidth) price *= 5f;   // outskirts animals stay out
            return price;
        }

        bool reached = grid.Find(start, goal, Passable, Price, cells);
        if (fleeing && !reached && cells.Count == 0)
        {
            // Boxed in by slopes on every side: better to cross one than to stand and be caught.
            steepest = catalog.maxSlope;
            reached = grid.Find(start, goal, Passable, Price, cells);
        }
        // Keep only the corners: from each point, go to the furthest cell in plain view.
        int from = start;
        for (int i = 0; i < cells.Count; i++)
        {
            int last = i;
            while (last + 1 < cells.Count && Straight(Centre(from), Centre(cells[last + 1]), c => Passable(c) && !ByASoldier(c))) last++;
            from = cells[last];
            way.Add(Centre(from));
            i = last;
        }
        if (reached && free[goal])
        {
            if (way.Count > 0) way[way.Count - 1] = to;
            else way.Add(to);
        }
        return reached;
    }
}
