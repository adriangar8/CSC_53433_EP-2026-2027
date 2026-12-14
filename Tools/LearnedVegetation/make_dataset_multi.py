# One row per 30 m land cell: the seven features, tree density, and (if fetch_species.py was run)
# the species shares and tree height.   python make_dataset_multi.py [name]
import os, sys, numpy as np
from features_multi import terrain_features, NAMES

name = sys.argv[1] if len(sys.argv) > 1 else "lake_louise"
d = np.load("patch_%s.npz" % name)
dem, land, res = d["dem"].astype(float), d["land"], float(d["res"])
# Water as in make_dataset.py: the satellite mask, plus exactly flat cells (lakes are flattened in the DEM).
flat = np.hypot(*np.gradient(dem, res)) < np.tan(np.radians(1.0))
water = ~land | flat
f = terrain_features(dem, water, res)

H, W = dem.shape
columns = {"row": np.repeat(np.arange(H), W), "col": np.tile(np.arange(W), H)}
columns.update({k: f[k].ravel() for k in NAMES})
columns["tree_density"] = d["tree"].ravel() / 100.0

keep = ~water.ravel()
species_file = "species_%s.npz" % name
if os.path.exists(species_file):
    s = np.load(species_file)
    pine, conifer, broadleaf = s["pine"].astype(float), s["conifer"].astype(float), s["broadleaf"].astype(float)
    other = np.maximum(conifer - pine, 0)
    total = pine + other + broadleaf
    share = lambda a: np.where(total > 0, a / np.maximum(total, 1e-6), 0).ravel()
    columns.update({"pine": share(pine), "other_conifer": share(other), "broadleaf": share(broadleaf),
                    "height": s["height"].ravel(), "has_species": (total > 0).ravel().astype(float)})

table = np.column_stack(list(columns.values()))[keep]
np.savetxt("vegetation_dataset_multi.csv", table, delimiter=",", comments="",
           header=",".join(columns), fmt="%.6g")
print("rows: %d (water left out: %d)  columns: %s" % (len(table), (~keep).sum(), ", ".join(columns)))
