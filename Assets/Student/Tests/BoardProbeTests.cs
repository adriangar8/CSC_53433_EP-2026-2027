using System.Collections.Generic;
using System.Linq;
using EvoSim;
using EvoSim.Neuro;
using EvoSim.Testing;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of <see cref="BoardProbe"/> on a 192 m board with two armies, red and blue, built in code.</summary>
public class BoardProbeTests : WorldFixture
{
    /// <summary>The board, the probe (first look at tick 0, then every <paramref name="every"/> ticks) and the two armies, with no soldiers.</summary>
    World Board(int every = 5)
    {
        void Army(WorldBuilder b, string id) => b.Species(id, s => s.PreyBody().Action<RestAction>("rest"));
        var b = New(name: "board probe").Flat(192, 192).Food(0f, 0f).Carcasses()
            .Service<KingdomBoard>("Kingdom board").Phase<BoardProbe>(p => p.Configure(every));
        Army(b, "red");
        Army(b, "blue");
        return b.Build();
    }

    static Vector3 Centre(RectInt r) => new Vector3(r.center.x, 0f, r.center.y);

    /// <summary>A soldier at a point. The board moves founders into their territory when they are born, so the soldier is put back after.</summary>
    static Animal Soldier(World w, string army, Vector3 p, Genome genome = null)
    {
        var a = Place.Animal(w.FindSpecies(army), p, genome);
        a.Position = p;
        a.PreviousPosition = p;
        w.Space.Moved(a);
        return a;
    }

    static double Col(World w, string column) => w.GetComponentInChildren<BoardProbe>(true).StatValue(column);

    [Test, Description("Classify agrees with KingdomBoard.CastleAt (the test that hides a soldier) on a grid of points, for both armies; a garden never counts inside a castle")]
    public void ClassifyMatchesTheBoard()
    {
        var w = Board();
        var probe = w.GetComponentInChildren<BoardProbe>(true);
        var board = w.Service<KingdomBoard>();
        var armies = new[] { "red", "blue" };
        int gardens = 0;
        for (float x = 0.25f; x < 192f; x += 2f)
            for (float z = 0.25f; z < 192f; z += 2f)
            {
                var p = new Vector3(x, 0f, z);
                bool inCastle = board.CastleAt(p, out string owner);
                for (int k = 0; k < 2; k++)
                {
                    probe.Classify(p, k, out bool own, out bool enemy, out bool garden);
                    Assert.AreEqual(inCastle && owner == armies[k], own, $"own castle at {p} for {armies[k]}");
                    Assert.AreEqual(inCastle && owner != armies[k], enemy, $"enemy castle at {p} for {armies[k]}");
                    if (inCastle) Assert.IsFalse(garden, $"castle first at {p}");
                    if (garden) gardens++;
                }
            }
        Assert.Greater(gardens, 0, "some points are in a garden");
    }

