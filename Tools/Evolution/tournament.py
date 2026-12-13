"""Analysis of the tournament runs (task T6): do the evolved armies beat the founders, and how fast does that grow with the army's age?

Usage: python3 Tools/Evolution/tournament.py MANIFEST [--T 500] [--no-plots] [--stage tournament|contact]
--stage contact (T6b): the contact tournament of the same manifest (variants with a width tag _w<m>), see contact.py.
MANIFEST: manifest.csv of run_board.sh (rows of stage tournament with failures 0; a later row of the same variant and seed replaces an
earlier one). Variants are named <A>_v_<B>_A<red|blue>-<tag> (make_tournament_scenario.py --board): A is the army on that side, B the other
(a1000, a3000, a10000 = the winner army of the source run <tag> at that tick, founders = the standard pool, nobody = initialPopulation 0).
founders_v_founders_Ared-control is the global control (red is "A").

Unit of analysis: the source run (tag). A match result is 1 / 0.5 / 0 for more / equal / fewer survivors of A at tick T (primary T = 500;
sensitivity at 250 and 1000). Per source: the mean over both assignments and all seeds; pooled: the mean over sources with a t 95 %
interval, the number of sources above 0.5 and the two-sided exact sign-test p-value (sources at exactly 0.5 left out).
Survivors: founders of an army with no death row with t <= T (no births, no immigrants in these runs). Kills (deaths with cause killed
of the other army) and the share of near-enemy probe samples pb_near_n / pb_n of both armies are summed over the ticks up to T (the
probe rows are per 100 ticks, so the near share covers the rows t <= T).
Output: tables on stdout; with matplotlib Logs/EvoSim/plots/tournament-curve-<stamp>.png (score against founders vs army age) and
tournament-survival-<stamp>.png (survivors vs tick, a10000 vs founders, mean over sources).
"""

import argparse
import csv
import json
import math
import re
import sys
import time
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from garden import t95

ROOT = Path(__file__).resolve().parents[2]
NAME = re.compile(r"^(?P<a>[a-z0-9]+)_v_(?P<b>[a-z0-9]+)_A(?P<side>red|blue)(?:_w(?P<w>\d+))?-(?P<tag>.+)$")
SENSITIVITY = (250, 1000)
SURVIVOR_TICKS_TO = 1000


def ages_of(runs):
    """[(name, ticks)] of the armies of the full arm that were played against founders (a1000, a3000, a10000, a30000, ...), by age."""
    names = {r["a"] for r in runs if r["arm"] == "r4_d100_c100" and r["b"] == "founders" and re.fullmatch(r"a\d+", r["a"])}
    return sorted(((n, int(n[1:])) for n in names), key=lambda x: x[1])


CURVE_TICKS = range(0, 1101, 10)


def ci(values):
    """(mean, low, high) with a t 95 % interval, or (mean, None, None) for fewer than 2 values; None for none."""
    n = len(values)
    if n == 0:
        return None
    m = sum(values) / n
    if n < 2:
        return m, None, None
    h = t95(n - 1) * math.sqrt(sum((x - m) ** 2 for x in values) / (n - 1) / n)
    return m, m - h, m + h


def fmt(x, d=2):
    if x is None:
        return "n/a"
    m, lo, hi = x
    return f"{m:.{d}f}" if lo is None else f"{m:.{d}f} ({lo:.{d}f}-{hi:.{d}f})"


def sign_test(values, mid=0.5):
    """(above, below, two-sided exact p) of values against mid, ties left out."""
    up, down = sum(1 for v in values if v > mid + 1e-9), sum(1 for v in values if v < mid - 1e-9)
    n = up + down
    if n == 0:
        return up, down, None
    k = min(up, down)
    return up, down, min(1.0, 2 * sum(math.comb(n, i) for i in range(k + 1)) / 2 ** n)


def mean(v):
    return sum(v) / len(v) if v else float("nan")


