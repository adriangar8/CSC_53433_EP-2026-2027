using System;
using System.Collections.Generic;
using UnityEngine;

// A river crossing along a road: where a bridge has to be placed. Positions are in world space,
// y is the deck height at that end.
[Serializable]
public class AncientRoadBridgeSite
{
    public int roadId;
    public Vector3 start;        // abutment on the side the road was drawn from
    public Vector3 end;          // abutment on the far side
    public float width;          // carriageway width the deck should have
    public float length;         // distance between the abutments along the road
    public float waterLevel;     // world height of the water below
    public bool complete;        // false when the road ends in the water (only one dry abutment)
    public int startIndex;       // centreline sample indices of the two abutments
    public int endIndex;

    public Vector3 Centre => (start + end) * 0.5f;

    public Vector3 Direction
    {
        get
        {
            Vector3 d = end - start;
            d.y = 0;
            return d.normalized;
        }
    }
}

// One road: its centreline in world space (y = height of the road surface in the middle; on a bridge,
// the height of the deck) and the half width of the carriageway at every point.
[Serializable]
public class AncientRoadRecord
{
    public int id;
    public int seed;
    public float crown;          // the surface in the middle is this much above the edges
    public float length;
    public Vector3[] points = new Vector3[0];
    public float[] halfWidths = new float[0];
    public List<AncientRoadBridgeSite> bridges = new List<AncientRoadBridgeSite>();

    // True when the segment from point i to point i + 1 is carried by a bridge
    public bool IsBridgeSegment(int i)
    {
        foreach (var b in bridges)
            if (i >= b.startIndex && i < b.endIndex)
                return true;
        return false;
    }
}

// Answer of a nearest-road query
public struct AncientRoadHit
{
    public AncientRoadRecord road;
    public int segment;          // between points[segment] and points[segment + 1]
    public Vector3 point;        // closest point of the centreline
    public Vector3 direction;    // horizontal unit vector along the road
    public float distance;       // horizontal distance from the query position
    public float arcLength;      // metres from the start of the road to "point"
    public float halfWidth;
}

// Geometric queries on road records (horizontal distances; heights only come back in the answer)
public static class AncientRoadQueries
{
    public static bool TryFindNearest(IEnumerable<AncientRoadRecord> roads, Vector3 position, out AncientRoadHit hit)
    {
        hit = new AncientRoadHit { distance = float.PositiveInfinity };
        if (roads == null)
            return false;
        float best = float.PositiveInfinity;
        foreach (var road in roads)
        {
            if (road == null || road.points == null)
                continue;
            float walked = 0;
            for (int i = 0; i + 1 < road.points.Length; i++)
            {
                Vector3 a = road.points[i], b = road.points[i + 1];
                float dx = b.x - a.x, dz = b.z - a.z;
                float squared = dx * dx + dz * dz;
                float segmentLength = Mathf.Sqrt(squared);
                float t = squared > 1e-8f ? Mathf.Clamp01(((position.x - a.x) * dx + (position.z - a.z) * dz) / squared) : 0;
                float ex = position.x - (a.x + dx * t), ez = position.z - (a.z + dz * t);
                float d = ex * ex + ez * ez;
                if (d < best)
                {
                    best = d;
                    hit.road = road;
                    hit.segment = i;
                    hit.point = Vector3.Lerp(a, b, t);
                    hit.direction = segmentLength > 1e-4f ? new Vector3(dx / segmentLength, 0, dz / segmentLength) : Vector3.forward;
                    hit.arcLength = walked + t * segmentLength;
                    float wa = i < road.halfWidths.Length ? road.halfWidths[i] : 0;
                    float wb = i + 1 < road.halfWidths.Length ? road.halfWidths[i + 1] : wa;
                    hit.halfWidth = Mathf.Lerp(wa, wb, t);
                }
                walked += segmentLength;
            }
        }
        if (hit.road == null)
            return false;
        hit.distance = Mathf.Sqrt(best);
        return true;
    }

    public static bool IsOnRoad(IEnumerable<AncientRoadRecord> roads, Vector3 position, float margin)
    {
        return TryFindNearest(roads, position, out var hit) && hit.distance <= hit.halfWidth + margin;
    }
}
