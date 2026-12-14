# Add species and tree height to a patch, from SCANFI V1.2 (Natural Resources Canada, 30 m, CC BY 4.0;
# Guindon et al., https://doi.org/10.23687/18e6a919-53fd-41ce-b4e2-44a9707c52dc). Canada only.
# Reads only the window of fetch_patch.py's patch over HTTP (slow server: several minutes).
#   python fetch_species.py [name] [region]      ->  species_<name>.npz
import sys, numpy as np, rasterio
from rasterio.vrt import WarpedVRT
from rasterio.enums import Resampling
from rasterio.transform import from_origin
from pyproj import Transformer

name = sys.argv[1] if len(sys.argv) > 1 else "lake_louise"
region = sys.argv[2] if len(sys.argv) > 2 else "SW"
patch = np.load("patch_%s.npz" % name)
lat, lon, res, n = float(patch["lat"]), float(patch["lon"]), float(patch["res"]), patch["dem"].shape[0]
crs = "EPSG:%d" % (32600 + int((lon + 180) // 6) + 1)
cx, cy = Transformer.from_crs("EPSG:4326", crs, always_xy=True).transform(lon, lat)
grid = from_origin(cx - n * res / 2, cy + n * res / 2, res, res)
BASE = "https://ftp.maps.canada.ca/pub/nrcan_rncan/Forests_Foret/SCANFI/v1/SCANFI_%s_" + region + "_2020_v1.2.tif"


def read(layer):
    with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR", CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif",
                      GDAL_HTTP_TIMEOUT="180", GDAL_HTTP_MAX_RETRY="4"):
        with rasterio.open(BASE % layer) as src, \
                WarpedVRT(src, crs=crs, transform=grid, width=n, height=n, resampling=Resampling.nearest) as vrt:
            a = vrt.read(1)
    a = np.where(a == 255, 0, a).astype(np.float32)   # 255 = no data
    print("%s: mean %.1f, max %.0f" % (layer, a.mean(), a.max()), flush=True)
    return a


height = read("att_height")              # metres
pine = read("sps_lodgepolePine")         # percent of the crown cover
broadleaf = read("sps_prcB")             # percent of the crown cover
np.savez_compressed("species_%s.npz" % name, height=height, pine=pine, broadleaf=broadleaf,
                    conifer=np.where(height > 0, 100 - broadleaf, 0))
print("wrote species_%s.npz" % name)
