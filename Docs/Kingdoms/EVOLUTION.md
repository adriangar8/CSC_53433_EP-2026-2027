# Evolution in Kingdoms: what we showed and how to rerun it

Status: 2026-11-26, branch `evo/neural`. Evidence for the checklist row "Agents optimizing their behavior…".

The sections below up to "How to rerun" are the older evidence on the 48 m world (tag `evo-48m`). The newer evidence on the 192 m board is the last section, "Board world (192 m)".

## Why the original scene did not evolve

- **Tiny armies and few births.** Start 6, floor 3, cap 15, maturity 150: with a random brain only about 30 % of the soldiers are born (the rest are floor immigrants), and the best lineage reaches generation 3–4 on average (up to 7) in 5000 ticks.
- **Weak coupling.** A soldier's sentence genes move an LLM only a little, so the changes we see in JEV runs are mostly drift (see Limits).
- **Slow.** A JEV run of 5000 ticks takes 6–60 minutes and needs the GPU servers, so we cannot run many seeds.

## What we changed

| | JEV showcase (K02) | Neural proof (K03, K04) |
|---|---|---|
| Brain | JEV (LLM reads the genes) | `NeuralBrain`, the weights are the genome |
| Maturity | 50 on `MatingRule` **and** `AgeSense` | 50 on `MatingRule` only (neural soldiers have no `AgeSense`) |
| Kill chance | 0.25 | 0.25 |
| Start / floor / cap | 6 / 3 / 15 (scene) | 20 / 5 / 20 (`cap20`) |
| Run | 5000 ticks, ~40 min, servers needed | 30 000 ticks, ~25 s, no servers |

**Scene builders** (editor closed, Unity 6000.3.9f1, from the repo root):

- `KingdomsNeuralScene` copies `Kingdoms.unity` to `Assets/Student/Scenes/KingdomsNeural.unity` and makes red and blue neural (menu Tools ▸ Kingdoms ▸ Build Neural Scene; or `-executeMethod KingdomsNeuralScene.RunCommandLine [-source scene] [-out scene]`). Species ids stay `red` / `blue`. The source scene is only copied, never saved.
- `KingdomsGardenScene` turns that scene into `KingdomsGarden.unity`, with a founder pool made of three groups (evolved, founder, drifted); `-executeMethod KingdomsGardenScene.RunCommandLine`.

## Evidence

**Common garden (G4).** We release three groups of 20 networks per army into a fresh world (no floor, cap 60, 3000 ticks, seeds 1–3) and compare their death rates:

- *evolved*: the living soldiers (generation ≥ 1) of the better army of a 30 000-tick source run;
- *founder*: fresh networks from the standard founder pool;
- *drifted*: other founder networks given as many random mutations as the evolved ones carry on their lineages (k ≈ 50 in the first source run we checked), the "mutation alone" control.

Death-rate ratio (95 % CI), pooled over 3 seeds and both armies, for the 10 `cap20` source runs (with mutation) and the 10 `cap20_nomut` source runs:

| | evolved / founder | drifted / founder | source runs with the evolved CI below 1 |
|---|---|---|---|
| Mutating sources, pooled | **0.63 (0.56–0.71)** | 0.94 (0.84–1.05) | **7 of 10** |
| No-mutation sources, pooled | 0.76 (0.68–0.85) | 0.97 (0.87–1.09) † | 4 of 10 |

Per source run (seed of the source run; evolved/founder, drifted/founder):

| source | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 |
|---|---|---|---|---|---|---|---|---|---|---|
| mutating, evolved | 0.69 | 0.48 | 0.71 | 0.59 | 0.53 | 0.58 | 0.86 | 0.55 | 0.69 | 0.71 |
| mutating, drifted | 1.01 | 0.99 | 1.12 | 1.09 | 0.76 | 0.86 | 0.78 | 0.97 | 0.84 | 1.00 |
| no mutation, evolved | 0.95 | 0.51 | **1.60** | 0.64 | 0.82 | 0.85 | 0.52 | 0.56 | 0.75 | 0.78 |
| no mutation, drifted † | 1.08 | 0.85 | 1.27 | 1.07 | 0.94 | 1.05 | 0.81 | 1.04 | 0.72 | 0.89 |

