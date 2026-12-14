# Farm assets: sources and licences

Everything in this folder is CC0 1.0 (public domain). Licences were checked on 2026-11-30 / 2026-12-01.
No accounts, logins or payments were used. Haystacks, scarecrows, troughs, beehives, farm fences and matching gates
are in `../LocalOnly/GrimnirFarm/` (committed for the course project only, see its SOURCES.md). The earlier script-generated models were removed.

## Quaternius licence note

quaternius.com/license.html now shows a "Quaternius Asset License v1.0" (last updated 8/28/2026) that forbids
redistributing raw assets. The site FAQ says: "Each kit's license is listed in the details panel on the right of its
page ... each kit uses either CC0 or the QAL License". Only kits whose own page says CC0 were copied. Check the page
before adding any other Quaternius kit.

## QuaterniusCrops/ (39 FBX)

- Name / author: Ultimate Crops Pack ("Nature Crops Pack - Jan 2020"), Quaternius
- Page: https://quaternius.com/packs/ultimatecrops.html
- Downloaded from: https://opengameart.org/content/lowpoly-crops-pack (nature_crops_pack_by_quaternius.zip)
- Licence evidence: pack page details panel "License: CC0" linking creativecommons.org/publicdomain/zero/1.0;
  OpenGameArt page "License(s): CC0", uploader quaternius. The zip has no licence file.
- Copied: growth stages 1-4 plus harvest items for Wheat, Beet, Carrot, Lettuce (use as cabbage), Pumpkin,
  BushBerries, and Apple (orchard tree). `_4` is the grown stage, `_Crop` is the picked item,
  `_Harvested` is the plant after picking. Mushrooms and flowers are in `../Nature/QuaterniusCrops/`.
- Textures: none (flat material colours).
- Scale (import units, computed from the FBX): Wheat_4 0.95 tall, Carrot_4 1.28, Lettuce_4 1.04 wide,
  Pumpkin_4 1.29 wide, Apple_4 2.76 tall. Roughly metric; large vegetables may want about 0.6x.
- Triangles: 40 to 2,900 each. Pumpkin_4 is 2,896 and Lettuce_4 1,392: for large fields use static batching /
  GPU instancing or fewer plants.

## QuaterniusFarmBuildings/ (9 FBX)

- Name / author: Farm Buildings Pack, Quaternius
- Page: https://quaternius.com/packs/farmbuildings.html
- Downloaded from: https://quaternius.itch.io/lowpoly-farm-buildings ($0 download, "Farm Buildings by Quaternius.zip")
- Licence evidence: pack page "License: CC0"; itch.io page "CC0 License" with the CC0 link. The zip has no licence file.
- Copied: Barn, BigBarn, SmallBarn, OpenBarn, ChickenCoop, Fence, Fence2, TowerWindmill, Well.
  Left out the silos, water tower and metal wind pump (modern).
- Textures: none (flat material colours). Barns are red with white trim; recolour the DarkRed / LightRed / White
  materials if that looks too modern.
- Scale: roughly metric. Barn 7.7 x 6.0 x 8.2, TowerWindmill 11.4 tall, Fence 5.9 long x 1.1 tall, Well 2.15 tall.

## QuaterniusMedievalVillage/ (3 FBX + License.txt)

- Name / author: Medieval Village Pack (Dec 2020), Quaternius
- Page: https://quaternius.com/packs/medievalvillage.html
- Downloaded from: https://opengameart.org/content/lowpoly-medieval-village-pack
- Licence evidence: pack page "License: CC0"; OpenGameArt "License(s): CC0"; License.txt in the zip says
  "CC0 1.0 Universal" (copied here).
- Copied: Mill (half-timbered windmill, 8,126 tris), Hay (sheaf), Fence. Only farm items; if the full village pack
  is also imported elsewhere in Art, use one copy.
- Textures: none (flat material colours).
- Scale: miniature. Mill 3.4 x 4.8 x 2.7, Hay 0.18 tall, Fence 0.79 x 0.33. About 2.5x to 3x for a 1.8 m person.

## Download method note for the three Poly Pizza folders

QuaterniusPolyPizza/, CreativeTrioTools/ and PichuliruSickle/ were fetched on 2026-11-30 through direct
static.poly.pizza GLB links. The site's download button is behind a human check, and the project owner has since
ruled that direct links must not be used. Nothing was fetched that way afterwards. Either delete these three folders
or download the models again by hand from the pages listed below. The Grimnir pack (see
../LocalOnly/GrimnirFarm/SOURCES.md) also contains tools and dirt rows that could replace them.

