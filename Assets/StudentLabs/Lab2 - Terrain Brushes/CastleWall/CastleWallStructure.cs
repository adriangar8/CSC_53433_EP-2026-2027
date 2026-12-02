using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Colours, materials and optional prefabs of a wall.</summary>
[Serializable]
public class WallStyle
{
    [Header("Flat colours (used for the materials left empty)")]
    public Color stone = new Color(0.68f, 0.65f, 0.58f);
    public Color stoneShade = new Color(0.58f, 0.55f, 0.50f);
    public Color walkway = new Color(0.46f, 0.43f, 0.39f);
    [Tooltip("Roofs and pennants: e.g. red for one kingdom, blue for the other")]
    public Color roof = new Color(0.66f, 0.23f, 0.18f);
    public Color wood = new Color(0.30f, 0.20f, 0.12f);

    [Header("Own materials (optional)")]
    public Material stoneMaterial;
    public Material stoneShadeMaterial;
    public Material walkwayMaterial;
    public Material roofMaterial;
    public Material woodMaterial;

    [Header("Prefab slots (optional, replace the generated geometry)")]
    public GameObject towerPrefab;
    [Tooltip("Its local x axis runs along the wall, its pivot at ground level")]
    public GameObject gatePrefab;
    public float prefabYaw = 0f;
    public bool addCollider = true;

    public Material Override(WallSurface surface)
    {
        switch (surface)
        {
            case WallSurface.Stone: return stoneMaterial;
            case WallSurface.StoneShade: return stoneShadeMaterial;
            case WallSurface.Walkway: return walkwayMaterial;
            case WallSurface.Roof: return roofMaterial;
            default: return woodMaterial;
        }
    }

    public Color ColourOf(WallSurface surface)
    {
        switch (surface)
        {
            case WallSurface.Stone: return stone;
            case WallSurface.StoneShade: return stoneShade;
            case WallSurface.Walkway: return walkway;
            case WallSurface.Roof: return roof;
            default: return wood;
        }
    }

    public WallStyle Clone() => (WallStyle)MemberwiseClone();
}

/// <summary>A terrain tree removed to make room for a wall (kept so that it can come back).</summary>
[Serializable]
public struct WallTreeRecord
{
    public Vector3 position;
    public float widthScale, heightScale, rotation;
    public Color32 color, lightmapColor;
    public int prototypeIndex;
}

/// <summary>
/// A built castle wall. Holds what is needed to rebuild or undo it, and the data a simulation needs to make
/// the wall block agents: <see cref="Blocks"/>, <see cref="Gates"/> and <see cref="Centreline"/>.
/// All stored geometry is relative to this object, so it follows the object if it is moved.
/// </summary>
public class CastleWallStructure : MonoBehaviour
{
    [Tooltip("Edit these in edit mode, then press Rebuild")]
    public WallSettings settings = new WallSettings();
    public WallStyle style = new WallStyle();

    [HideInInspector] public WallBlueprint blueprint = new WallBlueprint();
    [HideInInspector] public TerrainData terrainData;
    [HideInInspector] public Vector3 terrainOrigin;
    [HideInInspector] public Vector3 anchor;
    [HideInInspector] public string assetName = "";
    [HideInInspector] public WallTerrainPatch patch = new WallTerrainPatch();
    [HideInInspector] public List<WallTreeRecord> removedTrees = new List<WallTreeRecord>();

    [SerializeField, HideInInspector] WallFootprint footprint = new WallFootprint();
    [SerializeField, HideInInspector] List<WallGate> gates = new List<WallGate>();
    [SerializeField, HideInInspector] Vector2[] centreline = new Vector2[0];

    [Header("Result of the last build")]
    public bool closed;
    public float length;
    public int towerCount;
    [Tooltip("Share of a closed town's inside reachable from outside, checked on a 1 m grid")]
    public float reachableShare = 1f;
    public List<string> warnings = new List<string>();

