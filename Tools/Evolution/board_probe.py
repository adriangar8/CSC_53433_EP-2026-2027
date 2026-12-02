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
With --groups (garden runs made with the probe's groupSplit, T2c) the script prints instead, per run and group (evolved,
founder, drifted: the origin label of the initial cohort's founder allele; "other" only as a count; descendants are not in any
group), over the whole run and both armies pooled (the sums of the stats.csv rows):
  n        soldier-samples of the group      gar   share of them in a garden (group_garden / group_n; no area correction)
  in/out   mean ground-plane displacement between two samples, m per sample, of soldiers that were in / outside a garden at the
           first sample (in_disp / in_n, out_disp / out_n); compare with sampleEvery x speed
  clos     closing distance toward the nearest garden of hungry soldiers outside every garden, m per sample (out_hungry_closing /
           out_hungry_n), and as a share of the mean displacement outside (clos / out)
  away     same-enemy near-away, m per sample: change of the distance to the enemy that was nearest at the first sample (< 15 m),
           counted only if it is alive at the second (near_same_away / near_same_n); positive = moved away
  stay/enter (runs made after T8) P(stay) = in_stay / in_n, the share of the soldiers in a garden at one sample that are in one at the
           next, and P(enter) = out_enter / out_n, the same for soldiers outside; printed as a second small table per run
