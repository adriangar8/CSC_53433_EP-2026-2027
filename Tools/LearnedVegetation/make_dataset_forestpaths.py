# Training data from European land: elevation (Copernicus GLO-30), tree cover (Hansen GFC) and tree genus
# (ForestPaths European tree genus map v0.0.1, 10 m, CC BY 4.0, https://doi.org/10.5281/zenodo.13341104).
# The genus map is itself a model's prediction from satellite images, not counted trees.
#   python make_dataset_forestpaths.py      ->  vegetation_dataset_forestpaths.csv
# Downloads only the map pieces it needs out of the zips (kept in forestpaths_cache/).
import io, math, os, urllib.request, zipfile, numpy as np, rasterio
from rasterio.transform import from_origin
from rasterio.warp import reproject, Resampling
from pyproj import Transformer
from fetch_patch import fetch, N, RES
from features_multi import terrain_features, NAMES

PATCHES = {"walchensee": (47.59, 11.34),   # Bavarian Alps: spruce, beech, pine around lakes and the Isar
           "drome": (44.75, 5.37)}         # French pre-Alps: oak, pine, beech along the Drome river
URL = "https://zenodo.org/api/records/13341104/files/%s/content"
PINE, CONIFER, BROADLEAF = (2,), (0, 1, 5), (3, 4, 6)   # larch 0, spruce 1, pine 2, beech 3, oak 4, others 5, 6
HEIGHT = 12.0                              # the genus map has no tree height: a constant, not learned


class Remote(io.RawIOBase):
    """A file on the web, read by byte ranges, so that one member of a zip can be fetched on its own."""
    def __init__(self, url):
        self.url, self.pos = url, 0
        with self.open(0, 0) as r:
            self.size = int(r.headers["Content-Range"].split("/")[1])

    def open(self, first, last):
        r = urllib.request.urlopen(urllib.request.Request(self.url, headers={"Range": "bytes=%d-%d" % (first, last)}), timeout=180)
        if r.status != 206:
            raise IOError("the server ignored the byte range")
        return r

    def seekable(self): return True
    def readable(self): return True
    def tell(self): return self.pos

    def seek(self, offset, whence=0):
        self.pos = offset + (0, self.pos, self.size)[whence]
        return self.pos

    def readinto(self, buffer):
        if self.pos >= self.size:
            return 0
        with self.open(self.pos, min(self.pos + len(buffer), self.size) - 1) as r:
            data = r.read()
        buffer[:len(data)] = data
        self.pos += len(data)
        return len(data)


def genus_tile(ulx, uly):
    name = "spp_pred_ulx_%d_uly_%d.tif" % (ulx, uly)
    path = os.path.join("forestpaths_cache", name)
    if not os.path.exists(path):
        os.makedirs("forestpaths_cache", exist_ok=True)
        with zipfile.ZipFile(io.BufferedReader(Remote(URL % ("ulx_%d.zip" % ulx)), 1 << 22)) as z:
            member = [m for m in z.namelist() if m.endswith(name)][0]
            data = z.read(member)
        with open(path, "wb") as fh:
            fh.write(data)
        print("downloaded %s (%.0f MB)" % (name, len(data) / 1e6), flush=True)
    return path


def genus_shares(lat, lon):
    """Share of each 30 m cell covered by pine, other conifers and broadleaf trees, on fetch_patch's grid."""
    crs = "EPSG:%d" % (32600 + int((lon + 180) // 6) + 1)
    cx, cy = Transformer.from_crs("EPSG:4326", crs, always_xy=True).transform(lon, lat)
    grid = from_origin(cx - N * RES / 2, cy + N * RES / 2, RES, RES)
    to_europe = Transformer.from_crs(crs, "EPSG:3035", always_xy=True)
    half = N * RES / 2
    xs, ys = to_europe.transform([cx - half, cx + half, cx - half, cx + half], [cy - half, cy - half, cy + half, cy + half])
    # tiles are 100 km squares, named by their upper left corner in km: ulx = ..00, uly = ..40
    columns = range(int(min(xs) // 1e5) * 100, int(max(xs) // 1e5) * 100 + 1, 100)
    rows = range(math.ceil((min(ys) / 1e3 - 40) / 100) * 100 + 40, math.ceil((max(ys) / 1e3 - 40) / 100) * 100 + 41, 100)
    shares = [np.zeros((N, N), np.float32) for _ in range(3)]
    for ulx in columns:
        for uly in rows:
            with rasterio.open(genus_tile(ulx, uly)) as src:
                a = src.read(1)
                for share, classes in zip(shares, (PINE, CONIFER, BROADLEAF)):
                    part = np.zeros((N, N), np.float32)
                    reproject(np.isin(a, classes).astype(np.float32), part, src_transform=src.transform, src_crs=src.crs,
                              dst_transform=grid, dst_crs=crs, resampling=Resampling.average)
                    share += part
    return shares


tables = []
for i, (name, (lat, lon)) in enumerate(PATCHES.items()):
    dem, tree, land = fetch(name, lat, lon)
    dem = dem.astype(float)
    # Water: the satellite mask, plus exactly flat cells (lakes are flattened in the elevation model).
    water = ~land | (np.hypot(*np.gradient(dem, RES)) < np.tan(np.radians(0.05)))
    f = terrain_features(dem, water, RES)
    pine, conifer, broadleaf = genus_shares(lat, lon)
    total = pine + conifer + broadleaf
    share = lambda a: np.where(total > 0, a / np.maximum(total, 1e-6), 0).ravel()
    columns = {"row": np.repeat(np.arange(N), N) + i * N, "col": np.tile(np.arange(N), N)}   # rows: patches stacked
    columns.update({k: f[k].ravel() for k in NAMES})
    columns.update({"tree_density": tree.ravel() / 100.0, "pine": share(pine), "other_conifer": share(conifer),
                    "broadleaf": share(broadleaf), "height": np.full(N * N, HEIGHT),
                    "has_species": (total > 0).ravel().astype(float)})
    table = np.column_stack(list(columns.values()))[~water.ravel()]
    tables.append(table)
    forest = total > 0
    print("%s: %.0f..%.0f m, water %.1f%%, mean tree cover %.0f%%; of the trees: pine %.0f%%, other conifer %.0f%%, broadleaf %.0f%%"
          % (name, dem.min(), dem.max(), 100 * water.mean(), tree.mean(),
             *(100 * s[forest].sum() / total[forest].sum() for s in (pine, conifer, broadleaf))), flush=True)

np.savetxt("vegetation_dataset_forestpaths.csv", np.vstack(tables), delimiter=",", comments="",
           header=",".join(columns), fmt="%.6g")
print("rows: %d" % sum(map(len, tables)))