def read_run(folder, Ts, tick_cap):
    """Per army (red, blue): founder times and death times by id, kills, near-enemy sums, from one run folder."""
    born, died, cause, species = {}, {}, {}, {}
    cls = {"starvation": "starved", "killed": "killed", "old_age": "old"}
    for line in open(Path(folder) / "events.jsonl", encoding="utf-8"):
        e = json.loads(line)
        if e["kind"] in ("founder", "immigrant", "birth"):
            born[e["id"]], species[e["id"]] = e["t"], e["species"]
        elif e["kind"] == "death":
            died[e["id"]], cause[e["id"]] = e["t"], e["cause"]
    arms = {}
    for sp in ("red", "blue"):
        ids = [i for i in born if species[i] == sp]
        arms[sp] = {"n": len(ids), "deaths": sorted(died[i] for i in ids if i in died),
                    "ticks": sum(min(died.get(i, tick_cap), tick_cap) - born[i] for i in ids),
                    "killed_at": sorted(died[i] for i in ids if i in died and cause[i] == "killed"),   # deaths of this army caused by the other
                    "causes": sorted((died[i], cls.get(cause[i], "other")) for i in ids if i in died)}
    near = {sp: [0.0, 0.0] for sp in ("red", "blue")}
    for r in csv.DictReader(open(Path(folder) / "stats.csv")):
        if int(r["t"]) <= max(Ts):
            for sp in near:
                near[sp][0] += float(r[f"{sp}_pb_near_n"])
                near[sp][1] += float(r[f"{sp}_pb_n"])
    for sp in arms:
        arms[sp]["near"] = near[sp]
    return arms


def alive(arm, t):
    return arm["n"] - sum(1 for d in arm["deaths"] if d <= t)


def load(manifest, Ts, stage="tournament"):
    """[run dict] of the rows of a stage: the variant parts, the seed, and A's and B's data."""
    latest = {}
    for r in csv.DictReader(open(manifest, newline="")):
        if r["stage"] == stage and r["failures"] == "0" and r["folder"]:
            latest[(r["variant"], r["seed"])] = r
    runs = []
    for (variant, seed), r in sorted(latest.items()):
        m = NAME.match(variant)
        if not m or not (Path(r["folder"]) / "events.jsonl").exists():
            continue
        arms = read_run(r["folder"], Ts, SURVIVOR_TICKS_TO)
        mine, other = (arms["red"], arms["blue"]) if m["side"] == "red" else (arms["blue"], arms["red"])
        runs.append({"variant": variant, "seed": int(seed), "a": m["a"], "b": m["b"], "side": m["side"], "tag": m["tag"],
                     "arm": m["tag"].split("-")[0], "w": m["w"], "A": mine, "B": other})
    return runs


def result(run, t):
    a, b = alive(run["A"], t), alive(run["B"], t)
    return 1.0 if a > b else 0.5 if a == b else 0.0


def by_source(runs, T):
    """{tag: mean result of A over its runs} of a list of runs."""
    g = defaultdict(list)
    for r in runs:
        g[r["tag"]].append(result(r, T))
    return {k: mean(v) for k, v in g.items()}


def pairing_table(runs, arm, T, compact, label=None):
    pairs = sorted({(r["a"], r["b"]) for r in runs if r["arm"] == arm}, key=lambda p: (p[1] != "founders", p[1], p[0]))
    if not pairs:
        return
    print(f"\n{label or arm}, T = {T}" + ("" if not compact else " (sensitivity)"))
    head = "| pairing A v B | sources | runs | score of A, mean over sources (t 95 %) | sources > 0.5 / < 0.5, sign p | survivors A / B |"
    print(head + ("" if compact else " survivor share A/(A+B) (both 0) | survivor-ticks A / B to %d | kills A / B per run | near share |" % SURVIVOR_TICKS_TO))
    print("|---" * (head.count("|") - 1) + ("|" if compact else "|---|---|---|---|"))
    for a, b in pairs:
        rs = [r for r in runs if r["arm"] == arm and (r["a"], r["b"]) == (a, b)]
        scores = by_source(rs, T)
        up, down, p = sign_test(list(scores.values()))
        sa, sb = [alive(r["A"], T) for r in rs], [alive(r["B"], T) for r in rs]
        verdict = f"{fmt(ci(list(scores.values())))} | {up} / {down}, p = {'n/a' if p is None else f'{p:.3f}'}" if b != "nobody" else "- (B has no soldier) | -"
        line = f"| {a} v {b} | {len(scores)} | {len(rs)} | {verdict} | {mean(sa):.1f} / {mean(sb):.1f} |"
        if not compact:
            shares = [x / (x + y) if x + y else 0.5 for x, y in zip(sa, sb)]
            zero = sum(1 for x, y in zip(sa, sb) if x + y == 0)
            near = lambda r: (r["A"]["near"][0] + r["B"]["near"][0], r["A"]["near"][1] + r["B"]["near"][1])
            nn, nd = sum(near(r)[0] for r in rs), sum(near(r)[1] for r in rs)
            killed = lambda who: mean([sum(1 for d in r[who]["killed_at"] if d <= T) for r in rs])      # deaths of who caused by the other army
            line += (f" {mean(shares):.2f} ({zero}) | {mean([r['A']['ticks'] for r in rs]):.0f} / {mean([r['B']['ticks'] for r in rs]):.0f} | "
                     f"{killed('B'):.2f} / {killed('A'):.2f} | {'n/a' if nd == 0 else f'{nn / nd:.2f}'} |")
        print(line)