    [Test, Description("Count on a hand-made set: every counter, the thresholds (hungry < 0.3, sated >= 0.7, near < 15, far >= 40) and the windows of two rows")]
    public void CountingOnAHandMadeSet()
    {
        var w = Board(every: 1000);                                  // the phase looks once, at tick 0, with no soldier: only Count adds
        var probe = w.GetComponentInChildren<BoardProbe>(true);
        float inf = float.PositiveInfinity;
        //            army own    enemy  garden energy near
        probe.Count(0, true,  false, false, 0.10f, true, 5f);         // hungry, near, in its castle
        probe.Count(0, false, true,  false, 0.50f, true, 20f);        // in an enemy castle, neither near nor far
        probe.Count(0, false, false, true,  0.29f, true, 40f);        // hungry in a garden, far (40 counts)
        probe.Count(0, false, false, true,  0.70f, true, 14.9f);      // sated in a garden, near (14.9)
        probe.Count(0, true,  false, false, 0.95f, true, 60f);        // sated, far, in its castle
        probe.Count(0, false, false, false, 0.30f, true, 15f);        // exactly 0.3 is not hungry; exactly 15 is not near
        probe.Count(0, true,  false, false, 0.50f, true, inf);        // no enemy alive: neither near nor far
        probe.Count(1, false, false, true,  0.00f, true, 3f);         // the other army, kept apart
        Assert.AreEqual(7, Col(w, "red_pb_n"));
        Assert.AreEqual(3, Col(w, "red_pb_own_castle"));
        Assert.AreEqual(1, Col(w, "red_pb_enemy_castle"));
        Assert.AreEqual(2, Col(w, "red_pb_garden"));
        Assert.AreEqual(2, Col(w, "red_pb_hungry_n"));
        Assert.AreEqual(1, Col(w, "red_pb_hungry_garden"));
        Assert.AreEqual(2, Col(w, "red_pb_sated_n"));
        Assert.AreEqual(1, Col(w, "red_pb_sated_garden"));
        Assert.AreEqual(2, Col(w, "red_pb_near_n"));
        Assert.AreEqual(1, Col(w, "red_pb_near_own_castle"));
        Assert.AreEqual(2, Col(w, "red_pb_far_n"));
        Assert.AreEqual(1, Col(w, "red_pb_far_own_castle"));
        Assert.AreEqual(1, Col(w, "blue_pb_n"));
        Assert.AreEqual(1, Col(w, "blue_pb_garden"));
        Assert.AreEqual(1, Col(w, "blue_pb_hungry_garden"));

        w.Advance(1);                                                // a new tick closes the window: the next row counts from here
        probe.Count(0, true, false, false, 0.5f, true, 20f);
        Assert.AreEqual(1, Col(w, "red_pb_n"), "the second window holds only its own sample");
        Assert.AreEqual(1, Col(w, "red_pb_own_castle"));
        Assert.AreEqual(0, Col(w, "blue_pb_n"));
    }

    [Test, Description("Looks at living soldiers every sampleEvery ticks: own and enemy castle, garden, energy and nearest enemy; the area shares are the board's")]
    public void SamplesTheSoldiersOnTheBoard()
    {
        var w = Board(every: 5);
        var board = w.Service<KingdomBoard>();
        var red = w.FindSpecies("red");
        var blue = w.FindSpecies("blue");
        var energy = red.Declarations.FindStat("energy");
        var castles = board.Castles.ToList();
        var redCastle = castles.First(c => c.owner == "red").rect;
        var blueCastle = castles.First(c => c.owner == "blue").rect;
        var garden = board.Gardens.First(g => g.owner == "red").rect;

        var inHome = Soldier(w, "red", Place.At(Centre(redCastle).x, Centre(redCastle).z));             // own castle, hungry
        var raider = Soldier(w, "red", Place.At(Centre(blueCastle).x, Centre(blueCastle).z));           // in an enemy castle, sated
        var grazer = Soldier(w, "red", Place.At(Centre(garden).x, Centre(garden).z));                   // in a garden, sated
        var enemy = Soldier(w, "blue", Place.At(Centre(blueCastle).x + 2f, Centre(blueCastle).z));      // 2 m from the raider
        inHome[energy] = 10f; raider[energy] = 90f; grazer[energy] = 80f;
        w.Advance(1);                                               // tick 0: the first look
        Assert.AreEqual(3, Col(w, "red_pb_n"));
        Assert.AreEqual(1, Col(w, "red_pb_own_castle"));
        Assert.AreEqual(1, Col(w, "red_pb_enemy_castle"));
        Assert.AreEqual(1, Col(w, "red_pb_garden"));
        Assert.AreEqual(1, Col(w, "red_pb_hungry_n"));
        Assert.AreEqual(0, Col(w, "red_pb_hungry_garden"));
        Assert.AreEqual(2, Col(w, "red_pb_sated_n"));
        Assert.AreEqual(1, Col(w, "red_pb_sated_garden"));
        Assert.AreEqual(1, Col(w, "red_pb_near_n"), "only the raider is within 15 m of the blue soldier");
        Assert.AreEqual(1, Col(w, "blue_pb_n"));
        Assert.AreEqual(1, Col(w, "blue_pb_own_castle"));

        w.Advance(4);                                               // ticks 1 to 4: no look, and a new window
        Assert.AreEqual(0, Col(w, "red_pb_n"));
        w.Advance(1);                                               // tick 5: a look; the window holds this one only
        Assert.AreEqual(3, Col(w, "red_pb_n"));

        // Constants: castle area ÷ kingdom area (half of 192 × 192 m), garden area likewise.
        double half = 192.0 * 192.0 / 2;
        double castleArea = board.Castles.Where(c => c.owner == "red").Sum(c => c.rect.width * c.rect.height);
        double gardenArea = board.Gardens.Where(g => g.owner == "red").Sum(g => g.rect.width * g.rect.height);
        Assert.AreEqual(castleArea / half, Col(w, "red_pb_castle_area_share"), 0.002);
        Assert.AreEqual(gardenArea / half, Col(w, "red_pb_garden_area_share"), 0.002);
        Assert.AreEqual(Col(w, "red_pb_castle_area_share"), Col(w, "blue_pb_castle_area_share"), 1e-9, "the board is symmetric");

        // A dead soldier is not counted.
        w.RecordDeath(grazer, "test");
        w.Advance(5);
        Assert.AreEqual(2, Col(w, "red_pb_n"), "only the living are looked at");
    }

