using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// The food of the Kingdoms board: grass grows only in the board's gardens (3 × 3 cells by default), never elsewhere.
/// Inside a garden, each empty cell regrows at random, so tiles appear and disappear within the square; with
/// <see cref="Cycles"/> set, the eaten cells of a garden grow back together on a timer instead.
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

    [System.Serializable]
    public struct CropCycle
    {
        public string crop;
        [Min(1)] public int everyTicks;
        [Min(1)] public int growTicks;
    }

    [SerializeField, Tooltip("Timed regrowth, one entry per crop, gardens of a kingdom taking them in turn. Empty = random regrowth.")]
    CropCycle[] cycles;

    readonly List<(int kind, List<int> cells)> farms = new List<(int, List<int>)>();
    int[] growStart;                                             // per cell of the grid: the tick it began to grow, or -1

    /// <summary>The timed regrowth of each crop; null or empty for random regrowth.</summary>
    public CropCycle[] Cycles { get => cycles; set => cycles = value; }

    /// <summary>True when eaten food grows back on the farms' cycles instead of at random.</summary>
    public bool Timed => cycles != null && cycles.Length > 0;

    /// <summary>How far a cell's food has grown back, 0 to 1; -1 when it is not growing.</summary>
    public float Growth(int cell) => growStart == null || growStart[cell] < 0 || !Timed || HasItem(cell) ? -1f
        : Mathf.Clamp01((World.Tick - growStart[cell]) / (float)growTicks[cell]);

    int[] growTicks;                                             // per cell: how long its farm's crop takes to grow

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
        farms.Clear();
        growStart = new int[Grid.Count];
        growTicks = new int[Grid.Count];
        for (int i = 0; i < growStart.Length; i++) growStart[i] = -1;
        var board = World.Service<KingdomBoard>();
        if (board == null) { Debug.LogWarning("KingdomGardens: no KingdomBoard under the World, so no food.", this); return; }

        var seen = new HashSet<int>();
        var perOwner = new Dictionary<string, int>();
        foreach (var (r, owner) in board.Gardens)
        {
            perOwner.TryGetValue(owner, out int index);
            perOwner[owner] = index + 1;
            int kind = Timed ? index % cycles.Length : 0;
            var farm = new List<int>();
            farms.Add((kind, farm));
            for (int z = r.yMin; z < r.yMax; z++)
                for (int x = r.xMin; x < r.xMax; x++)
                {
                    var p = new Vector3(x + 0.5f, 0f, z + 0.5f);
                    int c = Grid.CellOf(p);
                    if (c >= 0 && seen.Add(c)) { gardenCells.Add(c); farm.Add(c); }
                }
        }
        gardenCells.Sort();
        foreach (int c in gardenCells) gardenCentres.Add(Grid.Center(c));

        if (Timed)                                               // the farms start full
        {
            foreach (var p in gardenCentres) SetItem(p, true);
            return;
        }
        var rng = World.Random.Get("world/" + ServiceName + "/gardens");
        foreach (var p in gardenCentres)
            if (rng.NextDouble() < initialFill) SetItem(p, true);
    }

    /// <summary>Each empty garden cell grows grass with probability <c>gardenRegrowP</c> × <see cref="FoodGrid.RegrowFactor"/>.</summary>
    /// <remarks>One draw per empty garden cell, in cell order; the rest of the ground never grows anything.</remarks>
    /// <inheritdoc/>
    public override void Regrow(RandomStream rng)
    {
        if (Timed) { GrowOnCycles(); return; }
        double p = gardenRegrowP * RegrowFactor;
        if (p <= 0) return;
        for (int i = 0; i < gardenCells.Count; i++)
        {
            if (HasItem(gardenCells[i])) continue;
            if (rng.NextDouble() < p) SetItem(gardenCentres[i], true);
        }
    }

    /// <summary>
    /// Every <c>everyTicks</c>, all the eaten cells of a farm start to grow together; <c>growTicks</c> later they hold food
    /// again. A cell eaten while its farm is growing waits for the next cycle. No random numbers.
    /// </summary>
    void GrowOnCycles()
    {
        int tick = World.Tick;
        foreach (var (kind, cells) in farms)
        {
            var cycle = cycles[kind];
            bool starts = tick > 0 && tick % Mathf.Max(1, cycle.everyTicks) == 0 && RegrowFactor > 0f;
            foreach (int c in cells)
            {
                if (HasItem(c)) { growStart[c] = -1; continue; }
                if (growStart[c] < 0)
                {
                    if (starts) { growStart[c] = tick; growTicks[c] = Mathf.Max(1, cycle.growTicks); }
                }
                else if (tick - growStart[c] >= growTicks[c]) { SetItem(Grid.Center(c), true); growStart[c] = -1; }
            }
        }
    }
}
