"""Takeoff rate of an army on the board: how often does a population leave the floor and stay away?  (stdlib only)

Usage, from anywhere:
    python3 Tools/Evolution/board_takeoff.py "K05_BoardNeural-r3_*" "K05_BoardNeural-r2_low-s*" ...   # run folders, globs or name prefixes
    options: --factor 1.5          takeoff threshold, times the floor
             --timings FILE.json   {run folder name: wall-clock seconds}, adds timing lines
             --min-stretch N --min-gen G   the stretch and generation conditions above (T3b rule: 0 and 0)
             --max-t N             ignore stats.csv rows and events with t > N: every takeoff number is then "within N ticks"
                                   (T3b: 5000, so 8000-tick and 5000-tick runs are comparable; "last row" = the last row <= N)
             --expect-ticks N      fail if a run did not reach N ticks
Same run-finding rules as board_demography.py (the newest folder of a variant and seed wins).

Definitions (stats.csv rows, every 100 ticks):
  takeoff     an army takes off in a run when its population is >= factor x its floor from some row to the LAST row,
              that stretch lasts >= --min-stretch ticks (default 1000) and its mean generation in the last row is
              >= --min-gen (default 5).  --min-stretch 0 --min-gen 0 is the T3b rule.
  takeoff time  the tick of the first such row (the earliest row from which the condition holds to the end).
Per config and army: takeoffs / runs, rate with a 95 % Wilson interval, median takeoff tick. Per config also the rate of
"any army takes off" and "both armies take off" over runs, with the same interval.
For army-runs that took off, pooled over them: mean of the final <army>_mean_gen, and from the death rows the share of
dead soldiers that ate >= 1 meal (death "food" >= 1) and the starvation share of deaths, for generation 0 and for
generation >= 11 (a learning indicator: it should rise if soldiers learn to eat). n = number of deaths in the group.
With --timings: ms per 1000 soldier-ticks (as in board_demography.py), mean wall-clock of runs with a takeoff vs without,
and "projected seconds for a 10 000-tick run with takeoff" = mean over the takeoff runs of wall-clock x 10000 / ticks the run
was actually run for (a linear scaling; population, not ticks, drives the cost, so this is only indicative). Timing lines always
use the whole run (not cut by --max-t), because the wall-clock covers the whole run.
The override check of board_demography.py is applied to every run; exit code 1 on a mismatch or on failures > 0.
"""

import argparse
import csv
import json
import math
import statistics
import sys
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from board_demography import check_overrides, find_runs  # noqa: E402

ARMIES = ("red", "blue")
LATE_GEN = 11


def wilson(k, n, z=1.96):
    """95 % Wilson score interval for k successes in n trials."""
    if n == 0:
        return 0.0, 0.0, 0.0
    p = k / n
    d = 1 + z * z / n
    centre = (p + z * z / (2 * n)) / d
    half = z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n)) / d
    return p, max(0.0, centre - half), min(1.0, centre + half)


def rate(k, n):
    p, lo, hi = wilson(k, n)
    return f"{k}/{n} = {p:.2f} [{lo:.2f}, {hi:.2f}]"


def takeoff_tick(ticks, pops, floor, factor):
    """Tick of the first row from which pop >= factor x floor holds to the last row, or None."""
    limit = factor * floor
    first = None
    for t, p in zip(reversed(ticks), reversed(pops)):
        if p < limit:
            break
        first = t
    return first


def load(run, factor, max_t, min_stretch, min_gen):
    info = json.loads((run / "run_info.json").read_text())
    summary = json.loads((run / "summary.json").read_text())
    with open(run / "stats.csv", newline="") as f:
        stats = list(csv.DictReader(f))
    full = stats
    stats = [r for r in stats if float(r["t"]) <= max_t]
    ticks = [float(r["t"]) for r in stats]
    res = dict(full_t=float(full[-1]["t"]), variant=info.get("variant") or run.name, seed=summary["seed"], failures=summary.get("failures", 0),
               problems=check_overrides(info), run=run.name, last_t=ticks[-1], sha=summary.get("events_sha"), armies={})
    for sp in ARMIES:
        floor = float(info["settings"][f"{sp}/Life/FloorRule/floor"])
        pops = [float(r[f"{sp}_pop"]) for r in stats]
        fpops = [float(r[f"{sp}_pop"]) for r in full]
        fticks = [float(r["t"]) for r in full]
        gen = float(stats[-1][f"{sp}_mean_gen"])
        first = takeoff_tick(ticks, pops, floor, factor)
        if first is not None and (ticks[-1] - first < min_stretch or gen < min_gen):
            first = None
        res["armies"][sp] = dict(floor=floor, takeoff=first, final_gen=gen, final_pop=pops[-1],
                                 soldier_ticks=sum(p * (b - a) for p, a, b in zip(fpops, [0.0] + fticks, fticks)))
    return res


def death_groups(run, sp, max_t):
    """{'g0': [dead soldiers of generation 0], 'late': [generation >= LATE_GEN]} as (ate, starved) pairs."""
    groups = {"g0": [], "late": []}
    with open(run / "events.jsonl") as f:
        for line in f:
            e = json.loads(line)
            if e["kind"] != "death" or e.get("species") != sp or e["t"] > max_t:
                continue
            g = e.get("gen", 0)
            key = "g0" if g == 0 else "late" if g >= LATE_GEN else None
            if key:
                groups[key].append((e.get("food", 0) >= 1, e.get("cause") == "starvation"))
    return groups