    static void MoveTo(World w, Animal a, float x, float z)
    {
        a.Position = Place.At(x, z);
        a.PreviousPosition = a.Position;
        w.Space.Moved(a);
    }

    [Test, Description("Approach sums on a hand-made case: closing distance toward a garden by energy class, nothing inside a garden, flee distance of a near soldier, a dead soldier dropped")]
    public void ApproachRatesOnAHandMadeCase()
    {
        var w = Board(every: 5);
        var board = w.Service<KingdomBoard>();
        var probe = w.GetComponentInChildren<BoardProbe>(true);
        var red = w.FindSpecies("red");
        var energy = red.Declarations.FindStat("energy");
        var garden = board.Gardens.First(g => g.owner == "red").rect;
        float z = garden.center.y;

        var hungry = Soldier(w, "red", Place.At(garden.xMin - 10f, z));      // 10 m from the garden, west of it
        var sated = Soldier(w, "red", Place.At(garden.xMin - 12f, z));
        var inside = Soldier(w, "red", Place.At(garden.center.x, z));
        var runner = Soldier(w, "red", Place.At(5f, 187f));                  // far from the others, next to a blue soldier
        var chaser = Soldier(w, "blue", Place.At(10f, 187f));
        hungry[energy] = 10f; sated[energy] = 90f; inside[energy] = 10f; runner[energy] = 50f;
        foreach (var a in new[] { hungry, sated, inside })
            Assert.Greater(Vector3.Distance(a.Position, chaser.Position), 20f, "the pair is alone: the test places it far from the rest");

        w.Advance(1);                                                        // tick 0: the first look, no previous sample yet
        Assert.AreEqual(0, Col(w, "red_pb_out_hungry_n"));
        Assert.AreEqual(0, Col(w, "red_pb_near_away_n"));
        Assert.AreEqual(4, probe.Tracked(0));

        MoveTo(w, hungry, garden.xMin - 8f, z);                              // 2 m toward the garden
        MoveTo(w, sated, garden.xMin - 9f, z);                               // 3 m toward it
        MoveTo(w, inside, garden.center.x + 1f, z);                          // inside before and after: counts nothing
        MoveTo(w, runner, 1f, 187f);                                         // from 5 m to 9 m of the chaser: 4 m away
        w.Advance(5);                                                        // tick 5: the second look
        Assert.AreEqual(1, Col(w, "red_pb_out_hungry_n"));
        Assert.AreEqual(2, Col(w, "red_pb_out_hungry_closing"), 1e-4);
        Assert.AreEqual(1, Col(w, "red_pb_out_sated_n"));
        Assert.AreEqual(3, Col(w, "red_pb_out_sated_closing"), 1e-4);
        Assert.AreEqual(1, Col(w, "red_pb_near_away_n"));
        Assert.AreEqual(4, Col(w, "red_pb_near_away"), 1e-4);
        Assert.AreEqual(1, Col(w, "blue_pb_near_away_n"), "the chaser's enemy was near too: it sees the runner 4 m further");
        Assert.AreEqual(4, Col(w, "blue_pb_near_away"), 1e-4);

        w.RecordDeath(hungry, "test");                                       // dead: not counted, and forgotten at the next sample
        MoveTo(w, sated, garden.xMin - 7f, z);                               // 2 m toward the garden again
        w.Advance(5);                                                        // tick 10
        Assert.AreEqual(0, Col(w, "red_pb_out_hungry_n"), "a dead soldier adds nothing");
        Assert.AreEqual(1, Col(w, "red_pb_out_sated_n"));
        Assert.AreEqual(2, Col(w, "red_pb_out_sated_closing"), 1e-4);
        Assert.AreEqual(3, probe.Tracked(0), "the dead soldier dropped out");
    }

