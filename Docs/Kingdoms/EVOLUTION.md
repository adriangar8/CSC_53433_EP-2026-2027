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

**Final numbers, rerun 2026-12-13 on the terrain board (D-001: `KingdomsNeural.unity` rebuilt from the terrain `Kingdoms.unity`), after the feature freeze.** They replace the flat-board numbers of 2026-12-02, which were measured before the freeze. The numbers are read from the files in `Logs/EvoSim/board-20261213/` (not committed): `takeoff.txt`, `garden-analysis.txt`, `tournament-analysis.txt`, `contact-analysis.txt`, `probe-groups.txt`, `first-meal.txt`. Intervals are t 95 % over source runs unless said otherwise. **There are only 4 full and 3 no-mutation source runs, so the intervals are wide and the sign tests cannot go below p = 0.125 (4 of 4) or 0.25 (3 of 3).**

### 1. Setting and takeoff

Variant `r4_d100_c100` of `K05_BoardNeural.asset`, both armies: start 100, floor 10, cap 100, maturity 20, mateEnergy 30, kill chance 0.25, baseCost and moveCost 0.2, start energy 60, grass meal energy 50. The control `r4_d100_c100_nomut` is the same with `World/noMutation` on. Harvest: 10 seeds per arm, 3000 ticks. An army takes off in a run if its population is at least 1.5 × floor from some row to the last row, that stretch lasts at least 1000 ticks, and its mean generation in the last row is at least 5 (`board_takeoff.py`, defaults `--min-stretch 1000 --min-gen 5`; the header of `takeoff.txt` names only the first condition).

| arm | p(any army takes off) [95 % Wilson] | sources in the garden and tournament |
|---|---|---|
| full (mutation) | 4/10 = 0.40 [0.17, 0.69] | 4 (seeds 4, 6, 8, 10) |
| no mutation | 3/10 = 0.30 [0.11, 0.60] | 3 (seeds 3, 4, 9) |

On the terrain, takeoff is rarer than on the flat board (11/21 and 10/21 before the freeze). We make learning claims on takeoff runs only: the 4 full and 3 no-mutation sources. The source runs are rerun to 10 000 ticks.

### 2. Common garden

Three groups of soldiers (evolved, founder, drifted) go into a fresh garden world, 3 seeds per source (`garden-analysis.txt`). Death-rate ratio, 95 % CI:

| arm | evolved / founder, pooled | evolved / founder, run level | drifted / founder, pooled |
|---|---|---|---|
| full, 4 sources | 0.55 (0.47–0.64) | 0.56 (0.42–0.73), 4 of 4 sources below 1 | 0.97 (0.84–1.13) |
| no mutation, 3 sources | 0.57 (0.47–0.68) | 0.56 (0.25–1.26), 3 of 3 sources below 1 | 1.02 (0.87–1.21) |

The run-level interval is the geometric mean of the per-source ratios with a t interval over sources. It is the wider one and the one to quote. In the full arm the evolved soldiers beat the founders in every source and the per-source interval is entirely below 1 in 4 of 4; in the no-mutation arm it is 2 of 3 and the run-level interval includes 1. In the no-mutation arm "drifted" is a second set of founders, not a mutation control. ![Kaplan–Meier, board gardens](img/board-garden-km.png)

### 3. Tournament

Two armies of 40 soldiers fight on the board, no births, seeds 1–5, both assignments of the sides, 1100 ticks. Score of A: 1 / 0.5 / 0 for more / equal / fewer survivors at T = 500 (`tournament-analysis.txt`).

| pairing, full arm | sources | score of A | sources above 0.5 / below, sign p | survivors A / B (of 40) | kills A / B per run |
|---|---|---|---|---|---|
| a10000 v founders | 4 | 1.00 (1.00–1.00) | 4 / 0, p = 0.125 | 16.8 / 4.4 | 0.93 / 0.65 |
| a3000 v founders | 4 | 0.91 (0.75–1.08) | 4 / 0, p = 0.125 | 10.6 / 4.0 | 0.50 / 0.82 |
| a1000 v founders | 3 | 0.98 (0.91–1.06) | 3 / 0, p = 0.250 | 10.1 / 4.1 | 1.23 / 0.87 |
| a10000 v a3000 | 4 | 0.82 (0.32–1.33) | 3 / 1, p = 0.625 | 17.4 / 10.7 | 0.30 / 0.17 |

