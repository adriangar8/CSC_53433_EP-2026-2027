"""Offline first-meal check for the tournament (K07, far start) and contact (K08, w10 and w25) runs. Prints numbers only; no new runs.

Usage: python3 -I Tools/Evolution/first_meal.py MANIFEST [--T 200] [--out FILE] [--plot]
    MANIFEST: manifest.csv of run_board.sh (stages tournament and contact, failures 0, a later row of the same variant and seed replaces an
    earlier one). With --out the text goes to FILE as well (run_board.sh redirects stdout to <board folder>/first-meal.txt).

What "food" is: the death row's "food" is Animal.Meals, the number of times the animal ate (food item, kill or portion, every call of
InteractionResolver.Eat) over its whole life, so food 0 = never ate and food >= 1 = ate at least once. Soldiers still alive have no
death row; they are counted as alive.

Pairings a10000 v founders and a3000 v founders of the sources of arm r4_d100_c100 (full arm only), starts far (stage tournament), w10 and
w25 (stage contact). For each army (evolved = the a10000 / a3000 army, founders) and start, over its 40 soldiers (every founder, immigrant or
birth event of the army in the run):
    no meal     share that died at t < T with food 0
    ate         share that died at t < T with food >= 1
    alive       share with no death row at t < T (alive at the start of tick T)
The three shares add up to 1. Unit = the source run (tag): the mean over its matches (both assignments, all seeds). Printed: the mean over
sources with a t 95 % interval (as tournament.py ci), and for the differences (evolved - founders, contact - far start paired by source)
the mean, the t interval, the sources with a positive / negative difference and the two-sided exact sign-test p (zero differences left out).
With --plot, a10000 v founders (full arm) is also drawn: Logs/EvoSim/plots/first-meal-<timestamp>.png, one panel per share, bars per
start (far, w10, w25) and army, error bars = the t 95 % interval over sources.
"""
import argparse
import csv
import json
import sys
import time
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from tournament import NAME, ROOT, ci, fmt, mean, sign_test  # noqa: E402

STARTS = [("far", "tournament", None), ("w10", "contact", "10"), ("w25", "contact", "25")]
PAIRS = [("a10000", "founders"), ("a3000", "founders")]
CLASSES = ["no meal", "ate", "alive"]


def read_run(folder, T):
    """{army: [shares no meal, ate, alive]} of the soldiers of each army in one run folder; and {army: n}."""
    born, died = {}, {}
    for line in open(Path(folder) / "events.jsonl", encoding="utf-8"):
        e = json.loads(line)
        if e["kind"] in ("founder", "immigrant", "birth"):
            born[e["id"]] = e["species"]
        elif e["kind"] == "death":
            died[e["id"]] = (e["t"], e.get("food", 0))
    out = {}
    for sp in ("red", "blue"):
        ids = [i for i, s in born.items() if s == sp]
        n = len(ids)
        early = [died[i] for i in ids if i in died and died[i][0] < T]
        no_meal = sum(1 for _, f in early if f < 1)
        out[sp] = ([no_meal / n, (len(early) - no_meal) / n, (n - len(early)) / n], n) if n else None
    return out


def load(manifest, T):
    """[{start, a, b, side, tag, A: shares, B: shares}] of the full-arm tournament and contact runs of the two pairings."""
    latest = {}
    for r in csv.DictReader(open(manifest, newline="")):
        if r["stage"] in ("tournament", "contact") and r["failures"] == "0" and r["folder"]:
            latest[(r["stage"], r["variant"], r["seed"])] = r
    runs = []
    for (stage, variant, seed), r in sorted(latest.items()):
        m = NAME.match(variant)
        if not m or (m["a"], m["b"]) not in PAIRS or m["tag"].split("-")[0] != "r4_d100_c100":
            continue
        start = next((s for s, st, w in STARTS if st == stage and w == m["w"]), None)
        if start is None or not (Path(r["folder"]) / "events.jsonl").exists():
            continue
        arms = read_run(r["folder"], T)
        a, b = (arms["red"], arms["blue"]) if m["side"] == "red" else (arms["blue"], arms["red"])
        if a is None or b is None:
            continue
        runs.append({"start": start, "a": m["a"], "side": m["side"], "tag": m["tag"], "seed": seed,
                     "evolved": a[0], "founders": b[0], "n": (a[1], b[1])})
    return runs


def per_source(runs, army, k):
    """{tag: mean over its runs of the share k of the army}."""
    g = defaultdict(list)
    for r in runs:
        g[r["tag"]].append(r[army][k])
    return {t: mean(v) for t, v in g.items()}


