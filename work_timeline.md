# Work timeline: Kingdoms at war (CSC_53433_EP, 2026-2027)

What each member of the group added on top of what the teachers gave us: the course repository (EvoSim, Lab 1),
the Lab 2 terrain tools and slides, and the later labs. This file is the record we use for the report and the
defense on Dec 16, so it must say precisely who did what, how, and why.

Group: Adrián Garcia, Karl Zeeny, Prakhar.

## How to write your entries (everyone, please read)

- Write only in **your own section** (below). Several people editing the same lines makes merge conflicts.
- One entry per piece of work, **newest first**, with the template below. Add the entry in the same commit as the work
  (or right after it), not weeks later.
- Only what **we** added. When you change or extend teacher material, say what the teacher version did and what you
  changed ("Builds on").
- Be precise: file paths, commit hashes, scene and object names, parameter values, run folders, numbers. Someone else
  must be able to find and rerun your work from the entry alone.
- Explain the method: the algorithm, the maths (formulas in plain text), why this choice and not another one, and the
  references it comes from.
- Say what is not finished or not tested.
- Say whether an AI assistant helped and for what (code drafting, debugging, writing). Honest and short.

### Entry template

```
### YYYY-MM-DD: <short title>

- Builds on: <teacher material used, or "nothing">
- What I added: <one or two sentences>
- How it works: <method, algorithm, maths; why this choice>
- Files and commits: <paths; commit hashes; scenes/objects; settings>
- Results and evidence: <numbers, run folders, screenshots, videos>
- References: <papers, docs, assets with licence>
- Status: <done / partly done / not tested; known problems>
- Grading item: <the CHECKLIST.md row it serves, if any>
- AI assistance: <none / tool and what for>
```

---

## Adrián Garcia

### 2026-12-02: Scenery merge undone, to add the lab work step by step

- Builds on: my scenery commit ba85738 and the merge of Prakhar's branch a95b61a (both 2026-12-02).
- What I did: reverted both on master (two revert commits), so master is again the flat 192 m board with the knights,
  plus the teachers' learned vegetation brush (5dbe4b9). The plan is to bring Prakhar's brushes, his scenery and my
  walls back one lab at a time, each tested on its own.
- Where the work is: Prakhar's branch `prakhar` (0eb7922) and my commit ba85738: Kingdoms.unity built from KingdomsFlat
  by Prakhar's builder; KingdomTerrainGround (walls block soldiers: cells within wall half width 0.75 m + soldier radius
  0.4 m of a wall segment, or within tower radius + 0.4 m of a tower, are not walkable; checked with a flood fill: with
  the gates shut the capitals' insides are cut off, with them open every castle cell is reachable); KingdomsNeuralScene
  reading KingdomsFlat so Karl's runs stay on the flat board.
- Bringing it back: a reverted merge cannot simply be merged again (git counts it as merged). Use
  `git revert <revert commit>` to restore everything at once, or `git checkout ba85738 -- <paths>` /
  `git checkout 0eb7922 -- <paths>` for one piece at a time.
- Kept on master: the MARL builder settings that fixed the stalled run (tickLimit 0, PerFixedUpdate, 2 ticks per
  FixedUpdate, WaitMode Freeze), and the timeline entries.
- Status: done. The compile errors seen this afternoon were not from the merge: a new untracked file
  `02 - Instance Brushes/MultiprefabBrush.cs` declared a second `SimpleInstanceBrush` class; deleting it fixed them.
- AI assistance: Claude (revert plan, finding the compile error).

### 2026-12-01: First MARL training run (red MA-POCA against neural blue)

- Builds on: my MARL implementation (entry below).
- What I added: the first training run, on my laptop, with mlagents 1.1.0 in conda (Python 3.10.12, setuptools < 70,
  see Tools/MARL/README.md).
- How it works: `mlagents-learn Tools/MARL/kingdoms_poca.yaml --run-id red-poca-01`, then Play in KingdomsMARL.
- Results and evidence: Tools/MARL/results/red-poca-01 (not in git); ran 02:16 to 02:40, 72k steps; checkpoint
  RedArmy-71811.pt, no .onnx exported. Individual (meal) reward 0.13 to 0.53; entropy 1.79 to 1.51; group reward still noisy.
  Too short to conclude anything.
- Status: a long run is still to do. Bug found in EvoSim (World.Update, RunSpeed.Fast): after a Responsive wait for the
  brains, the loop `while (elapsed < fastBudgetMs && !stopped && !waiting)` never runs again, so the world stays at tick 0.
  Workaround: PerFixedUpdate or WaitMode Freeze. To report to Paul Boursin.
- AI assistance: Claude (setup, debugging).

### 2026-12-01: MARL implementation: red learns with ML-Agents (MA-POCA)

- Builds on: Unity ML-Agents Release 23 (com.unity.ml-agents 4.0.0, mlagents 1.1.0); EvoSim's Brain interface; Karl's
  neural-scene builder (for the blue army).
- What I added: an EvoSim brain backed by ML-Agents, the scene where red learns against neural blue, and the trainer
  configuration.
- How it works:
  - MarlBrain extends EvoSim's Brain. EvoSim's Ask-brains phase gives it the red soldiers due to decide this tick. For each
    one it finds or creates a SoldierAgent (an ML-Agents Agent), gives it its observation, calls RequestDecision, then
    steps the Academy once by hand (AutomaticSteppingEnabled = false, Academy.EnvironmentStep): the observations go to
    the Python trainer or the model, one discrete action per soldier comes back, and the brain answers EvoSim with a
    one-hot row, so EvoSim plays that action as usual. Memoizable = false (no memo, no answer cache).
  - Observation o_i (size: sum of the token counts of red's senses + 5): every sense token one-hot (Energy, Stamina,
    Enemy, Other soldier, Food, Carcass, Castle, Age...), the signed depth in its own territory / 100 m clipped to [-1, 1],
    the unit direction (x, z) to its nearest castle, that distance / 100 m clipped to [0, 1], and its army's share of the
    living soldiers. Action a_i: one discrete branch over red's 6 actions (eat, hunt, follow, rest, mate, hide).
  - All red soldiers are one SimpleMultiAgentGroup sharing one policy (behavior "RedArmy"). Group reward:
    r = +1 per blue soldier killed by red, -1 per red soldier killed, and at the end of each episode (2000 ticks)
    (n_red - n_blue) / (n_red + n_blue). Individual shaping: +0.05 per meal. The world never resets: EndGroupEpisode every
    2000 ticks, the soldiers alive start the next episode.
  - Births and deaths: an agent is created at the soldier's first decision and registered in the group; when the soldier
    dies its agent object is destroyed (never EndEpisode, as ML-Agents recommends for groups), so MA-POCA's attention
    critic still credits it with the army's later rewards (posthumous credit assignment). Agent MaxStep = 0 (the group
    handles episodes).
  - KingdomsMARL.unity (Tools ▸ Kingdoms ▸ Build MARL Scene): a copy of Kingdoms.unity with the board; blue converted to the
    neural brain exactly as Karl's builder does (no servers, fast); red keeps its Kingdoms actions and senses, its LLM
    mutation removed (the policy does not read the genes), its brain set to MarlBrain.
  - Trainer: Tools/MARL/kingdoms_poca.yaml (poca, batch 1024, buffer 10240, lr 3e-4, beta 0.01, epsilon 0.2,
    lambda 0.95, 3 epochs, 2 × 256 hidden units, gamma 0.99, time horizon 64, 5M steps).
- Files: Assets/Student/MARL/ (MarlBrain.cs, SoldierAgent.cs, Student.MARL.asmdef), Assets/Student/Editor/KingdomsMarlScene.cs,
  Assets/Student/Scenes/KingdomsMARL.unity, Tools/MARL/ (README.md, kingdoms_poca.yaml), Packages/manifest.json
  (com.unity.ml-agents 4.0.0).
- Results and evidence: compiles; KingdomsMARL plays in the Editor with 80 red agents in the group (random actions without a
  trainer), no errors. Training not started yet.
- References: as in the MARL design entry; ML-Agents documentation, "Agents: Groups for Cooperative Scenarios".
- Status: implemented, not trained.
- Grading item: "Agents optimizing their behavior to reach a goal by learning from the interaction".
- AI assistance: Claude (code, testing through Unity MCP).

### 2026-12-01: MARL design: one army learns to fight together (MA-POCA)

- Builds on: the RL course (CSC_53439_EP, MARL part: CTDE, credit assignment, what to share); Unity ML-Agents and the
  MA-POCA paper given by the professor.
- What I added: the design for training the red army with multi-agent reinforcement learning against the evolving blue
  army: [Docs/Kingdoms/MARL.md](Docs/Kingdoms/MARL.md). Implementation follows.
- How it works, why MA-POCA:
  - Inside an army the soldiers cooperate; between armies they compete. There are 80 to 160 soldiers per army, they die
    and are born every tick, and each one only sees its surroundings.
  - A centralised joint policy does not scale to 100+ agents; independent learners (one PPO per soldier) suffer
    non-stationarity and the credit assignment problem; MADDPG and COMA assume a fixed set of agents, and COMA is costly.
  - MA-POCA is centralised training with decentralised execution: one policy shared by all soldiers of the army
    (parameter sharing), each acting on its own observation; during training a centralised critic with self-attention
    over the soldiers alive at that time gives each one a counterfactual baseline (COMA's idea, without its cost).
  - It solves posthumous credit assignment: a soldier that dies still learns from the reward its army gets after its
    death, without absorbing states. That is exactly our case.
  - The enemy is treated as part of the environment (non-stationary, because blue keeps evolving); self-play can be added
    if both armies learn.
- Rewards planned: group reward +1 per enemy killed, -1 per own soldier killed, ±1 at the end of an episode (win/loss);
  +0.05 per meal as small individual shaping. Observations: the soldier's sense tokens one-hot plus its signed distance to
  the border and directions to the nearest castle, enemy and garden. Actions: the same 6 actions as the genome soldiers.
- Files and commits: Docs/Kingdoms/MARL.md (fae38ac).
- References: Cohen et al., "On the Use and Misuse of Absorbing States in Multi-agent Reinforcement Learning", 2021
  (MA-POCA); Foerster et al., "Counterfactual Multi-Agent Policy Gradients", AAAI 2018 (COMA); Lowe et al., "Multi-Agent
  Actor-Critic for Mixed Cooperative-Competitive Environments", NeurIPS 2017 (MADDPG); Juliani et al., "Unity: A General
  Platform for Intelligent Agents", 2018 (ML-Agents); ML-Agents Release 23 (com.unity.ml-agents 4.0.0, mlagents 1.1.0).
- Status: design only.
- Grading item: "Agents optimizing their behavior to reach a goal by learning from the interaction".
- AI assistance: Claude (literature search, comparison of the options, writing).

### 2026-12-01: The Kingdoms game board (territories, castles, gardens)

- Builds on: EvoSim's Lab 1 world (FlatGround, CoverLayer "thickets" from value noise, FoodGrid with uniform regrowth,
  random founder positions) and Lab1_Full's size (192 m).
- What I added: a fixed game board for the war, used by Kingdoms.unity and KingdomsNeural.unity:
  - an irregular, medieval-looking border that splits the ground into the red (lower-left) and blue (upper-right)
    territories;
  - castles where a soldier is safe from the enemy only if the castle belongs to its own kingdom;
  - food only in 3 × 3-tile gardens near the castles;
  - newcomers spawned in their own territory;
  - a new action and a new sense so that soldiers can go home to be safe;
  - a view that shows the board in Edit mode, without pressing Play, for the terrain and asset work of Labs 2 and 3.