- No mutation: a10000 v founders 0.72 (−0.50–1.94), 2 / 1, p = 1.000; a10000 v a3000 0.50 (0.25–0.75), 1 / 1, p = 1.000. Not distinguishable from 0.5 with 3 sources.
- Controls, founders v founders (30 matches): score of red 0.57 (0.39–0.74), no clear side effect.
- Kills per run are small and of the same order on both sides. The late army wins by having more survivors, not by killing clearly more. The tournament measures foraging and survival, not fighting skill.
- T = 250 is a sensitivity check and does not show the effect: a10000 v founders 0.59 (0.07–1.11), 2 / 2. The advantage shows from T = 500 on, when the founders have starved.

![Tournament, score against army age](img/board-tournament-curve.png) ![Tournament, survivors](img/board-tournament-survival.png)

### 4. Contact tournament

The same armies, but both start within 10 m (w10) or 25 m (w25) of the border (`contact-analysis.txt`). Full arm, 4 sources:

| start | a10000 v founders, score at T = 500 | survivors at T = 150, A / B | kill share of A to T = 500 | score at T = 150 |
|---|---|---|---|---|
| w10 | 0.94 (0.79–1.09), 4 / 0, p = 0.125 | 13.1 / 23.4 | 0.53 (0.49–0.57) | 0.03 (−0.05–0.10), 0 / 4 |
| w25 | 0.97 (0.90–1.05), 4 / 0, p = 0.125 | 21.1 / 26.3 | 0.51 (0.44–0.58) | 0.20 (−0.34–0.74), 1 / 3 |

The kill share is about 0.5: the evolved army does not kill more. At T = 500 the late army still wins. At T = 150 the founders are ahead (survivors 23.4 against 13.1 at w10; 26.3 against 21.1 at w25). The side-effect control at w25 hints at a red-side penalty (founders v founders: red scores 0.38 (0.21–0.56), the interval includes 0.5), so read w25 scores with that in mind. No mutation (3 sources): a10000 v founders 0.63 (−0.64–1.90) at w10 and 0.67 (−0.77–2.10) at w25. ![Contact, survivors](img/board-contact-survival.png) ![Contact, kills](img/board-contact-kills.png)

### 5. Where the evolved soldiers stand in the garden

`probe-groups.txt`, full arm, 4 sources (12 garden runs). Unit = source run: mean over its 3 garden seeds of evolved minus founder, then mean and t interval over sources.

| measure, evolved minus founder | difference [95 % interval] | sources positive | sign p |
|---|---|---|---|
| garden share | +0.163 [+0.053, +0.273] | 4 of 4 | 0.125 |
| P(enter): in a garden now, given outside before | +0.168 [+0.102, +0.233] | 4 of 4 | 0.125 |
| P(stay): in a garden now, given in one before | −0.136 [−0.205, −0.068] | 0 of 4 | 0.125 |
| hungry closing outside, m per sample | −0.006 [−0.042, +0.030] (not significant) | 1 of 4 | 0.625 |
| displacement in a garden, m per sample | +1.020 [+0.663, +1.378] | 4 of 4 | 0.125 |
| near-enemy events per sample (exposure) | −0.054 [−0.105, −0.003] | 0 of 4 | 0.125 |
| hungry-outside samples per sample (exposure) | −0.198 [−0.246, −0.149] | 0 of 4 | 0.125 |

The last two rows say how much of each situation a group meets, not how it behaves. The evolved soldiers spend more time in the gardens (share +0.16), get into them more often (P(enter) +0.17) and meet fewer hungry-outside situations and fewer near enemies. They also leave a garden more often once in one (P(stay) −0.14; negative on the flat board too, but only significant here), and they move more than the founders (+1.0 m per sample). The file gives only the differences, not the reason. No mutation (3 sources): garden share +0.210 [−0.071, +0.490], P(enter) +0.143 [−0.229, +0.515], P(stay) −0.010 [−0.707, +0.688]: all three intervals include 0.

One source differs from the rest in kind. In no-mutation source s3 the evolved soldiers hardly move (displacement about 0 inside and 0.1 outside, against 0.8–3.3 m for the founders), almost never enter a garden from outside (P(enter) 0.001–0.004) and never leave one (P(stay) 0.99–1.00); they barely move at all. This is the no-mutation source with the weakest death-rate ratio (0.78 (0.58–1.05)).

![Probe groups](img/board-probe-groups.png)

### 6. First meal

