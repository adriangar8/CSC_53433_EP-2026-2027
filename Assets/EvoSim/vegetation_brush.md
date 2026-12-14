# Learned vegetation brush: training and implementation

`MultiTreeBrush` plants trees using a model we trained on real European land. For each spot it answers two questions:
how dense are the trees here, and which kind are they (pine, other conifer, broadleaf)?

## 1. Dataset

500,311 cells of 30 m x 30 m from two areas of 15 km x 15 km (water cells left out).

| Area | Heights | Trees found there |
|---|---|---|
| Walchensee, Bavaria | 597 to 1829 m | 82% other conifer, 18% broadleaf, no pine |
| Drôme valley, France | 301 to 2003 m | 62% pine, 6% other conifer, 31% broadleaf |

| What | Source |
|---|---|
| Elevation, 30 m | Copernicus GLO-30 |
| Tree cover (density target) | Hansen Global Forest Change, year 2000 |
| Tree genus, 10 m (species target) | [ForestPaths European tree genus map](https://doi.org/10.5281/zenodo.13341104), CC BY 4.0 |

Genera are grouped as pine (Pinus), other conifer (spruce, larch, other needleleaf) and broadleaf (beech, oak,
other broadleaf). A cell's species target is each group's share of its tree pixels.

**Inputs (7 per cell):** elevation, slope, eastness and northness (which way the slope faces), curvature (hollow or
ridge), relative elevation (valley or summit, within 150 m), distance to water (capped at 1000 m).

## 2. Training

- Three model types compared: decision tree (depth 8), random forest (10 trees, depth 7), neural net (two hidden
  layers of 16).
- Separate models for density and for species. Species is trained only on cells that have trees.
- Tested on whole blocks of land (64 x 64 cells) that were not used for training, a quarter of all blocks, because
  neighbouring cells are nearly identical.
- The best model is written out as plain C# (`VegetationModel.cs`), so Unity needs no ML library.
- Training takes under a minute.

To reproduce, in `Tools/LearnedVegetation` (needs numpy, scipy, scikit-learn, rasterio, pyproj):

```
python make_dataset_forestpaths.py                          # downloads the maps, builds the dataset
python train_multi.py vegetation_dataset_forestpaths.csv    # trains, writes VegetationModel.cs
```

## 3. Results

Mean absolute error on the held-out blocks (0 = perfect, values are shares from 0 to 1):

| Model | Density | Pine | Other conifer | Broadleaf |
|---|---|---|---|---|
| Always guess the average | 0.326 | 0.386 | 0.445 | 0.345 |
| Decision tree, elevation and slope only | 0.214 | | | |
| Decision tree | 0.183 | 0.257 | 0.268 | 0.293 |
| Random forest | 0.184 | 0.259 | 0.271 | 0.294 |
| **Neural net (used)** | **0.172** | **0.246** | **0.258** | **0.289** |

Elevation matters most: 46% of the importance for density and 64% for species.

| Height | Density | Pine | Other conifer | Broadleaf |
|---|---|---|---|---|
| 300 to 600 m | 0.24 | 56% | 7% | 37% |
| 600 to 900 m | 0.61 | 41% | 28% | 31% |
| 900 to 1200 m | 0.78 | 15% | 61% | 24% |
| 1200 to 1600 m | 0.76 | 3% | 88% | 9% |
| 1600 to 2100 m | 0.18 | 17% | 82% | 2% |

Near water (Walchensee data), broadleaf trees are 37% of the forest within 60 m, against 17% beyond 400 m.

## 4. How the brush works

1. The terrain is cut into squares; each holds at most one plant. Each square has fixed random numbers, so painting
   the same place twice adds nothing.
2. **Keep clear:** nothing grows in water, or (with the menu below) around castles and gardens.
3. **Water's edge (hand-written rule, not learned):** within a strip along the water, a square gets a willow with
   chance 0.2, a reed with chance 0.5 (only if reed prefabs are assigned), otherwise nothing.
4. **Everywhere else (learned):** the brush measures the seven inputs and asks the model. A tree is planted if the
   square's random number is below the predicted density. Its group is drawn according to the predicted shares, so
   mixed forest appears naturally. A prefab is then picked from that group's list.

The model knows real heights and our hills are only about 20 m tall, so the brush treats the terrain's lowest point
as 400 m and its highest as 1600 m. One Unity unit counts as 10 m for hollows, valleys and water distance.

## 5. Implementation

| File | Role |
|---|---|
| `Assets/02 - Scripts/06 - Learned Vegetation/MultiTreeBrush.cs` | The brush: squares, rules, planting, menu |
| `.../VegetationFeatures.cs` | Computes the inputs in Unity, the same way as `features_multi.py` |
| `.../VegetationModel.cs` | The trained networks (generated, do not edit) |
| `.../MockWater.cs`, `Editor/MockWaterMenu.cs` | Stand-in ponds for testing |
| `Assets/Student/Kingdoms/KingdomRiver.cs` | River along the border; the brush treats it as water |
| `Assets/02 - Scripts/CustomTerrain.cs` | `LoadData()` added so the brush can run in Edit mode |
| `Tools/LearnedVegetation/make_dataset_forestpaths.py`, `train_multi.py` | Data and training |

The brush derives from `InstanceBrush`, like the course brushes, and adds trees as Unity terrain tree instances.

**Use on the Kingdoms terrain** (Edit mode, `Kingdoms.unity` open):

1. Tools > Kingdoms > Build Border River
2. Tools > Kingdoms > Plant Learned Trees (one plant at most every 4 m; Ctrl+Z undoes it)
3. Repaint the terrain with the shaper's Paint button (terrain changes can move the farms), then save.

To paint by hand instead: Tools > Kingdoms > Tree Brush, then drag in the Scene view (Shift+drag erases, `[` `]`
changes the size, Esc stops). Tools > Kingdoms > Remove Learned Trees clears them all.

## 6. Limits

- The genus map is itself a model's prediction from satellite images, not counted trees.
- The species model is only moderately better than guessing, especially for broadleaf.
- Tree height is not learned.
- The test blocks come from the same two valleys; we have not tested on a third region.
- The Drôme river was not detected as water, so the water effect comes from the Bavarian area, where it may partly
  be an effect of height (lakeshores are low).
- Plant Learned Trees placed 796 trees on the Kingdoms terrain (2026-12-13). Painting by hand with Tree Brush has not
  been tried.

AI assistance: Claude Code wrote the code and ran the training and checks.

## 7. The plain-terrain brush (2026-12-14)

`PlainVegetationBrush` is a second brush for flat land with small bumps. The first one (above) is unchanged.

**Data.** 523,540 cells of 30 m from two lowland forests: Fontainebleau (France, ground 40 to 154 m) and Białowieża
(Poland, 147 to 207 m). Heights are [FABDEM V1-2](https://data.bris.ac.uk/data/dataset/s5hqmjcdj8yo2ibzi9b4ew3sn)
(Hawker et al. 2022, CC BY-NC-SA 4.0), which has trees and buildings removed. Tree cover and genus as in section 1.
Height above sea level is not an input, as it would only tell the two places apart.

```
python make_dataset_plain.py                                            # builds vegetation_dataset_plain.csv
python train_multi.py vegetation_dataset_plain.csv PlainVegetationModel  # writes PlainVegetationModel.cs
```

**Results** (mean absolute error on held-out blocks, lower is better):

| | Model used | Always guess the average |
|---|---|---|
| Density (neural net) | 0.178 | 0.216 |
| Pine (random forest) | 0.279 | 0.307 |
| Other conifer | 0.160 | 0.160 |
| Broadleaf | 0.367 | 0.384 |

Density is learned moderately well. **The kind of tree is barely better than guessing:** on flat land the shape of the
ground says little about it. The table is not comparable with section 3 (different land).

**Rules written by hand, not learned:**
- One kind of tree on a terrain whose longer side is under 150 m, two above: those with the largest predicted share.
- Within 4 m of the water, cattail and loosestrife mixed half and half, at most one per 1.5 m square, chance 0.6.
  Trees start beyond that strip.
- The predicted density is multiplied by 0.35, because the learned land is mostly forest.
- Nothing grows within 2.5 m of road paint (the Paving or Cobble layer; `Road Clearance` in the Inspector).
- After planting, trees and plants standing on Rock or Stone paint are removed again (postprocessing).

**Water** is what the terrain shaper painted with its Water layer (streams and ponds); a border river counts too.

**Paint** counts from a weight of 0.25, so faint patches count too. Roads are kept clear while planting; rock and stone
are cleared after it, and only of this brush's own trees and plants. On the current Kingdoms terrain, rock and stone
cover 11.9% of the map and 13.6% of the 4 m strip along the water. Dirt paths are not treated as roads.

| File | Role |
|---|---|
| `Assets/02 - Scripts/06 - Learned Vegetation/PlainVegetationBrush.cs` | The brush and its rules; menu Use Plain Vegetation Brush |
| `.../PlainVegetationModel.cs` | The trained models (generated, do not edit) |
| `Assets/Student/Art/Nature/WaterPlants/` | Cattail and loosestrife models |
| `Tools/LearnedVegetation/make_dataset_plain.py`, `train_multi.py` | Data and training |

**Use:** open `Kingdoms.unity`, then Tools > Kingdoms > Use Plain Vegetation Brush, then Tree Brush (paint by hand)
or Plant Learned Trees (whole terrain). The water plants' prefabs are made the first time the brush is added. Credits for the
plant models: `Assets/Student/Art/Nature/WaterPlants/SOURCES.md`.

**Not yet tried in Unity:** the code compiles and the C# model gives the same numbers as the trained one.
