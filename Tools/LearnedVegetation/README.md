# Learned vegetation: training code

This folder trains the model behind `LearnedDensityBrush` (in `Assets/02 - Scripts/06 - Learned Vegetation/`).

The model is a decision tree. For one point of terrain it takes two numbers, **elevation** (metres) and
**slope** (degrees), and answers with a **tree density** from 0 (bare) to 1 (full forest).
It is learned from real land: a 15 km x 15 km patch of the Canadian Rockies around Lake Louise.

## The three steps

| Step | Script | What it does | Result |
|---|---|---|---|
| 1 | `fetch_patch.py` | Downloads one small patch of two public maps, both at 30 m per pixel: elevation (Copernicus GLO-30) and tree cover measured from satellite (Hansen Global Forest Change, year 2000). Only the patch is downloaded, about 1 MB. | `patch_lake_louise.npz` |
| 2 | `make_dataset.py` | Computes the slope of every cell and writes one row per cell: elevation, slope, tree density. Lakes are left out. | `vegetation_dataset.csv`, `preview_data.png` |
| 3 | `train.py` | Trains the decision tree, tests it on land it has not seen, and writes it as plain C# `if/else` code into the Unity project. | `VegetationDensityTree.cs`, `preview_prediction.png` |

The results of steps 1 and 2 are already in this folder, so you can start at step 3.

## Running it

You need Python with `numpy`, `scikit-learn` and `matplotlib` (plus `rasterio` and `pyproj` for step 1 only).
Run the scripts from this folder:

```
python fetch_patch.py lake_louise 51.42 -116.20     # step 1: name, latitude, longitude
python make_dataset.py lake_louise                  # step 2
python train.py 5                                   # step 3: the number is the depth of the tree
```

Training takes a few seconds. Unity recompiles when you switch back to it.

## Things to try

- **Change the depth** in step 3. Depth 2 gives 4 rules you can read at a glance; depth 8 gives over 100.
  The error printed by `train.py` tells you how much accuracy each depth buys.
- **Open `VegetationDensityTree.cs`** and read what the tree learned. Where is the treeline? At what slope do trees thin out?
- **Train on another place** by giving step 1 another latitude and longitude (northern hemisphere, and keep
  the patch away from towns and farms). Different land gives a different model: the model only knows what its data shows.
- **Look at `preview_prediction.png`**: real tree cover, the tree's prediction, and the difference.
  What does the model get wrong, and which missing input could explain it?

## The multi-tree model (`MultiTreeBrush`)

Seven terrain features (elevation, slope, eastness, northness, curvature, relative elevation, distance to water)
give tree density, the share of pine / other conifer / broadleaf, and tree height. A decision tree, a random forest
and a small neural net are compared on the same held-out blocks; the best one is written as plain C#.

```
python fetch_species.py lake_louise SW      # species + height from SCANFI (slow server, several minutes)
python make_dataset_multi.py lake_louise    # vegetation_dataset_multi.csv (not in git)
python train_multi.py                       # VegetationModel.cs
```

`features_multi.py` and `VegetationFeatures.cs` must measure the features the same way.

| Error on held-out land | density | pine | other conifer | height (m) |
|---|---|---|---|---|
| guess the average | 0.371 | 0.201 | 0.200 | 5.31 |
| old tree (elevation, slope) | 0.160 | | | |
| tree | 0.137 | 0.139 | 0.139 | 3.24 |
| random forest | 0.136 | 0.138 | 0.138 | 3.21 |
| neural net (used) | 0.130 | 0.128 | 0.129 | 3.16 |

Limits: this valley has almost no broadleaf trees (0.2%), so the model hardly ever plants one. The marsh strip
(willows, reeds) is a hand-written rule, and the water is `MockWater`. Species and height data: SCANFI V1.2,
Natural Resources Canada, CC BY 4.0, https://doi.org/10.23687/18e6a919-53fd-41ce-b4e2-44a9707c52dc

## European version (current `VegetationModel.cs`)

Trained on 500,311 cells of 30 m from two areas: Walchensee, Bavaria (597-1829 m) and the Drome valley, France
(301-2003 m). Genus from the ForestPaths European tree genus map (CC BY 4.0, https://doi.org/10.5281/zenodo.13341104),
itself a model's prediction. Tree height is not learned (constant 12 m).

```
python make_dataset_forestpaths.py                          # needs rasterio and pyproj
python train_multi.py vegetation_dataset_forestpaths.csv    # under a minute
```

| Error on held-out land | density | pine | other conifer | broadleaf |
|---|---|---|---|---|
| guess the average | 0.326 | 0.386 | 0.445 | 0.345 |
| neural net (used) | 0.172 | 0.246 | 0.258 | 0.289 |

In Unity: **Tools > Kingdoms > Plant Learned Trees** plants the Kingdoms terrain in Edit mode.
The previous Lake Louise model is kept in `VegetationModel_lake_louise.cs.bak`.
