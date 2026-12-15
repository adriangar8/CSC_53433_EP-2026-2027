# Sculpt brush

An Edit-mode brush that sculpts any mesh in the Scene view: add **Mesh Sculpt Brush** (`MeshSculptBrush`) to an object with a
`MeshFilter`, choose a tool and drag on the mesh. Our own deformation tool, as Lab 3 asks ("Deform better: create your
deformation functions"); it replaces the course's Play-mode `MeshDeformer` flow (left untouched in `Assets/02 - Scripts`).

| file | what |
|---|---|
| `MeshSculpt.cs` | the deformation core: plain C#, no editor API; the tests (`Assets/Student/Tests/MeshSculptTests.cs`) use it |
| `MeshSculptBrush.cs` | the component: tool, radius, strength, mirror, base lock; keeps the source mesh |
| `../Editor/MeshSculptBrushEditor.cs` | Scene view input, brush disc, one Undo step per stroke, Save / Revert buttons |

## Using it

To try it: **Tools ▸ Kingdoms ▸ Sculpt Playground** builds `Assets/Student/Sculpt/Playground/SculptPlayground.unity` (a dense clay
ball and a clay pillar with a locked base, both symmetric, matte clay, raking light; built by `../Editor/SculptPlayground.cs`; the
generated files are not committed). Select the ball or the pillar and sculpt. No Play mode: the brush works in Edit mode.

- **Left drag** on the mesh. **Alt+drag** still orbits the view. The disc under the cursor is the brush (its mirror is drawn
  faintly).
- **Sweep**: the surface under the cursor follows the mouse; **Shift+drag** twists it about the surface normal.
- **Dent**: pushes in, keeping the volume; **Shift** pulls out. A click dents up to 0.6 × strength × radius; a drag lays dabs every
  0.15 radius at a matching fraction, so a groove is about as deep as one click.
- **Smooth**: relaxes the surface (gen-AI meshes are noisy).
- **Ctrl+Z** undoes a whole stroke. The first stroke replaces the mesh by a copy: the source asset is never written.
- **Save sculpted mesh** writes `<source name>_sculpted.asset` next to the source (built-in meshes: `Assets/Student/Sculpt/Meshes/`)
  and puts it on the object; saving again overwrites it. **Revert to source** puts the source mesh back.
- A click off the sculpted object selects what is under the cursor, so you can switch objects by clicking them. Untick
  **Sculpt in Scene view** to use the move / rotate / scale handles.

## How it works, and where each tool comes from (lecture 2, Expressive design, p. 11–15)

- **Welding.** Imported meshes split vertices at UV seams; the core works on vertices welded by position, so seams neither tear
  nor stop a stroke.
- **Falloff over the surface.** A point's weight is f(d / r) = (1 − (d / r)²)². Only points reached along the surface (Dijkstra on
  the mesh's edges) count, so a stroke never leaks into a part that is close but not connected (an arm next to the body).
  d = max(distance in space, surface distance / 1.25): the surface distance rules where the surface folds back, the straight
  distance elsewhere, which keeps the falloff round (edge-path distances have kinked level sets that crease the surface).
- **Sweep**: Angelidis et al. 2004, *Sweepers*: F(P) = [f_tool(P) ⊙ M_tool](P), each point follows the fraction f(P) of the tool's
  motion M (translation and rotation). The motion is cut into steps with |∇f| · |step| ≤ 0.5 and f is measured again around the
  moved tool at each step: each step is one-to-one, so the surface never folds over itself, and the grabbed part is dragged along.
- **Dent**: Ferley et al. 2001: a push tool "creates a hole surrounded by bulges"; Dewaele and Cani 2004: deformations should keep
  a constant volume. The surface goes in by depth × f along its normals, then every point within twice the radius moves out by
  δ × f(d / 2r) along its normal, δ = (V0 − V) / Σ f A (A: the point's share of the triangle areas; V by the divergence theorem),
  repeated until the volume is back. The centre stays in and a rim comes out.
- **Smooth**: Laplacian smoothing weighted by f: each point moves towards the mean of its neighbours.
- **Mirror** about the mesh's local x = 0 (on by default): a point's partner gets the same weight and the mirrored motion, so a
  symmetric mesh stays symmetric; on the plane itself a point moves once, not twice.
- **Base lock**: points that were less than the set height above the lowest point *in the source mesh* never move (a statue keeps
  standing flat). It goes by the source heights, so a point you push down below that height later is still free to move.
- No randomness. Lengths are in world units; the object is assumed to be scaled uniformly.

## Limits

No topology changes (no subdivision, no adding or removing material). **Open meshes** (with holes or loose edges, as gen-AI meshes
often are) work too: Dent keeps the volume between the old and the new surface under the stroke (measured from the stroke's centre),
which is the enclosed volume's change on a closed mesh. An open mesh is taken to be wound as Unity winds it (front faces clockwise); a
closed one may be wound either way. A stroke that reaches a hole's edge keeps that volume only approximately. Very deep dents on a
coarse mesh come out pointed: the falloff's peak is finer than the mesh.

![Before and after](../../../Docs/Kingdoms/img/sculpt-brush.png)