    /// <summary>Gates, relative to this object (x, z).</summary>
    public IReadOnlyList<WallGate> Gates => gates;
    /// <summary>Wall bodies and towers, relative to this object (x, z).</summary>
    public WallFootprint Footprint => footprint;

    /// <summary>Stores the result of a build, converting world coordinates to this object's.</summary>
    public void Store(WallPlan plan)
    {
        var o = new Vector2(anchor.x, anchor.z);
        footprint = new WallFootprint { halfWidth = plan.footprint.halfWidth };
        foreach (var s in plan.footprint.segments)
            footprint.AddSegment(new Vector2(s.x, s.y) - o, new Vector2(s.z, s.w) - o);
        foreach (var d in plan.footprint.discs) footprint.AddDisc(new Vector2(d.x, d.y) - o, d.z);
        gates = new List<WallGate>();
        foreach (var g in plan.gates)
        {
            var local = g;
            local.centre -= o;
            gates.Add(local);
        }
        centreline = new Vector2[plan.line.points.Length];
        for (int i = 0; i < centreline.Length; i++) centreline[i] = plan.line.points[i] - o;
        closed = plan.line.closed;
        length = plan.line.ToPolyline().Length;
        towerCount = plan.towers.Count;
        warnings = new List<string>(plan.warnings);
    }

    /// <summary>
    /// True when a circle of the given radius (metres, horizontal) around a world position overlaps the wall
    /// or a tower. Gate openings do not block. The height of the position is ignored.
    /// </summary>
    public bool Blocks(Vector3 position, float radius)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        return footprint.Blocks(new Vector2(local.x, local.z), radius);
    }

    /// <summary>True when any of the walls blocks the circle.</summary>
    public static bool BlocksAny(IReadOnlyList<CastleWallStructure> walls, Vector3 position, float radius)
    {
        for (int i = 0; i < walls.Count; i++)
            if (walls[i] != null && walls[i].isActiveAndEnabled && walls[i].Blocks(position, radius)) return true;
        return false;
    }

    /// <summary>World position of the middle of a gate, on the ground.</summary>
    public Vector3 GatePosition(int i)
    {
        var g = gates[i];
        return transform.TransformPoint(new Vector3(g.centre.x, g.ground - anchor.y, g.centre.y));
    }

    /// <summary>World (x, y = anchor height, z) points of the wall's centre line.</summary>
    public Vector3[] Centreline()
    {
        var world = new Vector3[centreline.Length];
        for (int i = 0; i < world.Length; i++) world[i] = transform.TransformPoint(new Vector3(centreline[i].x, 0f, centreline[i].y));
        return world;
    }

    /// <summary>Horizontal distance from a world position to the centre line.</summary>
    public float DistanceTo(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        var p = new Vector2(local.x, local.z);
        float best = float.MaxValue;
        int n = closed ? centreline.Length : centreline.Length - 1;
        for (int i = 0; i < n; i++)
            best = Mathf.Min(best, WallMath.DistanceToSegment(p, centreline[i], centreline[(i + 1) % centreline.Length], out _));
        return best;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = Color.green;
        foreach (var g in gates)
        {
            var c = new Vector3(g.centre.x, g.ground - anchor.y + 0.2f, g.centre.y);
            var t = new Vector3(g.tangent.x, 0f, g.tangent.y) * (g.width * 0.5f);
            var o = new Vector3(g.outward.x, 0f, g.outward.y) * 3f;
            Gizmos.DrawLine(c - t, c + t);
            Gizmos.DrawLine(c, c + o);
        }
        Gizmos.color = Color.red;
        foreach (var s in footprint.segments)
            Gizmos.DrawLine(new Vector3(s.x, 0.5f, s.y), new Vector3(s.z, 0.5f, s.w));
        foreach (var d in footprint.discs)
            Gizmos.DrawWireSphere(new Vector3(d.x, 0.5f, d.y), d.z);
    }
}
