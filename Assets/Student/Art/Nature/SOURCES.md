# Nature assets: sources and licences

Everything in this folder is CC0 1.0. Checked 2026-11-30 / 2026-12-01.
No accounts, logins or payments were used. See `../Farm/SOURCES.md` for the note on the newer Quaternius Asset
License: only Quaternius kits whose own page says CC0 were copied.

## Why these packs

Quaternius Ultimate Nature Pack is flat-coloured low-poly in the same style as the project's Quaternius Knight.
The newer Quaternius "Ultimate Stylized Nature" and "Stylized Nature MegaKit" use textured foliage, so they were
not used. Kenney and KayKit are only used for pieces Quaternius lacks here. Better cliffs are in
`../LocalOnly/BrokenVectorCliffs/` (committed for the course project only). The earlier script-generated reeds were removed.

## QuaterniusUltimateNature/ (56 FBX + License.txt)

- Name / author: Ultimate Nature Pack (150 models), Quaternius
- Page: https://quaternius.com/packs/ultimatenature.html
- Downloaded from: https://quaternius.itch.io/150-lowpoly-nature-models ($0 download,
  "Ultimate Nature Pack by Quaternius.zip")
- Licence evidence: pack page "License: CC0" linking creativecommons.org/publicdomain/zero/1.0; itch.io
  "Asset license: Creative Commons Zero v1.0 Universal"; License.txt in the zip says "CC0 1.0 Universal" (copied here).
- Copied: CommonTree, BirchTree, PineTree, Willow (1-5 each); 4 dead trees; Rock and Rock_Moss (1-7);
  TreeStump(_Moss); WoodLog(_Moss); Bush_1/2; BushBerries_1/2; Grass, Grass_2, Grass_Short; Flowers; Lilypad;
  Plant_1-5. Left out snow, autumn, cactus and palm variants.
- Textures: none (flat material colours).
- Triangles: live trees 1,044 to 2,952; bushes 270 to 900; grass 192; rocks 70 to 128; stumps and logs 230 to 610.
  For Terrain trees, PineTree_5, CommonTree_4, Willow_3 are the cheaper ones; hundreds of trees will need
  distance culling or fewer instances.
- Scale (import units): trees 2.5 to 5.0 tall, bushes about 1.2, rocks under 1.3, grass 0.4 to 1.2.
  Against a 1.8 m person scale trees about 1.5x to 2x; scale rocks up (3x to 8x) for boulders.
- Terrain trees: each FBX has several materials and a root node with scale 100. If the Terrain tree painter
  ignores that scale or rotation, make a prefab with a baked mesh.

## QuaterniusCrops/ (11 FBX)

- Mushroom_1-4, Mushroom_Crop, Mushroom_Harvested, Flower_1-4, Flowers_Crop from the Ultimate Crops Pack,
  Quaternius. Page https://quaternius.com/packs/ultimatecrops.html (details panel "License: CC0");
  download https://opengameart.org/content/lowpoly-crops-pack ("License(s): CC0"). No licence file in the zip.
- No textures. Mushrooms 0.12 to 0.40 tall, flowers up to 0.82.

## KenneyNatureKit/ (11 FBX + License.txt)

- Nature Kit 2.1, Kenney, https://kenney.nl/assets/nature-kit. License.txt in the zip: "Creative Commons Zero, CC0".
- Copied: cliff_* (stone variants, 12 to 112 tris), lily_large, lily_small.
- No textures (material colours). The stone is pale blue with teal tops and does not match the grey Quaternius
  rocks: retint the materials (e.g. to the Rock colour, or use the Rock ground texture).
- Scale: cliff blocks are about 1 unit; scale 4x to 8x.

## KayKitMedievalHexagon/ (cattails and lilies, 5 OBJ + MTL + atlas + License.txt)

- KayKit Medieval Hexagon Pack 1.0, Kay Lousberg,
  https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0
- License.txt in the repository: "Creative Commons Zero, CC0" (copied here). Credit optional.
- waterplant_B and waterplant_C are cattails (162 / 338 tris), waterplant_A is a broad-leaf water plant (66 tris),
  waterlily_A/B (68 tris). For thin reeds use QuaterniusUltimateNature/Grass_2.fbx.
- Textures: shared atlas hexagons_medieval.png.
- Scale: miniature (cattails 0.25 tall). About 5x to 6x.

## Colour space note (not tested in Unity)

Quaternius material colours are dark, linear-looking values, like the project's Knight FBX. The
project is in Gamma colour space (m_ActiveColorSpace: 0), so they will likely import darker than the pack previews.
If so, apply `color.gamma` to those materials. Kenney colours and the KayKit texture do not need this.
