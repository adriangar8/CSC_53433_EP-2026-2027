"""Prints the tournament curves of K07 runs (task T5): per run, at t = 500 / 1000 / 2000 / 3000.

Usage: python3 Tools/Evolution/tournament_report.py [--ticks 500,1000,2000,3000] RUN_FOLDER ...
Per run and tick: survivors of each army (stats.csv pop), kills of each army (deaths of the other army with cause killed, from
events.jsonl, cumulative), deaths by cause per army (starvation, killed, other; cumulative), births and immigrants (cumulative;
must be 0), and the share of near-enemy samples pb_near_n / pb_n of each army in the window since the previous listed tick
(the probe writes counts per window, so the windows are summed).
"""

import csv
import json
import sys
from pathlib import Path


def report(run, ticks):
    rows = {int(r["t"]): r for r in csv.DictReader(open(run / "stats.csv"))}
    events = [json.loads(l) for l in open(run / "events.jsonl")]
    name = run.name.rsplit("-", 2)
    print(f"\n{name[0].replace('K07_Tournament-', '')} {name[1]}")
    print("   t | survivors r/b | kills r/b | starv r/b | killed r/b | other r/b | births | immig | near share r/b")
    prev = 0
    for t in ticks:
        if t not in rows:
            continue
        r = rows[t]
        count = lambda sp, c: sum(1 for e in events if e["kind"] == "death" and e["t"] <= t and e["species"] == sp
                                  and (e["cause"] if e["cause"] in ("starvation", "killed") else "other") == c)
        births = int(r["red_births"]) + int(r["blue_births"])
        immig = int(r["red_immigrants"]) + int(r["blue_immigrants"])
        share = []
        for sp in ("red", "blue"):
            window = [rows[k] for k in sorted(rows) if prev < k <= t]
            n = sum(float(w[f"{sp}_pb_n"]) for w in window)
            share.append(f"{sum(float(w[f'{sp}_pb_near_n']) for w in window) / n:.2f}" if n else "-")
        print(f"{t:5} | {r['red_pop']:>5}/{r['blue_pop']:<5} | {count('blue', 'killed'):>4}/{count('red', 'killed'):<4} | "
              f"{count('red', 'starvation'):>4}/{count('blue', 'starvation'):<4} | {count('red', 'killed'):>4}/{count('blue', 'killed'):<4} | "
              f"{count('red', 'other'):>3}/{count('blue', 'other'):<3} | {births:>6} | {immig:>5} | {'/'.join(share)}")
        prev = t


def main():
    args = sys.argv[1:]
    ticks = [500, 1000, 2000, 3000]
    if args[:1] == ["--ticks"]:
        ticks, args = [int(x) for x in args[1].split(",")], args[2:]
    for r in args:
        report(Path(r), ticks)


if __name__ == "__main__":
    main()