`first-meal.txt`: of the 40 soldiers of each army in a10000 v founders (full arm, 4 sources), the share that died before tick 200 with no meal, died after a meal, or was alive at tick 200.

- Far start: a10000 died with no meal 0.476 against 0.413 for the founders (difference +0.063 (−0.125–0.252), 3 of 4 sources positive). Not different from zero here, and the sign is opposite to the flat-board result of 2026-12-02.
- At w10 a10000 dies with no meal more often than the founders: 0.594 against 0.438 (difference +0.156 (−0.025–0.337), 4 of 4 sources positive), and its share alive at tick 200 is 0.304 against 0.485 (−0.181 (−0.365–0.002)). Compared with the far start, the share of a10000 that dies with no meal rises by 0.117 (0.088–0.147, 4 of 4 sources), that of the founders by 0.024 (0.012–0.037).
- At w25 the rise for a10000 is −0.029 (−0.087–0.029), not different from zero.

Kills are equal on both sides (kill share about 0.5 in section 4), so kills do not explain the extra loss of the evolved army at 10 m.

So the extra early loss of the evolved army in contact seems to be soldiers that never ate, and it shows at 10 m, not at 25 m. The w10 differences between the armies include 0 (no meal +0.156 (−0.025–0.337), alive −0.181 (−0.365–0.002), 4 of 4 sources, p = 0.125); the clearest figure is the rise of a10000 against its own far start (+0.117 (0.088–0.147)), which we did not test between the armies. ![First meal](img/board-first-meal.png)

### 7. What we claim and what we don't

We claim:

- Selection on the soldiers' networks improves foraging and survival. Evolved soldiers die at about 0.55 of the founders' rate in a common garden (4 of 4 full sources, run level 0.56 (0.42–0.73)), and 3 of 3 no-mutation sources are also below 1 (run level 0.56 (0.25–1.26), the interval includes 1). They win the tournament at T = 500 against founders (4 of 4 sources, full arm; section 3).
- The late army wins wars by surviving: more survivors, kills of the same order (sections 3 and 4).
- The evolved soldiers spend more time in gardens and enter them more often (section 5).

We do not claim:

- Better fighting. The kill share is about 0.5.
- Approach to gardens from afar. Hungry closing is not different from zero.
- Retreat from enemies. They meet fewer enemies, probably because they are in the gardens more often.
- Any difference between the full and the no-mutation arm. The no-mutation arm has 3 sources and its intervals include no effect in the tournament and in the three probe rows listed in section 5 (its near-enemy exposure row, not listed, is −0.060 [−0.114, −0.006]).
- Any result without takeoff. Runs without a takeoff are not in the sources.
- Anything about JEV from this section. These are neural runs.
- That the flat-board numbers (2026-12-02) hold on the terrain: the death-rate ratio is similar (0.55 against 0.50), but the sources are fewer (4 against 11), P(stay) is now significantly negative (it was not on the flat board), and the first-meal result changed.

Caveats:

- The sources are conditional on takeoff (4 of 10 and 3 of 10 runs).
- With 4 sources the smallest possible sign-test p is 0.125; with 3 it is 0.25. The significance comes from the run-level intervals, not from the sign tests.
- The pooled intervals are optimistic: soldiers in one run are not independent. Use the run-level and per-source numbers.
- The founders v founders control at w25 has a point estimate of 0.38 for red (0.21–0.56), a possible red-side penalty.
- One machine, one pipeline run (2026-12-13, Windows with WSL). Neural runs replay exactly from the same seed.

### 8. Reproduction

Close the Unity editor, then from the repo root:

```bash
Tools/Evolution/run_board.sh
python3 -I Tools/Evolution/publish_evidence.py
```

The plots need matplotlib in the `python3` that runs (Python 3.12 or newer; `board_takeoff.py` uses a nested f-string). Without it the stages still run and the analysis texts say "matplotlib is not importable"; install it and rerun `run_board.sh --only analyse`, `--only tournament` and `--only contact` with `--date <folder date>` (finished runs are skipped).

`run_board.sh` runs the stages harvest, extend, trends, garden, analyse, tournament, contact (on the terrain board with 10 seeds per arm about 1 h on the Windows laptop; the older flat board took 2.5–3 h and about 18 GB of disk). It writes `Logs/EvoSim/board-<date>/` and the plots in `Logs/EvoSim/plots/`. `publish_evidence.py` copies the newest plot of each kind to `Docs/Kingdoms/img/board-*.png`, so this page shows the new figures.
