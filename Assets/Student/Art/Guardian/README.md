# Guardian statue (gen-AI asset)

A stone lion on a plinth stands in front of each kingdom's capital, facing the other capital (`KingdomGuardians`). The lower (red)
kingdom's is the model as generated; the upper (blue) kingdom's is a **variant sculpted with our own brush** (T-010).

## How the model was made

- **Tool:** Meshy (meshy.ai, the tool of lecture 3, p. 33), model **Meshy 6 Lite**, **Image to 3D** (Lite has no text-to-3D), tab
  *High Detail*, pose *None*, no texture. Generated 2026-12-15, not published to Meshy's community.
- **Reference image:** made with Meshy's Image tool (model Nano Banana, 1:1); the first of 4, the only one with the mouth closed.
- **Prompt:** "A medieval stone guardian lion statue sitting upright on a thick square stone plinth. Perfectly symmetric, facing
  straight forward. Chunky, solid, rounded forms: a large heavy mane around a clearly defined head, mouth closed, front legs straight
  and close together, tail tucked tightly against the back of the plinth. A plain round shield carved in shallow relief on the front
  face of the plinth. One solid piece, no thin or separate parts. Weathered matte light grey granite, uniform colour, no moss, no
  paint. Front view, plain white background, whole statue in frame."
- **Licence:** CC BY 4.0, Meshy's wording: "Use, share, and remix freely, with attribution to the original creator and Meshy. If it
  involves anyone else's rights, get their permission before you use it." **Credit: model generated with Meshy (meshy.ai).**
- **Export:** FBX, 137,212 triangles, watertight (kept as `Meshy_AI_…_generate.fbx`, not used in the scene).

## What we did to it

| step | what |
|---|---|
| decimate | quadric decimation (Open3D `simplify_quadric_decimation`) to 30,000 triangles, still watertight → `Guardian_30k.obj` |
| prefab | `Guardian.prefab` (Tools ▸ Kingdoms ▸ Build Guardian): feet on y = 0, centred, 4 m tall (about two knights), front toward +Z, no collider, `Guardian_Stone.mat` |
| sculpt | Tools ▸ Kingdoms ▸ Sculpt Guardian Variant: the same strokes as the brush, scripted so they replay: Smooth on the mane, a 30° Sweep twist of the head, three Dent scars (mane, shoulder, shield); mirror off, plinth locked → `Guardian_30k_sculpted.asset` |
| tint | `KingdomGuardians` mixes the stone with the kingdom's colour (`MaterialPropertyBlock`, the material is shared) |
| placement | from the board layout: just outside the capital's square on the side of the other capital, on the terrain, facing it |

![Base and sculpted variant](../../../../Docs/Kingdoms/img/guardian-sculpt.png)

Left: as generated. Right: the sculpted variant (head turned, mane smoothed, scars).

## Using it

`Tools ▸ Kingdoms ▸ Add Guardians` puts `KingdomGuardians` on the open scene's `Run views` object with the prefab and the variant
(it changes the scene and leaves it unsaved: say so to whoever else edits it first). It draws in Edit and Play mode, is not saved with
the scene, has no collider and no effect on the simulation.

![Both statues](../../../../Docs/Kingdoms/img/guardians.png)
