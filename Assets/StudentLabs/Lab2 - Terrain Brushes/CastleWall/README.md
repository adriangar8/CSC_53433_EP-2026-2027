# Fractal castle wall brush

Drag a line on the terrain: on release it becomes a low-poly castle wall with parapets, merlons, towers,
gatehouses and earthworks. All sizes are in metres; the result depends only on the stroke, the settings and the seed.

## Use

1. Select the Terrain (the object with `CustomTerrain`), **Add Component > Castle Wall Brush**.
2. Set **Water Level** to the river's height (the `TerrainGround` value; the default -1 means no water)
   and **Gate Target** to the point the gates should face (default 96, 96: the middle of a 192 m map).
3. Play, press **Use** in the brush inspector, drag on the terrain and release.
   End within `closeDistance` (6 m) of the start to close a town.

| Input | Effect |
|---|---|
| drag | draw a wall (green preview = closed, yellow = open, red = gates) |
| Shift + drag over a wall | deform it further under the brush (radius = `brush_radius`, in metres) |
| Ctrl + drag over a wall | straighten it again |
| G (while drawing, or pointing at a wall) | add a gate |
| Shift + G | remove the nearest gate (a closed town keeps one) |
| R | new fractal seed (wall under the cursor, else the last one) |
| [ and ] | less / more fractal amplitude |
| Z | undo the last wall of this Play session (mesh, assets, terrain, trees) |

**Persistence.** Each wall is saved as a mesh and a prefab in `Assets/Student/Generated/CastleWalls`; terrain
changes are written to the TerrainData asset. When Play mode ends the new walls are placed under a
"Castle Walls" object: **save the scene** to keep them. If they are missing, select the prefabs and use
**Medieval Times > Castle Walls > Place selected wall prefabs**. In edit mode, a wall's inspector can rebuild it
with new settings or delete it and restore the terrain. Do not duplicate a wall object: both copies would share one mesh.

**Look.** Five flat Standard materials (stone, shaded stone, walkway, roof, wood) are created from the colours in
`style`; set the roof colour per kingdom, or assign your own materials. Optional tower and gate prefabs replace
the generated towers and gatehouses.

## Formulas

**Line.** Douglas-Peucker with tolerance ε; short edges, reversals (> 150°) and self-crossings are removed;
closed loops are made counter-clockwise, so the outward normal of direction t is n = (t_z, -t_x).

**Bastions** (optional, edges ≥ `bastionMinEdge`, 1 or 2 iterations). Koch: the middle third becomes a triangle of
height h = size · (√3/6) · L. Square: a rectangle of depth h = size · L/6.

**Midpoint displacement.** Over K = min(`depth`, floor(log2(L / minSegment))) levels, each midpoint moves by

    m' = (p + q)/2 + n · ξ · A(x) · w_k,   |ξ| in [0.35, 1] with random sign (System.Random, seeded per edge)
    w_k = g^k / (g^0 + ... + g^(K-1)),     g = 2^(-H),  H = 1 - roughness

Since the weights sum to 1, the line never strays more than the amplitude A from the edge. Each offset is also
capped at 0.35 of its sub-segment.

**Fractional Brownian motion** (the other mode): offset(s) = A(x) · taper(s) · clamp(1.8 · fbm(2s/λ), -1, 1),
fbm(u) = Σ g^k noise(2^k u) / Σ g^k, with the wall's own hashed value noise; the taper is 0 at the edge ends.

**Painted amplitude.** A(x) = clamp(A0 + Σ δ_i · (1 + cos(π |x - c_i| / R_i)) / 2, 0, 30).

**Guard.** Where the deformed wall would cross itself, come closer than its width, turn more than 150° or enter a
gate passage, that edge's deformation is scaled by 0.6 repeatedly (down to the drawn line).

**Earthworks.** Foundation: h = h0 + k · S(d) · (h_line - h0), S = 1 for d ≤ F, smoothly 0 at F + B, where h_line is
the ground along the wall averaged over ±4 m (level through each gate). Moat (outside) and rampart (inside) use

    c(v) = 1 (|v| ≤ b);  (1 + cos(π(|v| - b)/w)) / 2 (b < |v| < b + w);  0 beyond
    steepest slope = atan(π · height / (2w))          defaults: moat 30°, rampart 29° (walkable limit 35°)

They fade to 0 in front of each gate (causeway). Nothing under water is changed, and nothing is dug below it.

**Walls on slopes.** Panel tops are quantised to `stepHeight` (0 = follow the ground); feet go `footing` below the
lowest ground. Weathering displaces each vertex by 3D fbm; `damage` lowers tops and breaks merlons.

## Gates and the simulation

The simulation keeps only the largest walkable region on a 1 m grid. Closed loops always get a gate (clear width
≥ 4 m, default 5); if no gatehouse fits, a plain breach is cut, and extra gates that do not fit are skipped with a
warning. After each build the brush runs the same 1 m flood fill and reports how much of the inside is reachable.

Walls do **not** block agents by themselves. A later step can use `CastleWallStructure`:

```csharp
bool Blocks(Vector3 worldPosition, float radius);                 // one wall; gates are open
static bool BlocksAny(IReadOnlyList<CastleWallStructure> walls, Vector3 p, float radius);
IReadOnlyList<WallGate> Gates; Vector3 GatePosition(int i);       // gate data
Vector3[] Centreline(); WallFootprint Footprint;                  // wall data
```

Scripts can also build walls without the mouse: `WallStroke.Process` → `WallBlueprint.From` →
`CastleWallFactory.Create(..., new WallTerrainDataGrid(data, origin), data, saveAssets)`, then
`CastleWallAssets.Save(wall)` in the editor.

## Code and tests

`Wall*.cs` hold the maths and mesh building (no scene or asset access); `CastleWall*.cs` are the Unity side.
Tests: **Medieval Times > Castle Walls > Run self test**, or batch mode
`-batchmode -executeMethod CastleWallSelfTest.Run` (exit code 0 or 1).

Limits: `Blocks` ignores height and object scale; the outer point of a very sharp mitred corner can stick out
slightly beyond the blocking shape when towers are off.