- How it works:
  - **Border.** Medieval borders followed rivers, ridges and old fiefs, so they are irregular at every scale, like
    coastlines (Richardson; Mandelbrot). Along the diagonal from the top-left corner A to the bottom-right corner C
    (length L, parameter t in [0, 1], unit normal n pointing into red), the border point is
    P(t) = A + t (C - A) + o(t) n, with
    o(t) = a L sin(pi t) (f(t) - f(1 - t)) / (2 N).
    f is 1-D fractal value noise: f(t) = sum over k of 2^(-H k) v_k(b 2^k t), where v_k interpolates random lattice
    values with a smooth step, b = 2 (large bends), 6 octaves, Hurst exponent H = 0.65 (lower H = rougher),
    N = sum of the weights, a = 0.24. sin(pi t) pins the border to the two corners. Because f(t) - f(1 - t) is odd
    around t = 1/2, o(1 - t) = -o(t): the border is symmetric under the half-turn about the centre of the ground, so the
    two territories have exactly the same shape and area. A point p belongs to red when its signed distance
    s(p) = (p - A)·n - o(t(p)) is positive, with t(p) = (p - A)·(C - A) / L^2.
  - **Castles.** The capital is the point of the territory farthest from the border (the deepest refuge, the
    heartland). The other castles c_i minimise the expected squared distance a soldier must run to the nearest castle,
    weighted by danger: E = integral over the territory of rho(x) min_i |x - c_i|^2, with rho(x) = exp(-d(x) / lambda),
    d the distance to the border, lambda = 40 m. This is a weighted centroidal Voronoi tessellation, solved with Lloyd's
    algorithm (40 iterations): assign every point to its nearest castle, move each castle to the rho-weighted centroid
    of its cell, repeat; the capital stays fixed; a castle is never closer than 16 m to the border nor 9 m to the edge.
    Optimal quantisation theory (Gersho) gives a castle density proportional to rho^(1/2) in 2-D, so castles gather
    towards the front, like the marcher castles of medieval frontiers, while the whole kingdom stays covered. Start:
    farthest-point sampling. Sizes: capital 14 m, castles 10 m, 5 castles per kingdom.
  - **Gardens.** Von Thünen's model of land use: the most intensive farming lies in a ring around each settlement,
    where carrying food costs least. The 32 gardens of a kingdom are split between its castles in proportion to the land
    each castle serves (the area of its Voronoi cell, largest-remainder rounding). Around castle c, garden j sits at
    angle j * 137.5° (the golden angle, as in sunflower phyllotaxis, Vogel 1979: an even spread for any count) plus a
    small jitter, and at radius r = sqrt(U(13^2, 32^2)) m (uniform in area inside the ring). Gardens are snapped to the
    2 m food grid (a garden is exactly 3 × 3 food cells = 6 × 6 m), at least 4 m + their side from the border and 11 m
    from other gardens and castles. Food near shelter keeps a meal short; the front castles' gardens lie near the border
    and become the farms worth raiding (any soldier may eat in any garden).
  - **Fairness.** Blue's castles and gardens are the half-turn image of red's.
  - **Fixed board.** The layout comes from its own seed (Layout Seed = 1), not from the run seed (which changes every
    run), so the board is the same in every run and in Edit mode.
  - **Castles as cover.** KingdomCastles extends EvoSim's CoverLayer: the cover cells are the castle squares, and
    IsHiddenFrom is true only when the soldier stands in a castle of its own kingdom (then the enemy cannot see, target
    or strike it).
  - **Gardens as food.** KingdomGardens extends FoodGrid: grass exists only in garden cells; each empty garden cell
    regrows with probability 0.06 per tick (Lab 1 meadows: 0.0015), half of them full at the start.
  - **Newcomers.** KingdomBoard.OnBorn moves founders and floor immigrants (not babies) to a random point of their own
    territory at least 30 m from the border, outside castles.
  - **Hide and Castle.** CastleHideAction ("hide"): run to the nearest castle of your own kingdom and stay inside.
    CastleSense ("Castle"): inside / close (< 5 m) / near (< 20 m) / far / none; a soldier always knows the way home,
    so it is not limited by vision. The hide gene has 4 founder sentences ("Retreat to the castle when you are hungry
    and weak.", "Hide in the castle when an enemy is close.", "Stay out of the castle and keep fighting.", "Shelter in
    the castle only after a long chase.").
  - **Scale.** Ground 192 m (Lab1_Full); per army: start 80, floor 10, cap 160. Knights twice as big (scale 0.5).
- Files and commits (fae38ac):
  - Assets/Student/Kingdoms/: KingdomBoard.cs, KingdomCastles.cs, KingdomGardens.cs, CastleSense.cs,
    CastleHideAction.cs, KingdomBoardView.cs
  - Assets/Student/Editor/KingdomsBoardScene.cs: menu Tools ▸ Kingdoms ▸ Apply Board, applies everything to
    Kingdoms.unity (safe to run again)
  - Settings: Lab1 World/Environment/Kingdom board (inspector)
  - Scenes changed: Assets/EvoSim/Scenes/Kingdoms.unity; Assets/Student/Scenes/KingdomsNeural.unity (rebuilt with
    Karl's builder); prefabs Assets/Student/Soldiers/RedSoldier.prefab, BlueSoldier.prefab (knight scale)
- Results and evidence: KingdomsNeural plays on the new board with no errors; screenshots in Captures/ (local).
- References: L. F. Richardson, "The problem of contiguity", 1961; B. Mandelbrot, "How long is the coast of Britain?",
  Science 1967; S. Lloyd, "Least squares quantization in PCM", IEEE Trans. IT 1982; Q. Du, V. Faber, M. Gunzburger,
  "Centroidal Voronoi Tessellations", SIAM Review 1999; A. Gersho, "Asymptotically optimal block quantization", IEEE
  Trans. IT 1979; J. H. von Thünen, "Der isolierte Staat", 1826; H. Vogel, "A better way to construct the sunflower
  head", Math. Biosciences 1979.
- Status: done in KingdomsNeural; Kingdoms with the JEV brain not played yet (servers being set up on vanda); the board
  on a terrain ground (Lab 2) not tested.
- Grading item: "Theme compliance, originality, visual presentation"; "Agents responding to the surrounding
  environment" (castles, gardens, territory).
- AI assistance: Claude (code drafting, the maths write-up, testing through Unity MCP).

### 2026-11-30: Model servers when the GPUs are busy

- Builds on: Karl's evosim-connect.sh and my evosim-servers.sh (below).
- What I added: the connect script copes with other students' jobs on the room GPUs, and a scan of every room machine.
- How it works:
  - vLLM asks for 90 % of the GPU at start-up (gpu_memory_utilization 0.90), so a GPU is usable only if
    free × 10 ≥ total × 9. A machine of mine whose GPU is taken is skipped, and the script offers a second install on an
    idle machine; the old machine stays in CANDIDATE_MACHINES so all installs are tried later.
  - gpu-scan.sh: ssh to the ~170 machines of rooms 30 to 36 (DSI list) in parallel (40 at a time, 5 s timeout), read
    nvidia-smi and who, and print them sorted by free memory; `--best` returns the best idle machine (nobody logged in
    first).
  - Tunnels use `-o ControlMaster=no -o ControlPath=none`, because a shared (ControlMaster/ControlPersist) ssh
    connection kept ports 8000/11434 after Ctrl+C; free_ports recognises those processes.
- Files and commits: Tools/EvoSimServers/gpu-scan.sh, evosim-connect.sh, README.md (0ee08ca, 67e66f8).
- Results and evidence: on 2026-11-30 vendee, albatros, hibou and verdier were taken by one 8-process training job of
  another user (15-17 GB each); the scan found labre, and on 2026-12-01 vanda.
- Status: done.
- Grading item: infrastructure.
- AI assistance: Claude (scripts).

### up to 2026-11-30: Knight soldiers

- Builds on: EvoSim's ActionView (action marker and body darkening) and Body module.
- What I added: animated knights for both armies instead of capsules: red with a short sword and Helmet1, blue with a
  club and Helmet3.
- How it works: KnightView (extends ActionView) plays the knight's clips without an Animator Controller, with a
  PlayableGraph and an AnimationMixerPlayable of 4 inputs (idle, walk, run, attack). Each frame it picks the target clip
  from the soldier's state: attack on the rising edge of StruckThisTick (played once, for the clip's length), run when
  MetersMoved ≥ 1.5 m per tick, walk when ≥ 0.05, idle otherwise; the mixer weights move towards the target at
  Time.deltaTime / 0.15 s, so clips blend smoothly. The energy darkening is applied only to the tunic's material slot
  (MaterialPropertyBlock on material index 0), so skin and metal keep their colours. Weapons and helmets are parented to
  the Palm.R and Head bones.
- Files and commits: Assets/Student/Soldiers/KnightView.cs, RedSoldier.prefab, BlueSoldier.prefab, RedSoldier.mat,
  BlueSoldier.mat; Assets/Student/Models/Knight/ (import: Generic rig, Loop Time on idle, walk, run) (b9b79cd).
- References: Quaternius, "LowPoly Animated Knight" (CC0); Unity Playables API.
- Status: done; seen in KingdomsNeural; weapon orientation during attacks to check.
- Grading item: "Theme compliance, originality, visual presentation"; makes "Agents interacting with other agents"
  visible. Not "Procedural animated agent" (the clips are not procedural).
- AI assistance: Claude (KnightView code, import steps).

### 2026-11-15 to 2026-11-18: Kingdoms scene and first experiments

- Builds on: Lab 1 (Lab1_Small, the Predator and Prey species, the JEV brain and the Ollama mutator).
- What I added: the first version of the war, Assets/EvoSim/Scenes/Kingdoms.unity: two armies, red and blue, each a
  copy of the Lab 1 predator, each the other's prey, both grazing grass (Diet: Grass + the enemy).
  - Species red / blue ("red soldier", "blue soldier"); prompt header "You decide what a red soldier does next in a
    medieval war."; enemies are not edible meat (Edible energy 0); the Prey species kept in the first runs, removed in the "economy" runs.
  - The eat action and the Food sense copied from Prey; actions eat, hunt, follow, rest, mate.
  - Hunt gene founders: "Attack enemies whenever they come close.", "Hunt only when you are hungry.", "Chase any enemy
    you see.", "Keep chasing until the target is caught."
  - Prompts fixed for the new species (Search Rule, Kinematic Locomotion placeholders).
  - Act order "All Mixed" instead of "Species In Turn".
- Results and evidence (Logs/EvoSim/runs, local, 1000 ticks each, JEV brain):
  - With "Species In Turn" (kingdom_reference, seed 1234) red, first in the hierarchy, acts first every tick: red 71
    kills and 23 births against blue 53 kills and 3 births. With "All Mixed" the winner changes with the seed (seed 1234:
    red 82 kills / blue 66; seed 1: blue 119 / red 62; seed 2: blue 56 / red 59), so the order bias is gone.
  - "economy" runs (no prey; soldiers live on grass and on each other): no starvation, but soldiers die before maturity
    (150 ticks), so the floor keeps the armies alive (up to 32 immigrants per army in 1000 ticks); max generation 1 to 2;
    JEV invalid answers 11 to 14 %. Conclusion: too short and too few births for evolution, which Karl then studied
    properly (his entries).
  - Tool: compare_runs.py (local) compares runs side by side per species (births, deaths by cause, kills, lifespan,
    generations, actions).
- Files and commits: Assets/EvoSim/Scenes/Kingdoms.unity (c903e64, e4de84c).
- Status: superseded by the board (2026-12-01), which keeps this logic.
- AI assistance: Claude (step-by-step guidance, validation errors).

### 2026-11 (before 11-15, approx.): EvoSim model servers on the Polytechnique machines

- Builds on: the course's Docker image (docker compose with vLLM serving JEV-9B and Ollama with gemma4), which cannot run
  on the room machines (no root, no Docker).
- What I added: evosim-servers.sh, an install and start script without root or Docker, later integrated by Karl into
  Tools/EvoSimServers with the laptop-side connect scripts.
- How it works: everything under /Data/<login>/evosim (local disk of the machine): uv, a Python 3.12 venv, the course
  image's vLLM build (0.31.1rc1.dev88+g81198e97b, CUDA 13 wheels: cu130, which the 595 driver supports), Ollama from its
  tarball (CPU only), JEV-9B at the pinned revision with the jev-decision LoRA adapter, FP8 quantisation when the GPU has
  ≥ 15 GB and compute capability ≥ 8.0. vLLM flags copied from the course's compose.yaml. Ports from the user id
  (JEV = 20000 + uid mod 10000, Ollama = JEV + 10000) so several students can share a machine. Commands: setup, start,
  stop, status, logs. Unity reaches the servers through an ssh tunnel to localhost:8000 and :11434.
- Files and commits: Tools/EvoSimServers/evosim-servers.sh (integrated by Karl in 237ccf6).
- Results and evidence: JEV ready in 110 s on vendee (RTX 4000 Ada, 20 GB) at the first start.
- Status: done.
- Grading item: infrastructure.
- AI assistance: Claude (script).

---

## Karl Zeeny

### 2026-12-15: Audit of Adrián's and Prakhar's commits of 2026-12-14, merge into master, crop cycles 20/7 (not a ticket; checks of T-009)

- Builds on: the 4 commits on origin/master of 2026-12-14 (Adrián: terrain and knights; Prakhar: animals, crops, trees, `KingdomGardens` timed cycles) and the T-009 phase B evidence (`Docs/Kingdoms/EVOLUTION.md` section 7).
- What I added: a check whether those commits change the simulation, so whether T-009's numbers still hold on the final board; the merge into local master (`a34c694`); a fix of the crop cycles in `Kingdoms.unity` (`cfe3c51`); the evolution scenes rebuilt from the merged scene (`4ee4339`); a caveat in section 7 and the tag `t009-evidence` on `07ea365` (`9785417`).
- How it works: only two of the changes reach the simulation: 882 trees in `KingdomsTerrainData.asset` (6.5 % of the cells become unwalkable and the trees block the ray senses) and the timed crop cycles (75-100 ticks to grow, 25-50 to ripen). Everything else is view-only. Test: old scene + merged code with the tree footprint switched off gives the same event hashes as phase B on 6 of 6 runs, so the code merge itself changes nothing; the merged scene is deterministic (4 of 4 identical). Takeoff over seeds 1-21 (any army, full and no-mutation): T-009 baseline 10 of 21 and 10 of 21; merged 0 and 0; cycles off 7 and 6; trees ignored 1 and 1; cycles 20/7 8 and 4. So Prakhar's cycles stopped all learning: a wait longer than about 17 ticks is slower than the random regrowth the agents evolved with. 20/7 keeps that mean wait (17 ticks) and takeoff came back. `KingdomsNeuralScene` now enforces 20/7 on the evolution scenes.
- Files and commits: `Assets/Student/Scenes/Kingdoms.unity` and `Assets/Student/Editor/KingdomsNeuralScene.cs` (`cfe3c51`), `KingdomsBoardGarden.unity`, `KingdomsNeural.unity`, `KingdomsTournament.unity` (`4ee4339`), `Docs/Kingdoms/EVOLUTION.md` section 7 (`9785417`, `d4984c5`); logs in `Logs/EvoSim/audit-20261215/` and `validate-final/` (592 runs, 0 failures) in the `-runs` worktree.
- Results and evidence: final board, tournament a100000 against founders: 1.00 (10 of 10 sources) with full, 0.89 with no mutation, control 0.50; contact w10/w25 1.00 (10 of 10), controls 0.47 and 0.67; garden run level 0.51 (full, 10 of 10) and 0.55 (no mutation, 8 of 10). T-009's results hold on the final board without a rerun. Takeoff is weaker than in T-009 (8 of 21 and 4 of 21 against 10 of 21), reported as a caveat in section 7.
- References: nothing new (EvoSim and T-009).
- Status: done; not pushed. The numbers of section 7 replay exactly only from the tag `t009-evidence` (the trees changed the walkable grid since); Adrián and Prakhar must pull before they edit `Kingdoms.unity` (cycles 20/7). The cycles in `Kingdoms.unity` are Prakhar's design changed by me: tell him.
- Grading item: "Agents learning new behaviors with genetic algorithms" (keeps its evidence valid on the shared board).
- AI assistance: Claude (Opus 5.5) ran the audit, the runs and drafted this entry; I decided the 20/7 fix and the caveat.

### 2026-12-15: Gen-AI asset: guardian statues at the capitals, one sculpted with our brush (T-007)

- Builds on: lecture 3 (`3_DeepCreation.pdf`, p. 33): meshy.ai as the image/text-to-3D tool; our sculpt brush (T-010) for the "plus our creativity" half.
- What I added: a stone lion statue generated with Meshy (Meshy 6 Lite, Image to 3D from a reference image, prompt in `Assets/Student/Art/Guardian/README.md`; CC BY 4.0, credit Meshy), decimated to 30,000 triangles; a prefab; a variant sculpted with our brush (Smooth on the mane, 30 degree head twist, three Dent scars); `KingdomGuardians`, a view that stands one statue in front of each capital, on the terrain, facing the other capital, tinted red or blue, the upper kingdom's wearing the sculpted variant. It has no collider and no effect on the simulation.
- How it works: the statue stands just outside the capital's square on the side of the other capital (from `KingdomBoard.Castles`), at the terrain's height, drawn in Edit and Play mode, not saved with the scene (HideAndDontSave). `Tools > Kingdoms > Build Guardian` and `Sculpt Guardian Variant` rebuild the prefab and the variant (the strokes are scripted through the brush's core, so they replay); `Add Guardians` puts the view on the open scene's `Run views`.
- Files and commits: `Assets/Student/Art/Guardian/` (model, `Guardian_30k.obj`, `Guardian.prefab`, `Guardian_30k_sculpted.asset`, `README.md`), `Assets/Student/Kingdoms/KingdomGuardians.cs`, `Assets/Student/Editor/GuardianBuilder.cs`, `Assets/Student/Editor/KingdomGuardiansMenu.cs`; branch `t/T-007-genai-guardian`.
- Results and evidence: checked on a scratch copy of `Kingdoms.unity` (the shared scene is untouched): both statues stand on the terrain at (18, 6, 18) and (174, 6, 174), facing each other, in Edit and Play mode (`Docs/Kingdoms/img/guardians.png`, `guardian-sculpt.png`); batch EditMode `Student.Tests` 48/48.
- References: lecture 3 p. 33; Meshy's terms (CC BY 4.0) as shown at export.
- Review (Copilot CLI, 2026-12-15): approved; `Student.Tests` 48/48. `EvoSim.Tests.EditMode` 501/505, with the same `RegressionTests.PinnedHashes` hash as T-009; `KingdomGardens` conformance and `StubsCompile` also fail, one compatibility test is skipped. The visual screenshots were inspected; interactive Edit/Play mode was not re-run by the reviewer.
- Status: done; `KingdomGuardians` is wired to `Guardian.prefab` and the sculpted mesh in the local `Kingdoms.unity` scene change.
- Grading item: "An asset created with a generative AI tool, plus our creativity".
- AI assistance: Claude (Sonnet 5.5) wrote the code and this entry; I generated the model and chose the sculpt.

### 2026-12-15: Mesh sculpt brush: Sweep, volume-kept Dent, Smooth, with surface falloff, mirror and base lock (T-010)

- Builds on: Lab 3's mesh deformation (`Assets/02 - Scripts/MeshDeformer.cs` + `MeshDeformerInput.cs`: Play-mode forces on click, `PushVertex` left as an exercise). Ours replaces that flow with an Edit-mode authoring tool; the course files are untouched.
- What I added: a Scene view brush that sculpts any mesh (`MeshSculptBrush` component): Sweep (grab, Shift twists), Dent (push in at constant volume, Shift pulls out) and Smooth; mirror about the mesh's local x = 0, a locked base, one Undo step per stroke, "Save sculpted mesh" to `<name>_sculpted.asset` (the source asset is never written). It is the tool for the gen-AI guardian statue (T-007).
- How it works: vertices welded by position (imported meshes split at UV seams). Weight f(d/r) = (1 - (d/r)^2)^2; only points reached along the surface count (Dijkstra on the edges), so a stroke never leaks into a nearby but separate part; d = max(distance in space, surface distance / 1.25), so the falloff stays round where the surface is smooth (edge-path distances crease it). Sweep (Angelidis 2004, Sweepers): each point follows the fraction f of the tool's motion, F(P) = [f ⊙ M](P); the motion is cut into steps with |grad f| * |step| <= 0.5 and f is measured again around the moved tool at each step, so no face folds. Dent (Ferley 2001: a hole surrounded by bulges; Dewaele 2004: constant volume): push in by depth * f along the normals, then move every point within 2r out by delta * f(d/2r), delta = (V0 - V) / sum(f * A) (A = vertex area, V by the divergence theorem), until the volume is back. Smooth: Laplacian weighted by f. Mirror: a point's partner gets the same weight and the mirrored motion; near the plane, where both apply, the sum is scaled by max(w) / sum(w), so the plane moves once. A closed mesh's winding (Unity's clockwise or not) is read from the sign of its volume; an open mesh is taken as Unity winds it, and there Dent keeps the volume swept under the stroke (measured from the stroke's centre). The base lock goes by the heights in the source mesh, so a point pushed below it later stays free.
- Files and commits: `Assets/Student/Sculpt/MeshSculpt.cs` (core, no editor API), `Assets/Student/Sculpt/MeshSculptBrush.cs`, `Assets/Student/Editor/MeshSculptBrushEditor.cs`, `Assets/Student/Sculpt/README.md`, `Assets/Student/Editor/SculptPlayground.cs` (Tools > Kingdoms > Sculpt Playground: a test scene with a dense clay ball and pillar), tests `Assets/Student/Tests/MeshSculptTests.cs`; branch `t/T-010-sculpt-brush`: 9275b20 (core, component, editor, first tests), 0e9a62c (Unity winding, mirror plane moves once, round falloff), d6c50e4 (README, picture, CHECKLIST, this entry), f493c73 (clean-up), ae9855b (Sculpt Playground), 3164c7a (Dent fast and visible: local volume, one undo copy per stroke, deeper dabs; click-to-select), d9ffe02 (review: base lock by the source heights; open meshes), and this entry's update.
- Results and evidence: 10 EditMode tests pass (batch `Student.Tests`, 48/48 with the rest): dent keeps the volume within 1 % and raises a rim, for both windings; a grab of one brush radius flips no face (with the steps removed, the same test fails); a stroke on one sphere moves nothing on a second sphere 0.1 away; mirrored vertices move by the mirrored amount (1e-4); a stroke on the mirror plane moves it once; the locked base does not move, and a point swept below the lock height stays free (the lock goes by the source heights); on an open flat grid Dent pushes in, raises a rim and keeps the swept volume (within 1 %); smoothing halves the noise. Picture: `Docs/Kingdoms/img/sculpt-brush.png` (a sphere before; after a nose pull, mirrored eye dents and cheeks, a twisted crest and a smooth, rendered in batch from the core).
- References: lecture 2 (`2_Expressive_DesignCG.pdf`, p. 11-15): Ferley et al. 2001, Dewaele and Cani 2004, Angelidis et al. 2004 (Sweepers); Lab 3 (`Lab3pdf.pdf`, p. 3-5).
- Status: done and tested; the Scene view part (mouse strokes, Ctrl+Z, Save, Revert) was checked in the editor on 2026-12-15 (mouse events sent to the Scene view through UnityMCP: all passed). No topology changes (no subdivision).
- Grading item: "Asset creation tool, custom + smart"; also the "plus our creativity" half of the gen-AI asset (T-007).
- AI assistance: Claude (Opus 5.5) drafted the code, tests and this entry from the ticket's plan; I chose the tools and the references.

### 2026-12-15: Long training on the final terrain, 100 000 ticks and 10 sources per arm (T-009 phase B)

- Builds on: phase A below and its `--long-ticks` pipeline.
- What I added: the pipeline run with `--want 10 --max-seeds 40 --long-ticks 100000` (harvest until 10 takeoff runs per arm, seeds 1-21; each takeoff run extended to 100 000 ticks, about 33 min and 6.6 GB each; a pilot chose the length), and the "Board world (192 m)" section of `Docs/Kingdoms/EVOLUTION.md` rewritten from the new numbers, with a learning curve to 100 000 ticks and section 7 reworded; new plots in `Docs/Kingdoms/img/board-*.png`.
- Files and commits: `Docs/Kingdoms/EVOLUTION.md`, `Docs/Kingdoms/CHECKLIST.md`, `Docs/Kingdoms/img/board-*.png`, the regenerated board scenario assets and `KingdomsTournament.unity`. Branch `t/T-009-rerun-final-terrain`.
- Results and evidence: 3192 manifest rows, 0 failures; 10 full and 10 no-mutation sources. Death rate of evolved against founders 0.47 (0.43-0.52) pooled, run level 0.50 (0.40-0.62), 10 of 10 sources below 1; drifted 0.92 (0.80-1.05). Tournament at T = 500, full arm: army of 10 000, 30 000 and 100 000 ticks score 1.00 against founders in 10 of 10 sources; survivors 16.8, 19.2 and 21.0 of 40; a100000 v a10000 0.81 (0.66-0.96), 8 / 1. No mutation: no gain from 10 000 to 100 000 ticks. Hungry closing and P(stay) of phase A do not hold with 10 sources.
- Status: in review; claim wording in section 7 to be approved.
- Grading item: genetic algorithm / evolution.
- AI assistance: Claude Code ran the pipeline and wrote the section from the output files.

### 2026-12-14: Board evidence rerun on the final terrain (T-009 phase A)

- Builds on: T-008's pipeline and Adrián's final terrain (`729cb9c`, merged locally).
- What I added: the pipeline rerun on the final terrain (10 seeds per arm, takeoff runs extended to 10 000 ticks) and the "Board world (192 m)" section of `Docs/Kingdoms/EVOLUTION.md` rewritten from the new numbers (section 7 reworded where the numbers changed); new plots in `Docs/Kingdoms/img/board-*.png`. The pipeline now also takes `--long-ticks` (armies named by their true tick, per-folder army files) for the longer training run (phase B, below).
- Files and commits: `Docs/Kingdoms/EVOLUTION.md`, `Docs/Kingdoms/CHECKLIST.md`, `Docs/Kingdoms/img/board-*.png`, `Tools/Evolution/*` (`run_board.sh`, `make_tournament_scenario.py`, `tournament.py`, `contact.py`), the regenerated board scenario assets and scenes, `KingdomsNeural.unity`. Branch `t/T-009-rerun-final-terrain`.
- Results and evidence: takeoff any army 5/10 in each arm (5 full and 5 no-mutation sources). Death rate of evolved against founders 0.48 (0.42-0.56) pooled, run level 0.50 (0.34-0.75), 5 of 5 sources below 1; no mutation 0.39 (0.31-0.50). Tournament at T = 500: a10000 scores 1.00 against founders (5 of 5 sources). Contact: the late army wins at T = 500; at T = 150 the founders are ahead at w10 only; kill share about 0.5.
- Status: in review; claim wording in section 7 to be approved.
- Grading item: genetic algorithm / evolution.
- AI assistance: Claude Code ran the pipeline and wrote the section from the output files.

### 2026-12-13: Final board evidence rerun on the terrain (T-008)

- Builds on: the terrain `KingdomsNeural.unity` of T-006 and `Tools/Evolution/run_board.sh`.
- What I added: the full board pipeline rerun on the terrain board (10 seeds per arm, 3000 ticks, takeoff runs extended to 10 000), new plots in `Docs/Kingdoms/img/board-*.png`, and the "Board world (192 m)" section of `Docs/Kingdoms/EVOLUTION.md` rewritten from the new numbers (claims in section 7 reworded). `board_pipeline.py` now records run folders as `/mnt/c/...` paths under WSL.
- How it works: `Tools/Evolution/run_board.sh`, then `python3 -I Tools/Evolution/publish_evidence.py`; the plots need matplotlib in a Python 3.12.
- Files and commits: `Docs/Kingdoms/EVOLUTION.md`, `Docs/Kingdoms/CHECKLIST.md`, `Docs/Kingdoms/img/board-*.png`, `Tools/Evolution/board_pipeline.py`; the board scenario assets and scenes the pipeline regenerates (`K06_BoardGarden`, `K07_Tournament`, `K08_Contact`, `KingdomsBoardGarden`, `KingdomsTournament`). Branches `t/board-pipeline-wsl-paths`, `t/T-008-final-evidence`.
- Results and evidence: takeoff on terrain, any army: full 4/10, no-mutation 3/10 (flat: 11/21 and 10/21), so 4 full and 3 no-mutation sources. Death rate of evolved against founders 0.55 (0.47-0.64) pooled, run level 0.56 (0.42-0.73), 4 of 4 sources below 1; drifted control 0.97. Tournament at T = 500: a10000 scores 1.00 against founders (4 of 4 sources). Contact: the late army still wins at T = 500, the founders are ahead at T = 150, kill share about 0.5. With so few sources the sign tests cannot go below p = 0.125.
- Status: done; I approved the claim wording in EVOLUTION.md section 7 on 2026-12-13.
- Grading item: genetic algorithm / evolution.
- AI assistance: Claude Code ran the pipeline, fixed the path issue and wrote the section from the output files.

### 2026-12-12: Evolution scene rebuilt on the terrain board, takeoff smoke check (T-006)

- Builds on: `KingdomsNeuralScene` (K05's builder) and `Kingdoms.unity` with TerrainGround.
- What I added: `KingdomsNeural.unity` is rebuilt from the terrain scene, and the builder now lowercases the species object names (the terrain scene says `Red`/`Blue`, which broke the `run_info.json` keys that `board_takeoff.py` and `export_army.py` read).
- How it works: batch `KingdomsNeuralScene.RunCommandLine`, then 6 seeds x 2 arms at 3000 ticks (`run_board.sh --only harvest`).
- Files and commits: `Assets/Student/Editor/KingdomsNeuralScene.cs`, `Assets/Student/Scenes/KingdomsNeural.unity`; branch `t/T-006-evo-terrain`.
- Results and evidence: takeoff on terrain, any army: full 2/6, no-mutation 2/6 (flat: 11/21 and 10/21), so the D-001 fallback rule is not triggered; 6-20 s per run. Table in `Logs/EvoSim/board-terrain-smoke/takeoff.txt`. Student EditMode tests 28/28.
- Status: done, awaiting review. Apply Board fails on this scene (D-001); tell Adrián.
- Grading item: genetic algorithm / evolution.
- AI assistance: Claude Code ran the rebuild and the smoke runs and wrote this entry.

### 2026-12-12: CHECKLIST.md refreshed from the repo (T-005)

- Builds on: the 2026-12-01 checklist.
- What I added: every grading row of `Docs/Kingdoms/CHECKLIST.md` that has work now has status, owner (commit author) and evidence from `git log` and the READMEs; the five `todo` rows have none. Rows of Adrián and Prakhar are `doing` (their owners decide `done`), with commit ids. Upstream course tools (`Tools/LearnedVegetation`, `Tools/AITerrain`) are named as such, not claimed. New row: MARL.
- How it works: only the checklist changed; still `todo`: placement brush, gen-AI terrain, gen-AI asset (T-007), gait, changing the environment.
- Files and commits: `Docs/Kingdoms/CHECKLIST.md`; branch `t/T-005-checklist-refresh` (not pushed; heads-up to Adrián and Prakhar before merging).
- Results and evidence: every path in the Evidence column exists (checked with a shell loop).
- Status: done, awaiting review.
- Grading item: all rows.
- AI assistance: Claude Code wrote the rows and this entry.

### 2026-12-11: `.gitattributes`: LF for shell scripts and `Tools/` Python (T-004)

- Builds on: nothing (the repo had no `.gitattributes`, `core.autocrlf` unset).
- What I added: `.gitattributes` with `*.sh text eol=lf` and `Tools/**/*.py text eol=lf`.
- How it works: a Windows checkout with `core.autocrlf=true` would turn scripts into CRLF and break `#!/bin/bash` under WSL. Only these two patterns, no `* text=auto`: 81 tracked files (json, md, cs, csv, html, `prototype/promptevo/eventlog.py`) are CRLF in the index and a catch-all would flag them.
- Files and commits: `.gitattributes`; branch `t/T-004-xos-gitattributes` (not pushed).
- Results and evidence: `git ls-files --eol Tools | grep -E '\.(sh|py)$' | grep -c 'w/crlf'` gives 0; `git status` clean; a clone with `core.autocrlf=true` checks out 0 CRLF scripts and a clean status.
- Status: done; not pushed, no PR yet (public repo: heads-up to Adrián first).
- Grading item: none.
- AI assistance: Claude Code wrote the file and this entry.

### 2026-12-02: Training T7: board evidence in the repo (`publish_evidence.py`, two plots, EVOLUTION.md "Board world (192 m)")

- Builds on: T2c / T8 (`board_probe.py --groups`), T8 (`first_meal.py`), T6 / T6b (`tournament.py` plots), the board run folder `Logs/EvoSim/board-20261202/`.
- What I added: (1) `Tools/Evolution/publish_evidence.py`: copies the newest plot (by modification time) of seven kinds from `Logs/EvoSim/plots/` to `Docs/Kingdoms/img/board-*.png`
  (garden-km, tournament-curve, tournament-survival, contact-survival, contact-kills, probe-groups, first-meal), so the rerun after the freeze refreshes the page with one command.
  (2) `board_probe.py --groups --plot` (`probe-groups-<stamp>.png`: per arm, one row per measure, a dot per source for evolved minus founder, the mean as a bar with its t 95 % interval)
  and `first_meal.py --plot` (`first-meal-<stamp>.png`: shares no meal / ate / alive, by start and army, error bars as in the text); `run_board.sh` passes `--plot` in the analyse and contact stages.
  (3) `Docs/Kingdoms/EVOLUTION.md`: new last section "Board world (192 m)", every number marked pre-freeze 2026-12-02 and read from the board output files; the 48 m part is untouched
  (one line says it is the older evidence, tag `evo-48m`). (4) `CHECKLIST.md`: the status text of the GA row.
- How it works: the plots reuse the existing statistics (`t_interval` in `board_probe.py`, `ci` in `tournament.py`); the text output of both scripts is unchanged (checked against the files of the board folder).
- Files and commits: `Tools/Evolution/{publish_evidence.py,board_probe.py,first_meal.py,run_board.sh}`, `Docs/Kingdoms/{EVOLUTION.md,CHECKLIST.md}`, `Docs/Kingdoms/img/board-*.png`; branch `train/t7-evidence`.
- Results and evidence: see the section in EVOLUTION.md. No simulation was run, no C# changed.
- Status: done for the pre-freeze runs; to be refreshed after the freeze (Dec 7).
- Grading item: Agents learning new behaviors with genetic algorithms.
- AI assistance: Claude Code wrote the scripts, the section and this entry.
- T7b (wording fixes, same branch): takeoff rule completed from `board_takeoff.py`; displacement table for the sources s20 / s13 (computed from the per-run tables); "may be because" for the exposure reading; a kills sentence in section 6; a section reference fixed.

### 2026-12-02: Training T8: responding to the environment (source-level `--groups`, stay / enter counters, first-meal check)

- Builds on: T2c (`BoardProbe` groups, `board_probe.py --groups`), T6 / T6b (tournament and contact runs, `tournament.py`).
- What I added: (1) `board_probe.py --groups` now takes the source run as the unit (the variant part after `src-`): per source the mean over its garden seeds of
  evolved - founder, then mean, t 95 % interval over sources, sources with a positive difference, two-sided exact sign-test p; per-run blocks unchanged; two exposure rows
  (near-enemy events per sample = near_same_n / n, hungry-outside samples per sample = out_hungry_n / n). (2) Two read-only counters in `BoardProbe`, `in_stay` and
  `out_enter` (army columns `A_pb_*` and group columns `A_pbg_<group>_*`), and P(stay) = in_stay / in_n, P(enter) = out_enter / out_n in `--groups`. (3) `Tools/Evolution/first_meal.py`
  (offline, called at the end of the contact stage of `run_board.sh`, writes `first-meal.txt` in the board folder): of the 40 soldiers of each army in the K07 far-start and
  K08 w10 / w25 runs of a10000 v founders and a3000 v founders (full arm), the shares dead before tick 200 with no meal, dead before 200 having eaten, alive at 200.
- How it works: the counters sit in `BoardProbe.Approach`, on the same set as the displacement columns: a soldier alive at the previous and the current sample, in a garden at
  the previous one when its distance to the nearest garden square is 0 (`Seen.Garden == 0`), the same test for "now". So `in_n` and `out_n` are exactly the denominators
  (nothing new is read). This test is the closed garden rectangle with no castle precedence, so it differs from the `garden` column (`Classify`) on the border and under a castle.
  `first_meal.py` uses the death row's `food`, which is `Animal.Meals` (every call of `InteractionResolver.Eat`, lifetime), so 0 means never ate. Shares: died at t < 200
  / alive = no death row at t < 200, so the three add up to 1; unit = source run, mean over its matches, as in `tournament.py`.
- Files and commits: `Assets/Student/Kingdoms/BoardProbe.cs`, `Assets/Student/Tests/BoardProbeTests.cs` (`StayAndEnterAGarden`; column-count test updated),
  `Tools/Evolution/{board_probe.py,first_meal.py,run_board.sh}`; branch `train/t8-response`.
- Results and evidence: the numbers are in the task handoff, not interpreted here. The C# change is untested (editor not run): Test Runner, `BoardProbeTests`, and the K06 events hashes (garden rerun) are Karl's check.
- Status: Python done and run on the existing runs; C# not compiled.
- AI assistance: Claude Code wrote the code, tests and script and this entry.

### 2026-12-02: Training T6b: contact tournament (ContactStart, K08, `--stage contact`)

- Builds on: T6 (tournament stage, armies, `tournament.py`), `KingdomBoard` (read only: `SignedDepth`, `LowerKingdom`, `CastleAt`; same placement pattern as its `OnBorn`).
  No change to KingdomBoard, layoutSeed or any board field; no builder saves `Kingdoms.unity`.
- What I added: T6 measured foraging, not fighting (armies start at least 30 m from the border: kills 0.78 v 0.75 per run, near-enemy samples 6 %, an army alone did
  almost as well). (1) `ContactStart` (`Assets/Student/Tournament/`), a `TickPhase` placed first under Phases: at the first tick it moves every founder of both kingdoms to a
  random point of its own side with 0 < depth <= `width` m, walkable, outside every castle, ground-snapped (rejection sampling, stream
  `World.Random.Get("tournament/contact")`). Width 0 (default) returns before reading the board or drawing: strict no-op. Chosen as a phase, not an `OnBorn` service, so it does not
  depend on its hierarchy position relative to the board; it runs after the founders are placed and before every other phase, hence before the first Act. (2) `KingdomsTournamentScene` adds
  it (off); `KingdomsTournament.unity` regenerated (+1 object). (3) `make_tournament_scenario.py --contact`: K08_Contact.asset (per r4_d100_c100 source a10000 v founders, a3000 v
  founders, a10000 v a3000; per `_nomut` source a10000 v founders; both assignments; widths 10 and 25 via the path `ContactStart/width`; seeds 1-5; 1100 ticks) and
  K08_ContactControl.asset (founders v founders at both widths, seeds 1-30). (4) `tournament.py --stage contact` (`contact.py`): same metric as T6 (survivors at 500, source run as
  unit) plus kills by A and B to 150 and 500, kill share per source, deaths by cause, survivors at 150 and 500, comparison with the far start paired by source, side and seed, control,
  sensitivity at 150 and 1000, two plots. (5) `run_board.sh --only contact`.
- Files and commits: `Assets/Student/Tournament/ContactStart.cs`, `Assets/Student/Tests/ContactStartTests.cs`, `Assets/Student/Editor/KingdomsTournamentScene.cs`, `Assets/Student/Scenes/KingdomsTournament.unity`,
  `Tools/Evolution/{make_tournament_scenario.py,tournament.py,contact.py,run_board.sh}`; branch `train/t6b-contact`.
- Results and evidence: no-op check: 5 K07 variants (including solo and control) rerun with the new scene have the same events hash as the T6 manifest rows. EditMode tests `ContactStartTests`
  4/4. Tick 0 of `a10000_v_founders_Ared_*-r4_d100_c100-s6` seed 1: nearest red-blue pair 3.5 m (w10) / 4.3 m (w25) / 6.3 m (far start), median red-to-nearest-blue 10.0 / 16.0 / 48.8 m.
  68 contact runs in the editor (2 sources x 2 seeds + nomut + control) and the analysis on them: plumbing only, no result.
- Status: batchmode launches of the stage and the resume path not run by me.
- AI assistance: Claude Code drafted the code and this entry; I review and run the stage.

### 2026-12-02: Training T6: the tournament as a pipeline stage, `tournament.py`, two tooling fixes

- Builds on: T5 (`export_army.py`, `ArmyGenomeGene`, `KingdomsTournamentScene`, `make_tournament_scenario.py`), `run_board.sh` and `board_pipeline.py` (T4a), `garden.py` (T4a2).
  No C# change.
- What I added: (1) `run_board.sh --only tournament` (also the last stage of a plain run): for every garden source (same takeoff rule) it exports the winner army at
  the run's end (`a10000`, `--species winner --tick end`) and, with that species, at 3000 (`a3000`) and for `r4_d100_c100` at 1000 (`a1000`), to
  `Logs/EvoSim/armies/<arm>-s<seed>-aN.json`; an army with fewer than 20 soldiers is skipped and listed in `tournament-armies.txt` (`export_army.py --min-soldiers`, exit 3).
  (2) `make_tournament_scenario.py --board`: K07_Tournament.asset (40 soldiers per army, no births, seeds 1-5, 1100 ticks) with, per `r4_d100_c100` source, a1000/a3000/a10000
  v founders, a10000 v a3000, a10000 v a1000, a3000 v a1000 and a10000 alone (the other army has `initialPopulation` 0), each with both assignments (A red, A blue); per
  `_nomut` source a10000 v founders and a10000 v a3000; K07_TournamentControl.asset: founders v founders, seeds 1-30. Variant names: `<A>_v_<B>_A<red|blue>-<tag>`.
  One Unity launch per variant (all seeds), resumable through the manifest (stage `tournament`). (3) `tournament.py MANIFEST`: the analysis (below).
  (4) Separate commit T6a: `garden-sources.txt` no longer lists a launch-failed row that a later successful row of the same run supersedes; `garden.py` prints the run-level
  estimate (geometric mean of the per-source ratios, t 95 % interval, sources below 1) next to each pooled ratio.
- How it works: metric = survivors of A at T = 500 ticks (fixed armies die of old age at 1500 and the pilot curves are flat from about 500); a match scores 1 / 0.5 / 0 for more /
  equal / fewer survivors of A. The unit is the source run: per source the mean over both assignments and the seeds, then the mean over sources with a t 95 % interval,
  the number of sources above 0.5 and an exact two-sided sign test. Also reported: survivors, survivor share A/(A+B) (0.5 when both are 0, counted), survivor-ticks to 1000,
  kills, near-enemy share (pb_near_n / pb_n up to T), the learning curve (score against founders at army age 0 / 1000 / 3000 / 10000), the red/blue side control, the solo
  comparison (a10000 alone against v founders, paired by source, seed and side), sensitivity tables at T = 250 and 1000, and two plots in `Logs/EvoSim/plots/`.
  1100 ticks are enough: nothing in the analysis looks beyond 1000 and nobody dies of age before 1500. Survivors are counted from `events.jsonl` (stats.csv has a row every 100 ticks only).
- Files and commits: `Tools/Evolution/{tournament.py,run_board.sh,make_tournament_scenario.py,export_army.py,board_pipeline.py,garden.py}`, this entry; branch `train/t6-tournament`.
- Results and evidence: fixes checked on the existing K06 runs: full arm 0.50 (0.40-0.63), 10 of 11 sources below 1; no mutation 0.54 (0.42-0.71), 9 of 10. Dry run of the stage;
  exports of all 21 sources (the s1 source has 3 soldiers at tick 1000, so no a1000); 188 variants + the control generated; 100 runs of 5 sources (seeds 1-2) and 10 control runs
  through the editor (1 s each, no failure, solo variant works) and `tournament.py` on them and on the T5 pilot. These are plumbing tests, not results.
- References: sign test and t interval: standard.
- Status: the whole stage (Unity launches, resume) not run through the shell script yet (editor was open); no real result yet.
- Grading item: none directly (training evidence for the report).
- AI assistance: Claude Code drafted the code and this entry; I review and run the stage.

### 2026-12-02: Training T5: tournament building blocks (army export, army gene, tournament scene, pilot)

- Builds on: `GardenNeuralGenomeGene` (model of the gene), `KingdomsGardenScene` (model of the builder), `make_garden_scenario.board_rules()`, the K05 variant
  `r4_d100_c100`, the extended 10 000-tick run `K05_BoardNeural-r4_d100_c100-s10-20261202-020258`. No change to K03-K06, the board code, EvoSim or `Kingdoms.unity`.
- What I added: (1) `Tools/Evolution/export_army.py RUN --species red|blue|winner --tick N|end --out FILE`: the living soldiers (generation >= 1) of one army at a
  tick, rebuilt from `events.jsonl` + `vectors.jsonl`, as JSON. Alive at N = created at t <= N and no death row with t <= N (a death at tick N is not alive at N);
  `end` = no death row. (2) `ArmyGenomeGene` (`Assets/Student/Tournament/`): a `NeuralGenomeGene` whose founder pool is the file (one allele per soldier, file
  order, origin label); empty file = standard pool; wrong length throws; no random draw. (3) `KingdomsTournamentScene` (Tools > Kingdoms > Build Tournament Scene,
  `-executeMethod KingdomsTournamentScene.RunCommandLine -out path`): builds `KingdomsTournament.unity` from `KingdomsNeural.unity`, swapping the genes. (4)
  `make_tournament_scenario.py` writes K07 (generated asset not committed): K05 r4_d100_c100 settings, 40 per army, floor 0, cap 40, seeds 1-3, 3000 ticks, variants
  `founders_vs_founders`, `late_red_vs_founders_blue`, `founders_red_vs_late_blue`, `late_vs_early`. (5) `tournament_report.py`: survivors, kills, deaths by cause,
  births, immigrants and near-enemy share at chosen ticks.
- How it works: no births without touching a network input: every K07 variant has `remove: Phases/Breed` (the breed phase GameObject is switched off), so no egg is
  laid and no mating cost is paid. Maturity and mate energy stay at the evolution values (20 / 30), so input 2 (age/maturity), input 3 (ready to mate) and the
  ReadyKin ray hit read as in the evolution runs. Founders are drawn with replacement from the pool (`World.FounderGenome`), so an army of 40 is a sample of the file.
- Files and commits: `Tools/Evolution/{export_army.py,make_tournament_scenario.py,tournament_report.py}`, `Assets/Student/Tournament/ArmyGenomeGene.cs`,
  `Assets/Student/Editor/KingdomsTournamentScene.cs`, `Assets/Student/Tests/{ArmyGenomeGeneTests.cs,Student.Tests.asmdef}`, this entry; branch `train/t5-tournament`.
- Results and evidence: export `--tick end` on the s10 run = the 96 red soldiers of `final_population.json` (gen >= 1); `--tick 3000` = 99 soldiers = stats pop 99 minus
  0 founders/immigrants alive (checked also at t = 200/500/1000, both armies). 7 EditMode tests pass. Pilot: no births, no immigrants in any run; same-seed rerun gives the same
  events hash; everyone still alive at tick 1500 dies of old age (162 deaths, all at t = 1500), so the tournament tick must be below 1500. Tables in the T5 handoff.
- Status: full suite not run (Karl runs it); `late` army is from one run (s10, red); no choice of T yet.
- AI assistance: Claude Code wrote the code and ran the checks; Karl reviews.

### 2026-12-02: Training T4a2: garden rules (takeoff filter, no-mutation garden)

- Builds on: T4a (`run_board.sh`, `board_pipeline.py`, `make_garden_scenario.py --board`), `board_takeoff.py`, `garden.py`, the K05 variant
  `r4_d100_c100_nomut` (`World/noMutation` true). No C#, board code or EvoSim change; 48 m files untouched.
- What I added: (1) `board_pipeline.py folders --takeoff [--min-stretch 1000 --min-gen 5] [--report FILE]`: keeps only runs in which an army takes off by the
  `board_takeoff.py` rule, judged at the run's own last row; the garden stage uses it and writes `$DIR/garden-sources.txt` (every candidate extended run:
  included / excluded, with the reason per army: no takeoff at the end, stretch < 1000, or generation < 5). (2) `make_garden_scenario.py --board` turns a source
  run of `r4_d100_c100_nomut` into a variant `nomut-src-...` that also sets `World/noMutation` true (same path as the K05 nomut variant); the garden stage
  passes both kinds. (3) `garden.py` pools `nomut-src-` variants apart from the others (each with its own "evolved/founder, drifted/founder, evolved/drifted" and
  count of source runs below 1); in the no-mutation block "drifted" is labelled a second founder set, not a control (EVOLUTION.md, 48 m evidence).
- Files and commits: `Tools/Evolution/{run_board.sh,board_pipeline.py,make_garden_scenario.py,garden.py}`, this entry; branch `train/t4a2-garden-rules`.
- Results and evidence: `bash -n` and `run_board.sh --only garden --dry-run` clean. The filter on the 42 harvest runs (3000 ticks, relabelled "extend" in a scratch
  manifest, since no 10 000-tick run exists yet): 11 of 21 `r4_d100_c100` and 10 of 21 `r4_d100_c100_nomut` included; reasons read correctly (e.g. nomut s14
  "red: stretch 900 < 1000"). MCP smoke, 300 ticks, seed 1: `src-` variant (s10) mutations tried 26, `nomut-src-` variant (s10) mutations tried 0, `World/noMutation`
  true in its run_info; failures 0 in both; `garden.py` prints the two pooled blocks separately.
- Status: the filter and variant naming are tested on 3000-tick folders and the smoke only; the real extend runs and `run_board.sh` garden launch are not run. The
  Kaplan-Meier plot still pools all variants (not split by kind).
- AI assistance: Claude Code wrote the changes and ran the checks; Karl reviews.

### 2026-12-02: Training T4a: the one-command board pipeline (code and smoke tests; the long runs are T4b)

- Builds on: `run_night.sh` (one Unity launch per run, manifest-like log), `make_garden_scenario.py` and K04 (garden scenario per source
  run), `KingdomsGardenScene`, `board_takeoff.py`, `neural_trends.py`, `garden.py`. K03, K05, K04, `KingdomsGarden.unity`, `Kingdoms.unity`, the board code
  and EvoSim are unchanged (the 48 m garden keeps its meaning, tag evo-48m).
- What I added: `Tools/Evolution/run_board.sh` (stages harvest, extend, trends, garden, analyse; `--only`, `--seeds A-B`, `--ticks`, `--long-ticks`,
  `--want M --max-seeds N`, `--date`, `--dry-run`); `Tools/Evolution/board_pipeline.py` (manifest rows, resume test, takeoff selection);
  `--board` in `make_garden_scenario.py` (writes `K06_BoardGarden.asset`); a second menu item `Tools > Kingdoms > Build Board Garden Scene` and a `-out`
  argument in `KingdomsGardenScene.RunCommandLine` (writes `KingdomsBoardGarden.unity` from the current `KingdomsNeural.unity`).
- How it works: harvest runs K05 `r4_d100_c100` and `r4_d100_c100_nomut` seed-major. Extend takes the harvest runs where an army takes off
  (`board_takeoff.load`, its default rule: pop >= 1.5 x floor to the end for >= 1000 ticks, mean generation >= 5), either arm, and reruns the same seed at
  `--long-ticks`. With `--want M` seeds B+1, B+2 ... are added (both arms) until each arm has M takeoff runs or `--max-seeds` seeds were run. A run is
  skipped when `manifest.csv` has its (stage, variant, seed, ticks) with failures 0. K06 copies the settings of the K05 variant `r4_d100_c100` (read from the
  asset: maturity 20, mate energy 30, base and move cost 0.2, kill chance 0.25, energy start 60, grass meal 50) with initialPopulation 45, floor 0, cap 100,
  3000 ticks, seeds 1-3, one variant per extended full-arm run (`sourceRun` on both armies). Initial soldiers are drawn at random from the pool of 3 n alleles
  (n = number of living evolved soldiers, at most 128), so 45 gives 3 x 15 in expectation, not exactly.
- Files and commits: the files above, `Assets/Student/Scenes/KingdomsBoardGarden.unity` (+ .meta), this entry; branch `train/t4a-pipeline`.
  `manifest.csv` columns: stage, variant, seed, ticks, wall_s (run, from the Unity log), launch_s (whole launch with start-up), events_hash, failures, folder, log.
- Results and evidence: `bash -n` and `--dry-run` of a full default invocation (and with `--want 5`) are clean. `neural_trends.py` on `r4_d100_c100` s10
  (cap 100) needs no fix: winner (red) pop 84.8 -> 98.7, mean generation 13.7 -> 88.8, births per soldier 12.6 -> 18.8 per 1000 ticks, starvation
  hazard 8.7 -> 13.3; "both armies evolved" is 0 of 1 (the other army lives on floor immigrants) and means little on the board. K06 smoke through the
  MCP (`KingdomsBatch.RunNamed`, 300 ticks, variant of `r4_d100_c100` s10, seed 1): scene valid (2 garden genes), failures 0, alleles.jsonl has
  evolved / founder / drifted (99 each per army), 45 founders per army (realised cohort 24 / 37 / 29 over both armies), `garden.py` reads the folder.
- Status: Unity start-up (about 30 s per launch, EVOLUTION.md) against about 17 s per 3000-tick run: harvest of 2 arms x 10 seeds is about 40 launches, more than
  half of it start-up. A series method in `KingdomsBatch` (several seeds per launch) is proposed, not built. Not tested: any real `run_board.sh` launch (the editor
  was open), the `-out` command-line path of `KingdomsGardenScene` (built through the editor with the same `Build` call), the garden stage end to end.
- AI assistance: Claude Code wrote the scripts and the C# change and ran the checks; Karl reviews and runs the pipeline.

### 2026-12-02: Training T2c: BoardProbe groups (evolved, founder, drifted), same-enemy near-away, displacement

- Builds on: T2 and T2b (below): `BoardProbe`, `board_probe.py`; T4 `GardenNeuralGenomeGene` (the origin labels).
- What I added: a `groupSplit` setting on `BoardProbe` (off by default; `KingdomsGardenScene.Build` switches it on). When on, `stats.csv` gets per army
  `A_pbg_<group>_<counter>` for the groups evolved, founder, drifted, other and 14 counters (n, garden, hungry_n, hungry_garden, out_hungry_n,
  out_hungry_closing, out_sated_n, out_sated_closing, near_same_n, near_same_away, in_n, in_disp, out_n, out_disp), and the army columns
  `A_pb_near_same_n`, `_near_same_away`, `_in_n`, `_in_disp`, `_out_n`, `_out_disp`. `board_probe.py --groups`; a call in the analyse stage of `run_board.sh`
  (`$DIR/probe-groups.txt`); four tests.
- How it works: the group is the origin label of the soldier's founder allele (`Genome[locus].Origin`, the label `Alleles.Register` stores and
  `alleles.jsonl` shows), read at the species' first `NeuralGenomeGene`; fixed at the first sample by animal id, so descendants are in no group (group
  columns are the initial cohort only; they add up to at most the army columns). Same-enemy near-away: a soldier whose nearest enemy at the previous
  sample was < 15 m away counts only if that enemy (id kept in `Seen`) is alive now, with current - previous distance to that enemy (the old
  `pb_near_away` is unchanged and still compares whatever is nearest). Displacement: ground-plane distance between two samples, to `in_*` when the soldier
  was inside a garden (distance 0) at the previous sample, else `out_*`. `--groups` pools both armies and the whole run per group, then pairs evolved
  with founder within each run and gives the mean difference with a t 95 % interval and the runs with a positive difference, per arm.
