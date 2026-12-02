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

**Every number in this section is pre-freeze, 2026-12-02, rerun after the freeze.** The numbers are read from the files in `Logs/EvoSim/board-20261202/` (not committed): `takeoff.txt`, `garden-analysis.txt`, `tournament-analysis.txt`, `contact-analysis.txt`, `probe-groups.txt`, `first-meal.txt`. Intervals are t 95 % over source runs unless said otherwise.

### 1. Setting and takeoff

Variant `r4_d100_c100` of `K05_BoardNeural.asset`, both armies: start 100, floor 10, cap 100, maturity 20, mateEnergy 30, kill chance 0.25, baseCost and moveCost 0.2, start energy 60, grass meal energy 50. The control `r4_d100_c100_nomut` is the same with `World/noMutation` on. Harvest: 21 seeds per arm, 3000 ticks. An army takes off in a run if its population is at least 1.5 × floor from some row to the last row, that stretch lasts at least 1000 ticks, and its mean generation in the last row is at least 5 (`board_takeoff.py`, defaults `--min-stretch 1000 --min-gen 5`; the header of `takeoff.txt` names only the first condition).

| arm | p(any army takes off) [95 % Wilson] | sources in the garden and tournament |
|---|---|---|
| full (mutation) | 11/21 = 0.52 [0.32, 0.72] | 11 |
| no mutation | 10/21 = 0.48 [0.28, 0.68] | 10 |

We make learning claims on takeoff runs only: the 11 full and 10 no-mutation sources. The source runs are rerun to 10 000 ticks.

### 2. Common garden

Three groups of soldiers (evolved, founder, drifted) go into a fresh garden world, 3 seeds per source (`garden-analysis.txt`). Death-rate ratio, 95 % CI:

| arm | evolved / founder, pooled | evolved / founder, run level | drifted / founder, pooled |
|---|---|---|---|
| full, 11 sources | 0.50 (0.45–0.55) | 0.50 (0.40–0.63), 10 of 11 sources below 1 | 0.96 (0.88–1.06) |
| no mutation, 10 sources | 0.53 (0.48–0.58) | 0.54 (0.42–0.71), 9 of 10 sources below 1 | 1.01 (0.92–1.12) |

The run-level interval is the geometric mean of the per-source ratios with a t interval over sources. It is the wider one and the one to quote. In the no-mutation arm "drifted" is a second set of founders, not a mutation control. ![Kaplan–Meier, board gardens](img/board-garden-km.png)

### 3. Tournament

Two armies of 40 soldiers fight on the board, no births, seeds 1–5, both assignments of the sides, 1100 ticks. Score of A: 1 / 0.5 / 0 for more / equal / fewer survivors at T = 500 (`tournament-analysis.txt`).

| pairing, full arm | sources | score of A | sources above 0.5 / below, sign p | survivors A / B (of 40) | kills A / B per run |
|---|---|---|---|---|---|
| a10000 v founders | 11 | 0.91 (0.72–1.11) | 10 / 1, p = 0.012 | 17.8 / 4.3 | 0.78 / 0.75 |
| a3000 v founders | 11 | 0.85 (0.65–1.05) | 10 / 1, p = 0.012 | 11.0 / 4.3 | 0.63 / 0.68 |
| a1000 v founders | 10 | 0.86 (0.64–1.08) | 9 / 1, p = 0.021 | 9.8 / 4.3 | 0.84 / 0.87 |
| a10000 v a3000 | 11 | 0.81 (0.61–1.01) | 9 / 2, p = 0.065 | 17.8 / 11.0 | 0.35 / 0.26 |

- No mutation: a10000 v founders 0.86 (0.63–1.10), 9 / 1, p = 0.021; a10000 v a3000 0.49 (0.41–0.58), 4 / 3, p = 1.000.
- Controls, founders v founders (30 matches): score of red 0.47 (0.30–0.63), no side effect.
- Kills per run are about equal in the first three pairings. The late army wins by having more survivors, not by killing more. The tournament measures foraging and survival, not fighting skill.

![Tournament, score against army age](img/board-tournament-curve.png) ![Tournament, survivors](img/board-tournament-survival.png)

### 4. Contact tournament

The same armies, but both start within 10 m (w10) or 25 m (w25) of the border (`contact-analysis.txt`). Full arm, a10000 v founders, 11 sources:

| start | score at T = 500 | survivors at T = 150, A / B | kill share of A to T = 500 | score at T = 150 |
|---|---|---|---|---|
| w10 | 0.84 (0.61–1.07), 9 / 2, p = 0.065 | 17.3 / 22.1 | 0.50 (0.46–0.54) | 0.25 (0.03–0.48), 3 / 8 |
| w25 | 0.89 (0.68–1.09), 10 / 1, p = 0.012 | 24.4 / 24.8 | 0.48 (0.44–0.52) | 0.46 (0.21–0.71), 6 / 5 |

The kill share is 0.50 at w10: the evolved army does not kill more. At T = 500 the late army still wins. At T = 150 the founders are level (w25) or ahead (w10, survivors 22.1 against 17.3). ![Contact, survivors](img/board-contact-survival.png) ![Contact, kills](img/board-contact-kills.png)

### 5. Where the evolved soldiers stand in the garden

