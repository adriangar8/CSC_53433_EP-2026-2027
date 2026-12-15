# Checklist

Grading grid (out of 20, teachers' version of 2026-12-01) as a tracker. Status: todo / doing / done.

## General (4)

| Item | Points | Status | Owner | Target | Evidence |
|---|---|---|---|---|---|
| Theme compliance, originality, visual presentation | 4 | doing | Adrian | | Design: `Docs/Kingdoms/DESIGN.md`; medieval board, castles, knights (fae38ac, b9b79cd, Adrian); castle art `Assets/Student/Art/Castle` (owner = author of the board and knights; the team decides the final owner) |

## Terrain creation, labs 1 & 2 (8)

| Item | Points | Status | Owner | Target | Evidence |
|---|---|---|---|---|---|
| Terrain deformation brush, custom + smart | 1 | doing | Prakhar, Adrian | | Prakhar: `AncientRoad` and `CastleWall` brushes in `Assets/StudentLabs/Lab2 - Terrain Brushes/` (0eb7922, moved in 6e37e44; READMEs there). Adrian: `Assets/Student/Kingdoms/KingdomTerrainShaper.cs` + `Assets/Student/Editor/KingdomTerrainShaperEditor.cs`, ridged noise, erosion, levelled squares (d225d98, f76a5a2) |
| Asset placement brush, custom + smart | 1 | todo | | | Nothing of ours yet. `Tools/LearnedVegetation` (5dbe4b9) and `Tools/AITerrain` (10eb0b6) are course upstream code (Aryamaan Jain, merge 75c333b), not ours |
| Asset creation tool, custom + smart | 2 | doing | Adrian, Prakhar, Karl | | Adrian: `Assets/Student/Kingdoms/KingdomCastleBuilder.cs` + `Assets/Student/Editor/KingdomCastleBuilderEditor.cs` (f76a5a2). Prakhar: `CastleWall` fractal wall generator (`Assets/StudentLabs/Lab2 - Terrain Brushes/CastleWall/`, 0eb7922). Karl: mesh sculpt brush, Sweep / volume-kept Dent / Smooth with surface falloff, mirror and base lock (`Assets/Student/Sculpt/`, T-010, 9275b20; `Docs/Kingdoms/img/sculpt-brush.png`) |
| Part of the terrain created with a generative AI tool, plus our creativity | 2 | todo | | | Only the course upstream tool (`Tools/AITerrain`); no use of it on our terrain found |
| An asset created with a generative AI tool, plus our creativity | 2 | doing | Karl | guardian statues at the capitals (T-007) | `Assets/Student/Art/Guardian/README.md`, `Docs/Kingdoms/img/guardians.png`; done once `Tools > Kingdoms > Add Guardians` is saved in `Kingdoms.unity` |

## Character animation, labs 3 & 4 (8 max, not all needed)

| Item | Points | Status | Owner | Target | Evidence |
|---|---|---|---|---|---|
| Agents learning new behaviors with genetic algorithms | 4 | done | Karl | long run 2026-12-15 on the final terrain board (T-009 phase B, 729cb9c), 10 full and 10 no-mutation source runs trained to 100 000 ticks; EVOLUTION.md §7 reworded, waiting for Karl's approval; see EVOLUTION.md | [EVOLUTION.md](EVOLUTION.md) (48 m world): evolved networks' death rate 0.63 (0.56–0.71) of founders in a common garden, 7 of 10 source runs; drifted control 0.94. Board world (192 m, terrain): 0.47 (0.43–0.52) pooled, run level 0.50 (0.40–0.62), 10 of 10 sources below 1; drifted 0.92 (0.80–1.05); tournament score 1.00 against founders at T = 500 from the 10 000-tick army, and the 100 000-tick army beats the 10 000-tick army in 8 of 10 sources (0.81 (0.66–0.96)) |
| Procedural animation of the agents' gait | 2 | todo | | | |
| Agents responding to the surrounding environment | 2 | doing | Adrian, Karl | | Castle hide action and gardens (`Assets/Student/Kingdoms/CastleHideAction.cs`, `KingdomGardens.cs`, fae38ac, Adrian); evolved soldiers and the garden: [EVOLUTION.md](EVOLUTION.md) §5, first meal §6 (Karl); `Assets/Student/Kingdoms/BoardProbe.cs` (14154c0) |
| Agents interacting with other agents | 2 | doing | Adrian, Karl | | Fight, mate, follow, attack animation (`Assets/Student/Soldiers/KnightView.cs`, b9b79cd, Adrian); tournament and contact tournament: [EVOLUTION.md](EVOLUTION.md) §3–4 (Karl); `Assets/Student/Scenes/Kingdoms.unity` |
| Agents changing their environment | 2 | todo | | | |

## Defense

Dec 16, morning, 20 min (10 min talk, 5–10 min questions). A video of the tools and the environment is recommended.
The Unity project must be ready to run live.

## Project infrastructure

| Item | Status | Owner | Target | Evidence |
|---|---|---|---|---|
| Model servers guide | doing | Karl | | `Tools/EvoSimServers/README.md` (237ccf6) |
| Team docs | doing | Karl | | `Docs/Kingdoms/` (8e17755) |
| Unity MCP | done | Karl | | `Docs/Kingdoms/UNITY-MCP.md` |
| Scene builder for Kingdoms | doing | Adrian, Karl | | `Assets/Student/Editor/KingdomsBoardScene.cs`, `KingdomsMarlScene.cs` (fae38ac, a82e697, Adrian); `KingdomsNeuralScene.cs`, `KingdomsGardenScene.cs`, `KingdomsTournamentScene.cs` (4478278, 0e37a9a, d4bc2b0, Karl) |
| MARL (ML-Agents trainer) | doing | Adrian | | `Tools/MARL/README.md`, `Docs/Kingdoms/MARL.md`, `Assets/Student/MARL/` (a82e697, 9d3eeaa) |
