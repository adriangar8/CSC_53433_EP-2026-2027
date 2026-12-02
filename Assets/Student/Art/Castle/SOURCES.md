# Castle, fortification and crossing assets

Collected 2026-11-30. All packs are CC0. Nothing here has been imported or tested in Unity yet.

## Which to use for what

| Need | First choice (matches the Quaternius knight) | Alternative or addition |
|---|---|---|
| Straight wall | RTS `Wall_SecondAge`, `WallTowers_SecondAge`; Modular Castle parts `Cube.005`, `Cube.039`, `TallWallBricks.002` | Kenney `wall`, `wall-half`, `wall-narrow` |
| Corner | A tower at the junction (RTS or Modular Castle) | Kenney `wall-corner`, `wall-corner-slant`, `wall-corner-half-tower`, `wall-narrow-corner` |
| Wall end | A tower | Kenney `wall-half`, `wall-half-modular`, `wall-stud`, `wall-pillar` |
| Battlements | Built into the Quaternius walls and towers | Kenney `tower-square-top`, `tower-hexagon-top`, `tower-top` |
| Square towers | Modular Castle `LargeSimpleTower.002`, `Cube.043`, `Cube.044` (roofed), `Cube.025`, `Cube.041`, `Cube.042` (open); RTS `WatchTower_SecondAge_Level1..3` | Kenney `tower-square*` stackable base, mid, top and roof pieces |
| Round towers | Modular Castle `Cylinder` (cone roof), `Cylinder.001`, `Cylinder.002`, `Tower.002` | Kenney `tower-base` + `tower-top` (round), `tower-hexagon-*` (with roofs) |
| Gatehouse and portcullis | RTS `WallTowers_DoorClosed_SecondAge` (closed grille), `WallTowers_Door_SecondAge` (open); Modular Castle `Cube.037` (gatehouse block), `TallWallEntrance.002`, `WallEntranceBricks.002`, `Cube.045` | Kenney `metal-gate` (separate portcullis), `gate`, `door`, `wall-doorway`, `wall-narrow-gate` |
| Drawbridge | `Quaternius_PolyPizzaProps/Bridge.002` (deck, arch and chains) | Kenney `bridge-draw` (deck only, pivot at one end) |
| Keep / main castle | RTS `Wonder_SecondAge_Level1..3`; `WonderWalls_SecondAge` is the curtain wall layout without the keep | Stack Kenney tower pieces |
| Stairs | - | Kenney `stairs-stone`, `stairs-stone-square`, `wall-narrow-stairs`, `wall-narrow-stairs-rail` |
| Flags and banners | `Flag`, `Banner.002`, `Banner`, `Banner_wall`, `Flag_Wall2` | Kenney `flag*` |
| Siege equipment | none found | Kenney `siege-ballista`, `-catapult`, `-ram`, `-tower`, `-trebuchet`, each with a `-demolished` version |
| Wooden bridge | `Bridge_Small` (arched footbridge); RTS `Dock_FirstAge` (plank deck on posts, can be chained) | Kenney Nature `bridge_wood*`, `bridge_*_wood*`; `wall-narrow-wood` is a wall with a wooden platform, not a bridge |
| Stone bridge | none found | Kenney Nature `bridge_stone*`, `bridge_side_stone*`, `bridge_center_stone*`; Kenney Castle `bridge-straight`, `bridge-straight-pillar` |
| Wooden palisade (extra) | RTS `*_FirstAge*` walls, gates and watch towers | - |

The Quaternius pieces and the Kenney pieces differ visibly in shape language and palette. Build each castle from one family; use Kenney for what Quaternius lacks (siege, stairs, stone bridge).

## Scale

Sizes are metres at Unity's default FBX import, computed by reading vertices, node transforms and `UnitScaleFactor` from the files with a script (not measured in Unity). The soldier prefabs in `Assets/Student/Soldiers` have a body about 1 unit tall. The "suggested scale" column is a starting guess, not tested.

