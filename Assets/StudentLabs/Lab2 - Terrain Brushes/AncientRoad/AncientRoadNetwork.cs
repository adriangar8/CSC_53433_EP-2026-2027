using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// All the roads built on a terrain, saved as an asset so they survive Play mode. This is the public
// interface for the rest of the game (NPC paths, wall gates, bridge placement): reference the asset
// and read Roads / BridgeSites, or ask for the nearest road. Positions are in world space.
[CreateAssetMenu(fileName = "AncientRoads", menuName = "Medieval/Ancient Road Network")]
public class AncientRoadNetwork : ScriptableObject
{
    [SerializeField] List<AncientRoadRecord> roads = new List<AncientRoadRecord>();
    [SerializeField] int nextId = 1;

    public IReadOnlyList<AncientRoadRecord> Roads => roads;

    // Every river crossing of every road: where bridges go
    public IEnumerable<AncientRoadBridgeSite> BridgeSites
    {
        get
        {
            foreach (var road in roads)
                foreach (var site in road.bridges)
                    yield return site;
        }
    }

    public int NextId => nextId;

    // Stores a road under a new id, which is also written into the record and its bridge sites
    public int Add(AncientRoadRecord road)
    {
        road.id = nextId++;
        foreach (var site in road.bridges)
            site.roadId = road.id;
        roads.Add(road);
        return road.id;
    }

    public bool Remove(int id)
    {
        return roads.RemoveAll(r => r.id == id) > 0;
    }

    public void Clear()
    {
        roads.Clear();
    }

    // Closest centreline point of any road (horizontal distance)
    public bool TryFindNearest(Vector3 position, out AncientRoadHit hit)
    {
        return AncientRoadQueries.TryFindNearest(roads, position, out hit);
    }

    // Horizontal distance to the nearest centreline; infinity when there is no road
    public float DistanceToRoad(Vector3 position)
    {
        return TryFindNearest(position, out var hit) ? hit.distance : float.PositiveInfinity;
    }

    // True on a carriageway (or within "margin" metres of it)
    public bool IsOnRoad(Vector3 position, float margin = 0f)
    {
        return AncientRoadQueries.IsOnRoad(roads, position, margin);
    }

    // Writes the asset to disk (editor only; does nothing for a network that exists only in memory)
    public void Persist()
    {
#if UNITY_EDITOR
        if (!AssetDatabase.Contains(this))
            return;
        EditorUtility.SetDirty(this);
        AssetDatabase.SaveAssetIfDirty(this);
#endif
    }
}
