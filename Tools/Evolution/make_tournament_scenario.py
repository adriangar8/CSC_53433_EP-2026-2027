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

Usage (T6, the tournament stage of run_board.sh): python3 Tools/Evolution/make_tournament_scenario.py --board [--list FILE] RUN_FOLDER ...
RUN_FOLDER: the source runs (extended K05 runs that take off at their end). For a source with tag <arm>-s<seed> (e.g. r4_d100_c100-s1)
the armies are Logs/EvoSim/armies/<tag>-a1000.json, -a3000.json, -a10000.json (written by export_army.py; a missing file = army skipped,
and every variant that needs it, which is printed). Writes K07_Tournament.asset (seeds 1-5, 1100 ticks) and K07_TournamentControl.asset
(one variant, founders_v_founders_Ared-control, seeds 1-30); --list FILE gets one line "asset variant seeds ticks" per variant.
Variant names: <A>_v_<B>_A<red|blue>-<tag>, A being the army on that side (a10000, a3000, a1000, founders; B may also be nobody: the other
army has initialPopulation 0). Per source of r4_d100_c100: a1000, a3000, a10000 vs founders; a10000 vs a3000, a10000 vs a1000, a3000 vs a1000;
a10000 vs nobody; each with both assignments. A source of r4_d100_c100_nomut: a10000 vs founders and a10000 vs a3000, both assignments.
--long-ticks L (default 10000) --armies DIR (default Logs/EvoSim/armies): the sources were extended to L ticks and their armies are in DIR.
For L > 10000 the pairings are those above plus: r4_d100_c100: every age above 10000 (a30000, ..., a<L>) v founders, a<L> v a10000, a<L> v a3000,
a<L> v nobody; _nomut: a<L> v founders, a<L> v a10000. Contact (T6b): a<L> v founders and a<L> v a10000 for both arms in addition.

