"""Writes Assets/Student/Scenarios/K04_KingdomsGarden.asset: one variant per source run (the common garden's evolved group).

Usage: python3 Tools/Evolution/make_garden_scenario.py RUN_FOLDER ...     (the source runs, e.g. the K03 cap20 runs)
       python3 Tools/Evolution/make_garden_scenario.py --board RUN_FOLDER ...   (T4a: writes K06_BoardGarden.asset instead)
--board: scene KingdomsBoardGarden.unity; the scenario's settings are those of the K05 variant r4_d100_c100 (read from
K05_BoardNeural.asset) except initialPopulation 45 (3 cohorts of about 15), floor 0 and cap 100; 3000 ticks, seeds 1-3.
A source run of the K05 variant r4_d100_c100_nomut becomes a variant named nomut-src-... that also sets World/noMutation true (as the
K05 nomut variant does), so its garden has no mutation; the others are named src-... Every variant sets the gene's source run on both armies; the scenario sets the garden rules (3 x 10 soldiers per army,
floor 0, cap 60, 3000 ticks, seeds 1-3) and the K03 settings the source runs used (maturity 50, kill chance 0.25).
"""

import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCENARIO = ROOT / "Assets/Student/Scenarios"


def entries(items, indent):
    return "".join(f"{indent}- path: {sp}/{p}\n{indent}  value: {v}\n" for sp in ("red", "blue") for p, v in items)


BOARD_VARIANT = "r4_d100_c100"
BOARD_GARDEN = {"Species/initialPopulation": 45, "FloorRule/floor": 0, "CapRule/cap": 100}


def board_rules():
    """[(path, value)] of the K05 variant BOARD_VARIANT with the garden's population, floor and cap in place of its own."""
    text = (SCENARIO / "K05_BoardNeural.asset").read_text()
    block = text.split(f"  - name: {BOARD_VARIANT}\n", 1)[1].split("    remove:", 1)[0]
    pairs = re.findall(r"^    - path: (\S+)\n      value: (.*)$", block, re.M)
    if not pairs:
        sys.exit(f"no settings found for variant {BOARD_VARIANT} in K05_BoardNeural.asset")
    out = []
    for path, value in pairs:
        key = path.split("/", 1)[1] if "/" in path and path.split("/", 1)[0] in ("red", "blue") else None
        out.append((path, BOARD_GARDEN.get(key, value)))
    for key in BOARD_GARDEN:                                     # a garden key the variant did not set
        for sp in ("red", "blue"):
            if not any(p == f"{sp}/{key}" for p, _ in out):
                out.append((f"{sp}/{key}", BOARD_GARDEN[key]))
    return out


def main():
    board = "--board" in sys.argv[1:]
    runs = sorted(Path(r).resolve() for r in sys.argv[1:] if r != "--board")
    if not runs:
        sys.exit(__doc__)
    if board:
        head = (SCENARIO / "K05_BoardNeural.asset").read_text().split("  title:")[0].replace("K05_BoardNeural", "K06_BoardGarden")
        out = head + "  title: K06 Board garden\n  scene: Assets/Student/Scenes/KingdomsBoardGarden.unity\n  set:\n"
        out += "".join(f"  - path: {p}\n    value: {v}\n" for p, v in board_rules()) + "  variants:\n"
        nomut = 0
        for r in runs:
            no_mutation = r.name.split("-")[1].endswith("_nomut")
            nomut += no_mutation
            out += f"  - name: {'nomut-' if no_mutation else ''}src-{r.name.split('-', 1)[1]}\n    brain: \n    tier: T2\n    set:\n"
            out += entries([("Brain/GardenNeuralGenomeGene/sourceRun", r.relative_to(ROOT))], "    ")
            out += "    - path: World/noMutation\n      value: true\n" if no_mutation else ""
            out += "    remove: []\n"
        out += "  seeds: " + "".join(struct.pack("<i", n).hex() for n in (1, 2, 3)) + "\n  ticks: 3000\n  brain: \n  expect:\n  - invariants\n  tier: T2\n"
        (SCENARIO / "K06_BoardGarden.asset").write_text(out)
        print(f"{len(runs)} variants written to K06_BoardGarden.asset ({len(runs) - nomut} full, {nomut} no-mutation)")
        return
    head = (SCENARIO / "K03_KingdomsNeural.asset").read_text().split("  title:")[0].replace("K03_KingdomsNeural", "K04_KingdomsGarden")
    rules = [("MatingRule/maturity", 50), ("Diet/killChance", 0.25), ("Species/initialPopulation", 30), ("FloorRule/floor", 0), ("CapRule/cap", 60)]
    out = head + "  title: K04 Kingdoms garden\n  scene: Assets/Student/Scenes/KingdomsGarden.unity\n  set:\n" + entries(rules, "  ") + "  variants:\n"
    for r in runs:
        rel = r.relative_to(ROOT)
        out += f"  - name: src-{r.name.split('-', 1)[1]}\n    brain: \n    tier: T2\n    set:\n"
        out += entries([("Brain/GardenNeuralGenomeGene/sourceRun", rel)], "    ") + "    remove: []\n"
    out += "  seeds: " + "".join(struct.pack("<i", n).hex() for n in (1, 2, 3)) + "\n  ticks: 3000\n  brain: \n  expect:\n  - invariants\n  tier: T2\n"
    (SCENARIO / "K04_KingdomsGarden.asset").write_text(out)
    print(f"{len(runs)} variants written")


if __name__ == "__main__":
    main()
