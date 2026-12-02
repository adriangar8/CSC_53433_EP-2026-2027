# Fetch one small patch of real land: elevation (Copernicus GLO-30) and tree cover (Hansen GFC, year 2000),
# plus Hansen's land/water mask so lakes can be left out of training.
# Only the window we need is read over HTTP. Both are resampled to the same 30 m UTM grid.
#   python fetch_patch.py <name> <lat> <lon>     ->  patch_<name>.npz
import sys, math, numpy as np, rasterio
from rasterio.vrt import WarpedVRT
from rasterio.enums import Resampling
from rasterio.transform import from_origin
from pyproj import Transformer

N, RES = 512, 30.0           # 512 x 512 pixels of 30 m

def fetch(name, lat, lon):
    crs = "EPSG:%d" % (32600 + int((lon + 180) // 6) + 1)   # UTM zone, northern hemisphere
    la, lo = math.floor(lat), math.floor(lon)
    dem_name = "Copernicus_DSM_COG_10_%s%02d_00_%s%03d_00_DEM" % ("N" if la >= 0 else "S", abs(la), "E" if lo >= 0 else "W", abs(lo))
    dem_url = "https://copernicus-dem-30m.s3.amazonaws.com/%s/%s.tif" % (dem_name, dem_name)
    ta, to = int(math.ceil(lat / 10) * 10), int(math.floor(lon / 10) * 10)
    tree_url = "https://storage.googleapis.com/earthenginepartners-hansen/GFC-2023-v1.11/Hansen_GFC-2023-v1.11_treecover2000_%02d%s_%03d%s.tif" % (
        abs(ta), "N" if ta >= 0 else "S", abs(to), "E" if to >= 0 else "W")
    cx, cy = Transformer.from_crs("EPSG:4326", crs, always_xy=True).transform(lon, lat)
    transform = from_origin(cx - N * RES / 2, cy + N * RES / 2, RES, RES)
    def read(url, resampling):
        with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR", CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif"):
            with rasterio.open(url) as src, WarpedVRT(src, crs=crs, transform=transform, width=N, height=N, resampling=resampling) as vrt:
                return vrt.read(1)
    dem = read(dem_url, Resampling.bilinear).astype(np.float32)
    tree = read(tree_url, Resampling.average).astype(np.float32)
    land = read(tree_url.replace("treecover2000", "datamask"), Resampling.nearest) == 1   # 1 = land, 2 = water, 0 = no data
    np.savez_compressed("patch_%s.npz" % name, dem=dem, tree=tree, land=land, res=RES, lat=lat, lon=lon)
    return dem, tree, land

if __name__ == "__main__":
    dem, tree, land = fetch(sys.argv[1], float(sys.argv[2]), float(sys.argv[3]))
    print("elevation %.0f..%.0f m, mean tree cover %.0f%%, water %.1f%%" % (dem.min(), dem.max(), tree.mean(), 100 * (1 - land.mean())))
