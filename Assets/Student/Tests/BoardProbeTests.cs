using System.Linq;
using EvoSim;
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
    static Animal Soldier(World w, string army, Vector3 p)
    {
        var a = Place.Animal(w.FindSpecies(army), p);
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
}
