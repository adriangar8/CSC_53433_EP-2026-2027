#!/usr/bin/env python3
"""Where do the soldiers stand?  Reads the BoardProbe columns of stats.csv (stdlib only).

Usage, from anywhere:
    python3 Tools/Evolution/board_probe.py K05_BoardNeural-r4_d100_c100-s10 "K05_BoardNeural-r4_d100_c100_nomut-s10*"
    options: --max-t N     ignore stats.csv rows with t > N
             --armies a,b  the armies (default: every <army>_pb_n column found)
Run folders, globs or name prefixes, as in board_demography.py (the newest folder of a name wins when a prefix matches
several with the same variant and seed; give the full folder name to be exact).

Per run and army, over each third of the run (first, middle, last third of the ticks of stats.csv; every row is a window
of the probe's samples, so the thirds add up the rows' counts), the table prints:
  turtle   (own_castle / n) / castle_area_share      1 = as often in its castles as the area alone would give, >1 = turtling
  garden   (garden / n) / garden_area_share          same for the gardens
  hungry / sated  share of the hungry (energy < 30 % of max) and of the sated (>= 70 %) soldier-samples that are in a garden
  near / far      share of the soldier-samples with an enemy < 15 m away, resp. >= 40 m away, that are in the own castle
                  (the thresholds are the probe's serialized fields; the script does not know them)
  n, own, gar, hn, hg, sn, sg, nn, no, fn, fo   the raw counts (n, own_castle, garden, hungry_n, hungry_garden, sated_n,
                  sated_garden, near_n, near_own_castle, far_n, far_own_castle)
Runs made with the approach columns (T2b) get a second table per army and third, from the soldiers seen at two samples in a row
(sample interval = --sample-every ticks, the probe's sampleEvery, default 5):
  hungry/sated  outside every garden, by energy class at the first sample: nh/ns the soldier-intervals, then the mean closing
                distance toward the nearest garden (closing / n, m per sample interval; positive = approaching) and in m per tick
  near          soldiers with an enemy < 15 m at the first sample: n and the mean change of the distance to the nearest enemy
                (positive = moved away), m per sample interval and per tick
  speed         for comparison, the mean and the maximum of the <army>_nn_speed column of the rows (m per tick), and the largest
                closing the sample interval allows (that maximum x sample interval); closing means above it are a bug
A share with no samples (0 / 0) prints "-".  Each run is also checked: counts <= n and in the same row, the constants in [0, 1]
and constant over the run; problems are printed at the end of its table and the exit code is 1.
"""
import argparse
import csv
import glob
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from board_demography import find_runs  # noqa: E402

APPROACH = ["out_hungry_n", "out_hungry_closing", "out_sated_n", "out_sated_closing", "near_away_n", "near_away"]
PARTS = ["n", "own_castle", "enemy_castle", "garden", "hungry_n", "hungry_garden", "sated_n", "sated_garden",
         "near_n", "near_own_castle", "far_n", "far_own_castle"]


def ratio(a, b):
    return a / b if b else None


def fmt(x, places=2):
    return "-" if x is None else f"{x:.{places}f}"


def load(run, max_t):
    with open(Path(run) / "stats.csv", newline="") as f:
        rows = [r for r in csv.DictReader(f)]
    rows = [r for r in rows if max_t is None or int(r["t"]) <= max_t]
    return rows


def armies_of(rows, wanted):
    if wanted:
        return wanted
    return sorted(k[:-len("_pb_n")] for k in rows[0] if k.endswith("_pb_n")) if rows else []


def check(rows, army):
    problems = []
    cols = {c: f"{army}_pb_{c}" for c in PARTS}
    for key in ("castle_area_share", "garden_area_share"):
        vals = {r[f"{army}_pb_{key}"] for r in rows if r.get(f"{army}_pb_{key}", "") != ""}
        if not vals:
            problems.append(f"{army}: no {key} column")
        elif len(vals) > 1:
            problems.append(f"{army}: {key} changes during the run: {sorted(vals)}")
        elif not all(0 <= float(v) <= 1 for v in vals):
            problems.append(f"{army}: {key} outside [0, 1]: {sorted(vals)}")
    pairs = [("own_castle", "n"), ("enemy_castle", "n"), ("garden", "n"), ("hungry_n", "n"), ("sated_n", "n"), ("near_n", "n"),
             ("far_n", "n"), ("hungry_garden", "hungry_n"), ("sated_garden", "sated_n"), ("near_own_castle", "near_n"),
             ("far_own_castle", "far_n")]
    for r in rows:
        if r.get(cols["n"], "") == "":
            problems.append(f"{army}: t={r['t']} has no {cols['n']}")
            continue
        v = {c: float(r[col]) for c, col in cols.items()}
        if v["own_castle"] + v["enemy_castle"] + v["garden"] > v["n"]:
            problems.append(f"{army}: t={r['t']} castles + gardens exceed n")
        if v["hungry_n"] + v["sated_n"] > v["n"] or v["near_n"] + v["far_n"] > v["n"]:
            problems.append(f"{army}: t={r['t']} hungry + sated or near + far exceed n")
        for part, whole in pairs:
            if v[part] > v[whole]:
                problems.append(f"{army}: t={r['t']} {part} > {whole}")
    return problems


