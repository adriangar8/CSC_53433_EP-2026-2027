# Kingdoms: design

**Status: draft, will change.**

A medieval evolution simulator. Two kingdoms (red and blue soldiers) are each other's predator and prey. Final project for "Creative and Generative Models in CG"; defense on Dec 16 (morning, 20 min).

## World

A fixed game board (code: `Assets/Student/Kingdoms/`, details in `work_timeline.md`):

- 192 m ground. A fractal, medieval-looking border splits it into the red (lower-left) and blue (upper-right) territories, which have the same shape and area.
- 5 castles per kingdom: the capital (14 m side) and four others (10 m). Safe only inside **your own** castle: the `hide` action runs to the nearest own castle, and the enemy cannot see or strike a soldier there.
- 32 gardens per kingdom (3 × 3 food cells each). Food grows only in gardens. Any soldier may eat in any garden, so the enemy's gardens can be raided.
- The layout comes from `layoutSeed` (= 1 on `KingdomBoard`), not from the run seed, so it is the same in every run and in Edit mode. **Do not change it**: the team's scenes, runs and evidence assume this board.
- **Open: the river.** It is not on the board. Options: a river along the border with bridges; small impassable water inside the kingdoms; visual only.
- Earlier idea, not built: a dirt battlefield between the kingdoms.

## Wild animals

Cows, horses, donkeys, deer, stags, wolves, foxes and eagles (code: `Assets/Student/Animals/`, details in `work_timeline.md`).

- They are scenery with a life of their own, not EvoSim agents: they do not feed, harm or block the soldiers, so they do not change the evolution runs.
- Ground animals live in a strip along the edge of the map, with one mainland deer herd per kingdom. They keep away from soldiers.
- Each has its own traits, inherited with mutation. Grazers graze and flee; wolves hunt them; a hungry wolf leaves its pack to hunt alone.
- Placed by Tools > Kingdoms > Animals; all settings are in `AnimalCatalog.asset`.

## Sky

Large translucent low-poly clouds drift above the birds and fade to faint when the camera is at their height or above, so the view from above still shows the land (code: `Assets/Student/Scenery/KingdomClouds.cs`, details in `work_timeline.md`). Scenery only: no colliders, no shadows. Added by Tools > Kingdoms > Add Clouds.

## Agents and evolution

- JEV runs (LLM brain): a soldier's genes are English sentences, an LLM (JEV) reads them and picks actions; between generations an LLM mutator (gemma4:26b) rewrites the genes.
- Training that carries the "learning new behaviors" item: **GA vs GA**. Both armies are neural networks whose weights are the genome, evolved by selection, crossover and mutation (`KingdomsNeural`; evidence in [EVOLUTION.md](EVOLUTION.md)).
- Optional comparison: red trained with MARL (ML-Agents, MA-POCA) against evolving blue: [MARL.md](MARL.md). Implemented, not trained yet.

Configuration of the original scene (48 m world, before the board):

- Species `red` and `blue`, each eating Grass and the other species; kill chance 0.5.
- Actions: hunt, eat, rest, mate, follow (the board adds hide).
- 6 soldiers at start, floor 3, cap 15, maturity 150. On the board: 80 per army at start, floor 10, cap 160.

## Planned

- Sub-economies (peasants, livestock that the soldiers can use).
- War and peace cycles.
- "A civilization that grew from the river".
- Our own architectural or mathematical patterns on buildings (procedural castles, fractal or spiral brushes).

## Open questions

- Sub-economy design.
- How wars start and stop.
- How the river is drawn (see World).
