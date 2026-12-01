"""Writes Assets/Student/Scenarios/K05_BoardNeural.asset: the board demography screening grid (task T1).

Usage: python3 Tools/Evolution/make_board_scenario.py
Same scene and neural brains as K03 (Assets/Student/Scenes/KingdomsNeural.unity, mutation on), 5000 ticks, seeds 1-3.
Every variant lists all eight values on BOTH armies, so it never depends on the scene's defaults; variant "a" (b00)
is the reference and the others change one or two values of an earlier variant.
"""

import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCENARIO = ROOT / "Assets/Student/Scenarios"

PATHS = {"pop": "Species/initialPopulation", "floor": "FloorRule/floor", "cap": "CapRule/cap", "maturity": "MatingRule/maturity",
         "mateEnergy": "MatingRule/mateEnergy", "kill": "Diet/killChance", "baseCost": "Stats/Metabolism/baseCost",
         "start": "Stats/Energy/start"}
MOVE = "Stats/Metabolism/moveCost"                   # only in the variants that change it (the scene's value is 0.5)
GRASS = "Environment/Grass/Edible/energy"          # scene-level, not per army, only where a variant changes it
A = dict(pop=40, floor=10, cap=80, maturity=50, mateEnergy=50, kill=0.25, baseCost=0.7, start=60)

# (name, parent or None, changes, grass meal energy or None)
VARIANTS = [
    ("b00", None, {}, None),
    ("m20", "b00", dict(maturity=20), None),
    ("m20e30", "m20", dict(mateEnergy=30), None),
    ("m20e30_met", "m20e30", dict(baseCost=0.35), None),
    ("m20e30_en100", "m20e30", dict(start=100), None),
    ("m20e30_met_pop160", "m20e30_met", dict(pop=80, floor=20, cap=160), None),
    ("m20e30_met_k10", "m20e30_met", dict(kill=0.10), None),
    ("m20e30_meal", "m20e30", {}, 50),
    # round 2 (T3): a2 = m20e30 (40/10/80, maturity 20, mateEnergy 30, kill 0.25, baseCost 0.7, moveCost 0.5, start 60, scene meal)
    ("r2_meal100", "m20e30", {}, 100),
    ("r2_low", "m20e30", dict(baseCost=0.2, moveCost=0.2), None),
    ("r2_meal50_low", "m20e30", dict(baseCost=0.2, moveCost=0.2), 50),
    ("r2_meal100_low", "m20e30", dict(baseCost=0.2, moveCost=0.2), 100),
    ("r2_meal50_low_f2", "m20e30", dict(baseCost=0.2, moveCost=0.2, floor=2), 50),
    ("r2_meal50_low_dense", "m20e30", dict(baseCost=0.2, moveCost=0.2, pop=100, cap=200), 50),
    # round 3 (T3b, takeoff rate): L = r2_low; the study runs 8000 ticks, seeds 1-10, passed from the call (the asset keeps 5000 / 1-3)
    ("r3_low_f20", "r2_low", dict(floor=20), None),
    ("r3_low_dense", "r2_low", dict(pop=100, cap=200), None),
    ("r3_vlow", "r2_low", dict(baseCost=0.1, moveCost=0.1), None),
    ("r3_low_easy", "r2_low", dict(maturity=10, mateEnergy=20), None),
    ("r3_low_en100", "r2_low", dict(start=100), None),
    # round 4 (T3d, takeoff harvest): r2_meal50_low_dense with cap 100; _nomut also sets World/noMutation (as K03's _nomut variants)
    ("r4_d100_c100", "r2_meal50_low_dense", dict(cap=100), 50),
    ("r4_d100_c100_nomut", "r2_meal50_low_dense", dict(cap=100), 50),
]
NOMUT = {"r4_d100_c100_nomut"}


def main():
    values = {}
    out = (SCENARIO / "K03_KingdomsNeural.asset").read_text().split("  title:")[0].replace("K03_KingdomsNeural", "K05_BoardNeural")
    out += "  title: K05 Board neural\n  scene: Assets/Student/Scenes/KingdomsNeural.unity\n  set: []\n  variants:\n"
    for name, parent, changes, meal in VARIANTS:
        values[name] = {**(values[parent] if parent else A), **changes}
        out += f"  - name: {name}\n    brain: \n    tier: T2\n    set:\n"
        for army in ("red", "blue"):
            for key, path in PATHS.items():
                out += f"    - path: {army}/{path}\n      value: {values[name][key]}\n"
            if "moveCost" in values[name]:
                out += f"    - path: {army}/{MOVE}\n      value: {values[name]['moveCost']}\n"
        if name in NOMUT:
            out += "    - path: World/noMutation\n      value: true\n"
        if meal is not None:
            out += f"    - path: {GRASS}\n      value: {meal}\n"
        out += "    remove: []\n"
    out += "  seeds: " + "".join(struct.pack("<i", n).hex() for n in (1, 2, 3)) + "\n  ticks: 5000\n  brain: \n  expect:\n  - invariants\n  tier: T2\n"
    (SCENARIO / "K05_BoardNeural.asset").write_text(out)
    print(f"{len(VARIANTS)} variants written")


if __name__ == "__main__":
    main()
