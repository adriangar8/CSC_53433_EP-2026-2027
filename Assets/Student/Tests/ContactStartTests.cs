using System.Collections.Generic;
using System.Linq;
using EvoSim;
using EvoSim.Testing;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of <see cref="ContactStart"/> on a 192 m board with two armies of 40 stationary soldiers (red, blue).</summary>
public class ContactStartTests : WorldFixture
{
    /// <summary>The board, the contact phase (first phase) with the given width, and two armies that only rest.</summary>
    World Board(float width, int seed = 1234, bool withPhase = true)
    {
        var b = New(seed, name: "contact start").Flat(192, 192).Food(0f, 0f).Carcasses().Service<KingdomBoard>("Kingdom board");
        if (withPhase) b.Phase<ContactStart>(c => c.Configure(width));
        foreach (var id in new[] { "red", "blue" }) b.Species(id, s => s.PreyBody().Action<RestAction>("rest").Population(40));
        return b.Build();
    }

    static List<Vector3> Positions(World w) =>
        new[] { "red", "blue" }.SelectMany(id => w.FindSpecies(id).Animals).Select(a => a.Position).ToList();

    [Test, Description("Width 0 is a strict no-op: the founders stand where the board put them, with the component, after Apply and after a tick")]
    public void WidthZeroLeavesPositionsUntouched()
    {
        var without = Positions(Board(0f, withPhase: false));
        var w = Board(0f);
        CollectionAssert.AreEqual(without, Positions(w), "same founders as a world without the component");
        Assert.AreEqual(0, w.GetComponentInChildren<ContactStart>(true).Apply());
        CollectionAssert.AreEqual(without, Positions(w));
        w.Advance(1);
        CollectionAssert.AreEqual(without, Positions(w), "resting soldiers do not move: the tick changed nothing");
    }

    [TestCase(10f), TestCase(25f)]
    [Description("With width > 0 every founder of both armies is on its own side, within the band, walkable, outside every castle and on the ground")]
    public void FoundersAreInTheBand(float width)
    {
        var w = Board(width);
        var board = w.Service<KingdomBoard>();
        Assert.IsInstanceOf<ContactStart>(w.Phases[0], "the contact phase runs first");
        w.Advance(1);                                                         // the first tick moves them
        var phase = w.GetComponentInChildren<ContactStart>(true);
        Assert.AreEqual(80, phase.Moved);
        Assert.AreEqual(0, phase.Failed);
        foreach (var id in new[] { "red", "blue" })
        {
            Assert.AreEqual(40, w.FindSpecies(id).Animals.Count);
            foreach (var a in w.FindSpecies(id).Animals)
            {
                float d = board.SignedDepth(a.Position);
                Assert.AreEqual(id == board.LowerKingdom, d > 0f, $"{id} {a.Id} on its own side");
                Assert.LessOrEqual(Mathf.Abs(d), width, $"{id} {a.Id} depth");
                Assert.IsTrue(w.Ground.IsWalkable(a.Position), $"{id} {a.Id} walkable");
                Assert.IsFalse(board.CastleAt(a.Position, out _), $"{id} {a.Id} outside the castles");
                Assert.AreEqual(w.Ground.OnGround(a.Position), a.Position, $"{id} {a.Id} on the ground");
            }
        }
    }

    [Test, Description("The same seed and width give the same positions; another seed gives others")]
    public void SameSeedSamePositions()
    {
        List<Vector3> Run(int seed) { var w = Board(10f, seed); w.Advance(1); return Positions(w); }
        CollectionAssert.AreEqual(Run(1234), Run(1234));
        CollectionAssert.AreNotEqual(Run(1234), Run(99));
    }
}