def median_tick(values):
    return f"{statistics.median(values):.0f}" if values else "-"


def report(config, runs, folders, timings, factor, max_t):
    n = len(runs)
    seeds = ", ".join(str(r["seed"]) for r in runs)
    lines = [f"### {config} ({n} runs: seeds {seeds}; rows up to t = {int(min(r['last_t'] for r in runs))}; takeoff = pop >= {factor} x floor to the last row)", "",
             "| army | takeoffs / runs, rate [95 % Wilson] | median takeoff tick | seed:takeoff tick (final mean gen, final pop) |", "|---|---|---|---|"]
    took = {sp: [r for r in runs if r["armies"][sp]["takeoff"] is not None] for sp in ARMIES}
    for sp in ARMIES:
        ts = [r["armies"][sp]["takeoff"] for r in took[sp]]
        lines.append(f"| {sp} | {rate(len(took[sp]), n)} | {median_tick(ts)} | "
                     f"{', '.join(f's{r['seed']}:{int(t)} (gen {r['armies'][sp]['final_gen']:.0f}, pop {r['armies'][sp]['final_pop']:.0f})' for r, t in zip(took[sp], ts)) or '-'} |")
    anyk = [r for r in runs if any(r["armies"][sp]["takeoff"] is not None for sp in ARMIES)]
    both = [r for r in runs if all(r["armies"][sp]["takeoff"] is not None for sp in ARMIES)]
    lines += ["", f"p(any army takes off) = {rate(len(anyk), n)}; p(both) = {rate(len(both), n)}", ""]

    lines += ["Armies that took off (pooled over army-runs; learning indicator from the death rows):", "",
              f"| army | army-runs | final mean gen | gen 0: n deaths, ate >= 1, starved | gen >= {LATE_GEN}: n deaths, ate >= 1, starved |",
              "|---|---|---|---|---|"]
    for sp in ARMIES:
        if not took[sp]:
            lines.append(f"| {sp} | 0 | - | - | - |")
            continue
        pooled = {"g0": [], "late": []}
        for r in took[sp]:
            for k, v in death_groups(folders[r["run"]], sp, max_t).items():
                pooled[k] += v
        cells = [f"{len(v)}, {sum(a for a, _ in v) / len(v):.2f}, {sum(s for _, s in v) / len(v):.2f}" if v else "0, -, -"
                 for v in (pooled["g0"], pooled["late"])]
        gens = [r["armies"][sp]["final_gen"] for r in took[sp]]
        lines.append(f"| {sp} | {len(took[sp])} | {statistics.mean(gens):.1f} | {cells[0]} | {cells[1]} |")

    timed = [r for r in runs if r["run"] in timings]
    if timed:
        ticks = sum(sum(a["soldier_ticks"] for a in r["armies"].values()) for r in timed)
        secs = {r["run"]: timings[r["run"]] for r in timed}
        yes = [secs[r["run"]] for r in timed if r in anyk]
        no = [secs[r["run"]] for r in timed if r not in anyk]
        mean = lambda xs: f"{statistics.mean(xs):.1f} s (n {len(xs)}, max {max(xs):.1f})" if xs else "-"
        lines += ["", f"ms per 1000 soldier-ticks: {1000 * sum(secs.values()) / (ticks / 1000):.2f}. "
                  f"Mean wall-clock, run with a takeoff: {mean(yes)}; run without: {mean(no)}."]
        scaled = [secs[r["run"]] * 10000 / r["full_t"] for r in timed if r in anyk]
        proj = f"{statistics.mean(scaled):.0f} s" if scaled else "n/a (no takeoff run)"
        lines[-1] += f" Run lengths in the timings: {sorted({int(r['full_t']) for r in timed})}."
        lines.append(f"**Projected seconds for a 10 000-tick run with takeoff: {proj}**")
    bad = [f"{r['run']}: {p}" for r in runs for p in r["problems"]] + [f"{r['run']}: failures {r['failures']}" for r in runs if r["failures"]]
    lines += ["", f"Failures 0 and override check: {'OK' if not bad else 'FAILED'}.", *[f"- {b}" for b in bad], ""]
    return lines, bool(bad)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("runs", nargs="*")
    ap.add_argument("--factor", type=float, default=1.5)
    ap.add_argument("--timings")
    ap.add_argument("--min-stretch", type=float, default=1000)
    ap.add_argument("--min-gen", type=float, default=5)
    ap.add_argument("--max-t", type=float, default=float("inf"))
    ap.add_argument("--expect-ticks", type=int)
    args = ap.parse_args()
    timings = {Path(k).name: v for k, v in json.loads(Path(args.timings).read_text()).items()} if args.timings else {}
    folders = {r.name: r for r in find_runs(args.runs)}
    if not folders:
        sys.exit("no run folders found")
    latest = {}
    for name, folder in sorted(folders.items()):             # sorted by name = by start time: the newest of a config and seed wins
        res = load(folder, args.factor, args.max_t, args.min_stretch, args.min_gen)
        latest[(res["variant"], res["seed"])] = res
    by_config = defaultdict(list)
    for (variant, _), res in sorted(latest.items()):
        by_config[variant].append(res)
    failed = False
    for config, rs in by_config.items():
        lines, bad = report(config, rs, folders, timings, args.factor, args.max_t)
        print("\n".join(lines))
        failed |= bad
        if args.expect_ticks:
            short = [r["run"] for r in rs if r["full_t"] < args.expect_ticks - 100]
            if short:
                print(f"- TOO SHORT: {short}")
                failed = True
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
