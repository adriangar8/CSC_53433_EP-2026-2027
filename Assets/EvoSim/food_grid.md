# How the food grid works (Kingdoms)

## The idea
The ground is divided into square cells (2 m in `Kingdoms.unity`). The simulation stores one yes/no value per cell: **has food** or not. The crop models are only a picture of those values. A plant holds no food and soldiers never touch the model.

## Who does what
| Part | File | Job |
|---|---|---|
| `FoodGrid` | `Assets/EvoSim/Runtime/Environment/FoodGrid.cs` | Stores the cells, finds the nearest food, removes food that is eaten |
| `KingdomGardens` | `Assets/Student/Kingdoms/KingdomGardens.cs` | A `FoodGrid` that has food only inside the board's gardens, and decides when it grows back |
| `KingdomBoard` | `Assets/Student/Kingdoms/KingdomBoard.cs` | Decides where the gardens are |
| `KingdomCropView` | `Assets/Student/Kingdoms/KingdomCropView.cs` | Draws one plant per garden cell. It only reads the simulation |

## Eating
1. A soldier senses the nearest cell that has food and walks to it.
2. When it eats, `FoodGrid.Consume` marks the cell empty and the soldier gains energy.
3. Any soldier may eat in any garden, so raiding the enemy's farms is possible.

## Growing back
`KingdomGardens` has two rules. The `Cycles` list on the component picks which one is used.

**Random (list empty, the default).** Each tick, every empty garden cell has a small chance (`gardenRegrowP`, 0.06) of getting food again. Cells come back one by one. At the start, about half of the cells have food.

**Timed (list filled).** Farms start full. Each farm has a repeating timer. When it fires, all the eaten cells of that farm start growing together. They can be eaten only once fully grown. A cell eaten while its farm is growing waits for the next timer.

| Crop | Timer | Sprout to ripe |
|---|---|---|
| Carrot | 75 ticks (15 s) | 25 ticks (5 s) |
| Berry bush | 80 ticks (16 s) | 30 ticks (6 s) |
| Pumpkin | 90 ticks (18 s) | 40 ticks (8 s) |
| Apple | 100 ticks (20 s) | 50 ticks (10 s) |

The simulation counts in ticks. The seconds are for the watching speed of 5 ticks per second.

In timed mode a cell is in one of three states:

| State | Has food | Growth started |
|---|---|---|
| Ripe | yes | none |
| Eaten, waiting | no | none |
| Growing | no | the tick it began |

## What you see
| Cell | Plant |
|---|---|
| Has food | Ripe (stage 4) |
| Eaten, waiting | Harvested model: fruit gone. A carrot sinks into the soil |
| Growing | Stages 1 to 4, a quarter of the growth time each |

Each garden grows one crop. Each kingdom's gardens take the crops in turn: carrot, pumpkin, apple, berry bush.

## Turning it on
1. Open `Assets/Student/Scenes/Kingdoms.unity`.
2. Run **Tools > Kingdoms > Add Crop View**. It adds the crop view and fills the timed list.
3. Save the scene and press Play.

The plants appear only in Play mode.

## Good to know
- Timed regrowth changes how much food soldiers get, so results are not directly comparable with random regrowth.
- The brown soil is painted on the terrain separately. After editing terrain heights, press **Paint terrain** again. The plants follow the gardens by themselves.
- Tests: `Assets/Student/Tests/KingdomCropViewTests.cs` and `KingdomTimedRegrowthTests.cs`.
