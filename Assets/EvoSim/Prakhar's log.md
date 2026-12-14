# Prakhar's log

## 2026-12-14: butterflies (for the video)

- `KingdomButterflies` + `KingdomButterfly.shader`: swallowtails and tigers, about 60% at the water (some sit on the
  water plants), the rest circling trees. Scenery only. Tools > Kingdoms > Add Butterflies.
- Models: `Assets/Student/Art/Butterflies/` (CC-BY, **the video must credit sirkitree and Poly by Google**).
- Status: scripts compile outside Unity. **Not tried in Unity** (shader included). Not committed.
- Next: add them, save, press Play, check size, numbers and that they sit on the plants. Without water plants on the
  terrain they stay at the water's edge and never sit.

## 2026-12-14: clouds

- `KingdomClouds` + `KingdomCloud.shader`: translucent cloud banks at 165 m, no shadows, faint from above.
  Tools > Kingdoms > Add Clouds.
- Next: the object saved in `Kingdoms.unity` has the earlier settings (70 small clouds, fully opaque). Delete it, add it
  again, save, and check the view from above and below.
- Method and reasons: `work_timeline.md`, Prakhar's section.

## 2026-12-14: vegetation brush for the plain terrain (water, roads, rock)

- `PlainVegetationBrush` + `PlainVegetationModel`: model trained on two lowland forests (Fontainebleau, Bialowieza);
  the first brush is unchanged. One or two kinds of tree by terrain size.
- Hand-written rules: cattail and loosestrife within 4 m of the `Water` paint; nothing within 2.5 m of road paint
  (`Paving`, `Cobble`); after planting, removed again from `Rock` and `Stone` paint.
- Density is learned moderately well (error 0.178, guessing 0.216); the kind of tree barely better than guessing.
- Status: compiles, C# and Python models agree. **Not tried in Unity.** Not committed.
- Next: Tools > Kingdoms > Use Plain Vegetation Brush, then Tree Brush beside a pond; then Plant Learned Trees. Check
  water plants, roads, rock, density. Save.
- Details: [vegetation_brush.md](vegetation_brush.md), section 7.

## 2026-12-14: Animal movement rebuilt (flicker near farms and trees)

**Problem.** Animals flickered beside farms and trees. The builder's obstacle list had gardens and castles only, and animals steered straight at their goal, so behind an obstacle they swung left and right.

**Changes** (`Assets/Student/Animals`):
- Three levels as in the crowd lecture: path planning (`AnimalNavigation` + `GridPath`, A* on a 1.5 m grid read from the scene in Play mode, every 30 s), path following, local avoidance (`AnimalSteering`).
- Movement: walks where its head points, turns and speeds up gradually, walk and gallop by speed, slower uphill, tires when running. Eagles bank and glide.
- Behaviour: grazing as the main rest, young stay near an adult, fleeing picks a reachable spot and keeps it, predators stalk then sprint, a pack shares its kill and then digests, starving takes minutes.
- Fleeing still avoids slopes, except for an animal that would otherwise be boxed in.

**Checked** outside Unity, running the real scripts on the saved terrain and herds with a stand-in engine (trees made up): left-right swings 2.4 to 4.5 a minute per animal before tuning, 0.4 to 1.0 after. Horses near soldiers still swing the most.

**Wolves.** A hungry wolf leaves its pack to hunt alone and comes back after eating. The builder tightens its spacing rules when an animal would otherwise be left out (blue had no room for its wolf pack).

**Open.** Not yet judged by eye in Unity. The saved `Kingdoms.unity` has no wolves and no mainland deer: run Tools > Kingdoms > Animals > Add Missing Herds and save. The team documents (`work_timeline.md`, `Docs/Kingdoms/DESIGN.md`) now describe the animals.

## 2026-12-14: flickering near soldiers

- Cause (from code and a simplified simulation): 12 m flee distance with 160+ soldiers kept animals fleeing; the
  escape direction followed whichever soldier was nearest. Slopes and obstacles were not the cause.
- Fix: flee starts at 6 m and stops at 9 m, escape direction held 1 s, a cornered animal stands 1 s.
- Simulation: flights started fell to a third or less with moving soldiers; sharp turns halved with still soldiers but
  did not change with moving ones. Not watched in Unity.

## 2026-12-14: further out, bites, soldiers, jitter

- Outskirts strip is now 22 m (up to 34 m). Wolves are faster (walk 1.8, run 6.5 m/s).
- A wolf no longer kills on touch: it bites once a second (30 health), and a bitten animal runs at half speed for 3 s.
- Animals on foot flee a soldier within 12 m and are pushed out so that none is closer than 3 m plus its size.
- Jitter: walk/idle flicker fixed, velocity eased, a blocked animal waits 1.5 s, overlapping animals ease apart.
- Status: compiles, not watched in Unity. **Rebuild All Herds**, save, Play.