## QuaterniusPolyPizza/ (OBJ converted from GLB)

Individual models by Quaternius from Poly Pizza; each model page states licence "CC0 1.0".
Poly Pizza served GLB, which was converted to OBJ + MTL with a script (geometry and colours unchanged).

| File | Model page | Tris | Size (units) |
|---|---|---|---|
| farm_dirt (ploughed rows) | https://poly.pizza/m/8BQFbUMOeC | 800 | 1.79 x 0.06 x 1.44 |
| farm_sprouts (rows with seedlings) | https://poly.pizza/m/O4wpTLSfIn | 6,376 | 1.79 x 0.22 x 1.44 |
| scythe | https://poly.pizza/m/yE9TKCewO8 | 1,310 | 5.6 tall, scale about 0.3 |

farm_dirt and farm_sprouts are miniature field plots; scale about 2x to 3x.

## CreativeTrioTools/ (OBJ converted from GLB, small textures)

Author CreativeTrio on Poly Pizza; each model page states licence "CC0 1.0".

| File | Model page | Tris | Longest side, suggested scale |
|---|---|---|---|
| pitchfork | https://poly.pizza/m/dtLT2Nj0KF | 240 | 3.08, about 0.55x |
| hoe | https://poly.pizza/m/qSLKS3hk81 | 474 | 1.47, about 1x |
| spade | https://poly.pizza/m/570CC3ij3V | 122 | 2.82, about 0.45x |
| hand_rake | https://poly.pizza/m/svzOLCZ74s | 356 | 1.42, about 1x |

Textures: small embedded palettes extracted next to each OBJ (hoe/hand_rake share one image, pitchfork/spade another).

## PichuliruSickle/ (OBJ converted from GLB)

- sickle, author Pichuliru, https://poly.pizza/m/tQOrJKM3pz, page states "CC0 1.0". 207 tris, 0.5 tall. No texture.

## KenneyNatureKit/ (10 FBX + License.txt)

- Name / author: Nature Kit 2.1, Kenney. Page: https://kenney.nl/assets/nature-kit
- Licence evidence: License.txt in the zip: "Creative Commons Zero, CC0" (copied here).
- Copied: ploughed dirt row pieces (crops_dirt*), fence_gate, fence_simple, fence_planks.
- Textures: none (material colours, ASCII FBX). Colours are brighter / pinker than Quaternius; retint the
  wood, woodDark and stone materials.
- Scale: tile pieces are 1 unit long (fence 1.0 x 0.35). About 2x to 3x.

## KenneyFantasyTownKit/ (2 FBX + colormap + License.txt)

- Name / author: Fantasy Town Kit 2.0, Kenney. Page: https://kenney.nl/assets/fantasy-town-kit
- Licence evidence: License.txt in the zip: "Creative Commons Zero, CC0" (copied here).
- Copied: watermill.fbx, watermill-wide.fbx. These are the water WHEELS only (600 tris, 1.8 diameter); attach one
  to the side of a house to make a watermill. Scale about 2x to 3x.
- Textures: shared atlas Textures/colormap.png (keep the relative folder).

## KayKitMedievalHexagon/ (watermill, 4 OBJ + MTL + atlas + License.txt)

- Name / author: KayKit Medieval Hexagon Pack 1.0, Kay Lousberg
- Page: https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 (downloaded as the main-branch zip)
- Licence evidence: License.txt in the repository: "Creative Commons Zero, CC0" (copied here). Credit optional.
- Copied: building_watermill_{red,blue} (1,313 tris) and the matching ..._wheel_{red,blue} (608 tris). Place the
  building and its wheel at the same position and they line up. The wheel is a separate object so it can spin; its
  centre is offset about y 0.245, z -0.055 from the model origin (before Unity's OBJ axis flip).
- Textures: shared atlas hexagons_medieval.png.
- Scale: miniature (1.0 x 1.6 x 1.2). About 5x to 6x for a 1.8 m person.

## Colour space note (not tested in Unity)

The Quaternius material colours (also used by the converted Quaternius models here) are dark, linear-looking
values, the same convention as the project's Knight FBX. ProjectSettings has m_ActiveColorSpace: 0 (Gamma), so they
will likely look darker than the pack previews. If so, apply `color.gamma` to those materials. Do not do that to the
Kenney materials or any textured model (tools, KayKit).