- Files and commits: `Assets/Student/Kingdoms/BoardProbe.cs`, `Assets/Student/Tests/BoardProbeTests.cs`, `Assets/Student/Editor/KingdomsGardenScene.cs`,
  `Assets/Student/Scenes/KingdomsBoardGarden.unity` (groupSplit 1), `Tools/Evolution/board_probe.py`, `Tools/Evolution/run_board.sh`; branch `train/t2c-probe-groups`.
- Results and evidence: read-only: events hashes of 8 K06 runs (full and no-mutation, 2 sources x seeds 1, 2) equal the manifest
  `Logs/EvoSim/board-20261202/manifest.csv`; K05 `r4_d100_c100` s1 and K07 `a3000_v_founders_Ared-r4_d100_c100-s1` s1 equal too, and their `stats.csv` are
  byte-identical to the old runs. Old columns of a K06 run are identical with groupSplit on. At the first sample evolved + founder + drifted + other = 45
  per army (3 sources). Cost in the editor, same run four times: 69.5, 67.7 s without, 68.2, 75.1 s with the new columns (+0.7 % on the minima, +4.5 % on the
  means; run-to-run noise about 5 %). The numbers `--groups` prints are in the handoff of the task, not interpreted here.
- Status: done; filtered tests `BoardProbeTests` 8/8. Not run: the full EditMode suite (Karl), a real `run_board.sh` analyse stage.
- AI assistance: Claude Code wrote the code, tests and script, ran the runs and wrote this entry.