    // ---- T2c: groups, same-enemy near-away, displacement -------------------------------------------------------------

    /// <summary>The board with a neural gene after the rest gene in each army (so the origin is read at the right locus), the probe with groupSplit on or off.</summary>
    World BoardNeural(bool groups, string name, int every = 5)
    {
        void Army(WorldBuilder b, string id) => b.Species(id, s => s.PreyBody().Action<RestAction>("rest")
            .Module<NeuralGenomeGene>(g => { g.SetLabel("brain"); g.Configure(new[] { 3 }, 4); }, "Brain"));
        var b = New(name: name).Flat(192, 192).Food(0f, 0f).Carcasses()
            .Service<KingdomBoard>("Kingdom board").Phase<BoardProbe>(p => p.Configure(every, groups: groups));
        Army(b, "red");
        Army(b, "blue");
        return b.Build();
    }

    int salt;

    /// <summary>The i-th point of a row at z = 100 that is in no castle and no garden (3 m margin), 10 m apart.</summary>
    static Vector3 Open(World w, int i)
    {
        var board = w.Service<KingdomBoard>();
        bool Free(float x) => board.Castles.All(c => !Near(c.rect, x)) && board.Gardens.All(g => !Near(g.rect, x));
        bool Near(RectInt r, float x) => x > r.xMin - 3f && x < r.xMax + 3f && 100f > r.yMin - 3f && 100f < r.yMax + 3f;
        int found = -1;
        for (float x = 1f; x < 191f; x += 10f) if (Free(x) && ++found == i) return Place.At(x, 100f);
        throw new System.InvalidOperationException("no free point on the row");
    }

    /// <summary>A soldier whose neural allele carries the origin label <paramref name="origin"/> (a new value each time, so it is a new allele).</summary>
    Animal Cohort(World w, string army, Vector3 p, string origin)
    {
        var s = w.FindSpecies(army);
        var alleles = new Allele[s.Genes.Count];
        for (int i = 0; i < alleles.Length; i++)
        {
            if (s.Genes[i] is NeuralGenomeGene neural)
            {
                var v = new float[neural.Layout.VectorLength];
                v[0] = ++salt;
                alleles[i] = w.Alleles.Register(neural, AlleleValue.OfVector(v), origin);
            }
            else { var f = s.Genes[i].FounderPool[0]; alleles[i] = w.Alleles.Register(s.Genes[i], f.Value, f.Origin); }
        }
        return Soldier(w, army, p, new Genome(s, alleles));
    }