Then, per arm (full: variants src-...; nomut: nomut-src-...) and over the source runs (the part of the variant after "src-": source
seed and timestamp; the garden runs of a source are its seeds): per source the mean over its garden seeds of evolved - founder for
each measure (evolved and founder paired within the garden run), then the mean over sources, its t 95 % interval, the number of
sources with a positive difference and the two-sided exact sign-test p (zero differences left out). Two rows are exposure measures
(how much of the situation each group meets, not how it behaves): near-enemy events per sample (near_same_n / n) and hungry-outside
samples per sample (out_hungry_n / n). A run without a measure for both groups (a 0 / 0) is left out of that measure. Runs without
the group columns are skipped with a note. Checks per run: the groups add up to at most the army column in every row, and to
exactly the army column in a row whose window is the first sample alone (t < --sample-every, only a run made with a few ticks
has one: stats.csv rows are 100 ticks apart, so a normal run's first row already holds descendants).
With --plot (and --groups) the comparison is also drawn: probe-groups-<timestamp>.png in Logs/EvoSim/plots, one panel per arm.
A share with no samples (0 / 0) prints "-".  Each run is also checked: counts <= n and in the same row, the constants in [0, 1]
and constant over the run; problems are printed at the end of its table and the exit code is 1.
"""
import argparse
import csv
import glob
import json
import math
import re
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
from board_demography import find_runs  # noqa: E402

GROUPS = ["evolved", "founder", "drifted", "other"]
GROUP_PARTS = ["n", "garden", "hungry_n", "hungry_garden", "out_hungry_n", "out_hungry_closing", "out_sated_n", "out_sated_closing",
               "near_same_n", "near_same_away", "in_n", "in_disp", "out_n", "out_disp"]
GROUP_PARTS_T8 = ["in_stay", "out_enter"]     # T8: columns of runs made after the stay / enter counters; older runs have none
T95 = [12.706, 4.303, 3.182, 2.776, 2.571, 2.447, 2.365, 2.306, 2.262, 2.228, 2.201, 2.179, 2.160, 2.145, 2.131, 2.120, 2.110, 2.101,
       2.093, 2.086, 2.080, 2.074, 2.069, 2.064, 2.060, 2.056, 2.052, 2.048, 2.045, 2.042]
MEASURES = [("gar", "garden share"), ("in", "displacement in a garden, m/sample"), ("out", "displacement outside, m/sample"),
            ("clos", "hungry closing outside, m/sample"), ("closs", "closing as a share of the displacement outside"),
            ("away", "same-enemy near-away, m/sample"),
            ("near_exp", "near-enemy events per sample [exposure]"), ("hung_exp", "hungry-outside samples per sample [exposure]"),
            ("stay", "P(stay) = in garden now | in garden before"), ("enter", "P(enter) = in garden now | outside before")]

PLOT_ROWS = [("gar", "garden share"), ("enter", "P(enter)"), ("stay", "P(stay)"), ("clos", "hungry closing outside, m/sample"),
             ("near_exp", "near-enemy events per sample"), ("hung_exp", "hungry-outside samples per sample")]
PLOT_DIR = Path(__file__).resolve().parents[2] / "Logs/EvoSim/plots"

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


def group_sums(rows, armies):
    """{group: {part: sum over the rows and the armies}}, or None when a run has no group columns."""
    if not rows or not all(f"{a}_pbg_evolved_n" in rows[0] for a in armies):
        return None
    parts = list(GROUP_PARTS)
    if all(f"{a}_pbg_evolved_{c}" in rows[0] for a in armies for c in GROUP_PARTS_T8):
        parts += GROUP_PARTS_T8
    return {g: {c: sum(float(r[f"{a}_pbg_{g}_{c}"]) for r in rows for a in armies) for c in parts} for g in GROUPS}


def group_measures(s):
    """The measures of one group's sums (None for a 0 / 0, or for P(stay) and P(enter) of a run without those columns)."""
    out_mean = ratio(s["out_disp"], s["out_n"])
    clos = ratio(s["out_hungry_closing"], s["out_hungry_n"])
    return {"gar": ratio(s["garden"], s["n"]), "in": ratio(s["in_disp"], s["in_n"]), "out": out_mean, "clos": clos,
            "closs": ratio(clos, out_mean) if clos is not None and out_mean else None, "away": ratio(s["near_same_away"], s["near_same_n"]),
            "near_exp": ratio(s["near_same_n"], s["n"]), "hung_exp": ratio(s["out_hungry_n"], s["n"]),
            "stay": ratio(s["in_stay"], s["in_n"]) if "in_stay" in s else None,
            "enter": ratio(s["out_enter"], s["out_n"]) if "out_enter" in s else None}


def check_groups(rows, armies, every=5):
    problems = []
    for r in rows:
        first = int(r["t"]) < every                  # the window holds only the sample of tick 0: the groups are the whole cohort
        for a in armies:
            total = float(r[f"{a}_pb_n"])
            parts = {c: sum(float(r[f"{a}_pbg_{g}_{c}"]) for g in GROUPS) for c in ("n", "garden", "hungry_n", "in_n", "out_n")}
            for c, v in parts.items():
                whole = float(r[f"{a}_pb_{c}"]) if c in ("n", "garden", "hungry_n", "in_n", "out_n") else 0
                if v > whole + 1e-9:
                    problems.append(f"{a}: t={r['t']} groups' {c} {v:.0f} exceed the army's {whole:.0f}")
            if first and total > 0 and parts["n"] != total:
                problems.append(f"{a}: t={r['t']} the groups' n {parts['n']:.0f} is not the cohort {total:.0f}")
    return problems


def t_interval(diffs):
    n = len(diffs)
    m = sum(diffs) / n
    if n < 2:
        return m, None
    se = math.sqrt(sum((x - m) ** 2 for x in diffs) / (n - 1) / n)
    h = (T95[n - 2] if n - 1 <= 30 else 2.021 if n - 1 <= 40 else 2.000 if n - 1 <= 60 else 1.980 if n - 1 <= 120 else 1.960) * se
    return m, h


def source_of(name, info):
    """The source run of a garden run: the part of the variant after "src-" (source seed and its timestamp)."""
    variant = str(info.get("variant", ""))
    if "src-" not in variant:
        m = re.search(r"-src-(.+?)-s\d+-\d{8}-\d{6}$", name)
        return m.group(1) if m else name
    return variant.split("src-", 1)[1]


def sign_p(pos, neg):
    """Two-sided sign test: 2 x P(X <= min(pos, neg)), X ~ Binomial(pos + neg, 1/2), at most 1."""
    n = pos + neg
    if n == 0:
        return 1.0
    k = min(pos, neg)
    return min(1.0, 2 * sum(math.comb(n, i) for i in range(k + 1)) / 2 ** n)


def plot_groups(by_arm):
    """One panel per arm, one row per measure: a dot per source (mean over its garden seeds of evolved - founder), the mean as a bar
    with its t 95 % interval, a zero line. by_arm = {arm: {measure key: [per-source differences]}}. Writes probe-groups-<stamp>.png."""
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except ImportError:
        print("\nmatplotlib is not importable here: no plot (pip install matplotlib)")
        return
    panels = [(a, t) for a, t in (("full", "full arm (mutation on)"), ("nomut", "no-mutation arm")) if by_arm.get(a)]
    if not panels:
        return
    fig, axes = plt.subplots(1, len(panels), figsize=(6.5 * len(panels), 4.8), sharex=True, squeeze=False)
    for ax, (arm, title) in zip(axes[0], panels):
        n_max = 0
        for i, (key, name) in enumerate(PLOT_ROWS):
            d = by_arm[arm].get(key, [])
            if not d:
                continue
            n_max = max(n_max, len(d))
            y = len(PLOT_ROWS) - 1 - i
            m, h = t_interval(d)
            ax.barh(y, m, height=0.5, color="C3", alpha=0.30, xerr=h, error_kw={"ecolor": "C3", "capsize": 4, "lw": 1.6})
            ax.scatter(d, [y + (j % 5 - 2) * 0.05 for j in range(len(d))], s=22, color="C0", alpha=0.8, zorder=3)
        ax.axvline(0, color="0.4", lw=1)
        ax.set_yticks(range(len(PLOT_ROWS)))
        ax.set_yticklabels([n for _, n in PLOT_ROWS][::-1])
        ax.set_xlabel("evolved minus founder (per source)")
        ax.set_title(f"{title}, {n_max} sources")
        ax.grid(axis="x", color="0.9")
    axes[0][0].plot([], [], "o", color="C0", label="one source run")
    axes[0][0].bar([0], [0], color="C3", alpha=0.30, label="mean, t 95 % interval")
    fig.suptitle("Board gardens: evolved minus founder soldiers (last two rows: exposure, not behaviour)")
    fig.tight_layout(rect=(0, 0.06, 1, 1))
    fig.legend(*axes[0][0].get_legend_handles_labels(), loc="lower center", ncol=2, fontsize=9, frameon=False)
    PLOT_DIR.mkdir(parents=True, exist_ok=True)
    f = PLOT_DIR / f"probe-groups-{time.strftime('%Y%m%d-%H%M%S')}.png"
    fig.savefig(f, dpi=110)
    plt.close(fig)
    print(f"\nplot: {f.relative_to(PLOT_DIR.parents[2])}")


def groups_report(runs, max_t, armies_arg, every=5, plot=False):
    per_run = []        # (arm, run name, {group: sums})
    ok = True
    skipped = []
    for run in runs:
        rows = load(run, max_t)
        armies = armies_of(rows, armies_arg)
        sums = group_sums(rows, armies) if armies else None
        if sums is None:
            skipped.append(run.name)
            continue
        try:
            info = json.loads((Path(run) / "run_info.json").read_text())
        except (OSError, ValueError):
            info = {}
        arm = "nomut" if str(info.get("variant", run.name)).startswith("nomut-") or "nomut-src" in run.name else "full"
        per_run.append((arm, run.name, source_of(run.name, info), sums))
        print(f"\n{run.name}   arm {arm}, armies {','.join(armies)}, rows {len(rows)}")
        print("group     n      gar     in     out    clos   clos/out   away  | near_same_n  in_n  out_n  hungry_out_n")
        for g in GROUPS[:3]:
            m = group_measures(sums[g])
            print(f"{g:<8}{sums[g]['n']:6.0f}  {fmt(m['gar'], 3):>6} {fmt(m['in']):>6} {fmt(m['out']):>6} {fmt(m['clos']):>7} {fmt(m['closs']):>8} "
                  f"{fmt(m['away']):>7}  | {sums[g]['near_same_n']:10.0f} {sums[g]['in_n']:5.0f} {sums[g]['out_n']:6.0f} {sums[g]['out_hungry_n']:12.0f}")
        print(f"other   {sums['other']['n']:6.0f}  (not a group of the garden)")
        if "in_stay" in sums["evolved"]:
            print("group   P(stay)  in_stay  in_n | P(enter)  out_enter  out_n")
            for g in GROUPS[:3]:
                m, t = group_measures(sums[g]), sums[g]
                print(f"{g:<8}{fmt(m['stay'], 3):>6} {t['in_stay']:8.0f} {t['in_n']:5.0f} | {fmt(m['enter'], 3):>7} {t['out_enter']:10.0f} {t['out_n']:6.0f}")
        for p in check_groups(rows, armies, every)[:10]:
            print("  PROBLEM:", p)
            ok = False
    if skipped:
        print(f"\nSkipped, no group columns (made without groupSplit): {len(skipped)} runs, e.g. {skipped[0]}")
    if not per_run:
        print("\nno run with group columns: no comparison")
        return ok
    by_arm = {}
    for arm, label in (("full", "full arm (mutation on)"), ("nomut", "no-mutation arm")):
        mine = [(n, i, s) for a, n, i, s in per_run if a == arm]
        sources = sorted({i for _, i, _ in mine})
        print(f"\n{label}: {len(mine)} runs from {len(sources)} sources; unit = source run: mean over its garden seeds of evolved - founder,")
        print("  then the mean over sources, t 95 % interval over sources, sources with a positive difference, two-sided sign test p (zero differences left out)")
        if not mine:
            continue
        for key, name in MEASURES:
            diffs = []
            for src in sources:
                d = []
                for _, i, s in mine:
                    if i != src:
                        continue
                    e, f = group_measures(s["evolved"])[key], group_measures(s["founder"])[key]
                    if e is not None and f is not None:
                        d.append(e - f)
                if d:
                    diffs.append(sum(d) / len(d))
            if not diffs:
                print(f"  {name:<50} no source with both groups")
                continue
            by_arm.setdefault(arm, {})[key] = diffs
            m, h = t_interval(diffs)
            ci = "n/a (one source)" if h is None else f"{m - h:+.3f}, {m + h:+.3f}"
            pos, neg = sum(1 for d in diffs if d > 0), sum(1 for d in diffs if d < 0)
            print(f"  {name:<52} {m:+.3f}  [{ci}]  positive in {pos} of {len(diffs)} sources  sign p = {sign_p(pos, neg):.4f}")
    if plot:
        plot_groups(by_arm)
    return ok


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("runs", nargs="*")
    ap.add_argument("--max-t", type=int, default=None)
    ap.add_argument("--sample-every", type=int, default=5, help="the probe's sampleEvery (default 5)")
    ap.add_argument("--armies", default="")
    ap.add_argument("--groups", action="store_true", help="garden runs: the evolved / founder / drifted comparison (T2c)")
    ap.add_argument("--plot", action="store_true", help="with --groups: write Logs/EvoSim/plots/probe-groups-<stamp>.png")
    a = ap.parse_args()
    runs = find_runs(a.runs)
    if not runs:
        sys.exit("no run folders found")
    if a.groups:
        sys.exit(0 if groups_report(runs, a.max_t, [x for x in a.armies.split(",") if x], a.sample_every, a.plot) else 1)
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