### 2026-12-02: Training T2b: BoardProbe approach rates (responding without reverse causality)

- Builds on: T2 (below): `BoardProbe`, `board_probe.py`, `BoardProbeTests`.
- What I added: six window-sum columns per army in `BoardProbe`: `A_pb_out_hungry_n`, `_out_hungry_closing`, `_out_sated_n`,
  `_out_sated_closing`, `_near_away_n`, `_near_away`; a test `ApproachRatesOnAHandMadeCase`; a second table in `board_probe.py`.
- How it works: the T2 counts compare where hungry and sated soldiers are, but eating in a garden makes a soldier sated, so a
  hungry soldier being less often in a garden says nothing about responding. The probe now follows each soldier between two
  samples (dictionary by animal id, rebuilt at every sample, so the dead drop out): distance to the nearest garden square (0 inside;
  all gardens, because grass in any garden is edible by any soldier: `KingdomGardens` says raiding the enemy's farms is allowed),
  energy fraction and distance to the nearest living enemy. A soldier outside every garden at both samples adds
  closing = previous - current (positive = toward a garden) to the sum of its energy class at the previous sample (hungry < 0.3, sated
  >= 0.7) and 1 to that count; a soldier whose nearest enemy was < 15 m away at the previous sample (and with an enemy alive at both)
  adds current - previous (positive = moved away) and 1. `board_probe.py` prints closing / n in m per sample and per tick
  (`--sample-every`, default 5), the flee distance, and the mean and maximum `nn_speed` for comparison. The old table is unchanged,
  and runs without the new columns print only it.
- Files and commits: `Assets/Student/Kingdoms/BoardProbe.cs`, `Assets/Student/Tests/BoardProbeTests.cs`, `Tools/Evolution/board_probe.py`,
  `KingdomsNeural.unity` regenerated (semantic diff to T2: none, no serialized field changed); branch `train/t2b-approach`.
- Results and evidence (3 000 ticks, none committed): events_sha unchanged: `r4_d100_c100` s10 16d62a473ef41ad8, s5 8c44835e81079b8f,
  nomut s10 a0d9c3d239086e44. Cost, seed 10 (326 900 soldier-ticks): 52.6 and 52.0 ms per 1 000 soldier-ticks with the new code
  (17.2 s, 17.0 s), 51.7 and 51.4 without the probe (16.9 s, 16.8 s), T2 51.1 to 52.0: about +2 %, under +10 %. Red takeoff s10:
  hungry soldiers close 0.05 / 0.07 / 0.10 m per sample (0.01 to 0.02 m per tick) over the thirds, sated -0.24 / -0.16 / -0.07; the
  other runs are in the handoff of the task. A closing mean cannot exceed the largest speed x 5 ticks (about 3 to 4 m); the means
  are 0.1 m or less.
- Status: done; filtered tests pass (BoardProbeTests 4/4, PhaseConformance 15/15); the full EditMode suite is Karl's to run.
- AI assistance: Claude Code wrote the code, tests and script, ran the runs and wrote this entry.

### 2026-12-02: Training T2: BoardProbe, where do the soldiers stand?

- Builds on: `NeuroStats` (teacher: `IStatsColumns` on a module, window by ring buffer), `KingdomCastles` / `KingdomGardens` /
  `KingdomBoard` (our board), `KingdomsNeuralScene` (our builder), `Docs/Interface/22-extending-recipes.md`. `stats.csv` had no positions.
- What I added: `Assets/Student/Kingdoms/BoardProbe.cs`, a read-only tick phase (just before Record) with `IStatsColumns`; the builder
  `KingdomsNeuralScene.Build` adds it (`AddBoardProbe`); `KingdomsNeural.unity` regenerated; `Tools/Evolution/board_probe.py`;
  tests `Assets/Student/Tests/BoardProbeTests.cs`.
- How it works: every `sampleEvery` (5) ticks, for each living soldier: in own castle (the board's `CastleAt` owner equals the soldier's
  species, the same test `KingdomCastles.IsHiddenFrom` uses; checked against `CastleAt` on a grid in a test), in an enemy castle, in a
  garden (a board garden square and no castle: castle first), energy fraction (energy / max: hungry < 0.3, sated >= 0.7), distance to
  the nearest living enemy (near < 15 m, far >= 40 m; no enemy alive = neither). Columns per army A: `A_pb_n`, `_own_castle`,
  `_enemy_castle`, `_garden`, `_hungry_n`, `_hungry_garden`, `_sated_n`, `_sated_garden`, `_near_n`, `_near_own_castle`, `_far_n`,
  `_far_own_castle` (counts over the window since the previous row; the first column read at a new tick closes the window) and the
  constants `_castle_area_share`, `_garden_area_share` (area of own castles / gardens over the area of the kingdom, counted on a 1 m
  grid with `SignedDepth`). Red: castles 340 m2 / 18 432 m2 = 0.0184, gardens 32 x 36 = 1152 / 18 432 = 0.0625. No castle and
  garden overlap on this board (checked); the code still gives the castle precedence. No random number, no write, no event.
  `board_probe.py`: per army and third of the run, turtling index = (own_castle/n) / castle_area_share, garden index likewise, share in
  a garden for hungry vs sated, share in the own castle for near vs far enemy, raw counts; it also checks counts <= n and the constants.
- Files and commits: see the commit of this entry on `train/t2-probe`; scene objects: `Lab1 World/Phases/Board probe` (component
  `BoardProbe`, defaults). The semantic diff of the scene (hierarchy, components, properties with fileIDs resolved) adds only that
  object and its entry in the Phases children; K03 and K05 assets unchanged.
- Results and evidence (3 000 ticks, runs in `Logs/EvoSim/runs`, none committed): events_sha identical with and without the probe:
  `r4_d100_c100` s10 16d62a473ef41ad8 (as T3d), s5 8c44835e81079b8f, `r4_d100_c100_nomut` s10 a0d9c3d239086e44. Red takeoff (s10): turtling
  index 0.34 / 0.08 / 0.02 over the thirds, garden index 3.8 / 5.1 / 5.4, hungry in a garden 0.20 -> 0.27 against sated 0.33 -> 0.46.
  Cost, seed 10 (326 900 soldier-ticks): 51 ms / 1000 soldier-ticks both with (16.7, 16.8, 17.0 s; one 59.7 s outlier) and without (16.6,
  16.7 s) the probe: about +1 %, under the +10 % limit; one sample costs about 1.6 us per soldier.
- References: none beyond the Unity docs.
- Status: done; filtered tests pass (BoardProbeTests 3/3, PhaseConformance 15/15); the full EditMode suite is run by Karl.
- AI assistance: Claude Code wrote the code, tests and script, ran the runs and wrote this entry.

### 2026-12-02: Training T3d: takeoff harvest at 100/10/100 (K05 r4)

- Builds on: T3b (below): `board_takeoff.py`, the `r3_*` study; T3 `r2_meal50_low_dense` (100/10/200, meal energy 50).
- What I added: variants `r4_d100_c100` (= `r2_meal50_low_dense` with cap 100, meal energy 50 kept) and `r4_d100_c100_nomut`
  (same plus `World/noMutation = true`, as K03's `_nomut` variants) in K05; the 19 older variants are byte-identical, K03 untouched.
  `board_takeoff.py`: the takeoff rule now also needs the stretch to last >= 1000 ticks (`--min-stretch`) and mean generation >= 5
  in the last row (`--min-gen`); `--min-stretch 0 --min-gen 0` is the T3b rule. `board_demography.py`: the override check now
  compares non-numbers without case (a bool setting `True` against the override `true`); before, it flagged `World/noMutation`.
- How it works: the harvest is 20 seeds per variant at 3000 ticks (seed-major, 2 runs per MCP call), read with `--max-t 3000`.
- Results and evidence (runs `Logs/EvoSim/runs/K05_BoardNeural-r4_d100_c100[_nomut]-s1..20-*`, timings `Logs/EvoSim/t3d_timings.json`,
  none committed; failures 0, overrides applied, `mutations.tried` 0 in the nomut runs):
  - `r4_d100_c100`: red 7/20 = 0.35 [0.18, 0.57], blue 4/20 = 0.20 [0.08, 0.42], p(any) 10/20 = 0.50 [0.30, 0.70], p(both) 1/20.
  - `r4_d100_c100_nomut`: red 6/20 = 0.30 [0.15, 0.52], blue 5/20 = 0.25 [0.11, 0.47], p(any) 9/20 = 0.45 [0.26, 0.66], p(both) 2/20.
  - Cap 200 (`r2_meal50_low_dense`, seeds 1 to 5, 3000 ticks): 4/10 army-runs, p(any) 3/5; cap 100 gives 11/40 army-runs
    [0.16, 0.43] and p(any) 10/20 [0.30, 0.70]: no difference the data can show.
  - Takeoff runs take 55 s (plain) and 41 s (nomut) on average against 13.5 s and 14.8 s without; the rerun of seed 10 (plain)
    gives the same events_sha 16d62a473ef41ad8. New rule on the T3b table: drops `r3_low_en100` s1 red and also `r3_vlow` s1 blue
    (takeoff at 4300, only 700 ticks of stretch within 5000).
- Status: done for seeds 1 to 20 at 3000 ticks; takeoff seeds not rerun longer. No winner picked.
- AI assistance: Claude Code wrote the scripts, ran the harvest and wrote this entry.

### 2026-12-01: Training T3b: how often does an army take off on the board? (stage A done)

- Builds on: T3 (below): K05, `make_board_scenario.py`, `board_demography.py` (its run finder and override check are reused).
- What I added: 5 variants `r3_*` in K05, all built from `r2_low` (L: armies 40/10/80, maturity 20, mateEnergy 30, kill 0.25,
  baseCost 0.2, moveCost 0.2, start energy 60, scene grass): `r3_low_f20` (floor 20), `r3_low_dense` (100/10/200), `r3_vlow`
  (baseCost and moveCost 0.1), `r3_low_easy` (maturity 10, mateEnergy 20), `r3_low_en100` (start energy 100). The 14 older variants are
  byte-identical in the asset; K03 untouched. New script `Tools/Evolution/board_takeoff.py` (stdlib only).
- How it works: an army takes off in a run when its population in stats.csv is >= 1.5 x its floor from some row to the last row;
  takeoff time = tick of the first such row. Per config and army: takeoffs / runs with a 95 % Wilson interval, median takeoff tick,
  p(any army), p(both); for takeoff armies the mean final generation and, from the death rows, the share of dead soldiers that ate
  >= 1 meal and the starvation share, for generation 0 and generation >= 11 (learning indicator). `--max-t N` cuts rows and events
  at t = N so runs of different length are comparable. Why a rate: T3 found only 2 takeoffs in 42 army-runs, so "2 of 3 seeds" is too
  strict for a rare event.
- Results and evidence (stage A: 7 configs x seeds 1 to 5, 35 runs, failures 0, overrides applied; seed 1 was run at 8000 ticks,
  seeds 2 to 5 at 5000, all read with `--max-t 5000`; timings in Logs/EvoSim/t3b_timings.json, not committed). Takeoffs within 5000
  ticks, runs with any army taking off: r2_low 1/5, r2_meal50_low_dense 3/5, r3_low_f20 1/5, r3_low_dense 1/5, r3_vlow 2/5,
  r3_low_easy 0/5, r3_low_en100 2/5. With n = 5 every 95 % Wilson interval is wide (about 0.04 to 0.62 for 1/5), so no config can be
  told apart from another yet. Caveats: a takeoff at tick 100 (r2_meal50_low_dense s4 blue and s5 red, r3_low_en100 s5 red) only means
  the starting population never dropped below 1.5 x floor; r3_low_en100 s1 red "takes off" at the very last row (tick 5000).
  `r2_low` seed 1 twice at 8000 ticks: same events_sha 052c3e02abc4c19e. Takeoff runs are the slow ones (r2_meal50_low_dense s5,
  both armies at the cap: 450 s; s4: about 294 s, both over or at the 300 s limit, MCP call timed out but Unity finished).
  The T3 takeoff rule finds exactly the 2 known takeoffs in the T3 folders and none in the other 40 army-runs.
- Status: stage A done, seeds 6 to 10 not run (waiting for a decision). No winner picked.
- AI assistance: Claude Code wrote the scripts, ran the study and wrote this entry.

### 2026-12-01: Training T3: round 2 of the board demography screening

- Builds on: T1 (below): K05, `make_board_scenario.py`, `board_demography.py`.
- What I added: 6 variants `r2_*` in K05 (food and metabolism levers, floor 2, 100/10/200 armies; the 8 old variants are
  byte-identical in the asset); `board_demography.py` now also reports, per army, how many dead soldiers ate and
  had offspring, median age at death, births per 1000 ticks, share of rows above the floor, ms per 1000 soldier-ticks
  (`--timings`) and marks a variant `[REGIME FOUND]` (births > immigrants in 2 of 3 seeds and above the floor in half the rows,
  both armies). Default warm-up now 1000 (T1 used 2000).
- Results and evidence: 7 variants (6 `r2_*` and `m20e30_meal`) x seeds 1 to 3 x 5000 ticks, failures 0, all overrides
  applied, no variant meets the regime rule. Self-sustaining populations appear in single seeds only: `r2_low` red seed 1
  (3531 births, 2 immigrants after t > 1000) and `r2_meal50_low_dense` blue seed 2 (13520 births, population at the cap
  of 200). The T1 table is reproduced by the new script. Wall-clock per run varies a lot for identical runs (4.7 s and
  25.3 s for the same hash), so ms per 1000 soldier-ticks is only indicative.
- Status: done; no winner picked, round 3 to be decided.
- AI assistance: Claude Code wrote the scripts, ran the grid and wrote this entry.

### 2026-12-01: Training T1: screening grid for board demography (K05)

- Builds on: T0 (below), K03 and `KingdomsBatch`, `Tools/Evolution/demography.py` (same idea, written for the old 48 m world).
- What I added: scenario K05 `BoardNeural` (8 variants, 5000 ticks, seeds 1 to 3, same scene as K03), its generator
  `Tools/Evolution/make_board_scenario.py`, and `Tools/Evolution/board_demography.py` (stdlib only: per variant, pooled over
  seeds, births and immigrants after t > 2000, starvation share, kills by army, meals per tick, max generation, share at the floor).
- How it works: every variant lists all eight values on both armies (initialPopulation, floor, cap, maturity, mateEnergy,
  killChance, baseCost, energy start); a variant changes one or two values of an earlier one. The script compares each
  override in run_info.json with the value the World held (settings) and fails on a mismatch or a missing one.
- Files and commits: Assets/Student/Scenarios/K05_BoardNeural.asset, Tools/Evolution/make_board_scenario.py, board_demography.py
  (branch train/t1-board-demography). K03 untouched.
- Results and evidence: 6 of 8 variants run (18 runs, failures 0, all overrides applied); the grid stopped at
  `m20e30_met_pop160` because seed 2 took 64 s (> 60 s). `m20e30_met_k10` and `m20e30_meal` not run. The tool reproduces T0
  (immigrants 186/188 and 82/96, 0 births). Rerun of b00 seed 1 gives the same events_sha 3d58c59a44713f58. Table: see the Handoff of T1.
- Status: partly done (2 variants missing). No winner picked.
- AI assistance: Claude Code wrote the scripts, ran the grid and wrote this entry.

### 2026-12-01: Training T0: checks of the neural pipeline (no code changed)

- Builds on: my K03 scenario, KingdomsBatch and KingdomsNeuralScene (entry of 2026-11-26), Unity MCP (Docs/Kingdoms/UNITY-MCP.md).
- What I added: nothing in code; measurements before the training work. Through the Unity MCP, Unity open on HideVsFlee:
  forced refresh and compile (no errors; com.unity.ml-agents 4.0.0 resolved), `KingdomsNeuralScene.Validate()` returned
  `valid`, then K03 seed 1, 3000 ticks via `KingdomsBatch.RunNamed`, each timed with a Stopwatch around the call.
- Results and evidence (branch train/t0-checks, runs in Logs/EvoSim/runs/, not committed):
  - cap20 (20 founders, floor 5, cap 20): events_sha a9ee315ab82eb2c7, 1.46 to 1.55 s per run, about 0.5 s per 1000 ticks.
  - base (scene defaults 80 founders, floor 10, cap 160): events_sha 52a93f73e102c3fe, 2.52 s, about 0.84 s per 1000 ticks.
  - Rerun of cap20: same events_sha and byte-identical events.jsonl, so the run is deterministic.
  - Both runs: 0 births, armies are kept alive only by immigrants and die of starvation; base has 7 kills.
- Status: done. The MCP `execute_code` tool was needed to call RunNamed (UNITY-MCP.md says to keep that group off).
- AI assistance: Claude Code ran the checks and wrote this entry.

### 2026-12-01: Housekeeping: tag, checklist, design, timeline

- Builds on: the teachers' grading grid of 2026-12-01 and Adrián's board entries.
- What I added: tag `evo-48m` on f6ba04b (the 48 m evidence, before the board); CHECKLIST.md rewritten to the new grid;
  DESIGN.md World section matched to the board code; this section.
- Files and commits: Docs/Kingdoms/CHECKLIST.md, DESIGN.md, work_timeline.md (branch docs/refresh-dec1).
- Status: done; the tag is local, not pushed.
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

### 2026-11-26: Evolution on the 48 m world (neural genomes, scenarios, common garden)

- Builds on: EvoSim's neural species, its scenario system and Adrián's Kingdoms scene. The original scene (6 soldiers,
  JEV brain) had too few births and took 6 to 60 minutes per 5000-tick run, so it could not show evolution.
- What I added: scenarios K01 to K04, the batch runner, builders for a neural and a garden scene, a genome gene for
  the garden experiment, and the analysis scripts.
  - K01 (demography variants, random brain) and K02 (JEV showcase, 4 variants × 3 seeds).
  - K03 `KingdomsNeural`: both armies get NeuralBrain, the weights are the genome; 30 000 ticks in about 25 s, no servers.
  - K04 common garden: three groups of 20 networks per army (evolved, founder, drifted) released into a fresh world and
    compared by death rate.
- How it works: the evolved group is the living soldiers (generation ≥ 1) of the better army of a K03 run; the drifted
  group is founder networks given as many random mutations as the evolved ones carry (mutation without selection).
  Death-rate ratios with 95 % confidence intervals are pooled over 3 seeds and both armies (Tools/Evolution/garden.py).
- Files and commits (87c5339 … f6ba04b): Assets/Student/Scenarios/K01 to K04 (.asset), Assets/Student/Editor/KingdomsBatch.cs,
  KingdomsNeuralScene.cs, KingdomsGardenScene.cs, Assets/Student/Garden/GardenNeuralGenomeGene.cs, Assets/Student/Scenes/
  KingdomsNeural.unity, KingdomsGarden.unity, Tools/Evolution/ (demography.py, neural_trends.py, make_garden_scenario.py,
  garden.py, jev_alleles.py, run_night.sh, requirements.txt), Docs/Kingdoms/EVOLUTION.md (how to rerun). Tag `evo-48m`.
- Results and evidence (EVOLUTION.md, 10 source runs): evolved/founder death-rate ratio 0.63 (95 % CI 0.56–0.71),
  below 1 in 7 of 10 source runs; drifted/founder 0.94 (0.84–1.05). Sources without mutation: evolved 0.76 (0.68–0.85).
  Neural runs replay exactly (same events hash on two launches of cap20 seed 1).
- Limits: on the 48 m world one army wins the shared grass; the other lives on floor immigrants. JEV changes are mostly
  drift. Not yet rerun on the 192 m board.
- Status: done on 48 m; rerun on the board pending.
- Grading item: "Agents learning new behaviors with genetic algorithms".
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

### 2026-11-25: Unity MCP

- Builds on: nothing (the MCP for Unity package, v10.3.0).
- What I added: the package in the project, team defaults, and a guide for the group.
- How it works: McpTeamDefaults (editor script, runs on load) sets the EditorPrefs for auto-register off and telemetry off
  when they are not set yet, before the package's own startup rewrite of client configs; the guide covers the team setup
  and the rule that shared scenes are never edited or saved through the MCP.
- Files and commits (f2fdff2 … c0f7eea): Packages/manifest.json and packages-lock.json (MCP for Unity v10.3.0), Assets/Student/Editor/McpTeamDefaults.cs,
  Docs/Kingdoms/UNITY-MCP.md.
- Status: done; verified on macOS only.
- Grading item: infrastructure.
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

### 2026-11-25: Team docs

- Builds on: nothing.
- What I added: Docs/Kingdoms (README, DESIGN, CONVENTIONS, CHECKLIST; UNITY-MCP.md came with the MCP entry) so that everyone and every AI assistant works
  with the same rules and grading tracker (d7ad439).
- Status: done; CHECKLIST and DESIGN updated 2026-12-01.
- Grading item: infrastructure.
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

### 2026-11-24: Model servers guide and connect scripts

- Builds on: the course's Docker setup and Adrián's evosim-servers.sh (see his entry "EvoSim model servers on the
  Polytechnique machines"; he wrote the install and start script, I integrated it).
- What I added: a guide and laptop-side scripts to reach the servers (ssh tunnel to localhost:8000 and :11434),
  background tunnel (-b) and disconnect, a candidate list of machines (france and vanda added), a reminder after setup.
  Later changes for busy GPUs and gpu-scan.sh are Adrián's (entry 2026-11-30).
- Files and commits (237ccf6 … 96f7c8f): Tools/EvoSimServers/ (README.md, evosim-connect.sh, evosim-servers.sh).
- Status: done.
- Grading item: infrastructure.
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

### 2026-11-18: New seed for each run

- Builds on: EvoSim's run seed and run folders.
- What I added: RandomSeedPerRun, so each run in Kingdoms gets a new seed and its folder is named after it
  (573beb3). Also gave Kingdoms its own scene GUID (the .meta) and restored Lab1_Small (204f8f0).
- Files and commits: Assets/Student/RandomSeedPerRun.cs; Assets/EvoSim/Scenes/Kingdoms.unity.meta.
- Status: done.
- AI assistance: Claude (chat for planning and review, Claude Code for implementation).

---

## Prakhar

> Note (Adrián, 2026-12-02): this work is on branch `prakhar` (0eb7922). It was merged into master and then reverted the
> same day, to bring it back one lab at a time; see Adrián's entry "Scenery merge undone".

### 2026-12-14: Drifting clouds above the eagles

- Builds on: the Kingdoms scene and terrain; Unity's built-in render pipeline. No teacher code and no downloaded assets:
  the clouds are generated by our script and drawn by our shader.
- What I added: large translucent low-poly cloud banks that drift over the map above the birds, and stay faint when seen
  from above so that the battlefield remains visible. Scenery only: no colliders, no shadows, no effect on the
  simulation.
- How it works:
  - Shape: each puff is an icosahedron whose 20 faces are split once (80 triangles), pushed onto a sphere, squashed
    vertically (y x 0.65) and cut flat underneath (y >= -0.2 r). One normal per face gives the faceted low-poly look.
  - Bank: 8 puffs overlapping along a slightly bent spine, so that the bank is one piece (radius from 0.15 W in the
    middle to 0.09 W at the ends), plus 22 smaller puffs around them for an irregular outline. W is 150 m, varied by
    plus or minus 25%. One mesh of 2400 triangles per bank.
  - Placement: seeded (same sky every run), on a jittered grid covering the terrain plus a quarter of its size on every
    side, at 165 m plus or minus 12 m.
  - Movement: all banks move with one wind, (2.5, 1) m/s, and wrap round at the edge. A bank shrinks to nothing within
    half its width of the edge, so that it does not pop.
  - Transparency: the shader first writes depth only, then colour, so only the outer surface of a bank is drawn and the
    overlapping puffs inside do not show as darker patches. Colour goes from blue-grey underneath to warm white on top
    by the normal's y; no scene lights are used; scene fog applies.
  - Fade: opacity = lerp(below, above, smoothstep(start, end, camera height)), with below = 0.85, above = 0.05,
    start = height - spread - 30 = 123 m and end = height + spread + 15 = 192 m.
- Why this choice:
  - Real geometry rather than clouds painted in the skybox: a skybox shows only at low camera angles and cannot look
    "above the eagles". Cloud shadows alone would show no clouds; we left shadows out.
  - Generated meshes rather than a downloaded cloud model or particles: they match the low-poly style, need no asset
    licence, and their size and number are Inspector settings.
  - The fade is needed because the camera looks down on the map from about the clouds' height or higher; solid clouds
    would hide the soldiers.
  - 165 m is above the scenery eagles of `Kingdoms_scaled_update` (up to about 122 m). The simulated eagles of
    `Kingdoms` fly lower (18-40 m).
- Files and commits: `Assets/Student/Scenery/KingdomClouds.cs`, `KingdomCloud.shader`, `KingdomCloud.mat`,
  `Assets/Student/Editor/KingdomCloudsMenu.cs`; menu Tools > Kingdoms > Add Clouds; object "Clouds (scenery)" in
  `Kingdoms.unity`. The cloud meshes are rebuilt when the scene opens and are not saved. Not committed yet.
- Results and evidence: the two C# scripts compile with no warnings (outside Unity). No screenshots or frame-rate
  measurements yet.
- References: none beyond Unity's documentation; the split icosahedron is a standard construction.
- Status: partly done. The large banks have not been judged by eye. The object saved in `Kingdoms.unity` still holds
  earlier settings (70 clouds, 38 m, opacity 1 from below and from above): delete "Clouds (scenery)", add it again and
  save. The fade depends on the camera's height only, not on each cloud's.
- Grading item: not assigned (scenery).
- AI assistance: Claude Code wrote the script, the shader, the menu and this entry from my requests.

### 2026-12-14: Wild animals in Kingdoms (placement, traits, herds, flocking, hunting)

- Builds on: the Kingdoms board and terrain, the CC0 animal models of the 2026-12-01 downloads, and the crowd
  simulation lecture (Van Toll and Pettré). The teachers' EvoSim is unchanged: these animals are a separate system, not
  EvoSim agents, and do not affect the soldiers or their evolution.
- What I added: cows, horses, donkeys, deer, stags, wolves, foxes and eagles that live on the outskirts of the map (a
  few deer in the mainland), with per-animal traits (life, abilities, actions, mutation), a placement builder, herd and
  flock movement, and simple life rules (grazing, hunting, breeding, death).
- How it works:
  - Placement: seeded, in herds of 3 to 4 plus single animals, sized against the measured knight (3.47 m), spaced from
    castles and from predators or prey; the spacing is tightened step by step when an animal would not fit.
  - Traits: lifespan, health, maturity, hunger rate, walk and run speed, sight, size, `Dash`/`Fly`, and the actions
    Roam, Eat, Run, Hunt, Breed. A baby takes the parents' mean, each value changed with probability 0.2 by a Gaussian
    factor of standard deviation 0.1.
  - Ground movement, in the lecture's three levels: A* on a 1.5 m grid read from the scene in Play mode (every 30 s),
    way-point following, and velocity-based local avoidance (sample velocities; cost = distance to the preferred one and
    to the current one, time to collision, staying near the 3 nearest herd mates). The body turns and accelerates
    gradually and never moves sideways. Legs use the models' walk, gallop, eating and death clips (no inverse kinematics).
  - Eagles: Reynolds flocking (separation, alignment, cohesion) with wandering, a height band and turning back before
    the edge of the map.
  - Rules: flee a soldier closer than 6 m until 9 m and never come within 3 m plus body size; a bite takes 30 health
    and halves speed for 3 s; fleeing avoids slopes over 8 degrees unless boxed in; a hungry wolf leaves its pack,
    stalks, sprints within 12 m, gives up when out of breath, shares the kill with the pack and waits 150 s.
- Why this choice: velocity-based groups suit small herds that steer round each other, and flocking suits a few dozen
  birds (both chosen from the lecture's methods); a grid A* was added because local avoidance alone swung left and right
  behind farms and trees.
- Files and commits: `Assets/Student/Animals/` (`AnimalHerds`, `KingdomAnimal`, `AnimalNavigation`, `GridPath`,
  `AnimalSteering`, `AnimalTraits`, `AnimalCatalog` with `AnimalCatalog.asset` for all settings, `Materials/`),
  `Assets/Student/Editor/KingdomAnimal{Builder,Editor,Preview}.cs`, menu Tools > Kingdoms > Animals. In Play mode the
  Inspector shows each animal's state, age, health, hunger and breath. Not committed yet.
- Results and evidence: the pathfinder passes 8 test cases. These tests and the measurements below used throwaway
  programs that are not in the repository. The real scripts were run outside Unity with a stand-in
  engine, the saved terrain and herds and made-up trees: left-right swings per animal per minute fell from 2.4-4.5 to
  0.4-1.0, real time stuck is about 1% or less with moving soldiers (about 6% with 160 standing ones), and with 160
  moving soldiers animals were within 3 m of one 0.01% of the time (closest 1.9 m). With test wolves added, hunting,
  bites, deaths and births all occur.
- References: Paris et al. 2007 and Karamouzas and Overmars 2010, 2012 (velocity-based groups); Reynolds 1987
  (flocking); Quaternius animal models (CC0, `Assets/Student/Art/Animals/SOURCES.md`).
- Status: compiles; seen running in Unity during development, but the current movement has not been judged by eye and
  its speed cost was not measured. Horses near soldiers still swing the most. The saved `Kingdoms.unity` has 96
  animals, with no wolves and no mainland deer: run Tools > Kingdoms > Animals > Add Missing Herds and save.
- Grading item: not assigned. Candidates: agents responding to the environment, agents interacting with other agents
  (team to decide, as these animals do not evolve with the soldiers).
- AI assistance: Claude Code wrote the code, the tests and this entry from my requests and feedback on screenshots.

### 2026-12-14: Vegetation brush for the plain terrain, with water, road and rock rules

- Builds on: `MultiTreeBrush` (entry below), the teachers' instance brush, `KingdomTerrainShaper`'s painted layers.
- What I added: `PlainVegetationBrush`, a second learned tree brush for flat land with small bumps. It mixes two water
  plants along the water and keeps vegetation off roads, rock and stone.
- How it works: a small neural net predicts tree density and a random forest the kind (pine, other conifer, broadleaf)
  from slope, facing, curvature, relative elevation and water distance; height above sea level is not an input. Learned
  from two lowland forests with ground heights that have the trees removed, so the model is not reading tree tops as
  bumps. Hand-written rules (not learned): one kind of tree on a terrain under 150 m, else two; density times 0.35;
  cattail and loosestrife within 4 m of `Water` paint; nothing within 2.5 m of `Paving` or `Cobble` paint; a
  postprocess removes the brush's plants from `Rock` and `Stone` paint. Paint counts from weight 0.25.
- Files and commits: `Assets/02 - Scripts/06 - Learned Vegetation/{PlainVegetationBrush,PlainVegetationModel}.cs`
  (`MultiTreeBrush.cs` opened for subclassing), `Tools/LearnedVegetation/{make_dataset_plain,train_multi}.py`,
  `Assets/Student/Art/Nature/WaterPlants/`, menu Tools > Kingdoms > Use Plain Vegetation Brush. Not committed yet.
- Results and evidence: 523,540 cells; held-out mean absolute error (guessing the average in brackets): density 0.178
  (0.216), pine 0.279 (0.307), other conifer 0.160 (0.160), broadleaf 0.367 (0.384). C# and Python agree on 200 cells.
  Details in [vegetation_brush.md](Assets/EvoSim/vegetation_brush.md), section 7.
- References: FABDEM V1-2 (Hawker et al. 2022, CC BY-NC-SA 4.0, non-commercial), ForestPaths European tree genus map
  (CC BY 4.0), Hansen Global Forest Change; water plant models from Poly Pizza (CC BY 3.0, see their `SOURCES.md`).
- Status: compiles; not tried in Unity. The kind of tree is barely better than guessing on flat land.
- Grading item: Asset placement brush.
- AI assistance: Claude Code wrote the code, found the data and models, and ran the training and checks.

### 2026-12-12: Multi-tree brush with species and height learned from real land

- Update 2026-12-13: retrained on European data (height no longer learned); current method and numbers in
  [vegetation_brush.md](Assets/EvoSim/vegetation_brush.md).
- Builds on: `LearnedDensityBrush` and `Tools/LearnedVegetation` (tree density from elevation and slope), Lab 3
  (multiple instances, terrain-aware brushes).
- What I added: `MultiTreeBrush`, which picks how dense, which kind (pine, other conifer, broadleaf) and how tall,
  from seven terrain features; a marsh strip (willows, reeds) along `MockWater`; a comparison of a decision tree, a
  random forest and a small neural net. Also copied `Kingdoms.unity` to `Kingdoms.copy.unity` and removed the unused
  `Kingdoms_update` scene (still in git history).
- Files: `Assets/02 - Scripts/06 - Learned Vegetation/{MultiTreeBrush,MockWater,VegetationFeatures,VegetationModel}.cs`, `Editor/MockWaterMenu.cs`
  (Tools > Kingdoms > Add Mock Water, for `Kingdoms.unity`),
  `Tools/LearnedVegetation/{features_multi,fetch_species,make_dataset_multi,train_multi}.py`.
- Results and evidence: held-out density error 0.130 (old two-input tree 0.160); height error 3.2 m (guessing the
  average 5.3 m). C# and Python give the same numbers on test cells. Table in the tool's README.
- References: SCANFI V1.2 (Natural Resources Canada, CC BY 4.0), Copernicus GLO-30, Hansen GFC.
- Status: compiles; painting in Unity not tested yet. Water is a mock; broadleaf is almost absent in the data.
- Grading item: Asset placement brush.
- AI assistance: Claude Code wrote the code and ran the training and checks.

### 2026-12-02: One map, two different castles, eagles in the sky

- Builds on: the scenery scene builder of 2026-12-01 (entry below), the two brushes, Adrián's `KingdomBoard`.
- What I added: the builder now makes only `Kingdoms_scaled_update.unity` (384 m, river off, so it can be done later with
  physics). The two capitals are no longer alike. Red is a **fortress**: wall height 3.8 soldier heights (a soldier is
  3.47 m in the scene), thickness 1.3, towers every 34 m, a second wall (also the castle wall brush) round the keep,
  two big gate towers, siege engines (Kenney trebuchet, catapult, ballista), a small garrison, about 14 people. Blue is
  a **market town**: wall 0.7 times the radius and lower (2.4), 22 houses inside round a fountain square with a bell
  tower, 26 more houses outside the wall, about 46 people. Eagles (12 to 14) circle at 70 to 110 m above ground.
- How it works: `KingdomSceneryBuilder.RealmOf` gives each kingdom its parameters (wall radius, heights, tower gap, house
  counts, people). Houses are placed by `Scatter`: random points in a ring, at least 9 m apart, rejected inside the gate
  lane, the keep or the square (rejection sampling, seeded). `KingdomBirdFlight` (new, `Assets/Student/Scenery`) moves
  each eagle on a circle: angle = phase + direction * speed / radius * t, height = h + bob * sin(0.45 t), heading =
  tangent, banked 12 degrees into the turn; the eagle model faces -Z so the model is turned 180 degrees. The clip
  `Flying` loops through `KingdomScenicAnimator`. Capitals sit in the two opposite corners (`edgeMargin` 62 m). The
  board seed is searched (4 front weights times 80 seeds, best 40 tried through the full terrain shaping) so that no
  garden lies inside a capital's wall. `ringInner/ringOuter` were pushed to 66/106 m.
- Files and commits: `Assets/Editor/KingdomScenery/KingdomSceneryBuilder.cs` (menu Tools > Kingdoms > Build Scenery
  Scenes; batch `-executeMethod KingdomSceneryBuilder.RunCommandLine`), `Assets/Student/Scenery/KingdomBirdFlight.cs`,
  scene `Assets/Student/Scenes/Kingdoms_scaled_update.unity`, generated meshes, layers and materials in
  `Assets/Student/Scenery/Generated/Kingdoms_scaled_update/`. Nothing committed yet at the time of writing.
- Results and evidence: headless run of 1000 ticks (random brain, no mutation): 0 soldiers off walkable ground,
  fields on a simulation garden 78/78, 0 gardens inside a wall, walkable 75 %; armies fall to the floor of 10, as the
  original Kingdoms scene does with a random brain. 2 of 80 gardens lie 56 to 59 m from a capital and have no field drawn.
- References: assets below (all CC0 except the local-only textures).
- Status: Play mode and mouse drawing with the brushes not retested after this change; eagles not seen flying in Play.
  Walls do not block soldiers. No sleep animation exists in any animal model.
- Grading item: Terrain deformation brush, Asset placement brush (the scene is where they are used).
- AI assistance: Claude Code wrote the builder code and ran the Unity batch checks; I chose the design and reviewed it.

### 2026-12-01: Scenery scene builder, `Kingdoms_update` and `Kingdoms_scaled_update`

- Builds on: `Assets/EvoSim/Scenes/Kingdoms.unity`, `KingdomBoard`, `KingdomCastles`, `KingdomGardens`, `TerrainGround`,
  the Lab 2 `CustomTerrain`, `HillBrush`, `MultiPrefabBrush`.
- What I added: a script that makes two playable scenes from `Kingdoms.unity`, without editing YAML by hand: the flat
  ground becomes a `Terrain` (layers grass, ploughed soil, cobblestone, packed dirt, rock, sand), the board's real
  castle and garden squares get walls, houses, roads, fenced fields, farmsteads, trees, props and animals, and the
  food view reads the terrain. The simulation stays the board's: a final check says "scenery matches the board".
- How it works: the board is read on flat ground, the land is shaped (hills, rim mountains, flat ground under
  castles and gardens), the board is read again, and this repeats until the castles stop moving (at most 6 passes).
  The brush rig of the lab (Cursor Highlight projector, "SecondCamera", `CustomTerrain`, HillBrush,
  MultiPrefabBrush, AncientRoadBrush, CastleWallBrush) is added to the scene. Walls come from `CastleWallFactory.Create`
  on a closed polygon, roads from `AncientRoadBrush.BuildRoad` between gates and castles. Fields skip cells on the
  actual road points. Trees do not block walking (footprint 0), so planting them cannot move the board.
  Trees and models use flat colours converted for Gamma colour space (`KingdomSceneryAssets`).
- Files and commits: `Assets/Editor/KingdomScenery/{KingdomSceneryBuilder,KingdomSceneryAssets}.cs`,
  `Assets/Student/Scenery/KingdomScenicAnimator.cs` (idle/eat clips by `PlayableGraph`, scenery only),
  scenes in `Assets/Student/Scenes/`. Early on, `Kingdoms_update` was 256 m and `Kingdoms_scaled_update` 384 m with a river.
- Results and evidence: as in the entry above; earlier runs also reached 1000 ticks with 64/64 and 80/80 fields on gardens.
- References: Unity 6000.3.9f1 terrain API; Lab 2 handout (`Course Material`).
- Status: done for `Kingdoms_scaled_update`; `Kingdoms_update` is kept in the repo but no longer rebuilt.
  Running the builder again overwrites the scene and any terrain edits made by hand.
- Grading item: Terrain deformation brush, Asset placement brush.
- AI assistance: Claude Code (code, batch tests, screenshots).

### 2026-12-01: The two mathematical brushes (ancient road, fractal castle wall)

- Builds on: Lab 2 `Brush`, `TerrainBrush`, `CustomTerrain` (the lab brushes were left unchanged apart from a fix in
  `CustomTerrain.registerPrefab`, which used `object_prefab` instead of `go`; the same fix reached main).
- What I added: `AncientRoadBrush` (drag a line, get a cart road) and `CastleWallBrush` (drag a closed or open line, get
  a fractal castle wall with towers and gates). Full formulas are in the README next to each.
- How it works: **Road**: the stroke is resampled every 1 m and a dynamic programme moves control points sideways inside a
  corridor, minimising length + 3 (grade/G)^2 + 0.375 (cross slope/G)^2 + 8 water length + smoothness terms; the
  ground is cut and filled within a maximum grade, painted with stone, dirt and verge, trees and grass are cleared, and
  the centreline is saved in `<TerrainData> AncientRoads.asset` (`AncientRoadNetwork`). **Wall**: Douglas-Peucker on the
  stroke, optional Koch or square bastions, then midpoint displacement with weights w_k = g^k / sum g^j, g = 2^(-H),
  H = 1 - roughness, offsets capped by the painted amplitude; foundation, moat and rampart profiles use a cosine blend.
- Files and commits: `Assets/02 - Scripts/01 - Terrain Brushes/AncientRoad/` (16 files + `Editor/AncientRoadSelfTest.cs`),
  `.../CastleWall/` (14 files + `Editor/`). Meshes and prefabs of walls: `Assets/Student/Generated/CastleWalls/`.
- Results and evidence: self tests in Unity batch mode: road 23/23, wall 518/518 (before the pull of 2026-11-30 and
  not rerun since; everything still compiles).
- References: Douglas-Peucker; midpoint displacement and fractional Brownian motion (Fournier, Fussell, Carpenter 1982;
  Musgrave); Koch curve.
- Status: done in code; mouse drawing of walls was not tested by hand, only through code in Play mode.
- Grading item: Terrain deformation brush, custom + smart.
- AI assistance: Claude Code wrote both brushes with two helper agents, from my brief.

### 2026-12-01: Asset downloads (castle, town, townsfolk, farm, nature, animals, ground textures)

- Builds on: nothing (the Knight soldier style, Quaternius low-poly, set the look).
- What I added: about 142 MB under `Assets/Student/Art/` with a `SOURCES.md` in each folder that says where each file came
  from and its licence: Castle, Town, Townsfolk, Farm, Nature, Animals (29 models), GroundTextures.
- How it works: downloads only from public pages; no accounts, payment or human checks bypassed. Everything is CC0
  except `LocalOnly/` (FreeStylized ground textures, GrimnirFarm, BrokenVectorCliffs): free to use, but the licence does not
  say we may redistribute them. We are three students using them for this project only, so they are committed with the
  rest (22 MB); delete them from the repository after the defense. 49 model files (27 castle, 14 animal, 8 farm tools) came through direct Poly Pizza
  download links that skip a Cloudflare page; I should download those by hand before the final commit, or remove them.
- Files and commits: `Assets/Student/Art/**`.
- Results and evidence: bestiary page with pictures and moves of each animal (artifact made with Claude, not in the repo).
- References: Quaternius, Kenney, KayKit (CC0); FreeStylized (free, not redistributable).
- Status: done; the terrain uses the FreeStylized textures in `LocalOnly/`.
- Grading item: asset use for the Kingdoms scene.
- AI assistance: Claude Code subagents searched and downloaded.

### Opening the scene on another machine

- No new Unity package: `Packages/manifest.json` and `ProjectSettings` are unchanged by this work. Unity 6000.3.9f1,
  Built-in render pipeline, Gamma colour space.
- Everything the scene needs is in the repository once committed, including the FreeStylized ground textures in
  `Assets/Student/Art/LocalOnly/` (22 MB). About 250 MB in total (Art 142 MB, Scenery 57 MB, Scenes 35 MB; the largest
  file is under 50 MB). Delete `LocalOnly/` after the defense; then the terrain layers lose their textures.
