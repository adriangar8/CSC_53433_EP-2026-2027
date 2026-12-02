# Turn a fetched patch into a table: one row per 30 m cell of land.   python make_dataset.py <name>
import sys, numpy as np, matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from features import terrain_features, NAMES

name = sys.argv[1]
d = np.load("patch_%s.npz" % name)
dem, tree, land, res = d["dem"], d["tree"] / 100.0, d["land"], float(d["res"])
f = terrain_features(dem, res)
# Leave out water: cells the satellite mask calls water, and cells that are exactly flat
# (the elevation data flattens lakes and wide rivers, so a slope under 1 degree is almost always water).
keep = land & (f["slope"] >= 1.0)
H, W = dem.shape
table = np.column_stack([np.repeat(np.arange(H), W), np.tile(np.arange(W), H)] + [f[k].ravel() for k in NAMES] + [tree.ravel()])[keep.ravel()]
np.savetxt("vegetation_dataset.csv", table, delimiter=",", comments="",
           header="row,col," + ",".join(NAMES) + ",tree_density", fmt=["%d", "%d", "%.1f", "%.2f", "%.2f"])
print("rows: %d (left out as water: %d)  elevation %.0f..%.0f m" % (len(table), (~keep).sum(), dem.min(), dem.max()))

fig, ax = plt.subplots(1, 3, figsize=(16, 5))
for a, (t, img, cm) in zip(ax, [("elevation (m)", dem, "terrain"), ("tree density (real, satellite)", tree, "Greens"), ("slope (deg)", f["slope"], "magma")]):
    im = a.imshow(img, cmap=cm); a.set_title(t); a.axis("off"); plt.colorbar(im, ax=a, fraction=0.046)
plt.tight_layout(); plt.savefig("preview_data.png", dpi=70)
