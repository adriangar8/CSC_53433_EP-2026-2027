using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The parent of every placed animal: the list of those alive, the ground they may walk on, and births. The animals are
/// their own small system: they are not EvoSim animals and do not affect the soldiers.
/// </summary>
public class AnimalHerds : MonoBehaviour
{
    public AnimalCatalog catalog;
    public Terrain terrain;
    [Tooltip("Ground rectangles (x, z) the builder places no animal on. In Play mode the scene is read again (AnimalNavigation).")]
    public List<Rect> blocked = new List<Rect>();

    [Min(0f), Tooltip("Animals lower than this share of a soldier's height (Relative Height) cannot cross the border river. 0 = all can.")]
    public float tooSmallToCross = 0.6f;

    readonly List<KingdomAnimal> alive = new List<KingdomAnimal>();
    System.Random random;
    KingdomRiver river;
    KingdomBoard board;
    bool searched;

    class Plan { public Vector3 goal; public float until; public bool moving; }
    readonly Dictionary<string, Plan> plans = new Dictionary<string, Plan>();

    public IReadOnlyList<KingdomAnimal> Alive => alive;

    // The soldiers are the only EvoSim animals of the scene: their views are where they are seen.
    EvoSim.AnimalView[] soldiers = new EvoSim.AnimalView[0];
    float nextLook;

    float nextBake = 0.5f;   // after the scene's run-time views are made

    /// <summary>The obstacle map and path finder, or null in the first moments of Play mode.</summary>
    public AnimalNavigation Navigation { get; private set; }

    void Start() => nextBake = Time.time + 0.5f;

    void Update()
    {
        if (terrain != null && catalog != null && Time.time >= nextBake)
        {
            nextBake = Time.time + 30f;   // things may be built or planted while it runs
            var made = Navigation ?? new AnimalNavigation(this);
            made.Bake(FindAnyObjectByType<KingdomBoard>(), FindAnyObjectByType<KingdomRiver>());
            Navigation = made;
        }
        if (Time.time >= nextLook)
        {
            nextLook = Time.time + 0.25f;
            soldiers = FindObjectsByType<EvoSim.AnimalView>(FindObjectsSortMode.None);
        }
        SortSoldiers();
    }

    // Where the soldiers are this frame, in squares of ground: path finding asks about them thousands of times.
    const float Square = 8f;
    readonly Dictionary<int, List<Vector3>> squares = new Dictionary<int, List<Vector3>>();

    static int Key(int x, int z) => x * 4096 + z;

    void SortSoldiers()
    {
        foreach (var list in squares.Values) list.Clear();
        foreach (var s in soldiers)
        {
            if (s == null || !s.isActiveAndEnabled || s.AnimalId < 0) continue;
            var at = s.transform.position;
            int key = Key(Mathf.FloorToInt(at.x / Square), Mathf.FloorToInt(at.z / Square));
            if (!squares.TryGetValue(key, out var list)) squares[key] = list = new List<Vector3>();
            list.Add(at);
        }
    }

    /// <summary>The nearest soldier closer than <paramref name="range"/> to a point (on the ground plane).</summary>
    public bool SoldierNear(Vector3 p, float range, out Vector3 soldier)
    {
        soldier = default;
        float best = range * range;
        bool found = false;
        int x1 = Mathf.FloorToInt((p.x + range) / Square), z1 = Mathf.FloorToInt((p.z + range) / Square);
        for (int x = Mathf.FloorToInt((p.x - range) / Square); x <= x1; x++)
            for (int z = Mathf.FloorToInt((p.z - range) / Square); z <= z1; z++)
            {
                if (!squares.TryGetValue(Key(x, z), out var list)) continue;
                foreach (var at in list)
                {
                    float d = (at.x - p.x) * (at.x - p.x) + (at.z - p.z) * (at.z - p.z);
                    if (d < best) { best = d; soldier = at; found = true; }
                }
            }
        return found;
    }

