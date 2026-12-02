using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ground a wall occupies: thick segments (wall bodies) and discs (towers), seen from above.
/// Gate openings and wet stretches are simply absent.
/// </summary>
[Serializable]
public class WallFootprint
{
    /// <summary>(ax, az, bx, bz) of each wall body piece.</summary>
    public List<Vector4> segments = new List<Vector4>();
    /// <summary>Half thickness of the wall at its foot.</summary>
    public float halfWidth;
    /// <summary>(x, z, radius) of each tower.</summary>
    public List<Vector3> discs = new List<Vector3>();

    public void AddSegment(Vector2 a, Vector2 b) => segments.Add(new Vector4(a.x, a.y, b.x, b.y));
    public void AddDisc(Vector2 centre, float radius) => discs.Add(new Vector3(centre.x, centre.y, radius));

    /// <summary>Does a circle of the given radius around p (x, z) overlap the wall?</summary>
    public bool Blocks(Vector2 p, float radius)
    {
        float reach = halfWidth + radius;
        for (int i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            if (p.x < Mathf.Min(s.x, s.z) - reach || p.x > Mathf.Max(s.x, s.z) + reach ||
                p.y < Mathf.Min(s.y, s.w) - reach || p.y > Mathf.Max(s.y, s.w) + reach) continue;
            if (WallMath.DistanceToSegment(p, new Vector2(s.x, s.y), new Vector2(s.z, s.w), out _) <= reach) return true;
        }
        for (int i = 0; i < discs.Count; i++)
        {
            var d = discs[i];
            float dx = p.x - d.x, dz = p.y - d.y, r = d.z + radius;
            if (dx * dx + dz * dz <= r * r) return true;
        }
        return false;
    }

    public WallFootprint Clone() => new WallFootprint
    {
        halfWidth = halfWidth,
        segments = new List<Vector4>(segments),
        discs = new List<Vector3>(discs),
    };
}
