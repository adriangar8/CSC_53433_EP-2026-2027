using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// The Kingdoms terrain: EvoSim's <see cref="TerrainGround"/> (slopes, water, trees) plus the castle walls, which
/// soldiers can no longer walk through. Gates stay open.
/// </summary>
/// <remarks>
/// <para>The walls are stored as their footprints in world space (segments with a half width, and discs for the towers),
/// copied from the castle wall brush's <c>CastleWallStructure</c> by the scenery builder, so this runtime code needs
/// nothing from the brush. At start-up every cell of the walkability grid within <c>halfWidth + agentRadius</c> of a
/// segment, or inside a tower disc grown by <c>agentRadius</c>, is marked blocked. EvoSim's locomotion slides along
/// unwalkable cells (Ground.SlideTo) and the act phase never leaves an animal on one, so soldiers walk round walls and
/// through gates.</para>
/// <para><see cref="IsTerrainWalkable"/> ignores the walls: the <see cref="KingdomBoard"/> lays out its castles and gardens
/// with it, so adding walls never moves the board.</para>
/// <para><b>In a scene.</b> On the World's <c>Ground</c> object, in place of TerrainGround (the scenery builder,
/// Tools ▸ Kingdoms ▸ Build Scenery, does it).</para>
/// </remarks>
public class KingdomTerrainGround : TerrainGround
{
    [Header("Walls")]
    [SerializeField, Tooltip("Wall segments in world space: (x1, z1, x2, z2).")]
    List<Vector4> wallSegments = new List<Vector4>();
    [SerializeField, Tooltip("Towers in world space: (x, z, radius).")]
    List<Vector3> wallDiscs = new List<Vector3>();
    [SerializeField, Min(0f), Tooltip("Half the thickness of a wall, in meters.")]
    float wallHalfWidth = 0.75f;
    [SerializeField, Min(0f), Tooltip("A soldier's radius, in meters: how close to a wall its centre may go.")]
    float agentRadius = 0.4f;

    bool[] blocked;

    /// <summary>How many walkability cells the walls block (for the logs and the checks).</summary>
    public int BlockedCells { get; private set; }

    /// <summary>Replaces the walls (world-space footprints). Call Initialize afterwards to apply them.</summary>
    public void SetWalls(IEnumerable<Vector4> segments, IEnumerable<Vector3> discs, float halfWidth)
    {
        wallSegments = new List<Vector4>(segments);
        wallDiscs = new List<Vector3>(discs);
        wallHalfWidth = halfWidth;
    }

    /// <summary>The terrain's walkability, then the cells under walls and towers marked blocked.</summary>
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        var grid = Grid;
        blocked = grid != null ? new bool[grid.Count] : null;
        BlockedCells = 0;
        if (grid == null) return;
        float reach = wallHalfWidth + agentRadius;
        foreach (var s in wallSegments) Mark(grid, new Vector2(s.x, s.y), new Vector2(s.z, s.w), reach);
        foreach (var d in wallDiscs) Mark(grid, new Vector2(d.x, d.y), new Vector2(d.x, d.y), d.z + agentRadius);
    }

    /// <summary>Marks every cell whose centre lies within <paramref name="reach"/> of the segment ab.</summary>
    void Mark(CellGrid grid, Vector2 a, Vector2 b, float reach)
    {
        int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - grid.X0) / grid.CellSize);
        int x1 = Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - grid.X0) / grid.CellSize);
        int z0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - grid.Z0) / grid.CellSize);
        int z1 = Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - grid.Z0) / grid.CellSize);
        var ab = b - a;
        float len2 = Mathf.Max(ab.sqrMagnitude, 1e-8f);
        for (int z = Mathf.Max(0, z0); z <= Mathf.Min(grid.Height - 1, z1); z++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(grid.Width - 1, x1); x++)
            {
                int c = grid.Index(x, z);
                if (blocked[c]) continue;
                var centre = grid.Center(c);
                var p = new Vector2(centre.x, centre.z);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                if ((a + ab * t - p).sqrMagnitude <= reach * reach) { blocked[c] = true; BlockedCells++; }
            }
    }

    /// <summary>Walkable terrain and not under a wall or a tower.</summary>
    /// <inheritdoc/>
    public override bool IsWalkable(Vector3 p)
    {
        if (!base.IsWalkable(p)) return false;
        if (blocked == null) return true;
        int c = Grid.CellOf(p);
        return c < 0 || !blocked[c];
    }

    /// <summary>The terrain's walkability without the walls (the board's layout uses it).</summary>
    public bool IsTerrainWalkable(Vector3 p) => base.IsWalkable(p);
}
