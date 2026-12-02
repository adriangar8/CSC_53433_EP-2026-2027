# Ancient road brush

A terrain-aware brush: drag a stroke on the terrain, release, and an old cart road appears. It follows easy
ground, cuts and fills within a maximum grade, stops at the river and records a bridge site, paints stones,
dirt and verges, clears trees and grass, and saves its centreline for the rest of the game.

## Use it in Unity

1. Select the Terrain object of a scene that has `CustomTerrain` (`00 - Scenes/Scene - 1`), then
   Add Component > **Ancient Road Brush**.
2. Set **Water Level** to the world height of the river surface (or assign **Water Surface**). Use the same
   value as `TerrainGround`'s water level.
3. Check the three texture layer indices. Defaults fit the course terrain: stone 2 (Granite), dirt 3 (Sand),
   verge 0 (mud and rock). `-1` skips a role; a missing index falls back to another one.
4. Press Play, press **Use**, drag with the left mouse button and release. `Esc` cancels a stroke, `Z` (or the
   inspector button) undoes the last road. A summary appears on screen and in the Console.
5. Start or end a stroke within 3 m of a road to join it. Draw a river crossing as one stroke from bank to bank.

Good to know:

- Terrain edits made in Play mode stay in the TerrainData asset. Undo history lasts only for the Play session;
  back up (or commit) the TerrainData before painting a final map.
- Roads are saved in `<TerrainData name> AncientRoads.asset`, next to the TerrainData. If you revert the terrain
  by other means, press **Clear saved road records**.
- Ditches and cuttings need ground above height 0: raise a flat terrain a few metres first.
- Cobble relief needs a fine heightmap (about 2 to 3 samples per stone). For a 192 m map use a heightmap
  resolution of 513 (stones faint in relief) or 1025 (clear), and an alphamap of 512 or 1024.
- `CustomTerrain` clears detail layer 0 (grass) each time Play starts.
- `Tools > Ancient Road > Self Test` runs the checks on a temporary terrain.

## Reading the roads from code

```csharp
public AncientRoadNetwork roads;                       // assign the asset

foreach (var road in roads.Roads)                      // road.points: world positions, y = road surface
    ;                                                  // road.halfWidths: carriageway half width per point
foreach (var site in roads.BridgeSites)                // site.start, site.end, site.width, site.waterLevel
    ;                                                  // site.Centre, site.Direction, site.complete
if (roads.TryFindNearest(position, out var hit))       // hit.point, hit.direction, hit.distance, hit.road
    ;
bool onRoad = roads.IsOnRoad(position, 0.5f);
```

Nothing is built under a bridge: until a bridge object exists, agents cannot cross the water.

## Formulas

Lengths in metres. All noise is the brush's own, seeded by **Seed** (`System.Random` shuffles the tables), and is
a function of world position, so results repeat exactly and do not depend on resolution.

### 1. Path (`AncientRoadSpline`, `AncientRoadRouter`)

- The stroke is resampled every 1 m, averaged (removes hand jitter) and reduced to control points.
- **Routing**: each control point may move sideways by `o_i`, |o_i| <= Route Corridor. Dynamic programming
  minimises the sum over segments of
  `length + 3 (grade/G)^2 + 0.375 (crossSlope/G)^2 + 8 waterLength + 6 (change of o / spacing)^2 + 0.6 (o/corridor)^2`
  (the squared terms are per metre).
  The terms mean: be short, avoid climbing, avoid hillsides, cross water where it is narrow, stay smooth, stay
  near the stroke.
- **Centripetal Catmull-Rom** spline (knot spacing `|P(i+1) - P(i)|^0.5`: no cusps or loops).
- Bends tighter than Min Radius are relaxed: `p <- p/2 + (p_prev + p_next)/4`.
- **Meander**: `p += n * A * taper(s) * noise(p / wavelength)`.

### 2. Longitudinal profile (`AncientRoadProfile`)

Ground height `g(s)` along the road, maximum grade `G`.

| Step | Formula | Effect |
|---|---|---|
| Smooth | `g_s = g * N(0, sigma)` | removes bumps shorter than sigma |
| Cut envelope | `U(s) = min_t [ g_s(t) + G abs(s-t) ]` | highest road of grade <= G that only digs |
| Fill envelope | `L(s) = max_t [ g_s(t) - G abs(s-t) ]` | lowest road of grade <= G that only piles |
| Blend | `z = b U + (1-b) L` | grade still <= G for any b in [0,1] |
| Balance | `b = F / (C + F)`, `C = sum(g_s-U)`, `F = sum(L-g_s)` | earth removed = earth added (along the centreline) |
| Pins | `max_k [p_k - G abs(s-s_k)] <= z <= min_k [p_k + G abs(s-s_k)]` | junction, bridge and end heights, grade kept |

