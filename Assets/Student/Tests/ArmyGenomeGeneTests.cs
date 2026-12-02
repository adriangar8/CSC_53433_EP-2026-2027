using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using EvoSim;
using EvoSim.Neuro;
using EvoSim.Testing;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of <see cref="ArmyGenomeGene"/>: the founder pool is the army file, in file order, with its origin label.</summary>
public class ArmyGenomeGeneTests : WorldFixture
{
    const string Folder = "Temp/ArmyGeneTests";

    /// <summary>A small world with one neural species whose gene is an army gene (file and label as given; empty file: the standard pool).</summary>
    World ArmyWorld(string file, string label, int seed = 3, int population = 6)
    {
        return New(seed, name: "army gene").Flat(30, 30).Food(0.1f, 0f).Service<EggSystem>("Eggs").ReferencePhases().DefaultBrain<RandomBrain>()
            .Species("prey", s => s.PreyBody().PreySenses()
                .Action<RestAction>("rest", withGene: false).Action<EatAction>("eat", withGene: false)
                .Module<Litter>(l => l.Configure(1, 1, 40f)).Module<CapRule>(c => c.Configure(20))
                .Module<ArmyGenomeGene>(g => { g.SetLabel("brain"); g.Configure(new[] { 3 }, 8); g.Configure(file, label); }, "Brain")
                .Module<NeuralMutation>().Module<NeuronCrossover>()
                .Population(population)).Build();
    }

    static ArmyGenomeGene GeneOf(World w) => (ArmyGenomeGene)w.FindSpecies("prey").Genes.Single(g => g is ArmyGenomeGene);

    /// <summary>The weights the world needs per network.</summary>
    int VectorLength()
    {
        var gene = GeneOf(ArmyWorld("", "founder", population: 0));
        return gene.Layout.VectorLength;
    }

    /// <summary>Writes an army file of <paramref name="count"/> soldiers whose weights depend on <paramref name="salt"/>; returns its project-relative path.</summary>
    static string WriteArmy(string name, int count, int length, int salt = 0)
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "..", Folder));
        var sb = new StringBuilder("{\"source\":\"test\",\"species\":\"red\",\"tick\":10,\"mean_gen\":2.5,\"soldiers\":[");
        for (int k = 0; k < count; k++)
        {
            if (k > 0) sb.Append(',');
            sb.Append("{\"id\":").Append(100 + k).Append(",\"gen\":").Append(1 + k).Append(",\"values\":[");
            for (int i = 0; i < length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(((float)Math.Sin(salt * 1000 + k * 37 + i) * 0.5f).ToString("R", CultureInfo.InvariantCulture));
            }
            sb.Append("]}");
        }
        sb.Append("]}");
        string relative = Folder + "/" + name + ".json";
        File.WriteAllText(Path.Combine(Application.dataPath, "..", relative), sb.ToString());
        return relative;
    }

    static float[] Weights(FounderAllele f) => f.Value.Vector.ToArray();

    [Test, Description("The pool is the file: one founder allele per soldier, in file order, with the origin label, the file's weights, all passing the gene's checks")]
    public void PoolEqualsTheFile()
    {
        int n = VectorLength();
        string file = WriteArmy("pool", 5, n);
        var gene = GeneOf(ArmyWorld(file, "late"));
        Assert.AreEqual(5, gene.FounderPool.Count);
        Assert.IsTrue(gene.FounderPool.All(f => f.Origin == "late"));
        for (int k = 0; k < 5; k++)
        {
            var expected = Enumerable.Range(0, n).Select(i => (float)Math.Sin(k * 37 + i) * 0.5f).ToArray();
            Assert.AreEqual(expected, Weights(gene.FounderPool[k]), $"soldier {k} in file order");
            Assert.IsNull(gene.Check(gene.FounderPool[k].Value));
        }
    }

    [Test, Description("An empty file is the plain neural gene: the standard founder pool, origin founder, whatever the label")]
    public void EmptyFileIsTheStandardPool()
    {
        var army = GeneOf(ArmyWorld("", "late"));
        var plain = ((NeuralGenomeGene)GeneOf(ArmyWorld("", "founder")));
        Assert.AreEqual(8, army.FounderPool.Count);
        Assert.IsTrue(army.FounderPool.All(f => f.Origin == "founder"));
        Assert.AreEqual(plain.FounderPool.Select(f => f.Value.Canonical()).ToArray(), army.FounderPool.Select(f => f.Value.Canonical()).ToArray());
    }

    [Test, Description("A soldier whose network does not have the layout's length makes the pool throw, naming the file")]
    public void WrongLengthThrows()
    {
        int n = VectorLength();
        string file = WriteArmy("wrong", 3, n + 1);
        var gene = GeneOf(ArmyWorld("", "late", population: 0));
        gene.Configure(file, "late");
        var e = Assert.Throws<InvalidOperationException>(() => { var _ = gene.FounderPool; });
        StringAssert.Contains(file, e.Message);
    }

    [Test, Description("The same file and seed give the same founders in the same order; another seed draws others")]
    public void SameFileAndSeedGiveTheSameFounders()
    {
        string file = WriteArmy("seed", 12, VectorLength());
        string[] Founders(int seed)
        {
            var w = ArmyWorld(file, "late", seed, 10);
            var gene = GeneOf(w);
            return w.FindSpecies("prey").Animals.Select(a => a.Genome[gene.Locus].Value.Canonical()).ToArray();
        }
        Assert.AreEqual(Founders(7), Founders(7));
        Assert.AreNotEqual(Founders(7), Founders(8));
    }

    [Test, Description("Founders drawn from an army carry the army's origin and are its networks")]
    public void FoundersComeFromTheArmy()
    {
        string file = WriteArmy("origin", 4, VectorLength());
        var w = ArmyWorld(file, "early", 5, 10);
        var gene = GeneOf(w);
        var inFile = gene.FounderPool.Select(f => f.Value.Canonical()).ToHashSet();
        foreach (var a in w.FindSpecies("prey").Animals)
        {
            Assert.IsTrue(inFile.Contains(a.Genome[gene.Locus].Value.Canonical()), "founder is a soldier of the file");
            Assert.AreEqual("early", a.Genome[gene.Locus].Origin);
        }
    }

    [Test, Description("Gene conformance (as the neural gene's): id, vector kind, read by the brain, a summary line, checks")]
    public void GeneConformance()
    {
        var w = ArmyWorld(WriteArmy("conf", 4, VectorLength()), "late");
        var gene = GeneOf(w);
        Assert.AreEqual("prey.brain", gene.LocusId);
        Assert.AreEqual(AlleleKind.Vector, gene.Kind);
        Assert.IsTrue(gene.ReadByBrain);
        Assert.IsNotNull(gene.Check(AlleleValue.OfVector(new float[3])), "wrong length");
        var bad = Weights(gene.FounderPool[0]);
        bad[0] = float.NaN;
        Assert.IsNotNull(gene.Check(AlleleValue.OfVector(bad)), "NaN");
    }

    [Test, Description("The gene draws no random number: no UnityEngine.Random and no random stream in its code")]
    public void NoRandomness()
    {
        string code = SourceScan.Code(Path.Combine(Application.dataPath, "Student/Tournament/ArmyGenomeGene.cs"));
        Assert.IsFalse(Regex.IsMatch(code, @"\bRandom\b|RandomStream|\.Range\("), "ArmyGenomeGene must not draw random numbers");
    }
}
