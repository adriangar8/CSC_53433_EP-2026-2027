using System.Collections.Generic;
using UnityEngine;

/// <summary>The materials of a wall, one submesh each.</summary>
public enum WallSurface { Stone, StoneShade, Walkway, Roof, Wood }

/// <summary>One solid of the wall (a panel, a merlon, a roof...): a range of vertices.</summary>
public sealed class WallPart
{
    public string name;
    public int vertexStart, vertexCount;
    /// <summary>A point inside the solid, in mesh coordinates.</summary>
    public Vector3 centre;
}

/// <summary>
/// A flat shaded mesh in plain arrays: no vertex is shared, and each triangle's three vertices carry its normal.
/// Triangles are wound clockwise as seen from outside, Unity's front face.
/// </summary>
public sealed class WallMeshData
{
    public const int SubmeshCount = 5;
    public readonly List<Vector3> vertices = new List<Vector3>();
    public readonly List<Vector3> normals = new List<Vector3>();
    public readonly List<int>[] triangles = new List<int>[SubmeshCount];
    public readonly List<WallPart> parts = new List<WallPart>();

    public WallMeshData()
    {
        for (int i = 0; i < SubmeshCount; i++) triangles[i] = new List<int>();
    }

    public int TriangleCount
    {
        get
        {
            int n = 0;
            foreach (var t in triangles) n += t.Count / 3;
            return n;
        }
    }

    /// <summary>The solid a vertex belongs to.</summary>
    public WallPart PartOf(int vertex)
    {
        int lo = 0, hi = parts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (parts[mid].vertexStart <= vertex) lo = mid;
            else hi = mid - 1;
        }
        return parts[lo];
    }
}