| Pack | Typical size at import (X x Y x Z) | Suggested scale |
|---|---|---|
| Ultimate Fantasy RTS | `Wall_SecondAge` 1.56 x 0.45 x 0.25; `WallTowers_SecondAge` 1.98 x 0.74 x 0.33; keep Level3 2.13 x 1.35 x 1.96 (miniature, RTS scale) | about x6 |
| Modular Castle Kit | wall part 1.52 x 2.35 x 0.42 (tall) or 1.54 x 1.55 x 0.56 (short); towers 1.8 to 5.4 tall | about x1.5 |
| Poly Pizza props | `Flag` 4.06 tall; `Banner` 3.80; `Banner_wall` 2.85 (hangs below its origin); `Flag_Wall2` 2.35 (hangs below); `Banner.002` 0.66; `Bridge.002` 0.88 x 1.19 x 0.91; `Bridge_Small` 6.94 x 2.62 x 2.64 | per model |
| Kenney Castle Kit | 1-unit grid: `wall` 1.00 x 1.31 x 1.00; `bridge-draw` 1.00 x 0.10 x 0.83; siege engines about 1.6 to 2.7 | about x3 |
| Kenney Nature bridges | 1-unit grid: about 1.04 x 0.40 x 1.04 | about x4, to suit the river width |

## Colours and red/blue teams

- **Quaternius** files use flat material colours and no textures. Swap or tint one material to recolour:
  - RTS: `Main` (roofs, banners, flags). `Wall_SecondAge`, `WonderWalls_SecondAge`, the FirstAge walls and gates, and `Dock_FirstAge` have no `Main` material.
  - Modular Castle: `Celing` (roofs). Other materials: `LightRock`, `DarkRock`, `Black`.
  - Flags: `Flag.fbx` uses `LightRed`; `Banner.002` uses `Celing`; `Banner` and `Banner_wall` use `Main`; `Flag_Wall2` uses `Flag`.
  - Drawbridge `Bridge.002`: `LightWood` (deck and arch), `Material` (chains).
  - Existing soldier colours for reference: blue (0.20, 0.27, 0.85), red (0.85, 0.25, 0.20).
