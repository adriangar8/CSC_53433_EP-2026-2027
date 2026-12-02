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
/// <para><b>Groups</b> (T2c, only with <c>groupSplit</c>, which the garden scene builder switches on; off by default, so the
/// <c>stats.csv</c> of the other scenes has none of the columns below). In a garden run the first soldiers are three cohorts of
/// one army. A soldier's group is the origin label of its founder allele, <c>Genome[i].Origin</c> at the first
/// <see cref="EvoSim.Neuro.NeuralGenomeGene"/> of its species (the label <c>Alleles.Register</c> stores and <c>alleles.jsonl</c>
/// shows): <c>evolved</c>, <c>founder</c>, <c>drifted</c>, and <c>other</c> for any other label or none. The group is fixed at the
/// first sample, by animal id, and <b>only that initial cohort is counted</b>: soldiers born later are in no group (the group
/// columns are at most the army columns). Per army <c>A</c> and group <c>G</c>: <c>A_pbg_G_</c> + <c>n</c>, <c>garden</c>,
/// <c>hungry_n</c>, <c>hungry_garden</c>, <c>out_hungry_n</c>, <c>out_hungry_closing</c>, <c>out_sated_n</c>,
/// <c>out_sated_closing</c> (as above), <c>near_same_n</c>, <c>near_same_away</c>, <c>in_n</c>, <c>in_disp</c>, <c>out_n</c>,
/// <c>out_disp</c>, <c>in_stay</c>, <c>out_enter</c>. The same eight counters without the group are army columns: <c>A_pb_near_same_n</c>, <c>_near_same_away</c>,
/// <c>_in_n</c>, <c>_in_disp</c>, <c>_out_n</c>, <c>_out_disp</c>, <c>_in_stay</c>, <c>_out_enter</c> (all soldiers).</para>
/// <para><b>Same-enemy near-away.</b> <c>_near_away</c> compares the distance to the nearest enemy at two samples, but the nearest
/// enemy may be another one at the second. <c>_near_same_*</c> counts a soldier whose nearest enemy at the previous sample was
/// closer than <c>nearBelow</c> only if that enemy (by animal id) is still alive now, and adds current − previous distance to
/// <i>that</i> enemy. <b>Displacement</b>: for a soldier seen at two samples in a row, the straight ground-plane distance
/// between its two positions goes to <c>_in_*</c> when it was in a garden (distance 0 to a garden square, the test of the approach
/// counters) at the previous sample, else to <c>_out_*</c>; mean m per sample = <c>disp / n</c>, to compare with
/// <c>sampleEvery</c> ticks × speed. <b>Stay and enter</b> (T8), on exactly the sets of those two counters (soldiers alive at the previous and the
/// current sample, in or outside a garden at the previous one, by the same distance-0 test): <c>_in_stay</c> counts those of
/// <c>_in_n</c> that are in a garden now, <c>_out_enter</c> those of <c>_out_n</c> that are in a garden now; P(stay) = in_stay / in_n,
/// P(enter) = out_enter / out_n. This test counts the garden square's whole closed rectangle, castle or not, so it differs from
/// <c>_garden</c> (<see cref="Classify"/>: castle first, half-open) on the border and under a castle.</para>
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
    [SerializeField, Tooltip("Also count the initial cohort by origin label of its founder allele (evolved, founder, drifted, other), the same-enemy near-away and the displacement in and out of gardens. Adds columns.")]
    bool groupSplit;

    // The counters of one army, in the order of Names: the first Base are always columns, the next Extra only with groupSplit,
    // then Groups.Length groups of GroupCounters each (column <army>_pbg_<group>_<counter>).
    const int N = 0, OwnCastle = 1, EnemyCastle = 2, Garden = 3, HungryN = 4, HungryGarden = 5, SatedN = 6, SatedGarden = 7,
              NearN = 8, NearOwnCastle = 9, FarN = 10, FarOwnCastle = 11,
              OutHungryN = 12, OutHungryClosing = 13, OutSatedN = 14, OutSatedClosing = 15, NearAwayN = 16, NearAway = 17, Base = 18,
              NearSameN = 18, NearSame = 19, InN = 20, InDisp = 21, OutN = 22, OutDisp = 23, InStay = 24, OutEnter = 25, ArmyCounters = 26;
    // The counters of one group, from ArmyCounters + group * GroupCounters.
    const int GN = 0, GGarden = 1, GHungryN = 2, GHungryGarden = 3, GOutHungryN = 4, GOutHungryClosing = 5, GOutSatedN = 6,
              GOutSatedClosing = 7, GNearSameN = 8, GNearSame = 9, GInN = 10, GInDisp = 11, GOutN = 12, GOutDisp = 13, GInStay = 14, GOutEnter = 15, GroupCounters = 16;
    static readonly string[] Groups = { "evolved", "founder", "drifted", "other" };
    static readonly string[] GroupNames =
    {
        "n", "garden", "hungry_n", "hungry_garden", "out_hungry_n", "out_hungry_closing", "out_sated_n", "out_sated_closing",
        "near_same_n", "near_same_away", "in_n", "in_disp", "out_n", "out_disp", "in_stay", "out_enter",
    };
    static readonly string[] Names = BuildNames();
    static readonly int Counters = Names.Length;

    static string[] BuildNames()
    {
        var names = new List<string>
        {
            "pb_n", "pb_own_castle", "pb_enemy_castle", "pb_garden", "pb_hungry_n", "pb_hungry_garden", "pb_sated_n",
            "pb_sated_garden", "pb_near_n", "pb_near_own_castle", "pb_far_n", "pb_far_own_castle",
            "pb_out_hungry_n", "pb_out_hungry_closing", "pb_out_sated_n", "pb_out_sated_closing", "pb_near_away_n", "pb_near_away",
            "pb_near_same_n", "pb_near_same_away", "pb_in_n", "pb_in_disp", "pb_out_n", "pb_out_disp", "pb_in_stay", "pb_out_enter",
        };
        foreach (var g in Groups) foreach (var c in GroupNames) names.Add("pbg_" + g + "_" + c);
        return names.ToArray();
    }

    /// <summary>What the probe remembers of a soldier from one sample to the next.</summary>
    public struct Seen
    {
        public float Garden;      // distance to the nearest garden square, 0 inside
        public float Energy;      // energy ÷ maximum
        public bool HasEnergy;
        public float Enemy;       // distance to the nearest living enemy, infinity when none
        public int EnemyId;       // animal id of that enemy, -1 when none
        public Vector3 Position;  // where the soldier was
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
        public readonly Dictionary<int, int> Group = new Dictionary<int, int>();   // the initial cohort: animal id -> index in Groups
        public bool Assigned;                                                      // the cohort is fixed (first sample done)
        public int OriginGene = -2;                                                // locus of the neural gene, -1 none, -2 not looked up yet
    }

    /// <summary>The column of the stats row a name stands for: an army's counter, or one of its two area shares.</summary>
    struct Source { public int Army, Index; }       // Index -1: castle area share, -2: garden area share

    KingdomBoard board;
    readonly List<Army> armies = new List<Army>();
    readonly List<RectInt> castleRects = new List<RectInt>();   // in the board's order, so the first hit is CastleAt's
    readonly List<int> castleOwner = new List<int>();           // index in armies of the castle's owner, -1 for another species
    readonly List<RectInt> gardenRects = new List<RectInt>();
    readonly List<string> columns = new List<string>();
    readonly Dictionary<string, Source> sources = new Dictionary<string, Source>();
    readonly Dictionary<int, Vector3> enemyAt = new Dictionary<int, Vector3>();   // living enemies of the army being looked at (groupSplit only)
    int snapshotTick = -1;

    /// <summary>Ticks between two looks at the soldiers.</summary>
    public int SampleEvery => sampleEvery;

    /// <summary>Whether the group, same-enemy and displacement columns are on.</summary>
    public bool GroupSplit => groupSplit;

    /// <summary>Sets the sampling period and thresholds from code (tests), as the Inspector does.</summary>
    /// <param name="every">Ticks between two looks.</param>
    /// <param name="hungry">Hungry below this share of the maximum energy.</param>
    /// <param name="sated">Sated from this share.</param>
    /// <param name="near">Near enemy: closer than this, in meters.</param>
    /// <param name="far">Far from the enemy: at least this, in meters.</param>
    /// <param name="groups">Also count the initial cohort by origin label, the same-enemy near-away and the displacement.</param>
    /// <returns>This phase.</returns>
    public BoardProbe Configure(int every = 5, float hungry = 0.3f, float sated = 0.7f, float near = 15f, float far = 40f, bool groups = false)
    {
        groupSplit = groups;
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
        armies.Clear(); castleRects.Clear(); castleOwner.Clear(); gardenRects.Clear(); columns.Clear(); sources.Clear();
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
            int index = armies.IndexOf(army);
            string id = army.Species.Id + "_";
            for (int i = 0; i < Base; i++) AddColumn(id + Names[i], index, i);
            AddColumn(id + "pb_castle_area_share", index, -1);
            AddColumn(id + "pb_garden_area_share", index, -2);
            if (groupSplit) for (int i = Base; i < Counters; i++) AddColumn(id + Names[i], index, i);
        }
    }

    void AddColumn(string column, int army, int index)
    {
        columns.Add(column);
        sources[column] = new Source { Army = army, Index = index };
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
            if (groupSplit)
            {
                enemyAt.Clear();
                if (enemy != null) for (int i = 0; i < enemy.Count; i++) if (enemy[i].IsAlive) enemyAt[enemy[i].Id] = enemy[i].Position;
                if (army.OriginGene == -2) army.OriginGene = FirstNeuralGene(army.Species);
            }
            for (int i = 0; i < soldiers.Count; i++)
            {
                var a = soldiers[i];
                if (!a.IsAlive) continue;
                Classify(a.Position, k, out bool own, out bool theirs, out bool garden);
                float fraction = army.Energy.IsValid && army.Energy.Max > 0f ? a[army.Energy] / army.Energy.Max : 0.5f;
                float nearest = NearestEnemy(a.Position, enemy, out int nearestId);
                int group = -1;
                if (groupSplit && !army.Assigned) army.Group[a.Id] = LabelGroup(OriginOf(a, army.OriginGene));
                if (groupSplit && !army.Group.TryGetValue(a.Id, out group)) group = -1;
                Count(k, own, theirs, garden, fraction, army.Energy.IsValid, nearest, group);
                var now = new Seen { Garden = GardenDistance(a.Position), Energy = fraction, HasEnergy = army.Energy.IsValid, Enemy = nearest,
                                     EnemyId = nearestId, Position = a.Position };
                if (army.Previous.TryGetValue(a.Id, out var before))
                {
                    float same = float.PositiveInfinity;
                    if (groupSplit && before.EnemyId >= 0 && enemyAt.TryGetValue(before.EnemyId, out var at))
                    {
                        float dx = at.x - a.Position.x, dz = at.z - a.Position.z;
                        same = Mathf.Sqrt(dx * dx + dz * dz);
                    }
                    Approach(k, before, now, same, group);
                }
                army.Current[a.Id] = now;
            }
            if (groupSplit) army.Assigned = true;
            var swap = army.Previous; army.Previous = army.Current; army.Current = swap;      // the dead are not in Previous any more
        }
    }

    /// <summary>The locus of the first <see cref="EvoSim.Neuro.NeuralGenomeGene"/> of a species (the gene whose founder pool carries the group labels); -1 when it has none.</summary>
    static int FirstNeuralGene(Species s)
    {
        var genes = s.Genes;
        for (int i = 0; i < genes.Count; i++) if (genes[i] is EvoSim.Neuro.NeuralGenomeGene) return i;
        return -1;
    }

    /// <summary>The origin label of an animal's allele at a locus, or null (no such locus, no genome).</summary>
    static string OriginOf(Animal a, int locus) =>
        locus >= 0 && a.Genome != null && locus < a.Genome.Count ? a.Genome[locus].Origin : null;

    /// <summary>Index in <see cref="Groups"/> of an origin label; the last group (other) for any other label or none.</summary>
    static int LabelGroup(string origin)
    {
        for (int i = 0; i < Groups.Length - 1; i++) if (Groups[i] == origin) return i;
        return Groups.Length - 1;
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
    /// <param name="sameEnemyNow">Distance now to the enemy that was nearest at the previous sample; infinity when it is dead (groupSplit only).</param>
    /// <param name="group">Index of the soldier's group, -1 for none (groupSplit only).</param>
    public void Approach(int army, Seen before, Seen now, float sameEnemyNow = float.PositiveInfinity, int group = -1)
    {
        var c = armies[army].Total;
        int o = group >= 0 ? ArmyCounters + group * GroupCounters : -1;
        if (before.HasEnergy && before.Garden > 0f && now.Garden > 0f && !float.IsPositiveInfinity(before.Garden) && !float.IsPositiveInfinity(now.Garden))
        {
            float closing = before.Garden - now.Garden;
            if (before.Energy < hungryBelow)
            {
                c[OutHungryN]++; c[OutHungryClosing] += closing;
                if (o >= 0) { c[o + GOutHungryN]++; c[o + GOutHungryClosing] += closing; }
            }
            else if (before.Energy >= satedFrom)
            {
                c[OutSatedN]++; c[OutSatedClosing] += closing;
                if (o >= 0) { c[o + GOutSatedN]++; c[o + GOutSatedClosing] += closing; }
            }
        }
        if (before.Enemy < nearBelow && !float.IsPositiveInfinity(now.Enemy))
        {
            c[NearAwayN]++;
            c[NearAway] += now.Enemy - before.Enemy;
        }
        if (!groupSplit) return;
        if (before.EnemyId >= 0 && before.Enemy < nearBelow && !float.IsPositiveInfinity(sameEnemyNow))
        {
            float away = sameEnemyNow - before.Enemy;
            c[NearSameN]++; c[NearSame] += away;
            if (o >= 0) { c[o + GNearSameN]++; c[o + GNearSame] += away; }
        }
        float mx = now.Position.x - before.Position.x, mz = now.Position.z - before.Position.z, moved = Mathf.Sqrt(mx * mx + mz * mz);
        if (before.Garden == 0f)
        {
            c[InN]++; c[InDisp] += moved;
            if (o >= 0) { c[o + GInN]++; c[o + GInDisp] += moved; }
            if (now.Garden == 0f) { c[InStay]++; if (o >= 0) c[o + GInStay]++; }
        }
        else
        {
            c[OutN]++; c[OutDisp] += moved;
            if (o >= 0) { c[o + GOutN]++; c[o + GOutDisp] += moved; }
            if (now.Garden == 0f) { c[OutEnter]++; if (o >= 0) c[o + GOutEnter]++; }
        }
    }

    /// <summary>How many soldiers of an army the probe remembers from the last sample (tests).</summary>
    /// <param name="army">Index of the army.</param>
    public int Tracked(int army) => armies[army].Previous.Count;

    /// <summary>The distance in the ground plane to the nearest living animal of a list, and its id; infinity and -1 when there is none.</summary>
    static float NearestEnemy(Vector3 p, IReadOnlyList<Animal> others, out int id)
    {
        float best = float.PositiveInfinity;
        id = -1;
        if (others == null) return best;
        for (int i = 0; i < others.Count; i++)
        {
            var o = others[i];
            if (!o.IsAlive) continue;
            float dx = o.Position.x - p.x, dz = o.Position.z - p.z, d = dx * dx + dz * dz;
            if (d < best) { best = d; id = o.Id; }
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
    /// <param name="group">Index of the soldier's group (groupSplit), -1 for none: then it also adds to that group's n, garden, hungry_n and hungry_garden.</param>
    public void Count(int army, bool own, bool enemy, bool garden, float energyFraction, bool hasEnergy, float nearestEnemy, int group = -1)
    {
        var c = armies[army].Total;
        if (group >= 0)
        {
            int o = ArmyCounters + group * GroupCounters;
            c[o + GN]++;
            if (garden) c[o + GGarden]++;
            if (hasEnergy && energyFraction < hungryBelow) { c[o + GHungryN]++; if (garden) c[o + GHungryGarden]++; }
        }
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
        if (!sources.TryGetValue(column, out var src)) return 0;
        var owner = armies[src.Army];
        if (src.Index == -1) return owner.CastleShare;
        if (src.Index == -2) return owner.GardenShare;
        return owner.Window[src.Index];
    }
}