def approach(rows, army, last, every):
    speeds = [float(r[f"{army}_nn_speed"]) for r in rows if r.get(f"{army}_nn_speed", "") != ""]
    top = max(speeds) if speeds else None
    print(f"      approach ({every} ticks per sample)       hungry: n   closing m/sample  m/tick |  sated: n  closing m/sample  m/tick |"
          f"  near: n  away m/sample  m/tick")
    for i, name in enumerate(("first", "middle", "last")):
        lo, hi = last * i / 3, last * (i + 1) / 3
        part = [r for r in rows if lo < int(r["t"]) <= hi]
        if not part:
            continue
        s = {c: sum(float(r[f"{army}_pb_{c}"]) for r in part) for c in APPROACH}
        cells = []
        for n, total in (("out_hungry_n", "out_hungry_closing"), ("out_sated_n", "out_sated_closing"), ("near_away_n", "near_away")):
            m = ratio(s[total], s[n])
            cells.append(f"{s[n]:7.0f} {fmt(m, 2):>10} {fmt(None if m is None else m / every, 3):>9}")
        print(f"      {name:<8}                              {cells[0]} | {cells[1]} | {cells[2]}")
    if speeds:
        print(f"      speed (nn_speed, m per tick): mean {sum(speeds) / len(speeds):.3f}, max {top:.3f}; "
              f"the largest closing per sample is {top * every:.2f} m")


def table(run, rows, armies, every=5):
    last = max(int(r["t"]) for r in rows)
    print(f"\n{run.name}   rows {len(rows)}, last t {last}")
    print("army  third   ticks           turtle garden  hungry sated | near   far  |"
          "     n   own   gar    hn    hg    sn    sg    nn    no    fn    fo   pop")
    problems = []
    for army in armies:
        cs = ratio(float(rows[-1][f"{army}_pb_castle_area_share"]), 1)
        gs = float(rows[-1][f"{army}_pb_garden_area_share"])
        for i, name in enumerate(("first", "middle", "last")):
            lo, hi = last * i / 3, last * (i + 1) / 3
            part = [r for r in rows if lo < int(r["t"]) <= hi]
            if not part:
                continue
            s = {c: sum(float(r[f"{army}_pb_{c}"]) for r in part) for c in PARTS}
            turtle = ratio(ratio(s["own_castle"], s["n"]) or 0, cs) if s["n"] and cs else None
            garden = ratio(ratio(s["garden"], s["n"]) or 0, gs) if s["n"] and gs else None
            print(f"{army:<5} {name:<7} {int(lo)+1:>5}-{int(hi):<5}  {fmt(turtle):>6} {fmt(garden):>6}  "
                  f"{fmt(ratio(s['hungry_garden'], s['hungry_n'])):>6} {fmt(ratio(s['sated_garden'], s['sated_n'])):>5} | "
                  f"{fmt(ratio(s['near_own_castle'], s['near_n'])):>4} {fmt(ratio(s['far_own_castle'], s['far_n'])):>5} |"
                  f"{s['n']:6.0f}{s['own_castle']:6.0f}{s['garden']:6.0f}{s['hungry_n']:6.0f}{s['hungry_garden']:6.0f}"
                  f"{s['sated_n']:6.0f}{s['sated_garden']:6.0f}{s['near_n']:6.0f}{s['near_own_castle']:6.0f}"
                  f"{s['far_n']:6.0f}{s['far_own_castle']:6.0f}  {part[-1].get(army + '_pop', '')}")
        print(f"      area shares: castles {cs:.4f}, gardens {gs:.4f}")
        if f"{army}_pb_out_hungry_n" in rows[0]:
            approach(rows, army, last, every)
        problems += check(rows, army)
    for p in problems[:20]:
        print("  PROBLEM:", p)
    if len(problems) > 20:
        print(f"  ... {len(problems) - 20} more")
    return not problems


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("runs", nargs="*")
    ap.add_argument("--max-t", type=int, default=None)
    ap.add_argument("--sample-every", type=int, default=5, help="the probe's sampleEvery (default 5)")
    ap.add_argument("--armies", default="")
    a = ap.parse_args()
    runs = find_runs(a.runs)
    if not runs:
        sys.exit("no run folders found")
    ok = True
    for run in runs:
        rows = load(run, a.max_t)
        armies = armies_of(rows, [x for x in a.armies.split(",") if x])
        if not rows or not armies:
            print(f"\n{run.name}: no probe columns (run made without the BoardProbe?)")
            ok = False
            continue
        ok &= table(run, rows, armies, a.sample_every)
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
