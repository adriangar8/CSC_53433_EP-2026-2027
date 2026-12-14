using System.Collections.Generic;
using System.Linq;
using EvoSim;
using EvoSim.Testing;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of the timed regrowth of <see cref="KingdomGardens"/> and of how <see cref="KingdomCropView"/> shows it.</summary>
public class KingdomTimedRegrowthTests : WorldFixture
{
    const int Every = 20, Grow = 8;
    readonly List<GameObject> made = new List<GameObject>();

    [TearDown]
    public void DestroyMade()
    {
        foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
        made.Clear();
    }

    World Board()
    {
        return New(name: "timed gardens").Flat(192, 192)
            .Service<KingdomBoard>("Kingdom board")
            .Service<KingdomGardens>("Grass", g =>
            {
                var so = new UnityEditor.SerializedObject(g);
                so.FindProperty("cellSize").floatValue = 2f;
                so.FindProperty("initialFill").floatValue = 0.5f;
                so.ApplyModifiedPropertiesWithoutUndo();
                g.Cycles = new[] { new KingdomGardens.CropCycle { crop = "Carrot", everyTicks = Every, growTicks = Grow } };
                g.gameObject.AddComponent<Edible>().Configure(EatMethod.Graze, 25f);
            })
            .Phase<EnvironmentPhase>()
            .Build();
    }

    /// <summary>The food cells of the first garden.</summary>
    static List<int> Farm(World w)
    {
        var food = w.Service<KingdomGardens>();
        var rect = w.Service<KingdomBoard>().Gardens.First().rect;
        var cells = new List<int>();
        for (int z = rect.yMin; z < rect.yMax; z++)
            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                int c = food.Grid.CellOf(new Vector3(x + 0.5f, 0f, z + 0.5f));
                if (!cells.Contains(c)) cells.Add(c);
            }
        return cells;
    }

    static void Eat(KingdomGardens food, int cell) => food.SetItem(food.Grid.Center(cell), false);

    [Test]
    public void EveryFarmStartsFull()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        Assert.AreEqual(food.GardenCells, food.Count);
    }

    [Test]
    public void SpotsEatenAtDifferentTimesGrowBackTogether()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var farm = Farm(w);
        w.Advance(2);
        Eat(food, farm[0]);
        w.Advance(9);
        Eat(food, farm[1]);
        Assert.Less(food.Growth(farm[0]), 0f, "waits for the cycle");

        w.Advance(Every + 1 - 11);                                  // the cycle tick has run
        Assert.GreaterOrEqual(food.Growth(farm[0]), 0f);
        Assert.AreEqual(food.Growth(farm[0]), food.Growth(farm[1]), 1e-6f);
        Assert.IsFalse(food.HasItem(farm[0]), "not edible while growing");

        w.Advance(Grow - 1);
        Assert.IsFalse(food.HasItem(farm[0]));
        w.Advance(1);
        Assert.IsTrue(food.HasItem(farm[0]));
        Assert.IsTrue(food.HasItem(farm[1]));
        Assert.Less(food.Growth(farm[0]), 0f);
    }

    [Test]
    public void ASpotEatenDuringTheGrowthWaitsForTheNextCycle()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var farm = Farm(w);
        Eat(food, farm[0]);
        w.Advance(Every + 2);
        Eat(food, farm[1]);
        w.Advance(Grow);
        Assert.IsTrue(food.HasItem(farm[0]));
        Assert.IsFalse(food.HasItem(farm[1]));
        Assert.Less(food.Growth(farm[1]), 0f);
        w.Advance(Every);
        Assert.IsTrue(food.HasItem(farm[1]));
    }

    [Test]
    public void ThePlantWaitsThenGrowsThroughTheStagesWithItsSpot()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var go = new GameObject("Crop view");
        made.Add(go);
        var view = go.AddComponent<KingdomCropView>();
        view.World = w;
        GameObject Model(string name)
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = name;
            made.Add(root);
            return root;
        }
        view.crops = new[] { new KingdomCropView.Crop { name = "Carrot", height = 1f, stages = Enumerable.Range(1, 4).Select(i => Model("Carrot_" + i)).ToArray() } };
        view.Build();
        int cell = Farm(w)[0];
        var plant = view.Plants.First(p => p.Cell == cell);
        string Shown() => plant.Root.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name).SingleOrDefault() ?? "nothing";

        Eat(food, cell);
        view.Refresh(1f);
        view.Refresh(1f);
        Assert.AreEqual("nothing", Shown(), "eaten and waiting");

        w.Advance(Every + 1);
        view.Refresh(0.1f);
        Assert.AreEqual("Carrot_1", Shown());
        w.Advance(Grow / 2);
        view.Refresh(0.1f);
        Assert.AreEqual("Carrot_3", Shown());
        w.Advance(Grow);
        view.Refresh(0.1f);
        Assert.AreEqual("Carrot_4", Shown());
    }
}