- **Possible dark import:** the colour values stored in the Quaternius FBX files are much darker than the previews (for example RTS `Stone` is stored as about #3E3E36; converted from linear it is about #86867E, close to the previews). They look like linear values, and this project uses Gamma colour space, so materials may need brightening (`Color.gamma`) after import. Not verified in Unity. Check before judging the look.
- **Kenney Castle Kit** uses one shared 512 x 512 atlas, `Textures/colormap.png` (sandstone, blue). Same UVs, ready-made swaps:
  - `variation-a.png`: sandstone, red
  - `variation-d.png`: grey stone, blue
  - `variation-e.png`: grey stone, red

  Grey stone (`d`, `e`) is nearer to the Quaternius stone than sandstone is, though darker and bluer.
- **Kenney Nature bridges** use flat materials (`stone`, `stoneDark`, `wood`, `woodBark`), no textures. The stone is a pale cyan-grey (stored #B7E1E7 / #9AB4BA); retint it to match the castle stone.

None of the files contains animation. A drawbridge or portcullis has to be moved by script.

## Packs

### 1. Ultimate Fantasy RTS (`Quaternius_UltimateFantasyRTS/`)

- Author: Quaternius
- Pack page: https://quaternius.com/packs/ultimatefantasyrts.html
- Downloaded from: https://poly.pizza/bundle/Ultimate-Fantasy-RTS-nSDjmACoSU (per-model zip files, no login)
- Licence: CC0. Verified on the pack page ("License: CC0", linked to the CC0 1.0 deed) and on Poly Pizza ("CC0 1.0").
- Copied: 19 FBX, plus a `LICENSE.txt` written here. The author's `License.txt` could not be downloaded.
- Textures: none (flat materials).

| File | Source page |
|---|---|
| `Wall_SecondAge` | https://poly.pizza/m/tdeAOh3LQV |
| `WallTowers_SecondAge` | https://poly.pizza/m/geisKzlSFZ |
| `WallTowers_Door_SecondAge` | https://poly.pizza/m/5d80r2XX3O |
| `WallTowers_DoorClosed_SecondAge` | https://poly.pizza/m/tKTchdiQzV |
| `WatchTower_SecondAge_Level1` | https://poly.pizza/m/dJLAD6p90F |
| `WatchTower_SecondAge_Level2` | https://poly.pizza/m/Rz4U5dZJz8 |
| `WatchTower_SecondAge_Level3` | https://poly.pizza/m/cMxuj2gt7D |
| `Wonder_SecondAge_Level1` | https://poly.pizza/m/17scbUKx6U |
| `Wonder_SecondAge_Level2` | https://poly.pizza/m/y15yE6kWLY |
| `Wonder_SecondAge_Level3` | https://poly.pizza/m/3r6gq3ow6O |
| `WonderWalls_SecondAge` | https://poly.pizza/m/opTOmcN3o9 |
| `Wall_FirstAge` | https://poly.pizza/m/8C9NBoi9cA |
| `WallTowers_FirstAge` | https://poly.pizza/m/L0TxLurnES |
| `WallTowers_Door_FirstAge` | https://poly.pizza/m/xKVeMHa2tJ |
| `WallTowers_DoorClosed_FirstAge` | https://poly.pizza/m/SiSjNL8GtO |
| `WatchTower_FirstAge_Level1` | https://poly.pizza/m/CygapExMf5 |
| `WatchTower_FirstAge_Level2` | https://poly.pizza/m/f2J0aSLVi4 |
| `WatchTower_FirstAge_Level3` | https://poly.pizza/m/VJZZW37Vsk |
| `Dock_FirstAge` | https://poly.pizza/m/XViKoBh2UN |

### 2. Modular Castle Kit (`Quaternius_ModularCastleKit/`)

- Author: Quaternius
- Page and download: https://poly.pizza/m/AhhyXvO6Fd (dated Mar 4, 2022)
- Licence: CC0. Verified on the model page ("Public Domain (CC0)"). No quaternius.com pack page was found for it.
- Copied: 1 FBX (`Modular castle.fbx`), plus a `LICENSE.txt` written here.
- Textures: none (flat materials).
- The one file holds 18 separate meshes laid out in two rows, offset from the origin (about 13 to 30 units along X). Take the child objects out and reset their positions before placing them.

### 3. Individual Quaternius models (`Quaternius_PolyPizzaProps/`)

- Author: Quaternius
- Pages: listed per file in `Quaternius_PolyPizzaProps/LICENSE.txt`
- Licence: CC0. Verified on each model's Poly Pizza page. Upload dates are 2021 to 2022. The quaternius.com pack each one came from was not identified.
- Copied: 7 FBX, plus the `LICENSE.txt` written here.
- Textures: none (flat materials).

### 4. Castle Kit 2.0 (`Kenney_CastleKit/`)

- Author: Kenney (www.kenney.nl)
- Page and download: https://kenney.nl/assets/castle-kit
- Licence: CC0. Verified on the page and in the pack's `License.txt` (copied).
- Copied: 68 of 76 FBX (left out ground, rocks and trees), 4 PNG (`colormap.png`, `variation-a`, `-d`, `-e`), `License.txt`.
- Textures: shared atlas. Keep `Textures/` next to the FBX files; they reference `Textures\colormap.png`.

### 5. Nature Kit 2.1, bridges only (`Kenney_NatureKit_Bridges/`)

- Author: Kenney (www.kenney.nl)
- Page and download: https://kenney.nl/assets/nature-kit
- Licence: CC0. Verified on the page and in the pack's `License.txt` (copied).
- Copied: 16 `bridge_*.fbx`, `License.txt`.
- Textures: none (flat materials).
- These are ASCII FBX 7.3 files, unlike the others.

## Note on Quaternius licensing

https://quaternius.com/license.html now shows the "Quaternius Asset License (QAL) v1.0" (last updated 8/28/2026), which forbids redistributing the assets themselves. The site FAQ (https://quaternius.com/faq.html) says each kit uses either CC0 or the QAL, as listed on its pack page. The Ultimate Fantasy RTS page lists CC0, and the other Quaternius files here are listed as CC0 on Poly Pizza with dates before the QAL. Do not assume a Quaternius pack is CC0 without checking its page.

## Considered and not used

- Quaternius Medieval Village MegaKit and Modular Medieval Building Pack: town buildings, outside this category.
- KayKit Medieval Hexagon: listed as CC0 on its itch.io page; not downloaded, to avoid mixing a third style and because it is built around hexagon tiles.