† In no-mutation sources there are no mutations to copy (k = 0), so this group is a second set of founder networks, not a mutation control.

Evolved soldiers also leave about 2–9 times the offspring of founder soldiers, and 74–91 % of the living soldiers' ancestry at the end is evolved (mutating sources). Kaplan–Meier curves: ![mutating sources](img/garden-km-full-sources.png) ![no-mutation sources](img/garden-km-nomut-sources.png)

**Trends over 30 000 ticks** (10 seeds, winning army, first → last 1000-tick window; `cap20` / `cap20_nomut`): starvation hazard 2.40 → 1.35 / 2.68 → 2.08 per soldier per 1000 ticks, stop share 0.42 → 0.13 / 0.42 → 0.03, speed 0.47 → 0.66 / 0.47 → 0.72, births per soldier 1.9 → 6.4 / 2.8 → 6.5. The losing army shrinks (8 → 5 soldiers) and stays at a mean generation of about 0.1, kept alive by floor immigrants. ![starvation hazard](img/winner-starve-hazard.png) ![mean generation](img/winner-mean-gen.png)

**What we claim, and what not.** The death rate of soldiers falls because of selection on their networks: evolved networks beat founder networks in 7 of 10 source runs, and the drifted control, which has the same amount of mutation without selection, does not beat them in any. Mutation alone does not help. The no-mutation sources still improve (0.76), so recombination of neurons under selection is enough for part of it; mutation adds the rest (0.63).

## Limits

- **One army wins the shared grass on the 48 m world.** In `cap30` the other army never evolves (0 of 10 runs); in `cap20` both armies evolve in 5 of 10. The losing army lives on floor immigrants. The garden's evolved group always comes from the winner.
- **Drifted k is approximate** (lineage load from `alleles.jsonl`, crossover counted as the mean of the parents). The garden's three cohorts are random draws from the pool (about 10/10/10 per army, not exact); `garden.py` reports the realised sizes.
- **JEV changes are mostly drift.** In the 12 K02 runs the winning allele of a locus is still a founder sentence in 25 of 30 cases in `full` and in all 30 in `nomut`, and a seed does not pin a JEV run (fresh runs with the same seed differ, replays from the answer cache are identical). Neural runs replay exactly: two Unity launches of `cap20` seed 1 give the same events hash.
- Source and garden runs live in `Logs/EvoSim/runs/` (not committed); K04's variants point at those local folders.

## How to rerun (on the 48 m world, or on a new source scene)

Close the Unity editor. From the repo root:

```bash
U=/Applications/Unity/Hub/Editor/6000.3.9f1/Unity.app/Contents/MacOS/Unity
python3 -m pip install -r Tools/Evolution/requirements.txt     # optional: plots; the scripts write CSV and tables without it
```

1. **Neural scene (~30 s).** `$U -batchmode -nographics -projectPath . -executeMethod KingdomsNeuralScene.RunCommandLine -source Assets/Student/Scenes/Kingdoms.unity` (for the 192 m world give its scene as `-source`; it overwrites `KingdomsNeural.unity`). Look for `valid` in the log. Scale start/floor/cap of the `cap20` variant in `K03_KingdomsNeural.asset` to the area.
2. **K03 `cap20`, 10 seeds (~5 min).**
   `for s in 1 2 3 4 5 6 7 8 9 10; do $U -batchmode -nographics -projectPath . -executeMethod KingdomsBatch.RunCommandLine -asset K03_KingdomsNeural -variant cap20 -seed $s -ticks 30000 -logFile /tmp/k03-$s.log; done`
   (variant `cap20_nomut` for the no-mutation sources). Each run is ~25 s and writes `Logs/EvoSim/runs/K03_KingdomsNeural-cap20-s<n>-<time>`; keep one folder per seed.
