# Terrain features for the multi-tree model. MultiTreeBrush.cs measures the same seven, the same way:
# central differences over STEP metres, +x = east, +z = north.
import numpy as np
from scipy.ndimage import distance_transform_edt, map_coordinates

NAMES = ["elevation", "slope", "eastness", "northness", "curvature", "relative_elevation", "water_distance"]
STEP = 30.0           # metres between the samples of a difference (one data cell)
RING = 150.0          # radius of the neighbourhood used by relative_elevation
RING_POINTS = 16
MAX_WATER = 1000.0    # water farther than this counts as "no water nearby"


def terrain_features(h, water, res):
    """h: heights in metres (row 0 = north), water: bool mask, res: cell size in metres."""
    rows, cols = np.mgrid[0:h.shape[0], 0:h.shape[1]].astype(float)

    def at(east, north):  # height "east, north" metres away from every cell
        return map_coordinates(h, [rows - north / res, cols + east / res], order=1, mode="nearest")

    e, w, n, s = at(STEP, 0), at(-STEP, 0), at(0, STEP), at(0, -STEP)
    dx, dz = (e - w) / (2 * STEP), (n - s) / (2 * STEP)
    norm = np.sqrt(1 + dx * dx + dz * dz)
    angles = 2 * np.pi * np.arange(RING_POINTS) / RING_POINTS
    ring = sum(at(RING * np.cos(a), RING * np.sin(a)) for a in angles) / RING_POINTS
    distance = distance_transform_edt(~water) * res if water.any() else np.full(h.shape, MAX_WATER)
    return {
        "elevation": h,
        "slope": np.degrees(np.arctan(np.hypot(dx, dz))),
        "eastness": -dx / norm,                              # east part of the surface normal
        "northness": -dz / norm,                             # north part: positive on north-facing slopes
        "curvature": 100 * (e + w + n + s - 4 * h) / STEP**2,  # positive in hollows, negative on ridges
        "relative_elevation": h - ring,                      # negative in valleys, positive on ridges
        "water_distance": np.minimum(distance, MAX_WATER),
    }
