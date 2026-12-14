# Animals and creatures: sources

Collected 2026-11-30 / 12-01. 29 FBX, 2 PNG, 2 original licence files, about 70 MB. All CC0 1.0.
Deer, Stag, Wolf, Fox, Cow, Horse, Donkey (QuaterniusUltimateAnimals) and Eagle (QuaterniusAnimalPack2) are used in
the Kingdoms scene (`Assets/Student/Animals/`), with brightened copies of their materials in
`Assets/Student/Animals/Materials/`; the original files are unchanged. The eagle model faces backwards and is turned
180 degrees. The other files have not been used.

## Licence check

Quaternius now has two licences. https://quaternius.com/license.html shows the "Quaternius Asset
License" (QAL v1.0, last updated 8/28/2026), which forbids redistributing raw assets. The FAQ says each
kit is CC0 or QAL, as listed on its pack page. **Only items with CC0 evidence of their own are included.**
Check the licence again before adding any further Quaternius file.

## Packs

| Folder | Pack / author | Download source | CC0 evidence (checked on the page or file) | Copied |
|---|---|---|---|---|
| QuaterniusUltimateAnimals | Ultimate Animated Animal Pack, Quaternius | poly.pizza per-model zips: https://poly.pizza/m/ + T6Cs7tmMHJ (Deer), tQdzbZ1Cmw (Stag), P1gU3Qkr9r (Wolf), Bc97C66HKi (Fox), 26zM1outCr (Cow), a8PIIYwF7r (Bull), qvTrSG9pZF (Horse), qmX6nhnvp7 (Donkey), wcWiuEqwzq (Husky) | Pack page https://quaternius.com/packs/ultimateanimatedanimals.html licence field "CC0"; each model page says "CC0 1.0" | 9 FBX |
| QuaterniusFarmAnimals | Farm Animal Pack, Quaternius | https://opengameart.org/content/lowpoly-animated-farm-animal-pack (FBX byte-identical to https://quaternius.itch.io/lowpoly-animated-animals) | License.txt in the zip (copied); https://quaternius.com/packs/farmanimal.html "CC0"; itch asset licence CC0 1.0 | 3 FBX, License.txt |
| QuaterniusCubeAnimals | Voxel-style animals, Quaternius (look like Cube World Kit; pack membership not confirmed) | poly.pizza per-model zips: u35l6uP5vj (Pig), rgJXF570ZK (Sheep), qKICY6xla2 (Cat), Z3RCoCYss4 (Chicken), LH96IMq0rE (Chick) | Each model page says "CC0 1.0"; https://quaternius.com/packs/cubeworldkit.html "CC0" | 5 FBX, Atlas.png (extracted from the FBX files; identical in all five) |
| QuaterniusEasyEnemies | Easy Enemy Pack (Jan 2019), Quaternius | https://quaternius.itch.io/animated-easy-enemies | itch page text "CC0 license"; https://quaternius.com/packs/easyenemy.html "CC0" | 4 FBX |
| QuaterniusMonsters | Animated Monster Pack, Quaternius | https://quaternius.itch.io/lowpoly-animated-monsters | itch page "CC0 License"; https://quaternius.com/packs/animatedmonster.html "CC0" | 2 FBX |
| QuaterniusFish | Animated Fish Pack, Quaternius | https://quaternius.itch.io/lowpoly-animated-fish | itch page "CC0 License"; https://quaternius.com/packs/animatedfish.html "CC0" | 3 FBX |
| QuaterniusAnimalPack2 | Animal Pack Vol.2 (2017), Quaternius | https://opengameart.org/content/animated-animales-low-poly | OpenGameArt licence field "CC0", posted by user "quaternius" (no quaternius.com pack page checked) | 1 FBX |
| KenneyCubePets | Cube Pets 1.0, Kenney | https://opengameart.org/content/cube-pets | License.txt in the zip (copied): CC0; OpenGameArt licence field "CC0" | 2 FBX, colormap.png, License.txt |

Why these: Quaternius matches the Knight model, and the Ultimate pack has the fullest animation sets.
The farm pack matches in style but its pig and sheep barely animate, so the blockier cube versions are
included as complete alternatives. Kenney is used only for rabbit and boar, where no suitable Quaternius
or other low-poly CC0 FBX was found.

## Species and clips

Clip names are the AnimationStack names read from the copied FBX files. Idle/walk gaps are noted too.

### Clip sets

- **U-hoof** (Deer, Stag, Cow, Bull, Horse, Donkey): `Idle, Idle_2, Idle_Headlow, Walk, Gallop, Gallop_Jump, Jump_toIdle, Eating, Attack_Headbutt, Attack_Kick, Death, Idle_HitReact_Left, Idle_HitReact_Right`
- **U-paw** (Wolf, Fox, Husky): `Idle, Idle_2, Idle_2_HeadLow, Walk, Gallop, Gallop_Jump, Jump_ToIdle, Eating, Attack, Death, Idle_HitReact_Left, Idle_HitReact_Right`
- Both U sets appear twice in each file: plain, and prefixed `AnimalArmature|`. `Bull` and `Cow` lack the prefixed `Idle_HitReact_Right`. Some twins differ in length (e.g. Cow/Bull `Gallop_Jump`, Donkey `Death`), so pick one set.
- **Cube4** (cube Pig, Sheep, Cat): `Idle, Idle_Eating, Walk, Run, Jump_Start, Jump_Loop, Headbutt, Death`, each prefixed `AnimalArmature|AnimalArmature|AnimalArmature|`
- **CubeBird** (Chicken, Chick): `Idle, Idle_Peck, Run, Attack, Death`, same triple prefix

