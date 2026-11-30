using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// The food of the Kingdoms board: grass grows only in the board's gardens (3 × 3 cells by default), never elsewhere.
/// Inside a garden, each empty cell regrows at random, so tiles appear and disappear within the square.
/// </summary>
/// <remarks>
/// <para>Replaces the Lab 1 food layer's uniform regrowth (<see cref="FoodGrid"/>) while keeping everything else: the
/// layer's name (<c>Grass</c>, which diets and the Food sense use), its <see cref="Edible"/>, the ground view, the
/// nearest-item search. Any soldier may eat in any garden: raiding the enemy's farms is allowed.</para>
/// <para>Random numbers: the first items come from the stream "world/&lt;name&gt;/gardens" (world seed, like the base
/// layer's map); regrowth uses the stream the environment phase gives the layer, as the base does.</para>
/// <para><b>In a scene.</b> On the World's <c>Environment/Grass</c> object, in place of the FoodGrid
/// (Tools ▸ Kingdoms ▸ Apply Board does it). It needs a <see cref="KingdomBoard"/> in the World.</para>
/// </remarks>
public class KingdomGardens : FoodGrid
{
    [SerializeField, Range(0f, 1f), Tooltip("Share of garden cells holding grass at the start.")]
    float initialFill = 0.5f;
    [SerializeField, Range(0f, 1f), Tooltip("Probability per empty garden cell per tick of growing grass (Lab 1 meadows: 0.0015).")]
    float gardenRegrowP = 0.06f;

    readonly List<int> gardenCells = new List<int>();            // cells of the food grid inside a garden, in index order
    readonly List<Vector3> gardenCentres = new List<Vector3>();  // the same cells' centres

    /// <summary>How many cells may grow grass (every cell of every garden).</summary>
    public int GardenCells => gardenCells.Count;

    /// <summary>
    /// Lets the base pick its eligible cells, empties the layer, then fills <c>initialFill</c> of the garden cells.
    /// </summary>
    /// <inheritdoc/>
    public override void Begin()
    {
        base.Begin();
        Clear();
        gardenCells.Clear();
        gardenCentres.Clear();
        var board = World.Service<KingdomBoard>();
        if (board == null) { Debug.LogWarning("KingdomGardens: no KingdomBoard under the World, so no food.", this); return; }

        var seen = new HashSet<int>();
        foreach (var (r, _) in board.Gardens)
            for (int z = r.yMin; z < r.yMax; z++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    var p = new Vector3(x + 0.5f, 0f, z + 0.5f);
                    int c = Grid.CellOf(p);
                    if (c >= 0 && seen.Add(c)) gardenCells.Add(c);
                }
        gardenCells.Sort();
        foreach (int c in gardenCells) gardenCentres.Add(Grid.Center(c));

        var rng = World.Random.Get("world/" + ServiceName + "/gardens");
        foreach (var p in gardenCentres)
            if (rng.NextDouble() < initialFill) SetItem(p, true);
    }

    /// <summary>Each empty garden cell grows grass with probability <c>gardenRegrowP</c> × <see cref="FoodGrid.RegrowFactor"/>.</summary>
    /// <remarks>One draw per empty garden cell, in cell order; the rest of the ground never grows anything.</remarks>
    /// <inheritdoc/>
    public override void Regrow(RandomStream rng)
    {
        double p = gardenRegrowP * RegrowFactor;
        if (p <= 0) return;
        for (int i = 0; i < gardenCells.Count; i++)
        {
            if (HasItem(gardenCells[i])) continue;
            if (rng.NextDouble() < p) SetItem(gardenCentres[i], true);
        }
    }
}