    [Test, Description("A soldier's group is the origin of its neural founder allele, fixed at the first sample; soldiers born later are in no group; the groups add up to the army")]
    public void GroupsFollowTheOriginAndIgnoreDescendants()
    {
        var w = BoardNeural(true, "probe groups");
        var garden = w.Service<KingdomBoard>().Gardens.First(g => g.owner == "red").rect;
        Cohort(w, "red", Place.At(garden.center.x, garden.center.y), "evolved");     // in a garden
        Cohort(w, "red", Open(w, 0), "evolved");
        Cohort(w, "red", Open(w, 1), "founder");
        Cohort(w, "red", Open(w, 2), "drifted");
        Cohort(w, "red", Open(w, 3), "mutant");                              // any other label: other
        Cohort(w, "blue", Open(w, 4), "evolved");
        w.Advance(1);                                                                 // tick 0: the first sample fixes the groups
        Assert.AreEqual(5, Col(w, "red_pb_n"));
        Assert.AreEqual(2, Col(w, "red_pbg_evolved_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_founder_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_drifted_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_other_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_evolved_garden"));
        Assert.AreEqual(0, Col(w, "red_pbg_founder_garden"));
        Assert.AreEqual(1, Col(w, "blue_pbg_evolved_n"), "armies are kept apart");

        Cohort(w, "red", Open(w, 5), "evolved");                            // born after the first sample: no group
        w.Advance(5);
        Assert.AreEqual(6, Col(w, "red_pb_n"));
        Assert.AreEqual(2, Col(w, "red_pbg_evolved_n"), "a later soldier is not in the initial cohort");
        Assert.AreEqual(5, new[] { "evolved", "founder", "drifted", "other" }.Sum(g => Col(w, "red_pbg_" + g + "_n")));
    }

    [Test, Description("Same-enemy near-away: a switch of the nearest enemy does not change what it measures; a dead enemy is not counted; the old near_away is unchanged")]
    public void SameEnemyRule()
    {
        var w = BoardNeural(true, "probe same enemy");
        var redA = Soldier(w, "red", Place.At(5f, 20f));
        var a1 = Soldier(w, "blue", Place.At(10f, 20f));         // 5 m from redA: its nearest
        var a2 = Soldier(w, "blue", Place.At(5f, 60f));          // 40 m away
        var redB = Soldier(w, "red", Place.At(100f, 20f));
        var b1 = Soldier(w, "blue", Place.At(106f, 20f));        // 6 m from redB
        var b2 = Soldier(w, "blue", Place.At(100f, 80f));        // 60 m
        w.Advance(1);
        MoveTo(w, a1, 25f, 20f);                                 // redA's nearest leaves (20 m) and another one arrives at 4 m
        MoveTo(w, a2, 5f, 24f);
        w.RecordDeath(b1, "test");                               // redB's nearest dies; the other is 60 m away
        w.Advance(5);
        Assert.AreEqual(2, Col(w, "red_pb_near_away_n"), "the old column compares whatever is nearest");
        Assert.AreEqual((4f - 5f) + (60f - 6f), Col(w, "red_pb_near_away"), 1e-3);
        Assert.AreEqual(1, Col(w, "red_pb_near_same_n"), "only redA's enemy is alive at both samples");
        Assert.AreEqual(20f - 5f, Col(w, "red_pb_near_same_away"), 1e-3, "the distance to the first enemy, not to the new nearest");
        Assert.AreEqual(1, Col(w, "red_pbg_founder_near_same_n"));
        Assert.AreEqual(15f, Col(w, "red_pbg_founder_near_same_away"), 1e-3);
        Assert.AreEqual(0, Col(w, "red_pbg_evolved_near_same_n"));
    }