If a cutting or embankment would exceed **Max Earthwork**, `G` is raised in steps (at most tan 25 deg) and a
warning is shown. Where the centreline is below the water level, a straight deck at least **Deck Clearance** above
the water spans from bank to bank (abutments **Abutment Setback** back from the water).

### 3. Cross-section (`AncientRoadCrossSection`)

`u` = signed distance from the centreline, `w` = half width on that side, `F = w + s + d` formation half width.

| Part | Height relative to the edge level `z` | Purpose |
|---|---|---|
| Crown, `abs(u) <= w` | `c (1 - (u/w)^2)` | camber sheds water |
| Shoulder (width s) | `-m (abs(u) - w)` | verge falling away |
| Ditch (width d) | `-m s - D (1 - cos(2 pi t))/2`, `t` in [0,1] | drainage; `D <= d tan(theta)/pi` keeps it walkable |
| Wheel ruts | `-R [ exp(-(u-o-g/2)^2 / 2 sig^2) + exp(-(u-o+g/2)^2 / 2 sig^2) ]` | Gaussian troughs one axle `g` apart, wandering by `o` |

Ditches fade out on embankments and near bridges.

**Resolution prefilter**: a feature of width `a`, depth `A` on a grid of spacing `h` becomes
`a' = sqrt(a^2 + (k h)^2)`, `A' = A a / a'` (same cross-section area, no aliasing).

**Banks** outside the formation, `k = tan(batter angle)`, `d` = distance beyond the formation edge:

`height = clamp( g, max_road [z_edge - k d], min_road [z_edge + k d] )`

with rounded corners. The ground is changed only as far as needed, banks are no steeper than `k`, and taking the
maximum and minimum over the whole road keeps them continuous on the inside of bends. A bank that cannot meet
very steep ground within **Max Batter Width** is faded out and reported.

A final relaxation (like thermal erosion, on the road and its rim only) moves material between neighbouring
samples until no step exceeds `tan(Max Surface Slope)`; the simulation blocks ground above 35 deg. Ground below
the water level is never changed, and dry ground is never lowered below water level + **Dry Margin**.

### 4. Ancient irregularity (`AncientRoadSurface`, `AncientRoadNoise`)

| Term | Formula | Effect |
|---|---|---|
| Width | `w = W/2 (1 + v noise(p/l_w)) + e noise(p/l_e)` | uneven width, ragged independent edges |
| Roughness | `a sum_o 2^-o noise(2^o p / l)` | lumpy surface; octaves finer than the grid are dropped |
| Potholes | random per square cell: `-D (1 - (r/R)^2)^2` | smooth-rimmed holes |
| Stones | Worley noise: one stone per cell, joint where `(F2 - F1) size/2` is small | irregular cobbles / flagstones |
| Missing paving | stone present if `0.6 patchNoise + 0.4 random < Paving` | worn patches of dirt |
| Stone relief | `h ((1-joint)(0.7 + 0.6 random) - 0.5)` | faded out below about 2 samples per stone |

### 5. Paint (`AncientRoadPainter`)

Carriageway: `stone = (1 - joint) * present * (1 - rutWear * rut(u))`, the rest dirt. Shoulders and ditches:
verge with a noisy fringe. `new = old (1 - coverage) + road weights`, renormalised to sum 1.

## Files

| File | Content |
|---|---|
| `AncientRoadBrush.cs` | the MonoBehaviour: stroke, build, undo, saving |
| `AncientRoadTerrainEdit.cs` | writes a road to the terrain (heights, textures, trees, grass) and reverts it |
| `AncientRoadNetwork.cs`, `AncientRoadRecords.cs` | saved roads, bridge sites, queries |
| `AncientRoadPlan.cs`, `Spline`, `Router`, `Profile` | stroke to 3D centreline |
| `AncientRoadStamp.cs`, `CrossSection`, `Field`, `Surface`, `Noise`, `Grid` | heightfield maths |
| `AncientRoadPainter.cs`, `AncientRoadSettings.cs` | texture weights, all parameters |
| `Editor/` | inspector and self-test |