    /// <summary>The point moved out to the smallest distance an animal keeps from every soldier.</summary>
    public Vector3 KeepOffSoldiers(Vector3 p, float radius)
    {
        float gap = catalog.soldierGap + radius;
        for (int pass = 0; pass < 8 && SoldierNear(p, gap, out var s); pass++)
        {
            var away = new Vector3(p.x - s.x, 0f, p.z - s.z);
            away = away.sqrMagnitude > 0.001f ? away.normalized : Vector3.forward;
            var o = terrain.transform.position;
            var size = terrain.terrainData.size;
            p.x = Mathf.Clamp(s.x + away.x * (gap + 0.01f), o.x + catalog.edge, o.x + size.x - catalog.edge);
            p.z = Mathf.Clamp(s.z + away.z * (gap + 0.01f), o.z + catalog.edge, o.z + size.z - catalog.edge);
        }
        if (SoldierNear(p, gap, out _))
        {
            // Hemmed in between soldiers: slip out towards where there is most room.
            float best = -1f;
            var to = p;
            for (int i = 0; i < 12; i++)
            {
                var q = p + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * gap;
                if (!Inside(q)) continue;
                float room = SoldierNear(q, gap * 2f, out var n) ? (q.x - n.x) * (q.x - n.x) + (q.z - n.z) * (q.z - n.z) : 4f * gap * gap;
                if (room > best) { best = room; to = q; }
            }
            p += (to - p) * Mathf.Min(1f, 3f * Time.deltaTime);
        }
        return p;
    }

    /// <summary>A small step apart for an animal standing in another, so that none stay stuck together.</summary>
    public Vector3 Apart(KingdomAnimal a, KingdomAnimal ignore)
    {
        var push = Vector3.zero;
        foreach (var other in alive)
        {
            if (other == a || other == ignore || other.Dead || other.Flies) continue;
            var d = a.transform.position - other.transform.position;
            d.y = 0f;
            float touch = (a.Radius + other.Radius) * 0.9f, far = d.magnitude;
            if (far < touch) push += (far > 0.01f ? d / far : a.transform.right) * (1f - far / touch);
        }
        return Vector3.ClampMagnitude(push, 1f);
    }
    public System.Random Random => random ?? (random = new System.Random(catalog != null ? catalog.seed : 1));

    public void Register(KingdomAnimal a) { if (!alive.Contains(a)) alive.Add(a); }
    public void Unregister(KingdomAnimal a) => alive.Remove(a);

    /// <summary>The middle of a herd's members that are with it (not away hunting), without <paramref name="except"/>.</summary>
    public bool Middle(string herd, KingdomAnimal except, out Vector3 middle)
    {
        middle = Vector3.zero;
        int n = 0;
        foreach (var m in alive)
            if (m != except && !m.Dead && m.herd == herd && m.Current != KingdomAnimal.State.Hunt) { middle += m.transform.position; n++; }
        if (n > 0) middle /= n;
        return n > 0;
    }

    /// <summary>Where this animal's herd is heading. A herd walks to a goal near home together, rests, then picks the
    /// next one.</summary>
    /// <returns>False while the herd rests.</returns>
    public bool HerdGoal(KingdomAnimal a, out Vector3 goal)
    {
        if (!plans.TryGetValue(a.herd, out var plan))
            plans[a.herd] = plan = new Plan { until = Time.time + (float)Random.NextDouble() * 6f };

        // A member away hunting does not drag the herd after it.
        if (!Middle(a.herd, null, out var middle)) middle = a.transform.position;

        var toGoal = plan.goal - middle;
        bool there = plan.moving && new Vector2(toGoal.x, toGoal.z).magnitude < 4f;
        if (plan.moving && (there || Time.time >= plan.until))
        {
            plan.moving = false;
            plan.until = Time.time + 5f + (float)Random.NextDouble() * 7f;
        }
        else if (!plan.moving && Time.time >= plan.until)
        {
            for (int i = 0; i < 20 && !plan.moving; i++)
            {
                float angle = (float)Random.NextDouble() * Mathf.PI * 2f, far = 8f + (float)Random.NextDouble() * 12f;
                var p = middle + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far;
                var fromHome = p - a.home;
                if (new Vector2(fromHome.x, fromHome.z).magnitude > 30f || !Inside(p) || !Navigation.Free(p) || RiverStops(a, p) || Beyond(a, p) || SoldierNear(p, catalog.soldierCalm, out _)) continue;
                plan.goal = p;
                plan.moving = true;
                plan.until = Time.time + 25f;
            }
        }
        goal = plan.goal;
        return plan.moving;
    }

    public float Height(Vector3 p) => terrain.SampleHeight(p) + terrain.transform.position.y;

    public bool Inside(Vector3 p)
    {
        var o = terrain.transform.position;
        var s = terrain.terrainData.size;
        float e = catalog.edge;
        return p.x > o.x + e && p.x < o.x + s.x - e && p.z > o.z + e && p.z < o.z + s.z - e;
    }