3. **Trends (seconds).** `python3 Tools/Evolution/neural_trends.py Logs/EvoSim/runs/K03_KingdomsNeural-cap20-s*-* --role winner` (and `--role loser`); plots go to `Logs/EvoSim/plots/`.
4. **Garden scene (~30 s) and K04 (seconds).** `$U ... -executeMethod KingdomsGardenScene.RunCommandLine`, then `python3 Tools/Evolution/make_garden_scenario.py Logs/EvoSim/runs/K03_KingdomsNeural-cap20-s*-*` (writes `K04_KingdomsGarden.asset`, one variant per source run).
5. **Garden runs (a few minutes for 10 sources × 3 seeds).** For each variant name in the asset: `$U ... -executeMethod KingdomsBatch.RunCommandLine -asset K04_KingdomsGarden -variant <name>` (all 3 seeds in one launch, ~5 s per run plus ~30 s start).
6. **Analysis.** `python3 Tools/Evolution/garden.py Logs/EvoSim/runs/K04_KingdomsGarden-*` prints the per-source and pooled table and writes the Kaplan–Meier PNG and a CSV.

JEV showcase (needs the servers, `Tools/EvoSimServers/evosim-connect.sh`): `Tools/Evolution/run_night.sh K02_KingdomsSelection` (12 runs, about 8 hours), then `python3 Tools/Evolution/jev_alleles.py` for the allele plots and the winning-allele table.

## Board world (192 m)

**Final numbers, long run 2026-12-15 (T-009 phase B) on the final terrain board (`729cb9c`, Adrián; D-001: `KingdomsNeural.unity` rebuilt from the terrain `Kingdoms.unity`).** They replace the numbers of the 2026-12-14 rerun (5 and 5 sources, 10 000 ticks; T-009 phase A, kept in the git history and the ticket Work log), the first terrain rerun (2026-12-13) and the flat-board numbers of 2026-12-02. The source runs now go to **100 000 ticks** and there are **10 full and 10 no-mutation source runs**. The numbers are read from the files in `Logs/EvoSim/board-20261215/` (not committed): `takeoff.txt`, `garden-analysis.txt`, `tournament-analysis.txt`, `contact-analysis.txt`, `probe-groups.txt`, `first-meal.txt`. Intervals are t 95 % over source runs unless said otherwise. With 10 sources the smallest sign-test p is 0.002 (10 of 10).

### 1. Setting and takeoff

Variant `r4_d100_c100` of `K05_BoardNeural.asset`, both armies: start 100, floor 10, cap 100, maturity 20, mateEnergy 30, kill chance 0.25, baseCost and moveCost 0.2, start energy 60, grass meal energy 50. The control `r4_d100_c100_nomut` is the same with `World/noMutation` on. Harvest: seeds 1–21 per arm at 3000 ticks, stopping once 10 runs per arm had a takeoff (`--want 10 --max-seeds 40`). An army takes off in a run if its population is at least 1.5 × floor from some row to the last row, that stretch lasts at least 1000 ticks, and its mean generation in the last row is at least 5 (`board_takeoff.py`, defaults `--min-stretch 1000 --min-gen 5`; the header of `takeoff.txt` names only the first condition). Each takeoff run is then extended to 100 000 ticks (about 33 min each, 6.6 GB; a pilot chose this length: 200 000 would not fit the 20 h budget). The mean generation of the taking-off armies at tick 100 000 ranges from 1271 to 4082 (`garden-sources.txt`).

| arm | p(any army takes off) [95 % Wilson] | takeoffs, red / blue armies | sources (seeds) |
|---|---|---|---|
| full (mutation) | 10/21 = 0.48 [0.28, 0.68] | 5 / 5 of 21 | 10 (1, 2, 4, 5, 6, 12, 13, 14, 15, 18) |
| no mutation | 10/21 = 0.48 [0.28, 0.68] | 7 / 3 of 21 | 10 (2, 5, 6, 7, 10, 13, 14, 15, 19, 21) |

