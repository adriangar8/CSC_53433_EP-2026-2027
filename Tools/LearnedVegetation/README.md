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
