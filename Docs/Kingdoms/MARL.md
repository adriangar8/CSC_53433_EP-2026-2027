# MARL: one army learns to fight together (MA-POCA)

Status: 2026-12-01, implemented (MarlBrain, SoldierAgent, KingdomsMARL.unity), runs in the Editor with red acting at random
when no trainer is connected; not trained yet. How to train: [Tools/MARL/README.md](../../Tools/MARL/README.md).

## The idea

Red learns with multi-agent reinforcement learning, blue keeps evolving its genomes. The defense can then compare two ways
of getting good: learning within a lifetime (red, gradient descent on a shared policy) and selection across generations
(blue, mutation and survival).

## Which algorithm, and why (RL course, CSC_53439_EP, MARL part)

The situation: cooperative inside an army, competitive between armies, 80 to 160 soldiers per army, soldiers die and are
born all the time, each soldier only sees its own surroundings.

| Option (slides) | Problem here |
|---|---|
| Centralised super-agent (one joint policy) | does not scale to 100+ soldiers; needs synchrony |
| Decentralised, independent learners (one PPO per soldier) | non-stationarity, and the credit assignment problem: "was the reward due to my actions or the others'?" |
| MADDPG (CTDE, one critic per agent) | made for a fixed set of agents with continuous actions |
| COMA (counterfactual baseline) | fixed number of agents, big computational cost |
| **MA-POCA (CTDE, ML-Agents `poca`)** | chosen |

MA-POCA is centralised training with decentralised execution:

- Execution: every soldier acts from its own observation, with one policy shared by the whole army ("what to share: model
  parameters").
- Training: a centralised critic sees the whole group. It uses self-attention over the soldiers alive at that moment, so
  it works for any number of them, and it gives a counterfactual baseline per soldier (COMA's idea for credit assignment,
  without COMA's cost).
- Posthumous credit assignment: a soldier that dies still learns from the reward its army earns after its death. Our
  armies lose and gain soldiers every tick, which is exactly the case MA-POCA was made for (Cohen et al., "On the Use and
  Misuse of Absorbing States in Multi-agent RL", 2021: it beats COMA and PPO most on tasks with dying and spawning agents).
- The enemy is part of the environment (the slides' "adversary as part of the environment": simple, robust, but
  non-stationary, because blue keeps evolving). If later both armies learn, add ML-Agents self-play on top of `poca`.

## How it plugs into EvoSim

| Piece | What it does |
|---|---|
| ML-Agents package `com.unity.ml-agents` 4.0.0 (Release 23), Python `mlagents` 1.1.0 | the toolkit |
| `MarlBrain` (new brain on red, `Assets/Student/MARL`) | EvoSim's Ask-brains phase steps the Academy by hand (`AutomaticSteppingEnabled = false`), every living red soldier requests a decision, the answer is the index of an EvoSim action |
| `SoldierAgent` (one Agent per living red soldier, made at its first decision, destroyed at its death) | observations and actions of one soldier; registered in the army's `SimpleMultiAgentGroup` when born, removed when it dies |
| Observations | the soldier's sense tokens one-hot (Energy, Stamina, Enemy, Other soldier, Food, Carcass, Castle, Age), plus its signed distance to the border and the directions to the nearest castle, enemy and garden |
| Actions | one discrete branch: eat, hunt, follow, rest, mate, hide (the same actions as the genome soldiers, so the comparison is fair) |
| Group rewards | +1 per enemy killed by red, -1 per red soldier killed, and every 2000 ticks (one episode) (red − blue) / (red + blue) living soldiers |
| Small individual rewards | +0.05 per meal (shaping, keep it small) |
| Training opponent | blue with the neural brain (no servers, about 1000x faster than JEV); evaluate at the end against JEV blue too |

## Training

- `mlagents-learn Tools/MARL/kingdoms_poca.yaml --run-id=red-poca-01` with `trainer_type: poca`, against a Linux build
  of the scene run headless (`-batchmode -nographics`), several environments in parallel (`--num-envs`).
- Where: the room machines (CPU is enough for small networks), at night (DSI rules: 18h-8h and weekends).
- Keep for the defense: TensorBoard curves (group reward, episode length, kills per episode), the `.onnx` policy, and a
  video of red against blue.

## Plan

1. Board compiled and applied (needs Unity).
2. Add the ML-Agents package; `MlAgentsBrain`, `SoldierAgent`, the group and the rewards; a scene builder for
   `KingdomsMARL.unity` (red learns, blue neural). Done 2026-12-01.
3. A short training run on a laptop to check that the reward goes up; then long runs on the room machines.
4. Evaluation runs: trained red against neural blue and JEV blue, several seeds.
