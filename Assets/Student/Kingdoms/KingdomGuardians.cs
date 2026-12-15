using System.Collections.Generic;
using EvoSim;
using UnityEngine;

/// <summary>
/// One stone guardian statue in front of each kingdom's capital, on the side of the border, facing the other capital, tinted with
/// the kingdom's colour. The upper kingdom's wears the sculpted mesh (made with <see cref="MeshSculptBrush"/>), so the two differ.
/// View only, in Edit and Play mode: nothing it makes is saved with the scene (HideAndDontSave), it has no colliders and no
/// effect on the simulation. Tools ▸ Kingdoms ▸ Add Guardians puts it on the scene's <c>Run views</c> object.
/// </summary>
[ExecuteAlways]
public class KingdomGuardians : MonoBehaviour
{
    [SerializeField, Tooltip("The World whose board is used; empty = the first World of the scene.")]
    World world;
    [SerializeField, Tooltip("The statue (its front faces +Z, its feet on y = 0).")]
    GameObject prefab;
    [SerializeField, Tooltip("The sculpted mesh the upper kingdom's statue wears instead of the prefab's own (empty = the same statue twice).")]
    Mesh upperMesh;
    [SerializeField] Color lowerColor = new Color(0.75f, 0.15f, 0.12f);   // red kingdom, as the board view's
    [SerializeField] Color upperColor = new Color(0.15f, 0.25f, 0.75f);   // blue kingdom
    [SerializeField, Range(0f, 1f), Tooltip("How far the stone goes toward the kingdom's colour.")]
    float tint = 0.45f;
    [SerializeField, Min(0f), Tooltip("Gap between the capital's square and the statue, in meters.")]
    float gap = 3f;
    [SerializeField, Min(0.1f), Tooltip("Size of the statues: 1 = the prefab's own (4 m tall).")]
    float scale = 1f;

    GameObject root;
    int builtVersion = -1;
    float builtHeights = float.NaN;
    Terrain terrain;

    void OnEnable()
    {
        Refresh();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += EditorTick;
#endif
    }

    void Update() => Refresh();
    void OnValidate() => builtVersion = -1;

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= EditorTick;
#endif
        Clear();
    }

#if UNITY_EDITOR
    int editorFrames;

    /// <summary>Edit mode: every 30 editor updates, draws again if a setting, the layout or the terrain changed.</summary>
    void EditorTick()
    {
        if (this == null || Application.isPlaying) return;
        if (++editorFrames % 30 == 0) Refresh();
    }
#endif

    void OnDestroy() => Clear();

    void Clear()
    {
        if (root != null) { if (Application.isPlaying) Destroy(root); else DestroyImmediate(root); }
        root = null;
        builtVersion = -1;
    }

    void Refresh()
    {
        if (prefab == null) { Clear(); return; }
        if (world == null) world = FindAnyObjectByType<World>();
        var board = world != null ? world.GetComponentInChildren<KingdomBoard>(true) : null;
        if (board == null || (Application.isPlaying && !world.IsInitialized)) { Clear(); return; }
        board.SignedDepth(Vector3.zero);                                          // draws the layout if needed (Edit mode)
        var ground = world.GetComponentInChildren<Ground>(true);
        terrain = ground != null ? ground.GetComponentInChildren<Terrain>(true) : null;
        var spots = Spots(board);
        float heights = 0f;
        foreach (var s in spots) heights += HeightAt(ground, s.position) * (1f + s.position.x);
        if (root != null && board.LayoutVersion == builtVersion && heights == builtHeights) return;
        Build(board, spots);
        builtVersion = board.LayoutVersion;
        builtHeights = heights;
    }

    /// <summary>Where each statue stands: outside its capital's square on the side of the other capital, facing it.</summary>
    List<(Vector3 position, Vector3 forward, bool lower)> Spots(KingdomBoard board)
    {
        var capitals = new List<(RectInt rect, string owner)>();
        string previous = null;
        foreach (var (r, owner) in board.Castles)
        {
            if (owner != previous) capitals.Add((r, owner));            // each kingdom's first castle is its capital
            previous = owner;
        }
        var spots = new List<(Vector3, Vector3, bool)>();
        if (capitals.Count != 2) return spots;
        for (int i = 0; i < 2; i++)
        {
            var r = capitals[i].rect;
            var other = capitals[1 - i].rect;
            var c = new Vector3(r.center.x, 0f, r.center.y);
            var d = new Vector3(other.center.x - c.x, 0f, other.center.y - c.z);
            if (d.sqrMagnitude < 1e-6f) continue;
            d.Normalize();
            float t = Mathf.Min(r.width * 0.5f / Mathf.Max(Mathf.Abs(d.x), 1e-4f), r.height * 0.5f / Mathf.Max(Mathf.Abs(d.z), 1e-4f));
            spots.Add((c + d * (t + gap), d, capitals[i].owner == board.LowerKingdom));
        }
        return spots;
    }

    float HeightAt(Ground ground, Vector3 p)
    {
        if (terrain != null) return terrain.SampleHeight(p) + terrain.transform.position.y;
        return ground != null ? ground.Height(p) : 0f;
    }

    void Build(KingdomBoard board, List<(Vector3 position, Vector3 forward, bool lower)> spots)
    {
        Clear();
        root = new GameObject("Guardians (view)") { hideFlags = HideFlags.HideAndDontSave };
        var ground = world.GetComponentInChildren<Ground>(true);
        foreach (var (position, forward, lower) in spots)
        {
            var p = position;
            p.y = HeightAt(ground, p);
            var g = Instantiate(prefab, p, Quaternion.LookRotation(forward, Vector3.up), root.transform);
            g.name = lower ? "Guardian lower" : "Guardian upper";
            g.transform.localScale = prefab.transform.localScale * scale;
            var color = Color.Lerp(Color.white, lower ? lowerColor : upperColor, tint);
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", color);
            block.SetColor("_BaseColor", color);
            foreach (var t in g.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.hideFlags = HideFlags.HideAndDontSave;
                t.gameObject.layer = ViewPool.IgnoreRaycastLayer;
            }
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (!lower && upperMesh != null)
                foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) mf.sharedMesh = upperMesh;
            foreach (var r in g.GetComponentsInChildren<Renderer>(true)) r.SetPropertyBlock(block);
        }
    }
}