    [Test, Description("Displacement is added to in_* when the soldier was in a garden at the previous sample, else to out_*, per army and per group")]
    public void DisplacementInAndOutOfGardens()
    {
        var w = BoardNeural(true, "probe displacement");
        var board = w.Service<KingdomBoard>();
        var garden = board.Gardens.First(g => g.owner == "red").rect;
        var far = Place.At(5f, 187f);
        foreach (var g in board.Gardens) Assert.IsFalse(far.x >= g.rect.xMin && far.x < g.rect.xMax && far.z >= g.rect.yMin && far.z < g.rect.yMax, "the walker starts outside every garden");
        var stays = Cohort(w, "red", Place.At(garden.center.x, garden.center.y), "evolved");    // in a garden, moves 1 m inside it
        var leaves = Cohort(w, "red", Place.At(garden.center.x, garden.center.y - 1f), "founder");   // in a garden, walks out
        var walks = Cohort(w, "red", far, "founder");                                          // outside, moves 4 m
        w.Advance(1);
        Assert.AreEqual(0, Col(w, "red_pb_in_n") + Col(w, "red_pb_out_n"), "no previous sample yet");
        MoveTo(w, stays, garden.center.x + 0.6f, garden.center.y + 0.8f);
        var outside = Place.At(garden.xMax + 30f, garden.center.y);
        float leap = Vector3.Distance(leaves.Position, outside);
        MoveTo(w, leaves, outside.x, outside.z);
        MoveTo(w, walks, far.x + 4f, far.z);
        w.Advance(5);
        Assert.AreEqual(2, Col(w, "red_pb_in_n"));
        Assert.AreEqual(1f + leap, Col(w, "red_pb_in_disp"), 1e-3, "the soldier that left was in a garden at the previous sample");
        Assert.AreEqual(1, Col(w, "red_pb_out_n"));
        Assert.AreEqual(4f, Col(w, "red_pb_out_disp"), 1e-3);
        Assert.AreEqual(1, Col(w, "red_pbg_evolved_in_n"));
        Assert.AreEqual(1f, Col(w, "red_pbg_evolved_in_disp"), 1e-3);
        Assert.AreEqual(1, Col(w, "red_pbg_founder_in_n"));
        Assert.AreEqual(leap, Col(w, "red_pbg_founder_in_disp"), 1e-3);
        Assert.AreEqual(1, Col(w, "red_pbg_founder_out_n"));
        Assert.AreEqual(4f, Col(w, "red_pbg_founder_out_disp"), 1e-3);
    }

    [Test, Description("Stay and enter: in_stay / out_enter are counted on the in_n / out_n sets (alive at both samples), per army and per group; a soldier that died or is in no group is not counted where it should not be")]
    public void StayAndEnterAGarden()
    {
        var w = BoardNeural(true, "probe stay enter");
        var garden = w.Service<KingdomBoard>().Gardens.First(g => g.owner == "red").rect;
        var inside = Place.At(garden.center.x, garden.center.y);
        var stayer = Cohort(w, "red", inside, "evolved");                          // in a garden at both samples
        var enterer = Cohort(w, "red", Place.At(5f, 187f), "founder");             // outside, then in the garden
        var leaver = Cohort(w, "red", Place.At(garden.center.x, garden.center.y - 1f), "evolved");   // in, then outside
        var dies = Cohort(w, "red", Place.At(garden.center.x + 1f, garden.center.y), "founder");     // in a garden, dead at the next sample
        var walker = Cohort(w, "red", Open(w, 0), "drifted");                      // outside at both samples
        w.Advance(1);                                                                 // tick 0: the first sample, no previous one
        Assert.AreEqual(0, Col(w, "red_pb_in_stay") + Col(w, "red_pb_out_enter"));
        var late = Soldier(w, "red", Place.At(garden.center.x - 1f, garden.center.y));   // born after the first sample: in no group
        MoveTo(w, stayer, garden.center.x + 0.6f, garden.center.y + 0.8f);
        MoveTo(w, enterer, garden.center.x, garden.center.y + 1f);
        MoveTo(w, leaver, garden.xMax + 30f, garden.center.y);
        w.RecordDeath(dies, "test");
        MoveTo(w, walker, walker.Position.x + 2f, walker.Position.z);
        w.Advance(5);                                                                 // tick 5
        Assert.AreEqual(2, Col(w, "red_pb_in_n"), "stayer and leaver: the dead soldier and the new one have no pair of samples");
        Assert.AreEqual(1, Col(w, "red_pb_in_stay"));
        Assert.AreEqual(2, Col(w, "red_pb_out_n"));
        Assert.AreEqual(1, Col(w, "red_pb_out_enter"));
        Assert.AreEqual(2, Col(w, "red_pbg_evolved_in_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_evolved_in_stay"));
        Assert.AreEqual(0, Col(w, "red_pbg_founder_in_n"), "the founder that was in a garden died");
        Assert.AreEqual(0, Col(w, "red_pbg_founder_in_stay"));
        Assert.AreEqual(1, Col(w, "red_pbg_founder_out_n"));
        Assert.AreEqual(1, Col(w, "red_pbg_founder_out_enter"));
        Assert.AreEqual(1, Col(w, "red_pbg_drifted_out_n"));
        Assert.AreEqual(0, Col(w, "red_pbg_drifted_out_enter"));
        w.Advance(5);                                                                 // tick 10: nobody moves
        Assert.AreEqual(3, Col(w, "red_pb_in_n"), "stayer, the soldier that entered, the new one");
        Assert.AreEqual(3, Col(w, "red_pb_in_stay"));
        Assert.AreEqual(2, Col(w, "red_pbg_evolved_in_n") + Col(w, "red_pbg_founder_in_n"), "the new soldier is in no group");
        Assert.AreEqual(2, Col(w, "red_pbg_evolved_in_stay") + Col(w, "red_pbg_founder_in_stay"));
        Assert.IsTrue(late.IsAlive);
    }