Takeoff is about as frequent as in the rerun of 2026-12-14 (5/10 in each arm) and on the flat board (11/21 and 10/21). In no run did both armies take off in the first 3000 ticks (p(both) = 0/21 [0.00, 0.15]). We make learning claims on takeoff runs only. In the longer runs the other army of a source often takes off too, between tick 1000 and tick 95 700 (`garden-sources.txt`).

### 2. Common garden

Three groups of soldiers (evolved, founder, drifted) go into a fresh garden world, 3 seeds per source (`garden-analysis.txt`). Death-rate ratio, 95 % CI:

| arm | evolved / founder, pooled | evolved / founder, run level | drifted / founder, run level |
|---|---|---|---|
| full, 10 sources | 0.47 (0.43–0.52) | 0.50 (0.40–0.62), 10 of 10 sources below 1 | 0.92 (0.80–1.05), 6 of 10 below 1 |
| no mutation, 10 sources | 0.55 (0.50–0.61) | 0.58 (0.40–0.86), 8 of 10 below 1 | 0.94 (0.84–1.05), 7 of 10 below 1 |

The run-level interval is the geometric mean of the per-source ratios with a t interval over sources. It is the wider one and the one to quote. In the full arm the evolved soldiers beat the founders in every source and the per-source interval is entirely below 1 in 9 of 10; the drifted soldiers are not different from the founders (entirely below 1 in 1 of 10), and evolved against drifted is 0.54 (0.43–0.68), 9 of 10 sources below 1. In the no-mutation arm "drifted" is a second set of founders, not a mutation control; the per-source interval is entirely below 1 in 7 of 10. Two no-mutation sources go the other way: s14 (1.16 (0.88–1.54)) and s15 (1.66 (1.24–2.23)). In both the ancestry column of `garden-analysis.txt` shows 0.00 for the evolved cohort at the end; we did not look further. ![Kaplan–Meier, board gardens](img/board-garden-km.png)

### 3. Tournament

Two armies of 40 soldiers fight on the board, no births, seeds 1–5, both assignments of the sides, 1100 ticks. Score of A: 1 / 0.5 / 0 for more / equal / fewer survivors at T = 500 (`tournament-analysis.txt`). The armies are the source's soldiers at tick 1000, 3000, 10 000, 30 000 and 100 000, taken only if at least 20 soldiers of that colour born in the run are alive at that tick.

**Learning curve, full arm: army of age k against founders**

| army age (ticks) | sources | score at T = 500 | sources above 0.5 / below, sign p | survivors A / B (of 40) | score at T = 250 |
|---|---|---|---|---|---|
| 0 (founders v founders, 30 control matches) | – | 0.43 (0.26–0.61) | – | 3.2 / 3.4 | – |
| 1 000 | 8 | 0.91 (0.76–1.06) | 7 / 0, p = 0.016 | 10.0 / 3.1 | 0.56 (0.36–0.76) |
| 3 000 | 10 | 0.98 (0.97–1.00) | 10 / 0, p = 0.002 | 10.8 / 2.8 | 0.47 (0.26–0.68) |
| 10 000 | 10 | 1.00 (1.00–1.00) | 10 / 0, p = 0.002 | 16.8 / 2.6 | 0.73 (0.52–0.95) |
| 30 000 | 10 | 1.00 (1.00–1.00) | 10 / 0, p = 0.002 | 19.2 / 2.6 | 0.89 (0.78–1.00) |
| 100 000 | 10 | 1.00 (1.00–1.00) | 10 / 0, p = 0.002 | 21.0 / 2.8 | 0.88 (0.81–0.95) |

The a1000 row has 8 sources: in s4 and s15 fewer than 20 soldiers of the winner army were alive at tick 1000. The score at T = 500 is at its ceiling from 10 000 ticks, so it cannot show later gains. Two measures that can: the survivors (16.8 → 19.2 → 21.0 of 40 from 10 000 to 100 000 ticks, while the founders stay at about 2.7) and the head-to-head matches against younger armies:

| pairing, full arm | sources | score of A | sources above 0.5 / below, sign p | survivors A / B |
|---|---|---|---|---|
| a100000 v a10000 | 10 | 0.81 (0.66–0.96) | 8 / 1, p = 0.039 | 21.2 / 16.9 |
| a100000 v a3000 | 10 | 0.98 (0.96–1.01) | 10 / 0, p = 0.002 | 21.4 / 11.1 |
| a10000 v a3000 | 10 | 0.84 (0.65–1.04) | 9 / 1, p = 0.021 | 16.8 / 10.9 |
| a10000 v a1000 | 8 | 0.81 (0.54–1.08) | 7 / 1, p = 0.070 | 17.7 / 10.0 |
| a3000 v a1000 | 8 | 0.54 (0.20–0.87) | 4 / 4, p = 1.000 | 11.1 / 10.2 |

So in the full arm the army keeps getting better beyond 10 000 ticks (the 100 000-tick army beats the 10 000-tick army in 8 of 10 sources), but each step adds less: +6.0 survivors from 3000 to 10 000, +2.4 to 30 000, +1.8 to 100 000. We did not play a30000 v a100000, so we cannot say whether the curve flattens between them. The 1000-tick and 3000-tick armies are not different from each other (4 / 4). At T = 250 the 100 000-tick army beats the founders in 10 of 10 sources (0.88 (0.81–0.95), p = 0.002) and the 10 000-tick army in 7 of 10 (0.73 (0.52–0.95), p = 0.344); the younger armies need the founders to starve first (T = 500). Alone on the board (the other army without soldiers), the 100 000-tick army has 22.4 survivors at T = 500 against 21.0 with the founders present: the founders take away 1.35 (1.01–1.69) of them.

**No mutation** (`r4_d100_c100_nomut`): a10000 v founders 0.93 (0.80–1.06), 8 sources, 8 / 0, p = 0.008; a100000 v founders 0.91 (0.79–1.03), 10 sources, 10 / 0, p = 0.002; survivors 14.5 and 13.8 of 40, so no gain from 10 000 to 100 000 ticks. a100000 v a10000: 0.56 (0.41–0.71), 8 sources, of which 7 are exactly 0.5 (equal survivors in every match; we did not check whether the two armies are the same soldiers) and 1 is above, survivors 15.3 / 14.6. a10000 v a3000: 0.48 (0.35–0.60), 6 sources, 1 / 1. The a10000 row has 8 sources (s5 and s14 had fewer than 20 soldiers of the army alive at tick 10 000) and the a3000 row 6. The no-mutation armies are as good as the full-arm ones against the founders at 10 000 ticks, and, unlike the full arm, do not improve afterwards.

- Controls, founders v founders (30 matches): score of red 0.43 (0.26–0.61) at T = 500, 0.58 (0.41–0.76) at T = 250, 0.57 (0.40–0.73) at T = 1000, no clear side effect.
- Kills per run are small and of the same order on both sides (a100000 v founders 0.53 / 0.62). The late army wins by having more survivors, not by killing clearly more. The tournament measures foraging and survival, not fighting skill.

![Tournament, score against army age](img/board-tournament-curve.png) ![Tournament, survivors](img/board-tournament-survival.png)

### 4. Contact tournament

The same armies, but both start within 10 m (w10) or 25 m (w25) of the border (`contact-analysis.txt`). Full arm, 10 sources:

