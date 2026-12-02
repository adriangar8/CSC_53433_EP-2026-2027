using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// A read-only statistics module for the Kingdoms board: where the soldiers are. Every <c>sampleEvery</c> ticks it looks at
/// each living soldier of each army and counts it in the castles, the gardens, hungry or sated, near or far from the
/// enemy; the <c>stats.csv</c> row gives the counts of the window since the previous row.
/// </summary>
/// <remarks>
/// <para><b>What it adds.</b> <c>stats.csv</c> has no positions, so castle turtling ("everyone sits in a castle") and
/// "responding to the environment" (hungry soldiers in gardens, soldiers hiding when an enemy is near) could not be
/// measured. The probe only reads: no random number, no write to the world, no event; the events hash is the same with or
/// without it.</para>
/// <para><b>Mechanism.</b> A <see cref="TickPhase"/> placed just before the record phase, so it sees the tick's final
/// positions and only living soldiers. A soldier is <i>in its own castle</i> by exactly the test
/// <see cref="KingdomCastles.IsHiddenFrom"/> applies (<c>KingdomBoard.CastleAt</c> gives the soldier's own species id), i.e.
/// when it is unstrikeable; <i>in an enemy castle</i> when the castle's owner is the other army; <i>in a garden</i> when
/// it is inside a <see cref="KingdomBoard.Gardens"/> square (the cells <see cref="KingdomGardens"/> grows grass on) and in
/// no castle (a castle takes precedence over a garden). Energy fraction = energy ÷ the energy stat's maximum: hungry
/// below <c>hungryBelow</c>, sated from <c>satedFrom</c>. The distance to the nearest living enemy is in the ground
/// plane; with no enemy alive the soldier is counted in neither the near nor the far group.</para>
/// <para><b>Columns</b> (world columns, at the end of the row), for each army <c>A</c> (the board's two kingdoms):
/// <c>A_pb_n</c> (soldier-samples), <c>_own_castle</c>, <c>_enemy_castle</c>, <c>_garden</c>, <c>_hungry_n</c>,
/// <c>_hungry_garden</c>, <c>_sated_n</c>, <c>_sated_garden</c>, <c>_near_n</c>, <c>_near_own_castle</c>, <c>_far_n</c>,
/// <c>_far_own_castle</c> (counts over the window since the previous row), and the constants <c>_castle_area_share</c>
/// (area of the army's castles ÷ area of its kingdom) and <c>_garden_area_share</c> (same for its gardens). The area of a
/// kingdom is counted on a 1 m grid with <see cref="KingdomBoard.SignedDepth"/>.</para>
/// <para><b>Approach rates</b> (they avoid the reverse causality of the counts above: a soldier that eats in a garden becomes
/// sated, so "hungry soldiers are less often in gardens" says nothing about responding). The probe keeps, per soldier (by
/// animal id, rebuilt at every sample so the dead drop out), its distance to the nearest garden square (0 inside; every
/// garden counts, since grass in any garden is edible by any soldier), its energy class and its distance to the nearest living
/// enemy at the previous sample. For a soldier outside every garden at the previous and the current sample it adds the closing
/// distance (previous − current, positive = toward a garden) to <c>_out_hungry_closing</c> or <c>_out_sated_closing</c>, by its
/// energy class at the previous sample, and 1 to <c>_out_hungry_n</c> or <c>_out_sated_n</c>. For a soldier whose nearest
/// enemy was closer than <c>nearBelow</c> at the previous sample (and with an enemy alive at both) it adds current − previous
/// (positive = moved away) to <c>_near_away</c> and 1 to <c>_near_away_n</c>. Divide by the count and by <c>sampleEvery</c>
/// for meters per tick.</para>
/// <para><b>In a scene.</b> On a new child of the World's <c>Phases</c> object, just before <c>Record</c> (the builder
/// <c>KingdomsNeuralScene</c> adds it). It needs a <see cref="KingdomBoard"/> in the World.</para>
/// </remarks>
public class BoardProbe : TickPhase, IStatsColumns
{
    [SerializeField, Min(1), Tooltip("Look at the soldiers every this many ticks.")]
    int sampleEvery = 5;
    [SerializeField, Range(0f, 1f), Tooltip("Hungry: energy below this share of the maximum.")]
    float hungryBelow = 0.3f;
    [SerializeField, Range(0f, 1f), Tooltip("Sated: energy at least this share of the maximum.")]
    float satedFrom = 0.7f;
    [SerializeField, Min(0f), Tooltip("Near: the nearest living enemy is closer than this, in meters.")]
    float nearBelow = 15f;
    [SerializeField, Min(0f), Tooltip("Far: the nearest living enemy is at least this far, in meters.")]
    float farFrom = 40f;

