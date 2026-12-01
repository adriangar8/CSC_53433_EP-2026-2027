"""Board demography: does each army reproduce, or only survive on floor immigrants?  (stdlib only)

Usage, from anywhere:
    python3 Tools/Evolution/board_demography.py                          # every Logs/EvoSim/runs/K05_BoardNeural-*
    python3 Tools/Evolution/board_demography.py RUN_FOLDER ...           # run folders
    python3 Tools/Evolution/board_demography.py "K05_BoardNeural-m20-s*"  # a glob or a name prefix, under Logs/EvoSim/runs
    options: --warmup 2000 (births and immigrants count from t > warmup; use 0 for whole-run totals)

One markdown table per variant, pooled over its seeds (a rerun of the same variant and seed: the newest folder is used),
one row per army:
  final pop            mean over seeds of the population at the last tick (summary.json)
  births, immigrants   sums over seeds of the birth / immigrant events with t > warmup (events.jsonl)
  births > immigr.     seeds where births > immigrants after the warm-up, out of all seeds
  starvation share     starvation deaths / all deaths, whole run
  kills                deaths in the other army whose "killer" is a soldier of this army (events.jsonl), summed over seeds
  meals/tick           mean of <army>_nn_meals_per_tick over every stats.csv row (a window average, rows every 100 ticks)
  max gen              largest <army>_max_gen
  at floor             share of stats.csv rows (every 100 ticks) where the population is at or below the floor
Below each table: the red/blue kill ratio and the override check. The override check compares run_info.json "overrides"
with "settings" (what the World really held) and, for K05, requires all eight values on both armies; exit code 1 on a mismatch.
"""

import argparse
import csv
import glob
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RUNS = ROOT / "Logs/EvoSim/runs"
K05_KEYS = ["Species/initialPopulation", "FloorRule/floor", "CapRule/cap", "MatingRule/maturity", "MatingRule/mateEnergy",
            "Diet/killChance", "Stats/Metabolism/baseCost", "Stats/Energy/start"]


def find_runs(args):
    """Run folders for the arguments: a folder, a glob, or a name prefix (searched under Logs/EvoSim/runs)."""
    found = []
    for a in args or ["K05_BoardNeural-"]:
        p = Path(a)
        if p.is_dir() and (p / "summary.json").exists():
            found.append(p.resolve())
            continue
        pattern = a if any(c in a for c in "*?[") else a + "*"
        found += [Path(m).resolve() for m in glob.glob(str(RUNS / pattern)) + glob.glob(pattern) if (Path(m) / "summary.json").exists()]
    return sorted(set(found), key=lambda r: r.name)


def check_overrides(info):
    """Problems of one run: an override missing from settings or with another value, or (K05) a missing override."""
    problems = []
    settings = info.get("settings") or {}
    overrides = info.get("overrides") or {}
    for path, value in overrides.items():
        if path == "brain" or path.startswith("remove:"):
            continue
        head, _, rest = path.partition("/")
        keys = [k for k in settings if k == path or (k.startswith(head + "/") and k.endswith("/" + rest))]
        if len(keys) != 1:
            problems.append(f"{path}: {len(keys)} matching settings")
        elif not same(settings[keys[0]], value):
            problems.append(f"{path}: override {value} but the World holds {settings[keys[0]]}")
    if str(info.get("scenario", "")).startswith("K05"):
        for army in ("red", "blue"):
            for k in K05_KEYS:
                if f"{army}/{k}" not in overrides:
                    problems.append(f"{army}/{k}: not applied")
    return problems


def same(a, b):
    try:
        return abs(float(a) - float(b)) < 1e-9
    except (TypeError, ValueError):
        return str(a) == str(b)


