# Townsfolk assets: sources

Checked 2026-11-30 / 2026-12-01. Both packs are CC0.

Licence note: quaternius.com/license.html now shows a "Quaternius Asset License" (dated 8/28/2026) that
forbids redistributing raw assets, and the site FAQ says each kit is either CC0 or that licence, as listed
on its pack page. Only packs whose own page lists "License: CC0" are included here. Re-check before adding more.

## Quaternius_AnimatedCharacters
- Pack: Ultimate Animated Character Pack (Nov 2019), author Quaternius
- Pack page: https://quaternius.com/packs/ultimatedanimatedcharacter.html
- Download used: https://opengameart.org/content/animated-characters-pack (uploader quaternius),
  file `ultimate_animated_character_pack_by_quaternius.zip`
- Licence evidence: pack page details panel reads "License: CC0" and links to
  creativecommons.org/publicdomain/zero/1.0/ with no mention of the QAL; the OpenGameArt page is also marked CC0.
  The zip has no licence file.
- Copied: 15 FBX (of 52): Casual_Male, Casual_Female, Casual2_Male, Casual2_Female, Casual3_Male,
  Casual3_Female, Casual_Bald, Chef_Male, Chef_Female, Cowboy_Male, Cowboy_Female, Viking_Male,
  Viking_Female, Wizard, Witch. About 24 MB.
- Suggested roles (by look, not named so by the author): Casual* = townspeople/peasants; Chef* = baker,
  innkeeper; Cowboy* (brimmed hat) = farmer; Viking* (leather) = blacksmith, labourer; Wizard = elder,
  scholar, stand-in noble; Witch = herbalist.
- Textures: none. Flat material colours.
- Animation clips (read from the FBX; the same 11 in all 15 files), prefixed `CharacterArmature|`:
  Defeat, Idle, PickUp, Punch, RecieveHit (author's spelling), Shoot_OneHanded, SitDown, StandUp,
  Victory, Walk, Walk_Carry.
  There is no Run, Sleep, Eat or Work clip.
- Rig: bones Bone, Body, Hips, Abdomen, Torso, Neck, Head, Shoulder/UpperArm/LowerArm/Fist (.L/.R),
  UpperLeg/LowerLeg/Foot, PoleTarget. Most names match the knight, but the knight's armature is
  `HumanArmature` with Palm/Fingers/Thumb bones, so do not expect Generic clips to transfer unchanged.
- Scale: bounding box about 3.1 to 4.3 units tall (hats included); bare adults about 3.15 to 3.35.
  Scale about 0.55 for 1.8 m. The knight FBX measures about 5.6 units tall, so match whichever you
  treat as the reference.
- Style: proportions are chunkier (bigger head, shorter) than the knight.
- Colours: the `Skin` material is near black by default (0.013 grey). Change it to a skin tone
  (the knight's Skin diffuse is about 0.75, 0.56, 0.32 before gamma correction).

## Quaternius_RPGCharacters
- Pack: RPG Character Pack (Nov 2020), author Quaternius
- Pack page: https://quaternius.com/packs/rpgcharacters.html
- Download used: https://opengameart.org/content/lowpoly-rpg-characters, file `rpg_characters_-_nov_2020.zip`
- Licence evidence: pack page reads "License: CC0"; OpenGameArt page is marked CC0; the included
  License.txt states CC0.
- Copied: FBX/Monk.fbx, Textures/Monk_Texture.png, License.txt. About 2.9 MB.
- Textures: one dedicated texture. The FBX has material `Monk_Texture` but no texture path, so assign the
  PNG by hand.
- Animation clips, prefixed `CharacterArmature|`: Attack, Attack2, Death, Idle, Idle_Attacking, PickUp,
  RecieveHit, RecieveHit_Attacking, Roll, Run, Walk.
- Scale: about 2.95 units tall; scale about 0.6.
- Note: this is a martial-arts style monk (bald, bearded, short trousers), not a robed friar, and it is
  textured rather than flat coloured.

## Colour space
The project is set to Gamma (`m_ActiveColorSpace: 0`). Quaternius FBX material colours appear to be stored
as linear values, so they are likely to import darker than the pack previews. Apply a linear-to-sRGB
conversion to the material colours if so. Not tested in the Unity editor.

## Not covered
No child (scaling a Casual model to about 0.7 is a stopgap), no proper noble, no robed monk, and no sleep,
eat or work animations.