    // The counters of one army, in the order of Names.
    const int N = 0, OwnCastle = 1, EnemyCastle = 2, Garden = 3, HungryN = 4, HungryGarden = 5, SatedN = 6, SatedGarden = 7,
              NearN = 8, NearOwnCastle = 9, FarN = 10, FarOwnCastle = 11,
              OutHungryN = 12, OutHungryClosing = 13, OutSatedN = 14, OutSatedClosing = 15, NearAwayN = 16, NearAway = 17, Counters = 18;
    static readonly string[] Names =
    {
        "pb_n", "pb_own_castle", "pb_enemy_castle", "pb_garden", "pb_hungry_n", "pb_hungry_garden", "pb_sated_n",
        "pb_sated_garden", "pb_near_n", "pb_near_own_castle", "pb_far_n", "pb_far_own_castle",
        "pb_out_hungry_n", "pb_out_hungry_closing", "pb_out_sated_n", "pb_out_sated_closing", "pb_near_away_n", "pb_near_away",
    };

    /// <summary>What the probe remembers of a soldier from one sample to the next.</summary>
    public struct Seen
    {
        public float Garden;      // distance to the nearest garden square, 0 inside
        public float Energy;      // energy ÷ maximum
        public bool HasEnergy;
        public float Enemy;       // distance to the nearest living enemy, infinity when none
    }

    sealed class Army
    {
        public Species Species;
        public StatId Energy;
        public readonly double[] Total = new double[Counters];      // since the start of the run
        public readonly double[] Before = new double[Counters];     // Total at the previous row
        public readonly double[] Window = new double[Counters];     // the counts of the current row
        public Dictionary<int, Seen> Previous = new Dictionary<int, Seen>();   // soldiers at the previous sample, by animal id
        public Dictionary<int, Seen> Current = new Dictionary<int, Seen>();
        public double CastleShare, GardenShare;
    }

    KingdomBoard board;
    readonly List<Army> armies = new List<Army>();
    readonly List<RectInt> castleRects = new List<RectInt>();   // in the board's order, so the first hit is CastleAt's
    readonly List<int> castleOwner = new List<int>();           // index in armies of the castle's owner, -1 for another species
    readonly List<RectInt> gardenRects = new List<RectInt>();
    readonly List<string> columns = new List<string>();
    int snapshotTick = -1;

    /// <summary>Ticks between two looks at the soldiers.</summary>
    public int SampleEvery => sampleEvery;

    /// <summary>Sets the sampling period and thresholds from code (tests), as the Inspector does.</summary>
    /// <param name="every">Ticks between two looks.</param>
    /// <param name="hungry">Hungry below this share of the maximum energy.</param>
    /// <param name="sated">Sated from this share.</param>
    /// <param name="near">Near enemy: closer than this, in meters.</param>
    /// <param name="far">Far from the enemy: at least this, in meters.</param>
    /// <returns>This phase.</returns>
    public BoardProbe Configure(int every = 5, float hungry = 0.3f, float sated = 0.7f, float near = 15f, float far = 40f)
    {
        sampleEvery = Mathf.Max(1, every);
        hungryBelow = hungry;
        satedFrom = sated;
        nearBelow = near;
        farFrom = far;
        return this;
    }

    /// <summary>Finds the board, copies its castles and gardens, measures the areas and lists the columns.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        armies.Clear(); castleRects.Clear(); castleOwner.Clear(); gardenRects.Clear(); columns.Clear();
        snapshotTick = -1;
        board = World.Service<KingdomBoard>();
        if (board == null) return;
        foreach (var id in new[] { board.LowerKingdom, board.UpperKingdom })
        {
            var s = World.FindSpecies(id);
            if (s == null) continue;
            armies.Add(new Army { Species = s, Energy = s.Declarations.FindStat("energy") });
        }
        foreach (var (r, owner) in board.Castles) { castleRects.Add(r); castleOwner.Add(ArmyIndex(owner)); }
        foreach (var (r, _) in board.Gardens) gardenRects.Add(r);