`probe-groups.txt`, full arm, 11 sources. Unit = source run: mean over its 3 garden seeds of evolved minus founder, then mean and t interval over sources.

| measure, evolved minus founder | difference [95 % interval] | sources positive | sign p |
|---|---|---|---|
| garden share | +0.220 [+0.140, +0.301] | 10 of 11 | 0.0117 |
| P(enter): in a garden now, given outside before | +0.164 [+0.112, +0.215] | 10 of 11 | 0.0117 |
| P(stay): in a garden now, given in one before | −0.048 [−0.161, +0.064] (not significant) | 3 of 11 | 0.2266 |
| hungry closing outside, m per sample | +0.025 [−0.062, +0.112] (not significant) | 5 of 11 | 1.0000 |
| near-enemy events per sample (exposure) | −0.068 [−0.089, −0.047] | 0 of 11 | 0.0010 |
| hungry-outside samples per sample (exposure) | −0.182 [−0.257, −0.106] | 1 of 11 | 0.0117 |

The last two rows say how much of each situation a group meets, not how it behaves. The evolved soldiers meet fewer near enemies. This may be because they spend more time in the gardens, but the file gives only the difference, not the reason. No mutation: garden share +0.140 [+0.049, +0.231], 9 of 10 sources; P(enter) +0.110 [+0.049, +0.170], 9 of 10; P(stay) −0.074 [−0.208, +0.060].

Three sources differ from the rest. These per-source values are computed (mean over the source's three garden seeds, from the per-run tables in `probe-groups.txt`; the summary does not list sources):

- Full source s20: garden share −0.080, P(enter) −0.043, P(stay) +0.313. It is the only full source where the evolved soldiers are in the gardens less, and the only one with evolved/founder death rate above 1 (1.07 (0.81–1.42)). The no-mutation source s20 looks the same (garden share −0.051, ratio 1.03).
- No-mutation source s13: garden share +0.392 (the largest), P(stay) +0.175, P(enter) +0.057. These soldiers get into the gardens and settle there.

Displacement in m per sample (computed, same way), inside a garden / outside:

| source | evolved inside / outside | founders inside / outside |
|---|---|---|
| full s20 | 0.04 / 0.28 | 2.01 / 2.27 |
| no mutation s20 | 0.01 / 0.51 | 2.06 / 2.30 |
| no mutation s13 | 0.31 / 2.50 | 1.48 / 2.27 |

In full s20 and no-mutation s20 the evolved soldiers hardly move, inside or outside, while the founders move about 2 m per sample. In no-mutation s13 the evolved soldiers hardly move inside gardens but move normally outside (2.50 against 2.27 for the founders).

![Probe groups](img/board-probe-groups.png)

### 6. First meal

`first-meal.txt`: of the 40 soldiers of each army in a10000 v founders (full arm, 11 sources), the share that died before tick 200 with no meal, died after a meal, or was alive at tick 200.

- Far start: a10000 died with no meal less often than founders, 0.361 against 0.458 (difference −0.097 (−0.195–0.002), 10 of 11 sources negative, p = 0.0117).
- At w10 that advantage is gone: 0.510 against 0.478. Compared with the far start, the share of a10000 that dies with no meal rises by 0.149 (0.115–0.183, 11 of 11 sources), that of the founders by 0.020 (−0.001–0.042). The share alive at tick 200 falls by 0.227 for a10000 and 0.089 for founders.
- At w25 the rise for a10000 is 0.012 (−0.014–0.037), not different from zero.

Kills are equal on both sides (kill share 0.50 in section 4), so kills do not explain the extra loss of the evolved army at 10 m.

So the extra loss of the evolved army in contact is soldiers that never ate, and it shows at 10 m, not at 25 m. ![First meal](img/board-first-meal.png)

### 7. What we claim and what we don't

We claim:

- Selection on the soldiers' networks improves foraging and survival. Evolved soldiers die at about half the rate of founders in a common garden, with and without mutation (section 2). They also win the tournament (section 3).
- The late army wins wars by surviving: more survivors, same kills (sections 3 and 4).

We do not claim:

- Better fighting. The kills are equal.
- Approach to gardens from afar. Hungry closing is not different from zero. The evolved soldiers enter gardens more often, but we did not show that they walk toward them.
- Retreat from enemies. They meet fewer enemies because they are in the gardens more often.
- Any result without takeoff. Runs without a takeoff are not in the sources.
- Anything about JEV from this section. These are neural runs.

Caveats:

- The sources are conditional on takeoff (11 of 21 and 10 of 21 runs).
- The pooled intervals are optimistic: soldiers in one run are not independent. Use the run-level and per-source numbers.
- One machine, one pipeline run. Neural runs replay exactly from the same seed.
- Pre-freeze: all numbers are to be rerun after the freeze.

### 8. Reproduction

Close the Unity editor, then from the repo root:

```bash
Tools/Evolution/run_board.sh
python3 -I Tools/Evolution/publish_evidence.py
```

`run_board.sh` runs the stages harvest, extend, trends, garden, analyse, tournament, contact (about 2.5–3 h, about 18 GB of disk). It writes `Logs/EvoSim/board-<date>/` and the plots in `Logs/EvoSim/plots/`. `publish_evidence.py` copies the newest plot of each kind to `Docs/Kingdoms/img/board-*.png`, so this page shows the new figures.