def line(label, values, diff=False):
    c = ci(values)
    if not diff:
        return f"{label:<44} {fmt(c, 3) if c else 'n/a'}"
    up, down, p = sign_test(values, mid=0.0)
    return f"{label:<44} {fmt(c, 3) if c else 'n/a'}  positive {up} / negative {down} of {len(values)} sources, sign p = {'n/a' if p is None else f'{p:.4f}'}"


def plot(data, T):
    """a10000 v founders: shares no meal / ate / alive by start and army, mean over sources with the t 95 % interval."""
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        print("\nmatplotlib is not importable here: no plot (pip install matplotlib)")
        return
    titles = [f"died with no meal (before tick {T})", f"died after a meal (before tick {T})", f"alive at tick {T}"]
    fig, axes = plt.subplots(1, 3, figsize=(11, 4.3), sharey=True)
    for k, ax in enumerate(axes):
        for j, (army, label, color) in enumerate((("evolved", "a10000", "C3"), ("founders", "founders", "C0"))):
            for i, (start, _, _) in enumerate(STARTS):
                c = ci(list(data[("a10000", start, army, k)].values()))
                if c is None:
                    continue
                x = i + (j - 0.5) * 0.36
                err = None if c[1] is None else [[c[0] - c[1]], [c[2] - c[0]]]
                ax.bar(x, c[0], width=0.34, color=color, alpha=0.8, label=label if i == 0 else None,
                       yerr=err, error_kw={"ecolor": "0.2", "capsize": 3, "lw": 1.2})
        ax.set_xticks(range(len(STARTS)))
        ax.set_xticklabels([s for s, _, _ in STARTS])
        ax.set_xlabel("start")
        ax.set_title(titles[k], fontsize=10)
        ax.grid(axis="y", color="0.9")
        ax.set_axisbelow(True)
    axes[0].set_ylabel("share of the army's 40 soldiers")
    axes[0].legend(loc="upper left")
    fig.suptitle("First meal: a10000 v founders, full arm. Start: far, w10 / w25 = within 10 / 25 m of the border. Bars: mean over sources, t 95 % interval", fontsize=10)
    fig.tight_layout()
    out = ROOT / "Logs/EvoSim/plots"
    out.mkdir(parents=True, exist_ok=True)
    f = out / f"first-meal-{time.strftime('%Y%m%d-%H%M%S')}.png"
    fig.savefig(f, dpi=110)
    plt.close(fig)
    print(f"\nplot: {f.relative_to(ROOT)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("manifest")
    ap.add_argument("--T", type=int, default=200)
    ap.add_argument("--out", default="")
    ap.add_argument("--plot", action="store_true")
    a = ap.parse_args()
    runs = load(a.manifest, a.T)
    out = []
    emit = out.append
    emit(f"First meal, soldiers dead before tick {a.T} by whether they ate (death row food), full arm r4_d100_c100; unit = source run")
    emit("share of the army's soldiers; mean over sources (t 95 % interval)")
    data = {}
    for pa, pb in PAIRS:
        for start, _, _ in STARTS:
            rs = [r for r in runs if r["a"] == pa and r["start"] == start]
            sources = {r["tag"] for r in rs}
            emit(f"\n{pa} v {pb}, start {start}: {len(rs)} runs, {len(sources)} sources, soldiers per army {sorted({x for r in rs for x in r['n']})}")
            for army, name in (("evolved", pa), ("founders", "founders")):
                for k, cls in enumerate(CLASSES):
                    s = per_source(rs, army, k)
                    data[(pa, start, army, k)] = s
                    emit(line(f"  {name:<9} {cls}", list(s.values())))
            for k, cls in enumerate(CLASSES):
                s, f = data[(pa, start, "evolved", k)], data[(pa, start, "founders", k)]
                emit(line(f"  {pa} - founders, {cls}", [s[t] - f[t] for t in sorted(s) if t in f], diff=True))
    emit(f"\nContact minus far start, paired by source (same pairing and army), share of the army's soldiers")
    for pa, pb in PAIRS:
        for start in ("w10", "w25"):
            for army, name in (("evolved", pa), ("founders", "founders")):
                for k, cls in enumerate(CLASSES):
                    c, f = data.get((pa, start, army, k), {}), data.get((pa, "far", army, k), {})
                    emit(line(f"  {pa} v {pb}, {name:<9} {cls}, {start} - far", [c[t] - f[t] for t in sorted(c) if t in f], diff=True))
    text = "\n".join(out)
    print(text)
    if a.out:
        Path(a.out).write_text(text + "\n")
    if a.plot:
        plot(data, a.T)


if __name__ == "__main__":
    main()