        // Areas: the kingdom on a 1 m grid; the castles and gardens are exact squares of the board.
        var b = World.Ground != null ? World.Ground.Bounds : new Rect(0, 0, 1, 1);
        long lower = 0, upper = 0;
        for (float x = b.xMin + 0.5f; x < b.xMax; x += 1f)
            for (float z = b.yMin + 0.5f; z < b.yMax; z += 1f)
                if (board.SignedDepth(new Vector3(x, 0f, z)) > 0f) lower++; else upper++;
        foreach (var army in armies)
        {
            long land = army.Species.Id == board.LowerKingdom ? lower : upper;
            double castle = 0, garden = 0;
            foreach (var (r, owner) in board.Castles) if (owner == army.Species.Id) castle += r.width * r.height;
            foreach (var (r, owner) in board.Gardens) if (owner == army.Species.Id) garden += r.width * r.height;
            army.CastleShare = land > 0 ? castle / land : 0;
            army.GardenShare = land > 0 ? garden / land : 0;
            foreach (var n in Names) columns.Add(army.Species.Id + "_" + n);
            columns.Add(army.Species.Id + "_pb_castle_area_share");
            columns.Add(army.Species.Id + "_pb_garden_area_share");
        }
    }

    int ArmyIndex(string id)
    {
        for (int i = 0; i < armies.Count; i++) if (armies[i].Species.Id == id) return i;
        return -1;
    }

    /// <summary>Every <c>sampleEvery</c> ticks, counts the living soldiers of each army. Reads only.</summary>
    /// <inheritdoc/>
    public override void Run(TickContext t)
    {
        if (board == null || armies.Count == 0 || t.Tick % sampleEvery != 0) return;
        for (int k = 0; k < armies.Count; k++)
        {
            var army = armies[k];
            var enemy = armies.Count == 2 ? armies[1 - k].Species.Animals : null;
            var soldiers = army.Species.Animals;
            army.Current.Clear();
            for (int i = 0; i < soldiers.Count; i++)
            {
                var a = soldiers[i];
                if (!a.IsAlive) continue;
                Classify(a.Position, k, out bool own, out bool theirs, out bool garden);
                float fraction = army.Energy.IsValid && army.Energy.Max > 0f ? a[army.Energy] / army.Energy.Max : 0.5f;
                float nearest = NearestEnemy(a.Position, enemy);
                Count(k, own, theirs, garden, fraction, army.Energy.IsValid, nearest);
                var now = new Seen { Garden = GardenDistance(a.Position), Energy = fraction, HasEnergy = army.Energy.IsValid, Enemy = nearest };
                if (army.Previous.TryGetValue(a.Id, out var before)) Approach(k, before, now);
                army.Current[a.Id] = now;
            }
            var swap = army.Previous; army.Previous = army.Current; army.Current = swap;      // the dead are not in Previous any more
        }
    }

    /// <summary>The distance in the ground plane from a point to the nearest garden square, 0 inside one; infinity with no garden.</summary>
    float GardenDistance(Vector3 p)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i < gardenRects.Count; i++)
        {
            var r = gardenRects[i];
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.z, 0f, p.z - r.yMax), d = dx * dx + dz * dz;
            if (d < best) best = d;
        }
        return float.IsPositiveInfinity(best) ? best : Mathf.Sqrt(best);
    }

    /// <summary>Adds what one soldier did between two samples to an army's approach counters (what <see cref="Run"/> does; public for tests).</summary>
    /// <param name="army">Index of the army.</param>
    /// <param name="before">The soldier at the previous sample.</param>
    /// <param name="now">The soldier at this sample.</param>
    public void Approach(int army, Seen before, Seen now)
    {
        var c = armies[army].Total;
        if (before.HasEnergy && before.Garden > 0f && now.Garden > 0f && !float.IsPositiveInfinity(before.Garden) && !float.IsPositiveInfinity(now.Garden))
        {
            float closing = before.Garden - now.Garden;
            if (before.Energy < hungryBelow) { c[OutHungryN]++; c[OutHungryClosing] += closing; }
            else if (before.Energy >= satedFrom) { c[OutSatedN]++; c[OutSatedClosing] += closing; }
        }
        if (before.Enemy < nearBelow && !float.IsPositiveInfinity(now.Enemy))
        {
            c[NearAwayN]++;
            c[NearAway] += now.Enemy - before.Enemy;
        }
    }

    /// <summary>How many soldiers of an army the probe remembers from the last sample (tests).</summary>
    /// <param name="army">Index of the army.</param>
    public int Tracked(int army) => armies[army].Previous.Count;

    /// <summary>The distance in the ground plane to the nearest living animal of a list; infinity when there is none.</summary>
    static float NearestEnemy(Vector3 p, IReadOnlyList<Animal> others)
    {
        float best = float.PositiveInfinity;
        if (others == null) return best;
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (!o.IsAlive) continue;
            float dx = o.Position.x - p.x, dz = o.Position.z - p.z, d = dx * dx + dz * dz;
            if (d < best) best = d;
        }
        return float.IsPositiveInfinity(best) ? best : Mathf.Sqrt(best);
    }

    /// <summary>Where a point is, for one army: in its own castle (the test that hides a soldier), in an enemy castle, in a garden.</summary>
    /// <param name="p">A world point.</param>
    /// <param name="army">Index of the army (0 = the board's lower kingdom, 1 = the upper one).</param>
    /// <param name="own">True in a castle of the army's own kingdom.</param>
    /// <param name="enemy">True in a castle of another kingdom.</param>
    /// <param name="garden">True in a garden and in no castle.</param>
    public void Classify(Vector3 p, int army, out bool own, out bool enemy, out bool garden)
    {
        own = enemy = garden = false;
        for (int i = 0; i < castleRects.Count; i++)
        {
            var r = castleRects[i];
            if (p.x < r.xMin || p.x >= r.xMax || p.z < r.yMin || p.z >= r.yMax) continue;
            if (castleOwner[i] == army) own = true; else enemy = true;      // the first castle holding the point, as CastleAt
            return;
        }
        for (int i = 0; i < gardenRects.Count; i++)
        {
            var r = gardenRects[i];
            if (p.x >= r.xMin && p.x < r.xMax && p.z >= r.yMin && p.z < r.yMax) { garden = true; return; }
        }
    }

    /// <summary>Adds one soldier-sample to an army's counters (what <see cref="Run"/> does for each soldier; public for tests).</summary>
    /// <param name="army">Index of the army.</param>
    /// <param name="own">In its own castle.</param>
    /// <param name="enemy">In an enemy castle.</param>
    /// <param name="garden">In a garden (and no castle).</param>
    /// <param name="energyFraction">Energy ÷ maximum.</param>
    /// <param name="hasEnergy">False when the species has no energy stat: then it is neither hungry nor sated.</param>
    /// <param name="nearestEnemy">Distance to the nearest living enemy, in meters; infinity when none.</param>
    public void Count(int army, bool own, bool enemy, bool garden, float energyFraction, bool hasEnergy, float nearestEnemy)
    {
        var c = armies[army].Total;
        c[N]++;
        if (own) c[OwnCastle]++;
        if (enemy) c[EnemyCastle]++;
        if (garden) c[Garden]++;
        if (hasEnergy && energyFraction < hungryBelow) { c[HungryN]++; if (garden) c[HungryGarden]++; }
        if (hasEnergy && energyFraction >= satedFrom) { c[SatedN]++; if (garden) c[SatedGarden]++; }
        if (nearestEnemy < nearBelow) { c[NearN]++; if (own) c[NearOwnCastle]++; }
        else if (nearestEnemy >= farFrom && !float.IsPositiveInfinity(nearestEnemy)) { c[FarN]++; if (own) c[FarOwnCastle]++; }
    }

    /// <summary>Warns when the world has no <see cref="KingdomBoard"/>: the probe would have nothing to look at.</summary>
    /// <inheritdoc/>
    public override void Validate(ValidationReport report)
    {
        if (World.Service<KingdomBoard>() == null)
            report.Warning("V-26", this, "BoardProbe needs a KingdomBoard under the World.");
    }

    /// <inheritdoc/>
    public IEnumerable<string> StatColumns => columns;

    /// <summary>
    /// The counts of the window: all the columns of one row see the same window, the one that starts at the last row. The
    /// first column asked for at a new tick closes the window (the recorder asks for every column of a row at once).
    /// </summary>
    /// <inheritdoc/>
    public double StatValue(string column)
    {
        if (World != null && World.Tick != snapshotTick)
        {
            snapshotTick = World.Tick;
            foreach (var army in armies)
                for (int i = 0; i < Counters; i++) { army.Window[i] = army.Total[i] - army.Before[i]; army.Before[i] = army.Total[i]; }
        }
        foreach (var army in armies)
        {
            string prefix = army.Species.Id + "_";
            if (!column.StartsWith(prefix)) continue;
            string name = column.Substring(prefix.Length);
            if (name == "pb_castle_area_share") return army.CastleShare;
            if (name == "pb_garden_area_share") return army.GardenShare;
            for (int i = 0; i < Names.Length; i++) if (Names[i] == name) return army.Window[i];
        }
        return 0;
    }
}
