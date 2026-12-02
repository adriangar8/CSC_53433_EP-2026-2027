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
