"""Helper of run_board.sh (T4a): the manifest and the takeoff selection.  (stdlib only)

    board_pipeline.py record  MANIFEST --stage S --log LOG --launch-s N [--exit CODE] --variant V --seed N --ticks N
        appends one manifest row per "EvoSim scenario:" line of the Unity log (the variant, seed and ticks given are used
        only when the log has no such line: a crashed launch is recorded with failures "launch-failed (exit CODE)")
    board_pipeline.py done    MANIFEST --stage S --variant V --seed N [N ...] [--ticks N]
        exit 0 when every seed has a row with failures 0 (and these ticks, when given), else 1
    board_pipeline.py takeoffs MANIFEST --variant V --ticks N [--count] [--min-stretch 1000 --min-gen 5]
        the harvest runs of that variant and ticks in which an army takes off (rule of board_takeoff.py): "seed folder" lines, or their number
    board_pipeline.py folders MANIFEST --stage S [--variant V] [--ticks N]      run folders of the rows with failures 0, one per line

manifest.csv columns: stage, variant, seed, ticks, wall_s (the run, from the Unity log), launch_s (the whole launch with start-up),
events_hash, failures, folder, log.
"""

import argparse
import csv
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

COLUMNS = ["stage", "variant", "seed", "ticks", "wall_s", "launch_s", "events_hash", "failures", "folder", "log"]
LINE = re.compile(r"EvoSim scenario: \S+ (\S+) seed (\d+) \(\w+\): (\d+) ticks, hash (\w+), .*?, ([\d.]+) s, model calls.*folder (.+)$")


def rows_of(path):
    return list(csv.DictReader(open(path, newline=""))) if Path(path).exists() else []


def ok_rows(path, stage=None, variant=None, ticks=None):
    return [r for r in rows_of(path) if r["failures"] == "0" and (stage is None or r["stage"] == stage)
            and (variant is None or r["variant"] == variant) and (ticks is None or r["ticks"] == str(ticks))]


def record(a):
    new = []
    log = Path(a.log)
    lines = [m for m in (LINE.search(l) for l in log.read_text(errors="replace").splitlines()) if m] if log.exists() else []
    for m in lines:
        variant, seed, ticks, sha, secs, folder = m.groups()
        folder = folder.strip()
        failures = "no-summary"
        try:
            import json
            failures = str(json.loads((Path(folder) / "summary.json").read_text()).get("failures", 0))
        except (OSError, ValueError):
            pass
        new.append([a.stage, variant, seed, ticks, secs, a.launch_s, sha, failures, folder, a.log])
    if not new:
        new.append([a.stage, a.variant, a.seed, a.ticks, "", a.launch_s, "", f"launch-failed (exit {a.exit})", "", a.log])
    fresh = not Path(a.manifest).exists()
    with open(a.manifest, "a", newline="") as f:
        w = csv.writer(f)
        if fresh:
            w.writerow(COLUMNS)
        w.writerows(new)
    for r in new:
        print("  manifest:", ", ".join(f"{c}={v}" for c, v in zip(COLUMNS, r) if c not in ("folder", "log")))


def done(a):
    have = {r["seed"] for r in ok_rows(a.manifest, a.stage, a.variant, a.ticks)}
    sys.exit(0 if all(str(s) in have for s in a.seed) else 1)


def takeoffs(a):
    import board_takeoff
    found = []
    for r in ok_rows(a.manifest, "harvest", a.variant, a.ticks):
        res = board_takeoff.load(Path(r["folder"]), 1.5, float("inf"), a.min_stretch, a.min_gen)
        if any(arm["takeoff"] is not None for arm in res["armies"].values()):
            found.append((int(r["seed"]), r["folder"]))
    if a.count:
        print(len({s for s, _ in found}))
    else:
        for s, f in sorted(set(found)):
            print(s, f)


def folders(a):
    for r in ok_rows(a.manifest, a.stage, a.variant, a.ticks):
        if r["folder"]:
            print(r["folder"])


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    for name, fn in (("record", record), ("done", done), ("takeoffs", takeoffs), ("folders", folders)):
        p = sub.add_parser(name)
        p.add_argument("manifest")
        p.set_defaults(fn=fn)
        if name in ("record", "done", "folders"):
            p.add_argument("--stage", required=True)
        if name in ("record", "done", "takeoffs", "folders"):
            p.add_argument("--variant")
            p.add_argument("--ticks")
        if name == "record":
            p.add_argument("--log", required=True)
            p.add_argument("--launch-s", default="")
            p.add_argument("--exit", default="?")
            p.add_argument("--seed")
        if name == "done":
            p.add_argument("--seed", nargs="+", required=True)
        if name == "takeoffs":
            p.add_argument("--count", action="store_true")
            p.add_argument("--min-stretch", type=float, default=1000)
            p.add_argument("--min-gen", type=float, default=5)
    a = ap.parse_args()
    a.fn(a)


if __name__ == "__main__":
    main()