| start | pairing | score at T = 500 | survivors at T = 150, A / B | score at T = 150 | kill share of A to T = 500 |
|---|---|---|---|---|---|
| w10 | a10000 v founders | 0.96 (0.91–1.01), 10 / 0, p = 0.002 | 15.4 / 22.4 | 0.14 (−0.01–0.30), 1 / 9, p = 0.021 | 0.49 (0.46–0.53) |
| w10 | a100000 v founders | 1.00 (1.00–1.00), 10 / 0, p = 0.002 | 15.9 / 22.6 | 0.13 (−0.03–0.29), 1 / 9, p = 0.021 | 0.48 (0.45–0.52) |
| w25 | a10000 v founders | 0.99 (0.97–1.01), 10 / 0, p = 0.002 | 22.4 / 25.4 | 0.34 (0.12–0.56), 3 / 6, p = 0.508 | 0.50 (0.46–0.53) |
| w25 | a100000 v founders | 1.00 (1.00–1.00), 10 / 0, p = 0.002 | 24.9 / 25.2 | 0.50 (0.32–0.68), 4 / 5, p = 1.000 | 0.48 (0.45–0.52) |

The kill share is about 0.5: the evolved army does not kill more. At T = 500 the late army wins in every source at both widths. At T = 150 the founders are ahead at w10 for both ages (1 of 10 sources above 0.5 and 9 below, p = 0.021, at both ages), level at w25 for the 100 000-tick army and a little behind for the 10 000-tick army. Compared with the far start, the 100 000-tick army ends with 6.6 fewer survivors at w10 (−6.61 (−8.35 – −4.87)) and 2.2 more at w25 (+2.20 (1.11–3.29)); the 10 000-tick army has 4.4 fewer at w10 (−4.38 (−5.62 – −3.14)) and 2.1 more at w25 (+2.13 (0.50–3.76)). The side-effect controls show no red-side penalty (founders v founders, T = 500: red scores 0.53 (0.36–0.71) at w10 and 0.57 (0.40–0.73) at w25). The 100 000-tick army against the 10 000-tick army: 0.68 (0.39–0.98), 7 / 3, p = 0.344 at w10 and 0.73 (0.52–0.95), 7 / 3, p = 0.344 at w25. No mutation: a10000 v founders 0.67 (0.31–1.03), 8 sources, 5 / 3 at w10 and 0.82 (0.58–1.07), 7 / 1 at w25; a100000 v founders 0.70 (0.41–0.99), 7 / 3 and 0.80 (0.58–1.02), 8 / 2. ![Contact, survivors](img/board-contact-survival.png) ![Contact, kills](img/board-contact-kills.png)

### 5. Where the evolved soldiers stand in the garden

`probe-groups.txt`, 10 sources per arm (30 garden runs each). Unit = source run: mean over its 3 garden seeds of evolved minus founder, then mean and t interval over sources.

| measure, evolved minus founder | full: difference [95 % interval] | sources positive, sign p | no mutation: difference [95 % interval] |
|---|---|---|---|
| garden share | +0.307 [+0.253, +0.362] | 10 of 10, 0.002 | +0.174 [+0.087, +0.260] |
| P(enter): in a garden now, given outside before | +0.214 [+0.188, +0.241] | 10 of 10, 0.002 | +0.147 [+0.079, +0.215] |
| P(stay): in a garden now, given in one before | +0.000 [−0.111, +0.111] | 4 of 10, 0.754 | −0.121 [−0.264, +0.022] |
| hungry closing outside, m per sample | +0.013 [−0.052, +0.079] | 6 of 10, 0.754 | +0.084 [−0.064, +0.232] |
| displacement in a garden, m per sample | +0.960 [+0.531, +1.388] | 9 of 10, 0.021 | +1.034 [+0.290, +1.779] |
| displacement outside, m per sample | +0.713 [+0.635, +0.792] | 10 of 10, 0.002 | +0.601 [+0.295, +0.907] |
| near-enemy events per sample (exposure) | −0.068 [−0.087, −0.050] | 0 of 10, 0.002 | −0.059 [−0.076, −0.042] |
| hungry-outside samples per sample (exposure) | −0.235 [−0.268, −0.202] | 0 of 10, 0.002 | −0.173 [−0.250, −0.097] |

