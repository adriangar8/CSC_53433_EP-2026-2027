using System;
using UnityEngine;

/// <summary>
/// Sculpts this object's mesh in the Scene view, in Edit mode (the editor is <c>MeshSculptBrushEditor</c>): Sweep (grab, Shift to
/// twist), Dent (Shift to pull out) and Smooth, with mirror about the mesh's local x = 0 and a locked base. The first stroke
/// replaces the mesh by a copy, so the source asset is never changed; "Save sculpted mesh" writes <c>&lt;name&gt;_sculpted.asset</c>
/// next to it. The deformation itself is <see cref="MeshSculpt"/>; Assets/Student/Sculpt/README.md says where each tool comes from.
/// </summary>
/// <remarks>Lengths are in world units; the object is assumed to be scaled uniformly.</remarks>
[RequireComponent(typeof(MeshFilter)), DisallowMultipleComponent]
public class MeshSculptBrush : MonoBehaviour
{
    [Tooltip("Sweep: drag the surface along (Shift: twist about the surface normal). Dent: push in, keeping the volume (Shift: pull out). Smooth: relax the surface.")]
    public SculptTool tool = SculptTool.Sweep;
    [Min(0.001f), Tooltip("Brush radius, measured along the surface, in world units.")]
    public float radius = 0.25f;
    [Range(0f, 1f), Tooltip("Dent: depth of one dab (up to 0.6 × the radius). Smooth: how far one dab relaxes. Sweep: twist speed.")]
    public float strength = 0.5f;
    [Tooltip("Mirror every stroke about the mesh's local plane x = 0.")]
    public bool mirror = true;
    [Min(0f), Tooltip("Points that were less than this height above the lowest point of the source mesh never move (world units; 0 = off).")]
    public float baseLock;

    [SerializeField, HideInInspector, Tooltip("The mesh before the first stroke.")]
    Mesh source;

    [NonSerialized] MeshSculpt core;
    [NonSerialized] Mesh coreMesh;

    /// <summary>The mesh before the first stroke (null until then).</summary>
    public Mesh Source { get => source; set => source = value; }

    /// <summary>World units to the mesh's own units.</summary>
    public float ToLocal(float worldLength) => worldLength / Mathf.Max(1e-6f, Mathf.Abs(transform.lossyScale.x));

    /// <summary>The deformation core of <paramref name="mesh"/>, built again when the mesh changed outside the brush (undo).</summary>
    public MeshSculpt Core(Mesh mesh)
    {
        if (core == null || coreMesh != mesh)
        {
            var original = source != null && source.vertexCount == mesh.vertexCount ? source.vertices : null;   // the base lock goes by the source
            core = new MeshSculpt(mesh.vertices, mesh.triangles, original: original);
            coreMesh = mesh;
        }
        core.Mirror = mirror;
        core.BaseLock = ToLocal(baseLock);
        return core;
    }

    /// <summary>Drops the core, so the next stroke reads the mesh again.</summary>
    public void Forget() => core = null;
}