    /// <summary>Distance from a point to the nearest edge of the map, in meters.</summary>
    public float EdgeDistance(Vector3 p)
    {
        var o = terrain.transform.position;
        var s = terrain.terrainData.size;
        return Mathf.Min(p.x - o.x, o.x + s.x - p.x, p.z - o.z, o.z + s.z - p.z);
    }

    /// <summary>Whether an animal of the outskirts may not head for a point: too far into the mainland. From further in
    /// it may still walk back towards the edge. Mainland herds and birds are not held.</summary>
    public bool Beyond(KingdomAnimal a, Vector3 to)
    {
        if (a.inland || a.Flies) return false;
        float there = EdgeDistance(to);
        return there > catalog.outskirtMaxWidth && there > EdgeDistance(a.transform.position);
    }

    /// <summary>How steep the ground is at a point, in degrees.</summary>
    public float Slope(Vector3 p)
    {
        var o = terrain.transform.position;
        var s = terrain.terrainData.size;
        return terrain.terrainData.GetSteepness((p.x - o.x) / s.x, (p.z - o.z) / s.z);
    }

    /// <summary>The direction straight out of the ground at a point.</summary>
    public Vector3 Normal(Vector3 p)
    {
        var o = terrain.transform.position;
        var s = terrain.terrainData.size;
        return terrain.terrainData.GetInterpolatedNormal((p.x - o.x) / s.x, (p.z - o.z) / s.z);
    }

    /// <summary>Whether an animal may be placed at a point (the builder's rule; in Play mode see <see cref="Navigation"/>).</summary>
    public bool Walkable(Vector3 p)
    {
        if (!Inside(p)) return false;
        // Not on steep ground, and not right at its foot either.
        float m = catalog.steepMargin;
        if (Slope(p) > catalog.maxSlope || Slope(p + Vector3.right * m) > catalog.maxSlope || Slope(p + Vector3.left * m) > catalog.maxSlope ||
            Slope(p + Vector3.forward * m) > catalog.maxSlope || Slope(p + Vector3.back * m) > catalog.maxSlope) return false;
        var flat = new Vector2(p.x, p.z);
        foreach (var r in blocked)
            if (r.Contains(flat)) return false;
        return true;
    }

    /// <summary>Whether the border river stops this animal from going towards a point: it is small, does not fly, and the
    /// point is in the water or on the other side. An animal already in the water may walk out.</summary>
    public bool RiverStops(KingdomAnimal a, Vector3 to)
    {
        if (!searched)
        {
            searched = true;
            river = FindAnyObjectByType<KingdomRiver>();
            board = FindAnyObjectByType<KingdomBoard>();
        }
        if (river == null || board == null || a.traits.Can(AnimalAbility.Fly)) return false;
        var species = catalog.Find(a.species);
        if (species == null || species.relativeHeight >= tooSmallToCross) return false;

        float here = board.SignedDepth(a.transform.position), there = board.SignedDepth(to);
        if (here * there < 0f) return true;
        float water = river.halfWidth + 0.5f * river.bank;                        // about where the water meets the bank
        return Mathf.Abs(there) < water && Mathf.Abs(there) < Mathf.Abs(here);
    }

    public int Count(string species)
    {
        int n = 0;
        foreach (var a in alive)
            if (!a.Dead && a.species == species) n++;
        return n;
    }

    /// <summary>The nearest living animal within range that passes the test, or null.</summary>
    public KingdomAnimal Nearest(KingdomAnimal from, float range, Predicate<KingdomAnimal> test)
    {
        KingdomAnimal best = null;
        float bestSq = range * range;
        foreach (var a in alive)
        {
            if (a == from || a.Dead) continue;
            float d = (a.transform.position - from.transform.position).sqrMagnitude;
            if (d < bestSq && test(a)) { best = a; bestSq = d; }
        }
        return best;
    }

    /// <summary>A baby next to its parents, with their mixed and mutated traits.</summary>
    public void Birth(KingdomAnimal a, KingdomAnimal b)
    {
        var baby = Instantiate(a.gameObject, a.transform.position, a.transform.rotation, a.transform.parent);
        baby.name = a.species + " (born)";
        var animal = baby.GetComponent<KingdomAnimal>();
        animal.traits = AnimalTraits.Inherit(a.traits, b.traits, Random);
        animal.generation = Mathf.Max(a.generation, b.generation) + 1;
        animal.customTraits = true;   // inherited: species settings must not overwrite it
        animal.startAge = 0f;
        animal.Restart();
    }
}
