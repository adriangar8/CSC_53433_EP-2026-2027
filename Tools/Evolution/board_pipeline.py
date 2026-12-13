"""Helper of run_board.sh (T4a): the manifest and the takeoff selection.  (stdlib only)

    board_pipeline.py record  MANIFEST --stage S --log LOG --launch-s N [--exit CODE] --variant V --seed N --ticks N
        appends one manifest row per "EvoSim scenario:" line of the Unity log (the variant, seed and ticks given are used
        only when the log has no such line: a crashed launch is recorded with failures "launch-failed (exit CODE)")
    board_pipeline.py done    MANIFEST --stage S --variant V --seed N [N ...] [--ticks N]
        exit 0 when every seed has a row with failures 0 (and these ticks, when given), else 1
    board_pipeline.py takeoffs MANIFEST --variant V --ticks N [--count] [--min-stretch 1000 --min-gen 5]
        the harvest runs of that variant and ticks in which an army takes off (rule of board_takeoff.py): "seed folder" lines, or their number
    board_pipeline.py folders MANIFEST --stage S [--variant V] [--ticks N] [--takeoff [--min-stretch 1000 --min-gen 5] [--report FILE]]
        run folders of the rows with failures 0, one per line. --takeoff keeps only the runs in which an army takes off by the
        board_takeoff.py rule, judged at the run's own end (the garden's sources); --report FILE appends one line per candidate
        run (every row of that stage, variant and ticks): "included" or "excluded", the run folder and the reason;
        a failed row is not listed when a later row of the same (variant, seed, ticks) succeeded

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


def posix_path(folder):
    """Unity on Windows logs C:\\dir\\run; under WSL the tools need /mnt/c/dir/run."""
    m = re.match(r"^([A-Za-z]):[\\/](.*)$", folder)
    if m and sys.platform == "linux":
        return "/mnt/" + m.group(1).lower() + "/" + m.group(2).replace("\\", "/")
    return folder


def record(a):
    new = []
    log = Path(a.log)
    lines = [m for m in (LINE.search(l) for l in log.read_text(errors="replace").splitlines()) if m] if log.exists() else []
    for m in lines:
        variant, seed, ticks, sha, secs, folder = m.groups()
        folder = posix_path(folder.strip())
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


def judge(folder, min_stretch, min_gen):
    """(takeoff in some army, reason) of a run, judged at its own last row by the board_takeoff.py rule."""
    import board_takeoff
    raw = board_takeoff.load(Path(folder), 1.5, float("inf"), 0, 0)             # the takeoff stretch with no stretch or generation condition
    kept = board_takeoff.load(Path(folder), 1.5, float("inf"), min_stretch, min_gen)
    parts = []
    for sp, arm in raw["armies"].items():
        t = arm["takeoff"]
        if kept["armies"][sp]["takeoff"] is not None:
            parts.append(f"{sp} takes off at t={t:.0f} (stretch {raw['last_t'] - t:.0f}, mean generation {arm['final_gen']:.1f})")
        elif t is None:
            parts.append(f"{sp}: pop below 1.5 x floor at the last row")
        elif raw["last_t"] - t < min_stretch:
            parts.append(f"{sp}: stretch {raw['last_t'] - t:.0f} < {min_stretch:.0f}")
        else:
            parts.append(f"{sp}: mean generation {arm['final_gen']:.1f} < {min_gen:g}")
    return any(arm["takeoff"] is not None for arm in kept["armies"].values()), "; ".join(parts) + f" (run ends at t={raw['last_t']:.0f})"


def folders(a):
    if not a.takeoff:
        for r in ok_rows(a.manifest, a.stage, a.variant, a.ticks):
            if r["folder"]:
                print(r["folder"])
        return
    seen, lines = set(), []
    rows = [r for r in rows_of(a.manifest) if r["stage"] == a.stage and (not a.variant or r["variant"] == a.variant)
            and (not a.ticks or r["ticks"] == str(a.ticks))]
    for i, r in enumerate(rows):
        if r["failures"] != "0" or not r["folder"]:
            key = lambda x: (x["variant"], x["seed"], x["ticks"])
            if any(key(x) == key(r) and x["failures"] == "0" and x["folder"] for x in rows[i + 1:]):
                continue                                         # a later successful row of the same run supersedes a failed attempt
            lines.append(f"excluded {r['variant']} s{r['seed']} {r['ticks']} ticks: failures {r['failures']} {r['folder']}")
            continue
        if r["folder"] in seen:
            continue
        seen.add(r["folder"])
        try:
            keep, why = judge(r["folder"], a.min_stretch, a.min_gen)
        except (OSError, ValueError, KeyError) as e:
            keep, why = False, f"unreadable run ({e})"
        lines.append(f"{'included' if keep else 'excluded'} {r['variant']} s{r['seed']} {r['ticks']} ticks: {why} {r['folder']}")
        if keep:
            print(r["folder"])
    if a.report:
        with open(a.report, "a") as f:
            f.write("".join(l + "\n" for l in lines))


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
        if name in ("takeoffs", "folders"):
            p.add_argument("--min-stretch", type=float, default=1000)
            p.add_argument("--min-gen", type=float, default=5)
        if name == "takeoffs":
            p.add_argument("--count", action="store_true")
        if name == "folders":
            p.add_argument("--takeoff", action="store_true")
            p.add_argument("--report")
    a = ap.parse_args()
    a.fn(a)


if __name__ == "__main__":
    main()