## 2026-12-14: animals on the outskirts, eagle facing

- Animals live in a strip along the map edge (30 m, up to 45 m when full), at least 20 m from castles, and stop 4 m
  short of steep ground at the foot of the mountains. One deer herd per kingdom stays in the mainland.
- Eagles flew backwards: their model is now turned 180 degrees (`modelTurn` in the catalog).
- Status: compiles, not watched in Unity. **Rebuild All Herds**, save, Play. Soldiers can still walk into the strip.

## 2026-12-14: herd movement (H1) and eagle flocking (E1)

Chosen from the crowd simulation lecture.

- `AnimalSteering.cs` (new): **H1, velocity-based groups** for animals on foot. Ten times a second each samples
  velocities and takes the cheapest: close to the preferred one, no collision soon, near its 3 nearest herd mates.
  Blocked ground, river and flee slope are not allowed. **E1, Reynolds flocking** for eagles: separation, alignment,
  weak cohesion, wandering, 18-40 m high, turns back before the map edge.
- A herd now shares a goal: walks there together, rests, picks the next. A predator after one alarms the herd.
- 30 eagles spread over the map; they feed on the wing and do not breed.
- Status: compiles. Not yet watched in Unity. Run **Rebuild All Herds**, save, press Play.

## 2026-12-13: river, learned trees, small animals and the river

### Goal
A river between the two kingdoms, and a brush with our own trained model that decides where trees go and which kind.

### What was built
| File | What it does |
|---|---|
| `Assets/Student/Kingdoms/KingdomRiver.cs` | Shallow, wadeable river along the border (Tools > Kingdoms > Build Border River) |
| `Assets/Student/Animals/AnimalHerds.cs`, `KingdomAnimal.cs` | Animals under 0.6 of a soldier's height (fox, wolf) do not cross the river |
| `Tools/LearnedVegetation/make_dataset_forestpaths.py` | Dataset from two European valleys (ForestPaths tree genus map) |
| `Assets/02 - Scripts/06 - Learned Vegetation/VegetationModel.cs` | Retrained neural net: tree density and pine / conifer / broadleaf |
| `.../MultiTreeBrush.cs` | Brush; menu: Plant Learned Trees, Tree Brush, Remove Learned Trees |
| `Assets/02 - Scripts/CustomTerrain.cs` | `LoadData()` so the brush runs in Edit mode |

Dataset, training, results, brush and limits: [vegetation_brush.md](vegetation_brush.md).

### Decisions
- Training must stay under 30 minutes (it takes under a minute).
- Willows along the water are a hand-written rule; density and tree type are learned. Say so at the defense (16 Dec).

### Status
- Plant Learned Trees placed 796 trees; Remove Learned Trees removed all 796.
- Tree Brush (Scene view painting): compiles, not tried yet.
- The saved `Kingdoms.unity` has no river object: build it again, then save.
- Fox and wolf stopping at the river: not checked in Play mode.
- Nothing is committed. Branch `prakhar`, last commit f9a4756.
- The previous (Canadian) model is in `Tools/LearnedVegetation/VegetationModel_lake_louise.cs.bak`.

### Next
- [ ] Try the Tree Brush on the riverbank and on a hill; tune spacing if too dense or sparse.
- [ ] Build the river, repaint the terrain last (terrain edits can move the farms), save.
- [ ] Screenshot for the report, then update the "not verified in Unity" line in `vegetation_brush.md`.
- [ ] Commit.

## 2026-12-12: animals in Kingdoms

### Goal
Put animals on the original Kingdoms terrain (`Assets/Student/Scenes/Kingdoms.unity`), in herds and alone, with
traits we can edit later.

### Decisions
- A builder script run after the terrain is shaped, not a hand-painted brush.
- The animals are their own small system, separate from EvoSim: no brain server, no effect on the soldiers.
  Soldiers and animals ignore each other.

### What was built
| File | What it does |
|---|---|
| `Assets/Student/Animals/AnimalTraits.cs` | Life, abilities (dash, fly), actions (roam, eat, run, hunt, breed), mutation |
| `Assets/Student/Animals/AnimalCatalog.cs` | Species defaults and placement rules |
| `Assets/Student/Animals/AnimalHerds.cs` | List of living animals, walkable ground, births |
| `Assets/Student/Animals/KingdomAnimal.cs` | One animal's life, behaviour, movement and animation |
| `Assets/Student/Editor/KingdomAnimalBuilder.cs` | Places the animals |
| `Assets/Student/Editor/KingdomAnimalEditor.cs` | Shows live state (doing, age, health, hunger) in the Inspector |
| `Assets/Student/Editor/KingdomAnimalPreview.cs` | Deer and bull running round a knight in the Scene view |

