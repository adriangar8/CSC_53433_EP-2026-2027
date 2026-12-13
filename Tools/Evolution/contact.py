"""Analysis of the contact tournament (task T6b); called by `tournament.py MANIFEST --stage contact`.

The runs are those of stage contact in the manifest: variants <A>_v_<B>_A<red|blue>_w<10|25>-<tag> (both armies start within w meters of the
border, on their own side, see ContactStart.cs), the control founders_v_founders_Ared_w<w>-control, and, for the comparison with the far start,
the runs of stage tournament of the same manifest (same pairing, source, side and seed). Same metric and unit as tournament.py: survivors of A
at T (500), result 1 / 0.5 / 0, one number per source run, t 95 % interval and sign test over sources.
New here, from the death rows of events.jsonl: kills by A (deaths of B with cause killed) and by B up to the fight window T = 150 and up to
500; the kill share A/(A+B) per source (kills of all its runs pooled; 0.5 when both are 0, counted); deaths by cause per army up to 500
(killed / starved / old, the rest in other); survivors at 150 and 500; the differences to the far start.
Paths in the manifest are absolute (board_pipeline.py writes them): the analysis runs on the machine that ran the stage.
"""

import sys
import time
from collections import defaultdict
from pathlib import Path

import tournament as T6
from tournament import alive, by_source, ci, fmt, mean, result, sign_test

FIGHT = 150
WIDTHS = ("10", "25")
PAIRS = [("a10000", "founders"), ("a3000", "founders"), ("a10000", "a3000")]


def pairs_of(runs, arm=None):
    """PAIRS first (those that were run), then the other pairings of the runs (a30000 v founders, a100000 v a10000, ...) by age."""
    seen = {(r["a"], r["b"]) for r in runs if arm is None or r["arm"] == arm}
    age = lambda n: int(n[1:]) if n[1:].isdigit() else 0
    return [p for p in PAIRS if p in seen] + sorted(seen - set(PAIRS), key=lambda p: (age(p[0]), p[1] != "founders", p[1]))


def kills(run, who, t):
    """Kills by A (who = "A") or by B up to tick t: deaths of the other army with cause killed."""
    other = "B" if who == "A" else "A"
    return sum(1 for d in run[other]["killed_at"] if d <= t)


def causes(run, who, t):
    out = defaultdict(int)
    for d, c in run[who]["causes"]:
        if d <= t:
            out[c] += 1
    return out


def kill_share(rs, t):
    """{tag: kills of A / (kills of A + B)} over the runs of each source (0.5 when none); and how many sources had no kill."""
    g = defaultdict(lambda: [0, 0])
    for r in rs:
        g[r["tag"]][0] += kills(r, "A", t)
        g[r["tag"]][1] += kills(r, "B", t)
    share = {k: (a / (a + b) if a + b else 0.5) for k, (a, b) in g.items()}
    return share, sum(1 for a, b in g.values() if a + b == 0)