def analyse(run, warmup):
    """Per-army measures of one run folder."""
    info = json.loads((run / "run_info.json").read_text())
    summary = json.loads((run / "summary.json").read_text())
    events = [json.loads(line) for line in open(run / "events.jsonl")]
    with open(run / "stats.csv", newline="") as f:
        stats = list(csv.DictReader(f))
    species_of = {e["id"]: e["species"] for e in events if e["kind"] in ("founder", "immigrant", "birth")}
    kills = defaultdict(int)
    for e in events:
        if e["kind"] == "death" and e.get("killer") is not None:
            kills[species_of.get(e["killer"])] += 1
    out = {}
    for sp in sorted(summary["species"]):
        mine = [e for e in events if e.get("species") == sp]
        deaths = [e for e in mine if e["kind"] == "death"]
        floor = float(info["settings"][f"{sp}/Life/FloorRule/floor"])
        pops = [float(r[f"{sp}_pop"]) for r in stats]
        out[sp] = dict(
            pop_final=summary["species"][sp]["pop_final"],
            births=sum(1 for e in mine if e["kind"] == "birth" and e["t"] > warmup),
            immigrants=sum(1 for e in mine if e["kind"] == "immigrant" and e["t"] > warmup),
            starved=sum(1 for e in deaths if e.get("cause") == "starvation"), deaths=len(deaths),
            kills=kills[sp], meals=[float(r[f"{sp}_nn_meals_per_tick"]) for r in stats],
            max_gen=max(int(r[f"{sp}_max_gen"]) for r in stats), at_floor=sum(p <= floor for p in pops), rows=len(pops))
    return dict(variant=info.get("variant") or run.name, seed=summary["seed"], failures=summary.get("failures", 0),
                problems=check_overrides(info), armies=out, run=run.name)


def ratio(a, b):
    return "-" if a == b == 0 else "inf" if b == 0 else f"{a / b:.2f}"


def table(variant, runs, warmup):
    n = len(runs)
    lines = [f"### {variant} ({n} seeds: {', '.join(str(r['seed']) for r in runs)}; births and immigrants after t > {warmup})", "",
             "| army | final pop | births | immigrants | births > immigr. | starvation share | kills | meals/tick | max gen | at floor |",
             "|---|---|---|---|---|---|---|---|---|---|"]
    kills = {}
    for sp in ("red", "blue"):
        a = [r["armies"][sp] for r in runs]
        deaths = sum(x["deaths"] for x in a)
        meals = [m for x in a for m in x["meals"]]
        kills[sp] = sum(x["kills"] for x in a)
        lines.append(
            f"| {sp} | {sum(x['pop_final'] for x in a) / n:.1f} | {sum(x['births'] for x in a)} | {sum(x['immigrants'] for x in a)} "
            f"| {sum(x['births'] > x['immigrants'] for x in a)}/{n} | {sum(x['starved'] for x in a) / max(deaths, 1):.2f} "
            f"| {kills[sp]} | {sum(meals) / max(len(meals), 1):.4f} | {max(x['max_gen'] for x in a)} "
            f"| {sum(x['at_floor'] for x in a) / max(sum(x['rows'] for x in a), 1):.2f} |")
    bad = [f"{r['run']}: {p}" for r in runs for p in r["problems"]] + [f"{r['run']}: failures {r['failures']}" for r in runs if r["failures"]]
    lines += ["", f"red/blue kill ratio: {ratio(kills['red'], kills['blue'])} ({kills['red']}/{kills['blue']}). "
              f"Override check: {'OK' if not bad else 'FAILED'}.", *[f"- {b}" for b in bad], ""]
    return lines, bool(bad)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("runs", nargs="*")
    ap.add_argument("--warmup", type=int, default=2000)
    args = ap.parse_args()
    runs = find_runs(args.runs)
    if not runs:
        sys.exit("no run folders found")
    latest = {}
    for r in runs:                                     # sorted by name = by start time: the newest of a variant and seed wins
        res = analyse(r, args.warmup)
        latest[(res["variant"], res["seed"])] = res
    by_variant = defaultdict(list)
    for (variant, _), res in sorted(latest.items()):
        by_variant[variant].append(res)
    failed = False
    for variant, rs in by_variant.items():
        lines, bad = table(variant, rs, args.warmup)
        print("\n".join(lines))
        failed |= bad
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