The two exposure rows say how much of each situation a group meets, not how it behaves. The evolved soldiers spend more time in the gardens (share +0.31), get into them more often (P(enter) +0.21), move more than the founders and meet fewer hungry-outside situations and fewer near enemies. They stay in a garden as often as the founders (P(stay) +0.00 in the full arm; in the 2026-12-14 rerun it was weakly negative with 5 sources, which does not hold with 10). Hungry soldiers do not close in on a garden more than the founders: the interval includes 0 in both arms (the 2026-12-14 rerun had +0.08 with an interval above 0 in the full arm; it does not hold with 10 sources). The file gives only the differences, not the reason.

![Probe groups](img/board-probe-groups.png)

### 6. First meal

`first-meal.txt`: of the 40 soldiers of each army in an army v founders match (full arm, 10 sources), the share that died before tick 200 with no meal, died after a meal, or was alive at tick 200.

- a10000 v founders, far start: no meal 0.509 against 0.491 (difference +0.018 (−0.056–0.093), 5 of 10 sources positive). Not different from zero.
- a10000 v founders at w10: no meal 0.557 against 0.463, difference +0.095 (0.013–0.176), 8 of 10 sources positive, sign p = 0.109; the share alive at tick 200 is 0.361 against 0.465 (−0.104 (−0.193 – −0.015), 2 of 10 positive). At w25 the difference is 0.000 (−0.100–0.100) and the share alive is 0.536 against 0.545.
- a3000 v founders: the 3000-tick army has more soldiers dying without a meal already at the far start (+0.115 (0.052–0.178), 10 of 10 sources, p = 0.002), at w10 (+0.197 (0.115–0.279), 10 / 10) and at w25 (+0.110 (0.037–0.182), 8 / 10).
- Compared with its own far start, a10000 at w10 has a larger no-meal share (+0.048 (0.012–0.083), 9 of 10 sources, p = 0.021), a larger share that ate (+0.076 (0.066–0.087), 10 of 10) and a smaller share alive (−0.124 (−0.160 – −0.089), 10 of 10). The founders show the same rise in meals (+0.059 (0.050–0.069)) and a smaller drop in the share alive (−0.031 (−0.053 – −0.009)).

Kills are equal on both sides (kill share about 0.5 in section 4). So the early loss of the evolved army when it starts at 10 m is real in the full arm at 10 sources (more soldiers dead without a meal, fewer alive at tick 200, and the founders ahead at T = 150 in section 4). The file does not say why these soldiers die; it is not fighting. ![First meal](img/board-first-meal.png)

### 7. What we claim and what we don't

We claim:

- Selection on the soldiers' networks improves foraging and survival. Evolved soldiers die at about half the founders' rate in a common garden (full arm: pooled 0.47, run level 0.50 (0.40–0.62), 10 of 10 sources; no mutation: run level 0.58 (0.40–0.86), 8 of 10). They win the tournament at T = 500 against founders in 10 of 10 sources (full arm, from the 3000-tick army on; section 3).
- In the full arm the army keeps improving after 10 000 ticks: 21.0 survivors for the 100 000-tick army against 16.8 for the 10 000-tick army, and it beats the 10 000-tick army in 8 of 10 sources (0.81 (0.66–0.96), p = 0.039). The steps get smaller.
- The late army wins wars by surviving: more survivors, kills of the same order (sections 3 and 4).
- The evolved soldiers spend more time in gardens and enter them more often (section 5).

We do not claim:

- Better fighting. The kill share is about 0.5.
- That hungry evolved soldiers approach gardens from afar. The hungry-closing interval includes 0 in both arms.
- That evolved soldiers stay in a garden more or less often than the founders (P(stay) is 0 in the full arm).
- Retreat from enemies. They meet fewer enemies, probably because they are in the gardens more often.
- That learning is faster or better with mutation in general. The full arm improves after 10 000 ticks and the no-mutation arm does not, but the run-level death-rate intervals overlap (0.50 (0.40–0.62) and 0.58 (0.40–0.86)), and the no-mutation arm wins the tournament against founders as well. We did not test why the no-mutation armies stop improving.
- That the curve is flat after 100 000 ticks, or between 30 000 and 100 000 (no such match).
- Any result without takeoff. Runs without a takeoff are not in the sources.
- Anything about JEV from this section. These are neural runs.
- That the flat-board numbers (2026-12-02) hold on the terrain in every respect: the death-rate ratio is similar (0.47 against 0.50), the sources are fewer (10 against 11), and the first meal now shows an early loss of the evolved army at w10.

