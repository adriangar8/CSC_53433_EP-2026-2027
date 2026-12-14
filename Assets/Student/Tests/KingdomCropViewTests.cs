using System.Collections.Generic;
using System.Linq;
using EvoSim;
using EvoSim.Testing;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of <see cref="KingdomCropView"/> on a 192 m board with food cells of 2 m, built in code.</summary>
public class KingdomCropViewTests : WorldFixture
{
    readonly List<GameObject> made = new List<GameObject>();

    [TearDown]
    public void DestroyMade()
    {
        foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
        made.Clear();
    }

    World Board()
    {
        return New(name: "crop view").Flat(192, 192)
            .Service<KingdomBoard>("Kingdom board")
            .Service<KingdomGardens>("Grass", g =>
            {
                var so = new UnityEditor.SerializedObject(g);
                so.FindProperty("cellSize").floatValue = 2f;
                so.FindProperty("initialFill").floatValue = 1f;
                so.ApplyModifiedPropertiesWithoutUndo();
                g.gameObject.AddComponent<Edible>().Configure(EatMethod.Graze, 25f);
            })
            .Build();
    }

    /// <summary>A stand-in model: a named 1 m cube standing on its origin.</summary>
    GameObject Model(string name)
    {
        var root = new GameObject(name);
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(root.transform, false);
        cube.transform.localPosition = new Vector3(0f, 0.5f, 0f);
        made.Add(root);
        return root;
    }

    KingdomCropView.Crop Crop(string name, bool keepsPlant, float height = 1f) => new KingdomCropView.Crop
    {
        name = name,
        height = height,
        stages = Enumerable.Range(1, 4).Select(i => Model(name + "_" + i)).ToArray(),
        harvested = keepsPlant ? Model(name + "_Harvested") : null,
    };

    KingdomCropView View(World w)
    {
        var go = new GameObject("Crop view");
        made.Add(go);
        var view = go.AddComponent<KingdomCropView>();
        view.World = w;
        view.crops = new[] { Crop("Carrot", false), Crop("Pumpkin", true, 0.5f) };
        view.Build();
        return view;
    }

    static string Shown(KingdomCropView.Plant p)
    {
        var active = p.Root.Cast<Transform>().Where(t => t.gameObject.activeSelf).ToList();
        Assert.LessOrEqual(active.Count, 1, "one model at a time");
        return active.Count == 0 ? "nothing" : active[0].name;
    }

    [Test]
    public void OnePlantStandsOnEveryGardenFoodCell()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var view = View(w);
        Assert.Greater(food.GardenCells, 0);
        Assert.AreEqual(food.GardenCells, view.Plants.Count);
        Assert.AreEqual(view.Plants.Count, view.Plants.Select(p => p.Cell).Distinct().Count(), "one per cell");
        foreach (var p in view.Plants)
        {
            var c = food.Grid.Center(p.Cell);
            Assert.AreEqual(c.x, p.Root.position.x, 1e-3f);
            Assert.AreEqual(c.z, p.Root.position.z, 1e-3f);
            Assert.AreEqual(w.Ground.Height(c), p.Root.position.y, 1e-3f);
        }
    }

    [Test]
    public void EachKingdomCyclesThroughTheCropsGardenByGarden()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var view = View(w);
        foreach (var kingdom in w.Service<KingdomBoard>().Gardens.GroupBy(g => g.owner))
        {
            var names = kingdom.Select(g => view.Plants.First(p => p.Cell == food.Grid.CellOf(new Vector3(g.rect.xMin + 0.5f, 0f, g.rect.yMin + 0.5f))).Crop).ToList();
            CollectionAssert.AreEqual(Enumerable.Range(0, names.Count).Select(i => i % 2 == 0 ? "Carrot" : "Pumpkin"), names, kingdom.Key);
        }
    }

    [Test]
    public void ColoursAreBrightenedOnACopyAsTheSceneryBuilderDoes()
    {
        var dim = new Material(Shader.Find("Standard")) { color = new Color(0.2f, 0.1f, 0.05f, 1f) };
        var w = Board();
        var go = new GameObject("Crop view");
        made.Add(go);
        var view = go.AddComponent<KingdomCropView>();
        view.World = w;
        var crop = Crop("Carrot", false);
        foreach (var s in crop.stages) s.GetComponentInChildren<Renderer>().sharedMaterial = dim;
        view.crops = new[] { crop };
        view.Build();
        var shown = view.Plants[0].Root.GetComponentInChildren<Renderer>().sharedMaterial;
        var expected = QualitySettings.activeColorSpace == ColorSpace.Gamma ? new Color(0.2f, 0.1f, 0.05f, 1f).gamma : dim.color;
        Assert.AreEqual(expected.r, shown.color.r, 1e-3f);
        Assert.AreEqual(expected.g, shown.color.g, 1e-3f);
        Assert.AreEqual(0.2f, dim.color.r, 1e-3f, "the downloaded material is never changed");
        Object.DestroyImmediate(dim);
    }

    [Test]
    public void RipeStandsAtTheCropHeight()
    {
        var view = View(Board());
        var pumpkin = view.Plants.First(p => p.Crop == "Pumpkin");
        Assert.AreEqual("Pumpkin_4", Shown(pumpkin));
        var top = pumpkin.Root.GetComponentsInChildren<Renderer>().Max(r => r.bounds.max.y);
        Assert.AreEqual(pumpkin.Root.position.y + 0.5f, top, 1e-3f);
    }

    [Test]
    public void EatenLeavesTheHarvestedPlantAndACarrotSinksAway()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var view = View(w);
        var carrot = view.Plants.First(p => p.Crop == "Carrot");
        var pumpkin = view.Plants.First(p => p.Crop == "Pumpkin");
        float soil = carrot.Root.position.y;
        food.SetItem(food.Grid.Center(carrot.Cell), false);
        food.SetItem(food.Grid.Center(pumpkin.Cell), false);

        view.Refresh(0.1f);
        Assert.AreEqual("Pumpkin_Harvested", Shown(pumpkin));
        Assert.Less(carrot.Root.position.y, soil, "the carrot is on its way down");
        Assert.AreNotEqual("nothing", Shown(carrot));

        view.Refresh(1f);
        Assert.AreEqual("nothing", Shown(carrot));
    }

    [Test]
    public void FoodThatComesBackGrowsFromSproutToRipe()
    {
        var w = Board();
        var food = w.Service<KingdomGardens>();
        var view = View(w);
        var carrot = view.Plants.First(p => p.Crop == "Carrot");
        float soil = carrot.Root.position.y;
        food.SetItem(food.Grid.Center(carrot.Cell), false);
        view.Refresh(2f);
        food.SetItem(food.Grid.Center(carrot.Cell), true);

        view.Refresh(0.01f);
        Assert.AreEqual("Carrot_1", Shown(carrot));
        Assert.AreEqual(soil, carrot.Root.position.y, 1e-3f);
        view.Refresh(view.growSeconds);
        Assert.AreEqual("Carrot_4", Shown(carrot));
    }
}