### Species
Cow, horse, donkey (farm); deer, stag, wolf, fox, eagle (wild). Per kingdom: one herd of 3-4 and two lone animals of
each (one lone eagle). Sizes are a share of the soldier's height.

### How they behave
- Priorities: run from a predator, then hunt or eat when hungry, then breed, otherwise idle or roam near home.
- Movement is basic steering on the terrain, without physics or pathfinding.
- Legs use the models' own animation clips. No inverse kinematics.
- Fleeing animals do not run onto ground steeper than 8 degrees (walking: 20 degrees).

### How to use it
Menu **Tools > Kingdoms > Animals**:
- **Add Missing Herds**: keeps hand edits.
- **Rebuild All Herds**: removes all animals and places them again.
- **Apply Species Settings To Placed Animals**: skips animals with Custom Traits ticked.
- **Remove All**
- **Preview Deer And Bull Running**: choose again to stop.

The settings file `Assets/Student/Animals/AnimalCatalog.asset` is created on the first run. Save the scene to keep
the animals.

### Status
- The scripts compile. Behaviour, sizes, the slope limit and the preview have not been checked in Unity yet.
- A first run placed 58 animals, with the old, too small sizes. That scene was not saved.

### Next
- [ ] Rebuild All Herds, check sizes next to a soldier, save the scene.
- [ ] Watch a Play run and tune hunger, breeding and the flee slope limit.
- [ ] Possible: match clip speed to walking speed (less foot sliding); slope limit for chasing wolves too.

## 2026-12-14 — Took Adrian's final Kingdoms; ours is now Kingdoms_copy

- `Kingdoms.unity` is Adrian's scene from master (0ecc324), with the code, prefabs and terrain it needs.
- Our scene (animals, castles) is `Kingdoms_copy.unity`; its terrain is `Assets/Student/Terrain/Kingdoms_copy/`.
  The old `Kingdoms.copy.unity` was deleted.
- In Kingdoms_copy, Castle Max Slope and Garden Max Slope are 90, so the new slope filter does not move the squares.
- Castle Raise was re-added to Adrian's terrain shaper (default 0; Kingdoms_copy keeps 2).
- Do not press Shape Terrain in Kingdoms_copy: the new shaper reshapes the land and chooses a new layout.
- Compiles outside Unity; neither scene has been opened or played in Unity since. Nothing committed.
- Backup from before the change: `D:\Github\MedievalTimes_backup_2026-12-14\`.

### Later the same day: farms and animals on Adrian's terrain
- `Kingdoms.unity` now has the crop view (timed regrowth) and 86 animals, saved.
- Wolves only fit with predator spacing 35-40 m and castle distance 21-24 m (catalog left at 50 and 30).
  **Rebuild All Herds** would drop most or all wolves again.
- Play mode (batch, 25 s): crops draw and animals move. The simulation stops at tick 0 without the brain server
  on `localhost:8000`; the untouched master scene does the same, as does a terrain "Detail index out of bounds" error
  from `CustomTerrain.saveDetails`.

### Castles and crop preview on Adrian's terrain
- **Tools > Kingdoms > Build Capital Castles** was run on `Kingdoms.unity` (saved): red fortress in the lower-left
  corner, a larger blue walled town in the upper right, a gate where each road arrives. Its meshes and materials are
  in `Scenery/Generated/KingdomsCastles_Kingdoms/` (`Kingdoms_copy` keeps `KingdomsCastles/`).
- Walls are scenery: soldiers walk through them.
- Crops now also show in Edit mode: `Run views` > Kingdom Crop View > **Show In Edit Mode**. Not saved with the scene.
- Checked in a temporary copy of the project: renders, Play mode (one set of crops, no new errors), 10 crop tests pass.
- Later removed the castles from `Kingdoms.unity` again (user's request); Draw Capitals is back on. `Kingdoms_copy`
  still has its own.

## 2026-12-14 (evening) — Took Adrian's b09be8c (knight slope walking, sun shadows)

- Copied KnightFeet, KnightView, both soldier prefabs and KingdomRoadBrush from master; no merge, nothing committed.
- `Kingdoms.unity`: only sun shadows, terrain pixel error 1 and the leftover on-screen text changed.
- Unity compiled it and reopened the scene. Not yet watched in Play (check walking and frame rate).