Caveats:

- The sources are conditional on takeoff (10 of 21 seeds with a takeoff per arm).
- The pooled intervals are optimistic: soldiers in one run are not independent. Use the run-level and per-source numbers.
- In the no-mutation arm 2 of 10 sources have a higher death rate for the evolved soldiers than for the founders (s14, s15) and the a1000, a3000 and a10000 rows have 8, 6 and 8 sources because armies with fewer than 20 soldiers are not played.
- The score ceiling (1.00 at T = 500 from 10 000 ticks) hides differences between old armies; survivors and head-to-head matches are the sensitive measures.
- One machine, one pipeline run (2026-12-15, Windows with WSL). Neural runs replay exactly from the same seed.
- The armies were trained on the board as it was at `729cb9c`: without the 882 trees added on 2026-12-14 (they block 6.5 % of the cells and are not placed symmetrically) and with random garden regrowth. The final scene has the trees and timed crop cycles, set to every 20 ticks, grown in 7 (the same mean wait as the random regrowth; the cycles first committed, every 75–100 ticks, stopped every army from taking off). On the final scene (master `4ee4339`, 2026-12-15; `Logs/EvoSim/validate-final/`, not committed) the results hold: the 100 000-tick armies beat the founders in 10 of 10 sources in the tournament (survivors 21.0 / 3.5; no mutation 0.89, 9 of 10) and in the contact tournament at w10 and w25; the garden death-rate ratio is 0.51 (0.44–0.58), 10 of 10 sources below 1 (no mutation 0.55 (0.39–0.78), 8 of 10). Training was not repeated there; takeoff on the final scene is 8/21 (full) and 4/21 (no mutation). The w25 contact control now favours red (0.67 (0.50–0.83)).

### 8. Reproduction

Close the Unity editor, then from the repo root:

```bash
Tools/Evolution/run_board.sh
python3 -I Tools/Evolution/publish_evidence.py
```

The long run of 2026-12-15 used `Tools/Evolution/run_board.sh --want 10 --max-seeds 40 --long-ticks 100000 --extend-deadline "2026-12-15 06:00" --date 20261215` (about 13.5 h on the Windows laptop: the harvest, 20 extends of about 25 min, then garden, tournament and contact; `Logs/EvoSim` is 82 GB afterwards, with phase A and the pilot). Armies are named by their true tick (`a1000` ... `a100000`) and each run folder keeps its own `armies/`.

The numbers of this section come from commit `07ea365`, tagged `t009-evidence`. Later commits add trees to the shared terrain data (`KingdomsTerrainData.asset`), which changes the walkable cells, so the runs replay exactly only from that tag: `git worktree add <dir> t009-evidence`.

The plots need matplotlib in the `python3` that runs (Python 3.12 or newer; `board_takeoff.py` uses a nested f-string). Without it the stages still run and the analysis texts say "matplotlib is not importable"; install it and rerun `run_board.sh --only analyse`, `--only tournament` and `--only contact` with `--date <folder date>` (finished runs are skipped).

`run_board.sh` runs the stages harvest, extend, trends, garden, analyse, tournament, contact (on the terrain board with 10 seeds per arm about 1 h on the Windows laptop; the older flat board took 2.5–3 h and about 18 GB of disk). It writes `Logs/EvoSim/board-<date>/` and the plots in `Logs/EvoSim/plots/`. `publish_evidence.py` copies the newest plot of each kind to `Docs/Kingdoms/img/board-*.png`, so this page shows the new figures.