def contact_table(runs, arm, w, T):
    pairs = pairs_of(runs, arm)
    if not pairs:
        return
    print(f"\n{arm}, start within {w} m of the border, primary T = {T}")
    print(f"| pairing A v B | sources | runs | score of A (t 95 %) | sources > 0.5 / < 0.5, sign p | survivors A / B at 150 | at {T} | kills A / B per run to 150 | to {T} | "
          f"kill share A/(A+B) per source, to 150 (no kill) | to {T} (no kill) | deaths of A killed/starved/old, to {T} | deaths of B | survivor-ticks A / B to 1000 | near share |")
    print("|---" * 15 + "|")
    for a, b in pairs:
        rs = [r for r in runs if r["arm"] == arm and (r["a"], r["b"]) == (a, b)]
        scores = by_source(rs, T)
        up, down, p = sign_test(list(scores.values()))
        per = lambda f: f"{mean([f(r) for r in rs]):.1f}"
        k = lambda who, t: f"{mean([kills(r, who, t) for r in rs]):.2f}"
        s150, n150 = kill_share(rs, FIGHT)
        sT, nT = kill_share(rs, T)
        dc = lambda who: "/".join(f"{mean([causes(r, who, T)[c] for r in rs]):.1f}" for c in ("killed", "starved", "old"))
        nn = sum(r["A"]["near"][0] + r["B"]["near"][0] for r in rs)
        nd = sum(r["A"]["near"][1] + r["B"]["near"][1] for r in rs)
        print(f"| {a} v {b} | {len(scores)} | {len(rs)} | {fmt(ci(list(scores.values())))} | {up} / {down}, p = {'n/a' if p is None else f'{p:.3f}'} | "
              f"{per(lambda r: alive(r['A'], FIGHT))} / {per(lambda r: alive(r['B'], FIGHT))} | {per(lambda r: alive(r['A'], T))} / {per(lambda r: alive(r['B'], T))} | "
              f"{k('A', FIGHT)} / {k('B', FIGHT)} | {k('A', T)} / {k('B', T)} | {fmt(ci(list(s150.values())))} ({n150}) | {fmt(ci(list(sT.values())))} ({nT}) | "
              f"{dc('A')} | {dc('B')} | {per(lambda r: r['A']['ticks'])} / {per(lambda r: r['B']['ticks'])} | {'n/a' if nd == 0 else f'{nn / nd:.2f}'} |")


def far_comparison(runs, far, arm, w, T):
    """Contact minus far start for the same pairing, source, side and seed: score, survivors and kills of A and of B at T."""
    key = lambda r: (r["tag"], r["a"], r["b"], r["side"], r["seed"])
    far_by = {key(r): r for r in far if r["arm"] == arm}
    rows = []
    for a, b in pairs_of(runs, arm):
        diffs = defaultdict(lambda: defaultdict(list))                     # source -> measure -> differences
        n = 0
        for r in runs:
            f = far_by.get(key(r))
            if r["arm"] != arm or (r["a"], r["b"]) != (a, b) or f is None:
                continue
            n += 1
            d = diffs[r["tag"]]
            d["score"].append(result(r, T) - result(f, T))
            d["surv A"].append(alive(r["A"], T) - alive(f["A"], T))
            d["surv B"].append(alive(r["B"], T) - alive(f["B"], T))
            d["kills A"].append(kills(r, "A", T) - kills(f, "A", T))
            d["kills B"].append(kills(r, "B", T) - kills(f, "B", T))
        if n:
            cells = [fmt(ci([mean(d[m]) for d in diffs.values()])) for m in ("score", "surv A", "surv B", "kills A", "kills B")]
            rows.append(f"| {a} v {b} | {len(diffs)} | {n} | " + " | ".join(cells) + " |")
    if rows:
        print(f"\nContact (w{w}) minus far start, T = {T}, paired by source, side and seed ({arm}; mean over sources, t 95 %)")
        print("| pairing | sources | pairs | score | survivors A | survivors B | kills by A | kills by B |")
        print("|---|---|---|---|---|---|---|---|")
        print("\n".join(rows))