def control(runs, label=""):
    ctl = [r for r in runs if r["tag"] == "control"]
    print(f"\nSide-effect control{label}: founders_v_founders (red is A), T = 500 / 250 / 1000")
    if not ctl:
        print("  no control run in the manifest")
        return
    for T in (500,) + SENSITIVITY:
        res = [result(r, T) for r in ctl]
        w, t, l = res.count(1.0), res.count(0.5), res.count(0.0)
        n = w + l
        if n:
            ph = w / n
            z = 1.96
            c = (ph + z * z / (2 * n)) / (1 + z * z / n)
            h = z * math.sqrt(ph * (1 - ph) / n + z * z / (4 * n * n)) / (1 + z * z / n)
            share = f"red win share of the decided matches {ph:.2f} (Wilson 95 % {c - h:.2f}-{c + h:.2f})"
        else:
            share = "no decided match"
        print(f"  T = {T}: {len(ctl)} matches, red {w} / equal {t} / blue {l}; {share}; mean result of red {fmt(ci(res))}; "
              f"mean survivors red / blue {mean([alive(r['A'], T) for r in ctl]):.1f} / {mean([alive(r['B'], T) for r in ctl]):.1f}")


def learning_curve(runs, ctl, T):
    print(f"\nLearning curve, r4_d100_c100: score of the army of age k against founders, T = {T} (mean over sources, t 95 %)")
    print("| army age (ticks) | sources | score | sources > 0.5 |")
    print("|---|---|---|---|")
    res = [result(r, T) for r in ctl]
    print(f"| 0 (founders v founders, control, {len(res)} matches) | - | {fmt(ci(res))} | - |")
    points = {}
    for name, age in ages_of(runs):
        s = by_source([r for r in runs if r["arm"] == "r4_d100_c100" and (r["a"], r["b"]) == (name, "founders")], T)
        points[age] = s
        print(f"| {age} | {len(s)} | {fmt(ci(list(s.values())))} | {sign_test(list(s.values()))[0]} |")
    return points


def solo(runs, age="a10000"):
    print(f"\nSolo comparison: survivors of {age} alone (the other army has no soldier) against vs founders, paired by source and seed and side")
    print("| arm | T | pairs | sources | survivors alone | survivors vs founders | difference alone - vs founders (mean over sources, t 95 %) |")
    print("|---|---|---|---|---|---|---|")
    for arm in sorted({r["arm"] for r in runs if r["b"] == "nobody"}):
        alone = {(r["tag"], r["seed"], r["side"]): r for r in runs if r["arm"] == arm and (r["a"], r["b"]) == (age, "nobody")}
        vs = {(r["tag"], r["seed"], r["side"]): r for r in runs if r["arm"] == arm and (r["a"], r["b"]) == (age, "founders")}
        keys = sorted(set(alone) & set(vs))
        for T in (500,) + SENSITIVITY:
            d = defaultdict(list)
            for k in keys:
                d[k[0]].append(alive(alone[k]["A"], T) - alive(vs[k]["A"], T))
            print(f"| {arm} | {T} | {len(keys)} | {len(d)} | {mean([alive(alone[k]['A'], T) for k in keys]):.1f} | "
                  f"{mean([alive(vs[k]['A'], T) for k in keys]):.1f} | {fmt(ci([mean(v) for v in d.values()]))} |")


