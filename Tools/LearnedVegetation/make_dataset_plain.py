# Training data for flat land: two lowland forests (Fontainebleau, France and Bialowieza, Poland).
# Heights come from FABDEM V1-2 (Hawker et al. 2022, CC BY-NC-SA 4.0): Copernicus GLO-30 with trees and buildings
# removed, so that the canopy does not look like a hill. Tree cover (Hansen) and genus (ForestPaths) as in
# make_dataset_forestpaths.py, whose download code is reused.
#   python make_dataset_plain.py      ->  vegetation_dataset_plain.csv
import io, math, os, zipfile, numpy as np, rasterio
from rasterio.vrt import WarpedVRT
from rasterio.enums import Resampling
from rasterio.transform import from_origin
from pyproj import Transformer
from fetch_patch import fetch, N, RES
from features_multi import terrain_features, NAMES

_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "make_dataset_forestpaths.py"), encoding="utf-8").read()
exec(_src.split("tables = []")[0])          # Remote, genus_tile, genus_shares

SITES = {"fontainebleau": (48.41, 2.66), "bialowieza": (52.72, 23.75)}
FABDEM = "https://data.bris.ac.uk/datasets/s5hqmjcdj8yo2ibzi9b4ew3sn/%s_FABDEM_V1-2.zip"


def ground_tile(la, lo):
    name = "N%02dE%03d_FABDEM_V1-2.tif" % (la, lo)
    path = os.path.join("fabdem_cache", name)
    if not os.path.exists(path):
        os.makedirs("fabdem_cache", exist_ok=True)
        la0, lo0 = la // 10 * 10, lo // 10 * 10
        block = "N%02dE%03d-N%02dE%03d" % (la0, lo0, la0 + 10, lo0 + 10)
        with zipfile.ZipFile(io.BufferedReader(Remote(FABDEM % block), 1 << 22)) as z:
            data = z.read([m for m in z.namelist() if m.endswith(name)][0])
        with open(path, "wb") as fh:
            fh.write(data)
        print("downloaded %s (%.0f MB)" % (name, len(data) / 1e6), flush=True)
    return path


def ground(lat, lon):
    crs = "EPSG:%d" % (32600 + int((lon + 180) // 6) + 1)
    cx, cy = Transformer.from_crs("EPSG:4326", crs, always_xy=True).transform(lon, lat)
    grid = from_origin(cx - N * RES / 2, cy + N * RES / 2, RES, RES)
    with rasterio.open(ground_tile(math.floor(lat), math.floor(lon))) as src, \
         WarpedVRT(src, crs=crs, transform=grid, width=N, height=N, resampling=Resampling.bilinear) as vrt:
        return vrt.read(1).astype(float)


tables = []
for i, (name, (lat, lon)) in enumerate(SITES.items()):
    _, tree, land = fetch(name, lat, lon)
    dem = ground(lat, lon)
    water = ~land                                   # satellite mask only: much of this land is almost exactly flat
    f = terrain_features(dem, water, RES)
    pine, conifer, broadleaf = genus_shares(lat, lon)
    total = pine + conifer + broadleaf
    share = lambda a: np.where(total > 0, a / np.maximum(total, 1e-6), 0).ravel()
    columns = {"row": np.repeat(np.arange(N), N) + i * N, "col": np.tile(np.arange(N), N)}
    columns.update({k: f[k].ravel() for k in NAMES})
    columns["elevation"] = np.zeros(N * N)          # not an input here: it would only tell the two sites apart
    columns.update({"tree_density": tree.ravel() / 100.0, "pine": share(pine), "other_conifer": share(conifer),
                    "broadleaf": share(broadleaf), "height": np.full(N * N, HEIGHT),
                    "has_species": (total > 0).ravel().astype(float)})
    tables.append(np.column_stack(list(columns.values()))[~water.ravel()])
    forest = total > 0
    print("%s: ground %.0f..%.0f m, median slope %.1f deg, tree cover %.0f%%; pine %.0f%%, other conifer %.0f%%, broadleaf %.0f%%"
          % (name, dem.min(), dem.max(), np.median(f["slope"]), tree.mean(),
             *(100 * s[forest].sum() / total[forest].sum() for s in (pine, conifer, broadleaf))), flush=True)

np.savetxt("vegetation_dataset_plain.csv", np.vstack(tables), delimiter=",", comments="",
           header=",".join(columns), fmt="%.6g")
print("rows: %d" % sum(map(len, tables)))