    [Test, Description("groupSplit off: no new columns, and the old columns have the same values as with groupSplit on")]
    public void GroupSplitOffLeavesTheOldColumnsAlone()
    {
        var off = BoardNeural(false, "probe off");
        var on = BoardNeural(true, "probe on");
        var old = new List<string>();
        foreach (var army in new[] { "red", "blue" })
        {
            old.AddRange(new[] { "pb_n", "pb_own_castle", "pb_enemy_castle", "pb_garden", "pb_hungry_n", "pb_hungry_garden", "pb_sated_n",
                "pb_sated_garden", "pb_near_n", "pb_near_own_castle", "pb_far_n", "pb_far_own_castle", "pb_out_hungry_n",
                "pb_out_hungry_closing", "pb_out_sated_n", "pb_out_sated_closing", "pb_near_away_n", "pb_near_away",
                "pb_castle_area_share", "pb_garden_area_share" }.Select(n => army + "_" + n));
        }
        CollectionAssert.AreEqual(old, off.GetComponentInChildren<BoardProbe>(true).StatColumns.ToList(), "the old columns, in the old order");
        var onColumns = on.GetComponentInChildren<BoardProbe>(true).StatColumns.ToList();
        CollectionAssert.AreEqual(old, onColumns.Where(old.Contains).ToList(), "with groupSplit on the old columns are the same and first for each army");
        Assert.AreEqual(old.Count + 2 * (8 + 4 * 16), onColumns.Count, "eight army columns and four groups of 16 per army");
        Assert.IsTrue(onColumns.Contains("red_pb_in_stay") && onColumns.Contains("blue_pbg_founder_out_enter"));
        Assert.IsTrue(onColumns.Contains("red_pbg_drifted_out_disp") && onColumns.Contains("blue_pb_near_same_away"));

        var garden = off.Service<KingdomBoard>().Gardens.First(g => g.owner == "red").rect;
        var movers = new List<(World w, Animal a)>();
        foreach (var w in new[] { off, on })
        {
            var h = Soldier(w, "red", Place.At(garden.xMin - 10f, garden.center.y));
            h[w.FindSpecies("red").Declarations.FindStat("energy")] = 10f;
            Soldier(w, "red", Place.At(5f, 187f));
            Soldier(w, "blue", Place.At(10f, 187f));
            movers.Add((w, h));
        }
        for (int step = 0; step < 3; step++)
        {
            off.Advance(5); on.Advance(5);
            foreach (var (w, a) in movers) MoveTo(w, a, a.Position.x + 2f, a.Position.z);
            foreach (var c in old) Assert.AreEqual(Col(off, c), Col(on, c), 1e-9, $"{c} at step {step}");
        }
        Assert.Greater(Col(off, "red_pb_out_hungry_n") + Col(off, "red_pb_n"), 0, "the check looked at something");
    }
}