def plots(runs, ctl, points, T):
    AGES = ages_of(runs)
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        print("\nmatplotlib is not importable here: no plots (pip install matplotlib)")
        return
    stamp = time.strftime("%Y%m%d-%H%M%S")
    out = ROOT / "Logs/EvoSim/plots"
    out.mkdir(parents=True, exist_ok=True)
    fig, ax = plt.subplots(figsize=(6.5, 4.5))
    xs = [0] + [age for _, age in AGES if points.get(age)]
    ax.axhline(0.5, color="0.6", lw=1, ls="--")
    tags = sorted({t for s in points.values() for t in s})
    for tag in tags:
        pts = [(age, points[age][tag]) for _, age in AGES if tag in points.get(age, {})]
        ax.plot([x for x, _ in pts], [y for _, y in pts], color="C0", alpha=0.25, lw=1, marker="o", ms=3)
    means = [(age, mean(list(points[age].values()))) for _, age in AGES if points.get(age)]
    c0 = ci([result(r, T) for r in ctl])
    if c0:
        means.insert(0, (0, c0[0]))
    ax.plot([x for x, _ in means], [y for _, y in means], color="C3", lw=2.2, marker="o", label="mean over sources (0: control, matches)")
    ax.set_xscale("symlog", linthresh=500)
    ax.set_xticks(xs)
    ax.set_xticklabels([str(x) for x in xs])
    ax.set_xlabel("age of the army (tick of the source run)")
    ax.set_ylabel(f"score against founders (survivors at T = {T})")
    ax.set_ylim(-0.05, 1.05)
    ax.set_title("Tournament: score against founders vs army age\nthin lines: one source run each")
    ax.legend(loc="lower right")
    fig.tight_layout()
    f1 = out / f"tournament-curve-{stamp}.png"
    fig.savefig(f1, dpi=110)
    plt.close(fig)
    print(f"\nplot: {f1.relative_to(ROOT)}")

    top = AGES[-1][0] if AGES else "a10000"          # the oldest army: a10000 in the first board rerun
    rs = [r for r in runs if r["arm"] == "r4_d100_c100" and (r["a"], r["b"]) == (top, "founders")]
    if rs:
        fig, ax = plt.subplots(figsize=(6.5, 4.5))
        for who, color, label in (("A", "C3", top), ("B", "C0", "founders")):
            per = defaultdict(list)
            for r in rs:
                per[r["tag"]].append([alive(r[who], t) for t in CURVE_TICKS])
            curves = [[mean(col) for col in zip(*v)] for v in per.values()]
            ax.plot(list(CURVE_TICKS), [mean(col) for col in zip(*curves)], color=color, lw=2, label=f"{label} (mean of {len(curves)} sources)")
        ax.axvline(T, color="0.6", lw=1, ls="--")
        ax.set_xlabel("tick")
        ax.set_ylabel("survivors (of 40)")
        ax.set_title(f"Tournament: survivors, {top} vs founders (both assignments)")
        ax.legend()
        fig.tight_layout()
        f2 = out / f"tournament-survival-{stamp}.png"
        fig.savefig(f2, dpi=110)
        plt.close(fig)
        print(f"plot: {f2.relative_to(ROOT)}")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("manifest")
    ap.add_argument("--T", type=int, default=500, help="primary tick (default 500)")
    ap.add_argument("--no-plots", action="store_true")
    ap.add_argument("--stage", default="tournament", choices=("tournament", "contact"))
    a = ap.parse_args()
    if a.stage == "contact":
        import contact
        return contact.report(a.manifest, a.T, a.no_plots)
    Ts = (a.T,) + SENSITIVITY
    runs = load(a.manifest, Ts)
    if not runs:
        print("no tournament run in the manifest")
        return
    ctl = [r for r in runs if r["tag"] == "control"]
    runs = [r for r in runs if r["tag"] != "control"]
    print(f"{len(runs)} runs of {len({r['tag'] for r in runs})} source runs, {len(ctl)} control runs; results: 1 / 0.5 / 0 for more / equal / fewer survivors of A.\n"
          f"Primary T = {a.T}; kills and deaths are of the armies up to T; the unit of analysis is the source run.")
    arms = sorted({r["arm"] for r in runs})
    for arm in arms:
        pairing_table(runs, arm, a.T, False)
    points = learning_curve(runs, ctl, a.T) if "r4_d100_c100" in arms else {}
    control(ctl)
    for age in sorted({r["a"] for r in runs if r["b"] == "nobody"}, key=lambda n: int(n[1:])):
        solo(runs, age)
    for T in SENSITIVITY:
        for arm in arms:
            pairing_table(runs, arm, T, True)
    if not a.no_plots and points:
        plots(runs, ctl, points, a.T)


if __name__ == "__main__":
    main()