### Table ("Lacks" covers sleep / eat / run / attack / death)

| Species | File | Role | Clips | Lacks |
|---|---|---|---|---|
| Deer | QuaterniusUltimateAnimals/Deer.fbx | prey | U-hoof | sleep |
| Stag | QuaterniusUltimateAnimals/Stag.fbx | prey | U-hoof | sleep |
| Wolf | QuaterniusUltimateAnimals/Wolf.fbx | predator | U-paw | sleep |
| Fox | QuaterniusUltimateAnimals/Fox.fbx | predator | U-paw | sleep |
| Cow | QuaterniusUltimateAnimals/Cow.fbx | livestock | U-hoof | sleep |
| Bull | QuaterniusUltimateAnimals/Bull.fbx | livestock | U-hoof | sleep |
| Horse | QuaterniusUltimateAnimals/Horse.fbx | livestock | U-hoof | sleep |
| Donkey | QuaterniusUltimateAnimals/Donkey.fbx | livestock | U-hoof | sleep |
| Dog (husky) | QuaterniusUltimateAnimals/Husky.fbx | livestock (town) | U-paw | sleep |
| Pig (cube) | QuaterniusCubeAnimals/Pig.fbx | livestock | Cube4 | sleep |
| Sheep (cube) | QuaterniusCubeAnimals/Sheep.fbx | livestock | Cube4 | sleep |
| Cat (cube) | QuaterniusCubeAnimals/Cat.fbx | livestock (town) | Cube4 | sleep |
| Chicken | QuaterniusCubeAnimals/Chicken.fbx | livestock | CubeBird | sleep (also no walk, jump) |
| Chick (juvenile) | QuaterniusCubeAnimals/Chick.fbx | livestock | CubeBird | sleep (also no walk, jump) |
| Pig (matching style) | QuaterniusFarmAnimals/Pig.fbx | livestock | `Armature\|Idle, Armature\|Jump` | sleep, eat, run, attack, death (also walk) |
| Sheep (matching style) | QuaterniusFarmAnimals/Sheep.fbx | livestock | `Armature\|Idle, Armature\|Jump` | sleep, eat, run, attack, death (also walk) |
| Pug | QuaterniusFarmAnimals/Pug.fbx | livestock (town) | `Armature\|Idle, Armature\|Jump` | sleep, eat, run, attack, death (also walk) |
| Rabbit | KenneyCubePets/animal-bunny.fbx | prey | `static, walk, run` | sleep, eat, attack, death (`static` does not move) |
| Wild boar | KenneyCubePets/animal-hog.fbx | prey | `static, walk, run` | sleep, eat, attack, death (`static` does not move) |
| Rat | QuaterniusEasyEnemies/Rat.fbx | prey | `Armature\|` + `Rat_Idle, Rat_Walk, Rat_Run, Rat_Jump, Rat_Attack, Rat_Death` | sleep, eat |
| Frog | QuaterniusEasyEnemies/Frog.fbx | prey | `Armature\|` + `Frog_Idle, Frog_Jump, Frog_Attack, Frog_Death` | sleep, eat, run (also walk) |
| Snake | QuaterniusEasyEnemies/Snake.fbx | predator | `SnakeArmature\|` + `Snake_Idle, Snake_Walk, Snake_Jump, Snake_Attack` | sleep, eat, run, death |
| Giant spider | QuaterniusEasyEnemies/Spider.fbx | predator (fantasy) | `HumanArmature\|` + `Spider_Idle, Spider_Walk, Spider_Jump, Spider_Attack, Spider_Death` | sleep, eat, run |
| Dragon | QuaterniusMonsters/Dragon.fbx | predator (fantasy) | `DragonArmature\|` + `Dragon_Flying, Dragon_Attack, Dragon_Attack2, Dragon_Hit, Dragon_Death` | sleep, eat, run (also idle, walk) |
| Bat | QuaterniusMonsters/Bat.fbx | predator | `BatArmature\|` + `Bat_Flying, Bat_Attack, Bat_Attack2, Bat_Hit, Bat_Death` | sleep, eat, run (also idle, walk) |
| Eagle | QuaterniusAnimalPack2/Eagle.fbx | predator | `EagleArmature\|Flying, EagleArmature\|Idle` (`Eagle\|Idle` is empty) | sleep, eat, run, attack, death |
| Fish (3 kinds) | QuaterniusFish/Fish1.fbx, Fish2.fbx, Fish3.fbx | prey | `Armature\|Swim` | sleep, eat, run, attack, death |

## Integration notes

- **No file has a sleep or lie-down clip.** Holding the last frame of `Death` is a possible stand-in.
- **Juveniles:** only the chick. Scale adults for other young.
- **Colour:** most Quaternius FBX files use flat material colours with no texture. The stored values are low (Wolf main 0.18/0.19/0.17), as if linear, and the project is in Gamma space, so they may import darker than the previews. The Knight's materials have similar values. Not checked in Unity.
- **Textures:** cube animals use `Atlas.png`; Kenney models use `Textures/colormap.png` (keep that relative path).
- **Rigs:** all Quaternius files are skinned. The Kenney files have no bones (parts are animated as transforms).
- **Scale:** relative size between packs is unverified; expect to set a scale per species.
- Several packs have files with the same name (Pig.fbx, Sheep.fbx), so reference them by folder.
