"""Writes Assets/Student/Scenarios/K07_Tournament.asset: the tournament pilot (task T5). Do not commit the generated asset.

Usage: python3 Tools/Evolution/make_tournament_scenario.py [--late FILE] [--early FILE]
FILE: army files written by export_army.py, relative to the project root (defaults: Logs/EvoSim/armies/late-s10.json = the
extended s10 run of K05 r4_d100_c100 at its end, early-s10.json = the same army at tick 3000). The variant late_vs_early
is written only when both files exist.

Scene KingdomsTournament.unity (Tools > Kingdoms > Build Tournament Scene). The settings are those of the K05 variant
r4_d100_c100 (board_rules() of make_garden_scenario.py) except 40 soldiers per army, floor 0 (no immigrants), cap 40.
No births: every variant removes the GameObject Phases/Breed (the breed phase), so no egg is laid and no mating cost is paid,
while maturity, mate energy and readiness, hence every network input, stay as in the evolution runs. 3000 ticks, seeds 1-3.
Each variant sets, for both armies, the army file and the origin label of the founders (empty file: the standard pool, "founder").
"""

import struct
import sys
from pathlib import Path

import make_garden_scenario as garden

ROOT = garden.ROOT
SCENARIO = garden.SCENARIO
TOURNAMENT = {"Species/initialPopulation": 40, "FloorRule/floor": 0, "CapRule/cap": 40}


def rules():
    """The K05 r4_d100_c100 settings with the tournament's head count, floor and cap."""
    out = []
    for path, value in garden.board_rules():
        key = path.split("/", 1)[1] if path.split("/", 1)[0] in ("red", "blue") else None
        out.append((path, TOURNAMENT.get(key, value)))
    return out


def arg(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


def main():
    late, early = arg("--late", "Logs/EvoSim/armies/late-s10.json"), arg("--early", "Logs/EvoSim/armies/early-s10.json")
    have = lambda f: (ROOT / f).exists()
    # (name, red file, red label, blue file, blue label); an empty file is the standard founder pool
    variants = [("founders_vs_founders", "", "founder", "", "founder"),
                ("late_red_vs_founders_blue", late, "late", "", "founder"),
                ("founders_red_vs_late_blue", "", "founder", late, "late")]
    if have(early):
        variants.append(("late_vs_early", late, "late", early, "early"))
    head = (SCENARIO / "K05_BoardNeural.asset").read_text().split("  title:")[0].replace("K05_BoardNeural", "K07_Tournament")
    out = head + "  title: K07 Tournament\n  scene: Assets/Student/Scenes/KingdomsTournament.unity\n  set:\n"
    out += "".join(f"  - path: {p}\n    value: {v}\n" for p, v in rules()) + "  variants:\n"
    for name, rf, rl, bf, bl in variants:
        out += f"  - name: {name}\n    brain: \n    tier: T2\n    set:\n"
        for army, f, label in (("red", rf, rl), ("blue", bf, bl)):
            out += f"    - path: {army}/Brain/ArmyGenomeGene/armyFile\n      value: {f}\n"
            out += f"    - path: {army}/Brain/ArmyGenomeGene/originLabel\n      value: {label}\n"
        out += "    remove:\n    - Phases/Breed\n"
    out += "  seeds: " + "".join(struct.pack("<i", n).hex() for n in (1, 2, 3)) + "\n  ticks: 3000\n  brain: \n  expect:\n  - invariants\n  tier: T2\n"
    (SCENARIO / "K07_Tournament.asset").write_text(out)
    print(f"{len(variants)} variants written to K07_Tournament.asset")


if __name__ == "__main__":
    main()