T6b: python3 Tools/Evolution/make_tournament_scenario.py --contact [--list FILE] RUN_FOLDER ... writes K08_Contact.asset (the same armies, the
scenario sets ContactStart/width to 10 or 25 per variant: both armies start within that many meters of the border on their own side; per
r4_d100_c100 source a10000 v founders, a3000 v founders, a10000 v a3000, per _nomut source a10000 v founders; both assignments; seeds 1-5, 1100
ticks) and K08_ContactControl.asset (founders v founders at both widths, seeds 1-30). Names: <A>_v_<B>_A<red|blue>_w<width>-<tag>.
"""

import struct
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))      # python3 -I does not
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


def asset_text(asset, title, variants, seeds, ticks):
    """Text of a scenario asset. variants: (name, red file, red label, blue file, blue label, [extra (path, value)])."""
    head = (SCENARIO / "K05_BoardNeural.asset").read_text().split("  title:")[0].replace("K05_BoardNeural", asset)
    out = head + f"  title: {title}\n  scene: Assets/Student/Scenes/KingdomsTournament.unity\n  set:\n"
    out += "".join(f"  - path: {p}\n    value: {v}\n" for p, v in rules()) + "  variants:\n"
    for name, rf, rl, bf, bl, extra in variants:
        out += f"  - name: {name}\n    brain: \n    tier: T2\n    set:\n"
        for army, f, label in (("red", rf, rl), ("blue", bf, bl)):
            out += f"    - path: {army}/Brain/ArmyGenomeGene/armyFile\n      value: {f}\n"
            out += f"    - path: {army}/Brain/ArmyGenomeGene/originLabel\n      value: {label}\n"
        out += "".join(f"    - path: {p}\n      value: {v}\n" for p, v in extra)
        out += "    remove:\n    - Phases/Breed\n"
    out += "  seeds: " + "".join(struct.pack("<i", n).hex() for n in seeds) + f"\n  ticks: {ticks}\n  brain: \n  expect:\n  - invariants\n  tier: T2\n"
    return out


ARMY_DIR = "Logs/EvoSim/armies"
LONG = 10000
FULL_PAIRS = [("a1000", "founders"), ("a3000", "founders"), ("a10000", "founders"), ("a10000", "a3000"), ("a10000", "a1000"), ("a3000", "a1000"),
              ("a10000", "nobody")]
NOMUT_PAIRS = [("a10000", "founders"), ("a10000", "a3000")]
AGES = (30000, 100000, 300000, 1000000)        # the exported ages above 10000 (run_board.sh age_list), then a<L> itself


def long_pairs(pairs, extra_long, between=True):
    """pairs (the L = 10000 pairings) plus, when LONG > 10000, the pairings of a<LONG> and the ages between: [(age v founders)..., extra_long]."""
    if LONG <= 10000:
        return pairs
    top = f"a{LONG}"
    ages = [f"a{x}" for x in AGES if x < LONG and between] + [top]
    return pairs + [p for p in [(x, "founders") for x in ages] + [(top, b) for b in extra_long] if p not in pairs]


def board(runs, list_file):
    """K07_Tournament.asset and K07_TournamentControl.asset for the source runs; the lines of the variants list."""
    variants, skipped, tags = [], [], {}
    for r in sorted(Path(r).resolve() for r in runs):
        tag = "-".join(r.name.split("-")[1:-2])
        if tag in tags:
            sys.exit(f"two source runs with the tag {tag}: {tags[tag]} and {r}")
        tags[tag] = r
        nomut = tag.split("-")[0].endswith("_nomut")
        for a, b in long_pairs(NOMUT_PAIRS, ["a10000"], False) if nomut else long_pairs(FULL_PAIRS, ["a10000", "a3000", "nobody"]):
            files = {x: f"{ARMY_DIR}/{tag}-{x}.json" if x != "founders" and x != "nobody" else "" for x in (a, b)}
            missing = [x for x in (a, b) if files[x] and not (ROOT / files[x]).exists()]
            if missing:
                skipped.append(f"{tag}: {a} vs {b} skipped, no army file for {', '.join(missing)}")
                continue
            for side in ("red", "blue"):
                mine, other = (a, b) if side == "red" else (b, a)
                label = lambda x: "founder" if x in ("founders", "nobody") else x
                extra = [(f"{'blue' if side == 'red' else 'red'}/Species/initialPopulation", 0)] if b == "nobody" else []
                variants.append((f"{a}_v_{b}_A{side}-{tag}", files[mine], label(mine), files[other], label(other), extra))
    seeds, ticks = (1, 2, 3, 4, 5), 1100
    (SCENARIO / "K07_Tournament.asset").write_text(asset_text("K07_Tournament", "K07 Tournament", variants, seeds, ticks))
    control = [("founders_v_founders_Ared-control", "", "founder", "", "founder", [])]
    (SCENARIO / "K07_TournamentControl.asset").write_text(asset_text("K07_TournamentControl", "K07 Tournament control", control, range(1, 31), ticks))
    if list_file:
        lines = [f"K07_Tournament {v[0]} {' '.join(map(str, seeds))} {ticks}" for v in variants]
        lines.append(f"K07_TournamentControl {control[0][0]} {' '.join(map(str, range(1, 31)))} {ticks}")
        Path(list_file).write_text("\n".join(lines) + "\n")
    print("\n".join(skipped))
    print(f"{len(variants)} variants of {len(tags)} sources written to K07_Tournament.asset (seeds 1-5, {ticks} ticks), "
          f"1 to K07_TournamentControl.asset (seeds 1-30); {len(skipped)} pairings skipped")


CONTACT_WIDTHS = (10, 25)
CONTACT_PAIRS = [("a10000", "founders"), ("a3000", "founders"), ("a10000", "a3000")]
CONTACT_NOMUT_PAIRS = [("a10000", "founders")]


def contact(runs, list_file):
    """K08_Contact.asset and K08_ContactControl.asset (T6b): the T6 armies, both armies starting within w meters of the border (ContactStart)."""
    variants, skipped, tags = [], [], {}
    for r in sorted(Path(r).resolve() for r in runs):
        tag = "-".join(r.name.split("-")[1:-2])
        tags[tag] = r
        nomut = tag.split("-")[0].endswith("_nomut")
        for a, b in long_pairs(CONTACT_NOMUT_PAIRS, ["a10000"], False) if nomut else long_pairs(CONTACT_PAIRS, ["a10000"], False):
            files = {x: f"{ARMY_DIR}/{tag}-{x}.json" if x != "founders" else "" for x in (a, b)}
            missing = [x for x in (a, b) if files[x] and not (ROOT / files[x]).exists()]
            if missing:
                skipped.append(f"{tag}: {a} vs {b} skipped, no army file for {', '.join(missing)}")
                continue
            for w in CONTACT_WIDTHS:
                for side in ("red", "blue"):
                    mine, other = (a, b) if side == "red" else (b, a)
                    label = lambda x: "founder" if x == "founders" else x
                    variants.append((f"{a}_v_{b}_A{side}_w{w}-{tag}", files[mine], label(mine), files[other], label(other), [("ContactStart/width", w)]))
    seeds, ticks = (1, 2, 3, 4, 5), 1100
    (SCENARIO / "K08_Contact.asset").write_text(asset_text("K08_Contact", "K08 Contact", variants, seeds, ticks))
    control = [(f"founders_v_founders_Ared_w{w}-control", "", "founder", "", "founder", [("ContactStart/width", w)]) for w in CONTACT_WIDTHS]
    (SCENARIO / "K08_ContactControl.asset").write_text(asset_text("K08_ContactControl", "K08 Contact control", control, range(1, 31), ticks))
    if list_file:
        lines = [f"K08_Contact {v[0]} {' '.join(map(str, seeds))} {ticks}" for v in variants]
        lines += [f"K08_ContactControl {v[0]} {' '.join(map(str, range(1, 31)))} {ticks}" for v in control]
        Path(list_file).write_text("\n".join(lines) + "\n")
    print("\n".join(skipped))
    print(f"{len(variants)} variants of {len(tags)} sources written to K08_Contact.asset (seeds 1-5, {ticks} ticks), {len(control)} to "
          f"K08_ContactControl.asset (seeds 1-30); {len(skipped)} pairings skipped")


def arg(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


def main():
    global ARMY_DIR, LONG
    ARMY_DIR, LONG = arg("--armies", ARMY_DIR).rstrip("/"), int(arg("--long-ticks", LONG))
    if "--board" in sys.argv or "--contact" in sys.argv:
        valued = ("--list", "--armies", "--long-ticks")
        rest = [x for i, x in enumerate(sys.argv[1:], 1) if x not in ("--board", "--contact") + valued and sys.argv[i - 1] not in valued]
        return (board if "--board" in sys.argv else contact)(rest, arg("--list", None))
    late, early = arg("--late", "Logs/EvoSim/armies/late-s10.json"), arg("--early", "Logs/EvoSim/armies/early-s10.json")
    have = lambda f: (ROOT / f).exists()
    # (name, red file, red label, blue file, blue label); an empty file is the standard founder pool
    variants = [("founders_vs_founders", "", "founder", "", "founder"),
                ("late_red_vs_founders_blue", late, "late", "", "founder"),
                ("founders_red_vs_late_blue", "", "founder", late, "late")]
    if have(early):
        variants.append(("late_vs_early", late, "late", early, "early"))
    (SCENARIO / "K07_Tournament.asset").write_text(asset_text("K07_Tournament", "K07 Tournament", [v + ([],) for v in variants], (1, 2, 3), 3000))
    print(f"{len(variants)} variants written to K07_Tournament.asset")


if __name__ == "__main__":
    main()