def plots(contact, far, T):
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        print("\nmatplotlib is not importable here: no plots (pip install matplotlib)")
        return
    stamp = time.strftime("%Y%m%d-%H%M%S")
    out = T6.ROOT / "Logs/EvoSim/plots"
    out.mkdir(parents=True, exist_ok=True)
    ticks = list(T6.CURVE_TICKS)
    pick = lambda rs: [r for r in rs if r["arm"] == "r4_d100_c100" and (r["a"], r["b"]) == ("a10000", "founders")]

    def mean_curve(rs, f):
        per = defaultdict(list)
        for r in rs:
            per[r["tag"]].append([f(r, t) for t in ticks])
        curves = [[mean(c) for c in zip(*v)] for v in per.values()]
        return [mean(c) for c in zip(*curves)], len(curves)

    series = [("far start", pick(far), "0.45", "-")] + [(f"w{w} m", pick([r for r in contact if r["w"] == w]), c, "-") for w, c in zip(WIDTHS, ("C0", "C3"))]
    if any(rs for _, rs, _, _ in series):
        fig, ax = plt.subplots(figsize=(7, 4.6))
        for name, rs, color, _ in series:
            if rs:
                for who, ls in (("A", "-"), ("B", "--")):
                    y, n = mean_curve(rs, lambda r, t: alive(r[who], t))
                    ax.plot(ticks, y, color=color, ls=ls, lw=2 if who == "A" else 1.4, label=f"{'a10000' if who == 'A' else 'founders'}, {name} ({n} sources)")
        ax.axvline(FIGHT, color="0.8", lw=1)
        ax.axvline(T, color="0.8", lw=1)
        ax.set_xlabel("tick")
        ax.set_ylabel("survivors (of 40)")
        ax.set_title("Survivors, a10000 (solid) v founders (dashed)")
        ax.legend(fontsize=7)
        fig.tight_layout()
        f1 = out / f"contact-survival-{stamp}.png"
        fig.savefig(f1, dpi=110)
        plt.close(fig)
        print(f"\nplot: {f1.relative_to(T6.ROOT)}")
    rs = pick([r for r in contact if r["w"] == "10"])
    if rs:
        fig, ax = plt.subplots(figsize=(7, 4.6))
        for who, color, label in (("A", "C3", "kills by a10000"), ("B", "C0", "kills by founders")):
            y, n = mean_curve(rs, lambda r, t: kills(r, who, t))
            ax.plot(ticks, y, color=color, lw=2, label=f"{label} (cumulative, mean of {n} sources)")
        ax.axvline(FIGHT, color="0.8", lw=1)
        ax.set_xlabel("tick")
        ax.set_ylabel("kills per run")
        ax.set_title("Contact tournament (w10): cumulative kills, a10000 v founders")
        ax.legend()
        fig.tight_layout()
        f2 = out / f"contact-kills-{stamp}.png"
        fig.savefig(f2, dpi=110)
        plt.close(fig)
        print(f"plot: {f2.relative_to(T6.ROOT)}")


def report(manifest, T, no_plots):
    Ts = (T, FIGHT) + T6.SENSITIVITY
    runs = T6.load(manifest, Ts, "contact")
    if not runs:
        print("no contact run in the manifest")
        return
    far = [r for r in T6.load(manifest, Ts, "tournament") if r["tag"] != "control"]
    ctl = [r for r in runs if r["tag"] == "control"]
    runs = [r for r in runs if r["tag"] != "control"]
    print(f"{len(runs)} contact runs of {len({r['tag'] for r in runs})} source runs, {len(ctl)} control runs, {len(far)} far-start runs for the comparison. "
          f"Result 1 / 0.5 / 0 for more / equal / fewer survivors of A.\nPrimary T = {T}, fight window {FIGHT}; the unit of analysis is the source run.")
    arms = sorted({r["arm"] for r in runs})
    widths = sorted({r["w"] for r in runs}, key=int)
    for w in widths:
        for arm in arms:
            contact_table([r for r in runs if r["w"] == w], arm, w, T)
    for w in widths:
        T6.control([r for r in ctl if r["w"] == w], f" (w{w})")
    for w in widths:
        for arm in arms:
            far_comparison([r for r in runs if r["w"] == w], far, arm, w, T)
    for t in (FIGHT,) + T6.SENSITIVITY:
        for w in widths:
            for arm in arms:
                T6.pairing_table([r for r in runs if r["w"] == w], arm, t, True, f"{arm}, w{w}")
    if not no_plots:
        plots(runs, far, T)


if __name__ == "__main__":
    sys.exit("run: python3 Tools/Evolution/tournament.py MANIFEST --stage contact")
