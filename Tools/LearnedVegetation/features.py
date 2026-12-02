# Terrain parameters per cell. The same two are measured in Unity by LearnedDensityBrush.cs.
import numpy as np

NAMES = ["elevation", "slope"]

def terrain_features(h, res):
    """h: heights in metres, res: cell size in metres. Returns a dict of 2D arrays."""
    gy, gx = np.gradient(h, res)
    slope = np.degrees(np.arctan(np.hypot(gx, gy)))  # degrees, 0 = flat
    return {"elevation": h, "slope": slope}
