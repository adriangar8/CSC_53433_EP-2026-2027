using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// The Kingdoms terrain with the capitals' walls in it: the wall bodies and their towers are not walkable, the gates are.
/// With <see cref="KingdomLocomotion"/>, a soldier whose target is on the other side of a wall goes round by a gate.
/// </summary>
/// <remarks>
/// <para>Everything else is the <see cref="TerrainGround"/> (heights, water, steepness). The walls are the ones built by
/// Tools ▸ Kingdoms ▸ Build Capital Castles (the Lab 2 castle wall brush); Tools ▸ Kingdoms ▸ Walls Into Simulation copies
/// their shape here (centre line, wall segments, towers, gates), so the simulation does not depend on the scenery
/// objects. Run it again after the castles are rebuilt.</para>
/// <para>On the way in, a soldier follows the gate's distance map (walking distances on 1 m cells round the capital,
/// made once per gate with Dijkstra), so it goes round trees and ponds in front of a gate instead of getting stuck.</para>
/// <para>The outposts have no walls: a soldier is safe as soon as it stands in their square, as before.</para>
/// </remarks>
public class KingdomGround : TerrainGround
{
    /// <summary>A gate: its middle, the direction out of the enclosure, the direction along the wall, its width (world x, z).</summary>
    [System.Serializable]
    public struct Gate
    {
        public Vector2 centre, outward, tangent;
        public float width;
    }

    /// <summary>One walled capital, in world coordinates (x, z).</summary>
    [System.Serializable]
    public class Enclosure
    {
        public string name;
        [Tooltip("The wall's centre line, a closed loop: what is inside it is inside the walls.")]
        public Vector2[] outline = new Vector2[0];
        [Tooltip("Wall bodies: (a.x, a.z, b.x, b.z), each as wide as twice halfWidth.")]
        public List<Vector4> segments = new List<Vector4>();
        [Tooltip("Towers: (x, z, radius).")]
        public List<Vector3> discs = new List<Vector3>();
        public float halfWidth;
        public List<Gate> gates = new List<Gate>();
        [Tooltip("Everything above, grown by the clearance: points outside it are never in this wall.")]
        public Rect box;
    }

    [SerializeField, Tooltip("The capitals' walls block soldiers (off: the ground of Lab 1 to 3, walls only drawn).")]
    bool walls = true;
    [SerializeField, Min(0f), Tooltip("How far a soldier's middle stays from a wall, in meters (its body's radius).")]
    float clearance = 0.35f;
    [SerializeField, HideInInspector] List<Enclosure> enclosures = new List<Enclosure>();
    [SerializeField, Min(10f), Tooltip("How far round a walled capital soldiers find their way to a gate round trees and ponds, in meters (farther: straight at it).")]
    float approach = 60f;

    // Per gate, made when first needed: the walking distance to the gate's outer end over the ground round the capital.
    sealed class Field
    {
        public int x0, z0, n;
        public float[] distance;
    }
    readonly Dictionary<int, Field> fields = new Dictionary<int, Field>();

    /// <summary>The walled capitals.</summary>
    public IReadOnlyList<Enclosure> Enclosures => enclosures;

    /// <summary>True when the walls block soldiers.</summary>
    public bool Walls => walls && enclosures.Count > 0;

    /// <summary>The soldier's body radius kept from the walls.</summary>
    public float Clearance => clearance;

    /// <summary>Replaces the walls (editor: Walls Into Simulation).</summary>
    public void SetEnclosures(List<Enclosure> list)
    {
        enclosures = list ?? new List<Enclosure>();
        fields.Clear();
    }

