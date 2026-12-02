# Town assets: sources

Checked 2026-11-30 / 2026-12-01. Every pack here is CC0.

Licence note: quaternius.com/license.html now shows a "Quaternius Asset License" (dated 8/28/2026) that
forbids redistributing raw assets; each Quaternius kit is CC0 or that licence, as listed on its pack page.
Only packs whose own page lists "License: CC0" (and no QAL mention) are included. Re-check before adding more.

Scale factors below are estimates from model bounding boxes towards metres (about 1.8 m adults). They were
not tested in the Unity editor.

## Quaternius_MedievalVillage (main town set)
- Medieval Village Pack (Dec 2020), Quaternius
- Page: https://quaternius.com/packs/medievalvillage.html
- Download: https://opengameart.org/content/lowpoly-medieval-village-pack
- Licence: pack page "License: CC0"; OpenGameArt CC0; License.txt in the folder says CC0.
- Copied: Buildings/ 10 FBX (Bell_Tower, Blacksmith with anvil and forge, House_1 to House_4, Inn, Mill,
  Sawmill, Stable); Props/ 34 FBX (well, market stands, cart, barrel, crate, bags, packages, benches,
  bonfires, cauldron, gazebo, bell, fence, hay, paths, rocks, stairs, doors, windows, smoke, saw).
- Textures: none (flat material colours). Scale: about x3.
- Suggested use: House_3 / House_4 (small stone blocks) as storehouses; any house plus bread props as bakery.
- Fence, Hay and Mill are byte-identical to files in ../Farm/QuaterniusMedievalVillage.

## Quaternius_Food
- Ultimate Food Pack (Oct 2019). Page: https://quaternius.com/packs/ultimatefood.html
- Download: https://opengameart.org/content/low-poly-food-pack
- Licence: pack page "License: CC0"; OpenGameArt CC0. No licence file in the zip.
- Copied: 24 FBX (bread, apples, vegetables, fish, meat, egg, bottles, jar, pots, plates, cutlery).
- Textures: none. Scale: about x0.1 to x0.3, set per item.

## Quaternius_Survival
- Survival Pack (Sept 2020). Page: https://quaternius.com/packs/survival.html
- Download: https://opengameart.org/content/lowpoly-survival-pack
- Licence: pack page "License: CC0"; OpenGameArt CC0; License.txt says CC0.
- Copied: 10 FBX (torches, axes, shovel, log, pots, pan). Textures: none. Scale: about x0.25.

## Quaternius_RPGItems
- Ultimate RPG Items Pack (Aug 2019), listed on the site as Ultimate RPG Pack.
- Page: https://quaternius.com/packs/ultimaterpg.html
- Download: https://opengameart.org/content/low-poly-rpg-pack
- Licence: pack page "License: CC0"; OpenGameArt CC0; License.txt says CC0.
- Copied: 17 FBX (bags, chests, coin, ingots, chalice, crown, key, padlock, books, scrolls, potions).
- Textures: none. Scale: varies per item (chest about x1, coin about x0.05).

## Quaternius_Furniture
- Furniture Pack. Page: https://quaternius.com/packs/furniture.html
- Download: https://opengameart.org/content/furniture-low-poly
- Licence: pack page "License: CC0"; OpenGameArt CC0. No licence file in the zip.
- Copied: 11 FBX (beds, chairs, stool, tables, bookcases, closets). Textures: none. Scale: about x1.2.

## Kenney_SurvivalKit (anvil, workbenches, tools, signposts)
- Survival Kit 2.0, Kenney. Page: https://kenney.nl/assets/survival-kit (direct download from the page)
- Licence: page states Creative Commons CC0; License.txt says CC0.
- Copied: 17 FBX and Textures/colormap.png (shared atlas). Scale: about x2.5 to x3.

## Kenney_FantasyTownKit (fountains, street lantern, carts, stalls, banners)
- Fantasy Town Kit 2.0, Kenney. Page: https://kenney.nl/assets/fantasy-town-kit
- Licence: page states Creative Commons CC0; License.txt says CC0.
- Copied: 14 FBX (of the modular kit; walls and roofs were left out) and Textures/colormap.png (shared atlas).
- Scale: about x2 to x2.5.
- ../Farm/KenneyFantasyTownKit holds other files from the same kit (watermills).

## KayKit_DungeonRemastered (tavern and interior props)
- KayKit Dungeon Remastered, Kay Lousberg
- Page: https://kaylousberg.itch.io/kaykit-dungeon-remastered
- Download: author's public repository https://github.com/KayKit-Game-Assets/KayKit-Dungeon-Remastered-1.0
  (main branch)
- Licence: LICENSE.txt in the folder says CC0; itch page lists Creative Commons Zero v1.0 Universal.
- Copied: 30 OBJ with MTL, and dungeon_texture.png (shared atlas): kegs, barrels, tables, chair, stool, food
  plates, bottles, candles, torches, banners in red and blue, shelves, crates, trunk, bed.
- OBJ because the repository has no FBX and the anonymous itch.io download (which advertises FBX) failed.
- Scale: about x0.6.

## KayKit_MedievalHexagon (church, market, small props)
- KayKit Medieval Hexagon Pack 1.0, Kay Lousberg
- Page: https://kaylousberg.itch.io/kaykit-medieval-hexagon
- Download: https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0 (main branch)
- Licence: LICENSE.txt says CC0; itch page lists Creative Commons Zero v1.0 Universal.
- Copied: 12 OBJ with MTL, and hexagons_medieval.png (shared atlas): church and market building in red and
  blue, sack, wheelbarrow, buckets, weapon rack, ladder, open crate, pallet. OBJ for the same reason as above.
- Scale: about x5 for buildings, x4 for props. Miniature style, chunkier than the Quaternius buildings.

## Colour space
The project is set to Gamma (`m_ActiveColorSpace: 0`). Quaternius FBX material colours appear to be stored
as linear values, so they are likely to import darker than the pack previews. Textured Kenney and KayKit
models are not affected by this. Not tested in the Unity editor.

## Not covered
No dedicated bakery, oven or storehouse building; no separate forge model (the Quaternius Blacksmith building
includes one); no hanging shop or tavern signs.
