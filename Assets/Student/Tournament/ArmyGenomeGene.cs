using System;
using System.Collections.Generic;
using System.IO;
using EvoSim;
using EvoSim.Neuro;
using UnityEngine;

/// <summary>
/// A neural genome whose founder pool is an army exported from a run (tournament building block, T5): one founder allele per
/// soldier of the file, in file order, each tagged with <see cref="originLabel"/>.
/// </summary>
/// <remarks>
/// <para><b>File.</b> Written by <c>Tools/Evolution/export_army.py</c>: <c>{"source", "species", "tick", "mean_gen",
/// "soldiers": [{"id", "gen", "values": [...]}]}</c>. <c>armyFile</c> is relative to the project root. Empty: the plain
/// neural gene, i.e. the standard founder pool.</para>
/// <para><b>Pool.</b> The pool is the file: same soldiers, same order, same origin label (so <c>alleles.jsonl</c> shows
/// e.g. <c>late</c> for every founder allele). The world draws founders from it with replacement
/// (<see cref="World.FounderGenome"/>), so an army of N soldiers is a sample of the file, not the file itself.</para>
/// <para><b>Randomness.</b> None: no random stream and no <c>UnityEngine.Random</c>. A network whose length is not the
/// species' layout length throws, as <see cref="GardenNeuralGenomeGene"/> does.</para>
/// </remarks>
public class ArmyGenomeGene : NeuralGenomeGene
{
    [SerializeField, Tooltip("Army file written by export_army.py, relative to the project root. Empty: the standard founder pool.")]
    string armyFile = "";
    [SerializeField, Tooltip("Origin label of every founder allele of the army (e.g. late, early, founder).")]
    string originLabel = "army";

    List<FounderAllele> army;

    /// <summary>What the last build did: file, soldiers, source army.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>Sets the file and the label from code (tests); the pool is rebuilt on next use.</summary>
    /// <param name="file">Army file, relative to the project root; empty: the standard pool.</param>
    /// <param name="label">Origin label of the founder alleles.</param>
    public void Configure(string file, string label)
    {
        armyFile = file;
        originLabel = label;
        army = null;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        army = null;
    }

    /// <inheritdoc/>
    public override IReadOnlyList<FounderAllele> FounderPool => string.IsNullOrEmpty(armyFile) ? base.FounderPool : army ??= Build();

    [Serializable] class Soldier { public int id; public int gen; public float[] values; }
    [Serializable] class ArmyData { public string source; public string species; public int tick; public float mean_gen; public Soldier[] soldiers; }

    List<FounderAllele> Build()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", armyFile));
        var data = JsonUtility.FromJson<ArmyData>(File.ReadAllText(path));
        if (data?.soldiers == null || data.soldiers.Length == 0) throw new InvalidOperationException($"{armyFile}: no soldiers");
        string origin = string.IsNullOrEmpty(originLabel) ? "army" : originLabel;
        var pool = new List<FounderAllele>(data.soldiers.Length);
        foreach (var s in data.soldiers)
        {
            if (s.values == null || s.values.Length != Layout.VectorLength)
                throw new InvalidOperationException($"{armyFile}: soldier {s.id} has {s.values?.Length ?? 0} weights, the layout needs {Layout.VectorLength}");
            var value = AlleleValue.OfVector(s.values);
            string problem = Check(value);
            if (problem != null) throw new InvalidOperationException($"{armyFile}: soldier {s.id}: {problem}");
            pool.Add(new FounderAllele(value, origin));
        }
        Summary = $"army of {Species.Id}: {pool.Count} soldiers from {armyFile} ({data.source}, {data.species} at tick {data.tick}), origin {origin}";
        Debug.Log("ArmyGenomeGene: " + Summary);
        return pool;
    }
}