    /// <summary>Reads the terrain (see <see cref="TerrainGround"/>); the gates' distance maps are made again when needed.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        fields.Clear();
    }

    /// <summary>Walkable as on the terrain, and not in a wall or a tower.</summary>
    /// <inheritdoc/>
    public override bool IsWalkable(Vector3 p) => base.IsWalkable(p) && !InWall(p);

    /// <summary>True when a soldier standing at the point would touch a wall or a tower (gates are open).</summary>
    public bool InWall(Vector3 p)
    {
        if (!Walls) return false;
        var q = new Vector2(p.x, p.z);
        foreach (var e in enclosures)
        {
            if (!e.box.Contains(q)) continue;
            float reach = e.halfWidth + clearance;
            foreach (var s in e.segments)
                if (DistanceToSegment(q, new Vector2(s.x, s.y), new Vector2(s.z, s.w)) <= reach) return true;
            foreach (var d in e.discs)
            {
                float r = d.z + clearance;
                if ((q - new Vector2(d.x, d.y)).sqrMagnitude <= r * r) return true;
            }
        }
        return false;
    }

    /// <summary>The walled capital the point is inside (inside its wall's centre line), or -1.</summary>
    public int EnclosureOf(Vector3 p)
    {
        if (!Walls) return -1;
        var q = new Vector2(p.x, p.z);
        for (int i = 0; i < enclosures.Count; i++)
            if (enclosures[i].box.Contains(q) && InsidePolygon(q, enclosures[i].outline)) return i;
        return -1;
    }

    /// <summary>
    /// Where to head first to reach <paramref name="target"/> from <paramref name="from"/> when a wall is between them:
    /// the near end of the best gate (the shortest way through it), then its far end; in a gate, straight through it.
    /// </summary>
    /// <returns>False when no wall is in the way (go straight).</returns>
    public bool Waypoint(Vector3 from, Vector3 target, out Vector3 waypoint)
    {
        waypoint = target;
        if (!Walls) return false;
        var f = new Vector2(from.x, from.z);
        var t = new Vector2(target.x, target.z);
        int to = EnclosureOf(target);

        // In a gate's passage: on through it, to the side the target is on.
        for (int e = 0; e < enclosures.Count; e++)
        {
            float depth = Depth(enclosures[e]);
            foreach (var g in enclosures[e].gates)
            {
                var rel = f - g.centre;
                if (Mathf.Abs(Vector2.Dot(rel, g.tangent)) > 0.5f * g.width || Mathf.Abs(Vector2.Dot(rel, g.outward)) > depth) continue;
                var w = to == e ? g.centre - g.outward * (depth + 0.5f) : g.centre + g.outward * (depth + 0.5f);
                if ((w - f).sqrMagnitude < 0.04f) return false;
                waypoint = At(w);
                return true;
            }
        }

        int at = EnclosureOf(from);
        if (at == to) return false;
        int which = at >= 0 ? at : to;                           // leave the enclosure first, else enter the target's
        bool leaving = at >= 0;
        var en = enclosures[which];
        if (en.gates.Count == 0) return false;
        float dep = Depth(en);
        float best = float.MaxValue;
        Vector2 pick = f;
        int chosen = 0;
        for (int i = 0; i < en.gates.Count; i++)
        {
            var g = en.gates[i];
            var near = leaving ? g.centre - g.outward * dep : g.centre + g.outward * dep;
            var far = leaving ? g.centre + g.outward * dep : g.centre - g.outward * dep;
            float walk = leaving ? Vector2.Distance(f, near) : Walking(which, i, f, near);
            float length = walk + Vector2.Distance(near, far) + Vector2.Distance(far, t);
            if (length < best) { best = length; pick = near; chosen = i; }
        }
        // Coming in: down the gate's distance map, round whatever stands in the way, a few cells at a time.
        if (!leaving && Downhill(which, chosen, f, out var next)) pick = next;
        waypoint = At(pick);
        return true;
    }

    // The walking distance from a point to a gate's outer end (straight when the point is off its map).
    float Walking(int e, int gate, Vector2 from, Vector2 end)
    {
        var field = FieldOf(e, gate);
        int c = CellOf(field, from);
        return c >= 0 && field.distance[c] < float.MaxValue ? field.distance[c] : Vector2.Distance(from, end);
    }

    // Three cells down the gate's distance map from the point: where to head now. False off the map or when cut off.
    bool Downhill(int e, int gate, Vector2 from, out Vector2 to)
    {
        to = from;
        var field = FieldOf(e, gate);
        int c = CellOf(field, from);
        if (c < 0) return false;
        if (field.distance[c] == float.MaxValue)                // the point's cell is blocked: start from its best neighbour
        {
            int best = Best(field, c);
            if (best < 0) return false;
            c = best;
        }
        // The farthest of the next three cells down the map that is in plain sight (a straight line clear of everything).
        var here = OnGround(new Vector3(from.x, 0f, from.y));
        int first = -1, seen = -1;
        for (int k = 0; k < 3; k++)
        {
            int b = Best(field, c);
            if (b < 0 || field.distance[b] >= field.distance[c]) break;
            c = b;
            if (first < 0) first = c;
            if (Clear(here, OnGround(Centre(field, c)))) seen = c;
        }
        int aim = seen >= 0 ? seen : first;
        if (aim < 0 || field.distance[aim] <= 1.5f) return false;       // at the gate: its own end is the way
        var centre = Centre(field, aim);
        to = new Vector2(centre.x, centre.z);
        return true;
    }

    static Vector3 Centre(Field field, int c) => new Vector3(field.x0 + c % field.n + 0.5f, 0f, field.z0 + c / field.n + 0.5f);

    static int Best(Field field, int c)
    {
        int x = c % field.n, z = c / field.n, best = -1;
        float d = float.MaxValue;
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, nz = z + dz;
                if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= field.n || nz >= field.n) continue;
                int i = nz * field.n + nx;
                if (field.distance[i] < d) { d = field.distance[i]; best = i; }
            }
        return best;
    }

    static int CellOf(Field field, Vector2 p)
    {
        int x = Mathf.FloorToInt(p.x) - field.x0, z = Mathf.FloorToInt(p.y) - field.z0;
        return x < 0 || z < 0 || x >= field.n || z >= field.n ? -1 : z * field.n + x;
    }

    // Walking distances (1 m cells, eight neighbours) from a gate's outer end over the walkable ground round the capital.
    Field FieldOf(int e, int gate)
    {
        int key = e * 16 + gate;
        if (fields.TryGetValue(key, out var field)) return field;
        var en = enclosures[e];
        var g = en.gates[gate];
        var end = g.centre + g.outward * Depth(en);
        int x0 = Mathf.FloorToInt(en.box.center.x - approach), z0 = Mathf.FloorToInt(en.box.center.y - approach);
        int n = Mathf.CeilToInt(2f * approach);
        field = new Field { x0 = x0, z0 = z0, n = n, distance = new float[n * n] };
        var open = new bool[n * n];
        for (int i = 0; i < open.Length; i++)
        {
            field.distance[i] = float.MaxValue;
            var p = new Vector3(x0 + i % n + 0.5f, 0f, z0 + i / n + 0.5f);
            open[i] = IsWalkable(p) && EnclosureOf(p) != e;     // outside the walls, on walkable ground
        }
        int start = CellOf(field, end);
        if (start >= 0)
        {
            // Dijkstra with a bucket queue (steps of 1 and 1.4 m, kept in tenths of a meter).
            var buckets = new List<List<int>>();
            void Push(int cell, float d)
            {
                int b = Mathf.RoundToInt(d * 10f);
                while (buckets.Count <= b) buckets.Add(new List<int>());
                buckets[b].Add(cell);
            }
            field.distance[start] = 0f;
            Push(start, 0f);
            for (int b = 0; b < buckets.Count; b++)
                for (int k = 0; k < buckets[b].Count; k++)
                {
                    int c = buckets[b][k];
                    float d = field.distance[c];
                    if (Mathf.RoundToInt(d * 10f) != b) continue;           // an older, longer entry
                    int x = c % n, z = c / n;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz;
                            if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                            int i = nz * n + nx;
                            if (!open[i]) continue;
                            if (dx != 0 && dz != 0 && (!open[z * n + nx] || !open[nz * n + x])) continue;   // no corner cutting
                            float nd = d + (dx != 0 && dz != 0 ? 1.4f : 1f);
                            if (nd < field.distance[i]) { field.distance[i] = nd; Push(i, nd); }
                        }
                }
        }
        fields[key] = field;
        return field;
    }

    /// <summary>Forgets the gates' distance maps (the walls or the terrain changed).</summary>
    public void ForgetWays() => fields.Clear();

    // Always the same side first, so that a soldier walks round a clump instead of swinging from one side to the other.
    static readonly float[] turns = { 30f, 60f, 90f, 120f, -30f, -60f, -90f, -120f };

    /// <summary>
    /// The direction to take for a step of <paramref name="length"/> meters toward <paramref name="direction"/>: itself when
    /// the way is clear, else the least turn that is clear (30° to 120°, the same side first), so that a soldier on its way to a
    /// gate goes round a tree in front of it instead of pushing into it. The direction itself when nothing is clear.
    /// </summary>
    public Vector3 AroundObstacles(Vector3 from, Vector3 direction, float length)
    {
        if (Clear(from, OnGround(from + direction * length))) return direction;
        foreach (float turn in turns)
        {
            var d = Quaternion.Euler(0f, turn, 0f) * direction;
            if (Clear(from, OnGround(from + d * length))) return d;
        }
        return direction;
    }

    // How far the ends of a gate's passage are from its middle: past the wall's thickness and a soldier's body.
    float Depth(Enclosure e) => e.halfWidth + clearance + 0.6f;

    Vector3 At(Vector2 p)
    {
        var v = new Vector3(p.x, 0f, p.y);
        v.y = Height(v);
        return v;
    }

    static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float l = ab.sqrMagnitude;
        float k = l > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / l) : 0f;
        return Vector2.Distance(p, a + k * ab);
    }

    static bool InsidePolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                inside = !inside;
        return inside;
    }
}
