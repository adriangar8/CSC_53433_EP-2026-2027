using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>Tests of the deformation core of the sculpt brush (<see cref="MeshSculpt"/>), on generated UV spheres.</summary>
public class MeshSculptTests
{
    /// <summary>
    /// A UV sphere as an imported mesh has it: the seam column and the pole rows are separate vertices at the same position,
    /// so the brush has to weld them. Longitudes are 2πk/lon with lon even, so the sphere is symmetric about x = 0.
    /// </summary>
    static (Vector3[] vertices, int[] triangles) Sphere(Vector3 centre, float radius = 1f, int lat = 24, int lon = 48)
    {
        var v = new List<Vector3>();
        for (int i = 0; i <= lat; i++)
        {
            float theta = Mathf.PI * i / lat;
            for (int j = 0; j <= lon; j++)
            {
                float phi = 2f * Mathf.PI * j / lon;
                v.Add(centre + radius * new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi)));
            }
        }
        var t = new List<int>();
        for (int i = 0; i < lat; i++)
            for (int j = 0; j < lon; j++)
            {
                int a = i * (lon + 1) + j, b = a + 1, c = a + lon + 1, d = c + 1;
                t.AddRange(new[] { a, b, c, b, d, c });
            }
        return (v.ToArray(), t.ToArray());
    }

    /// <summary>An open, flat grid in the plane y = 0, its front faces up as Unity winds them (clockwise seen from +y).</summary>
    static (Vector3[] vertices, int[] triangles) Grid(int n = 40, float size = 2f)
    {
        var v = new List<Vector3>();
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++) v.Add(new Vector3(size * (i / (float)n - 0.5f), 0f, size * (j / (float)n - 0.5f)));
        var t = new List<int>();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                int a = i * (n + 1) + j, b = a + n + 1, c = a + 1, d = b + 1;      // b: next x, c: next z
                t.AddRange(new[] { a, b, c, b, d, c });
            }
        return (v.ToArray(), t.ToArray());
    }

    /// <summary>Two meshes in one, as one asset with two parts.</summary>
    static (Vector3[] vertices, int[] triangles) Join((Vector3[] v, int[] t) a, (Vector3[] v, int[] t) b) =>
        (a.v.Concat(b.v).ToArray(), a.t.Concat(b.t.Select(i => i + a.v.Length)).ToArray());

    static int Nearest(Vector3[] v, Vector3 p) => Enumerable.Range(0, v.Length).OrderBy(i => (v[i] - p).sqrMagnitude).First();

    static Vector3 OnSphere(float x, float y, float z) => new Vector3(x, y, z).normalized;

    static Vector3[] FaceNormals(Vector3[] v, int[] t)
    {
        var n = new Vector3[t.Length / 3];
        for (int f = 0; f < n.Length; f++)
            n[f] = Vector3.Cross(v[t[3 * f + 1]] - v[t[3 * f]], v[t[3 * f + 2]] - v[t[3 * f]]);
        return n;
    }

    [TestCase(false), TestCase(true)]
    public void Dent_KeepsTheVolume_AndRaisesARim(bool unityWinding)
    {
        var (v, t) = Sphere(Vector3.zero);
        if (unityWinding)                                                              // Unity's front faces wind clockwise
            for (int f = 0; f < t.Length; f += 3) (t[f + 1], t[f + 2]) = (t[f + 2], t[f + 1]);
        var sculpt = new MeshSculpt(v, t);
        float before = sculpt.Volume();
        Vector3 at = OnSphere(0.6f, 0.3f, 0.74f);
        int centre = Nearest(v, at);

        sculpt.Dent(at, -1, 0.5f, 0.2f);

        var after = sculpt.Vertices;
        Assert.That(Mathf.Abs(sculpt.Volume() - before) / before, Is.LessThan(0.01f), "volume kept within 1 %");
        Assert.That(after[centre].magnitude, Is.LessThan(0.95f), "the centre of the stroke goes in");
        Assert.That(after.Max(p => p.magnitude), Is.GreaterThan(1.001f), "a rim comes out around the hole");
    }

    [Test]
    public void LargeGrab_FlipsNoFace()
    {
        var (v, t) = Sphere(Vector3.zero);
        var before = FaceNormals(v, t);
        var sculpt = new MeshSculpt(v, t) { Mirror = false };                         // the stroke is on the mirror plane
        Vector3 at = new Vector3(0f, 0f, 1f);
        int grabbed = Nearest(v, at);

        // one brush radius along the surface: in one step, |∇f| · |move| = 1.54 > 1 would fold the faces ahead of the tool
        // (much longer drags bend the front past 90° without folding, which this check cannot tell apart)
        sculpt.Sweep(at, -1, 0.5f, new Vector3(0.5f, 0f, 0f), Vector3.forward, 0f);

        var after = sculpt.Vertices;
        Assert.That(after[grabbed].x - v[grabbed].x, Is.GreaterThan(0.45f), "the grabbed point follows the tool");
        var normals = FaceNormals(after, t);
        for (int f = 0; f < before.Length; f++)
            if (before[f].sqrMagnitude > 1e-12f)                                      // the pole rows have degenerate faces
                Assert.That(Vector3.Dot(before[f], normals[f]), Is.GreaterThan(0f), $"face {f} flipped");
    }

    [Test]
    public void SurfaceFalloff_DoesNotReachASeparatePart()
    {
        var a = Sphere(Vector3.zero);
        var (v, t) = Join(a, Sphere(new Vector3(2.1f, 0f, 0f)));                     // 0.1 apart: inside the brush radius in space
        var sculpt = new MeshSculpt(v, t) { Mirror = false };
        Vector3 at = new Vector3(1f, 0f, 0f);
        int hit = Enumerable.Range(0, t.Length / 3).First(f => t[3 * f] == Nearest(a.vertices, at));   // the clicked triangle, on sphere A

        sculpt.Sweep(at, hit, 0.8f, new Vector3(0f, 0.3f, 0f), Vector3.right, 30f);
        sculpt.Dent(at, hit, 0.8f, 0.2f);
        sculpt.Smooth(at, hit, 0.8f, 0.5f);

        var after = sculpt.Vertices;
        Assert.That(Enumerable.Range(0, a.vertices.Length).Any(i => after[i] != v[i]), "the brushed sphere changed");
        for (int i = a.vertices.Length; i < v.Length; i++)
            Assert.That(after[i], Is.EqualTo(v[i]), $"vertex {i} of the other sphere moved");
    }

    [Test]
    public void Mirror_MovesTheMirroredVertexByTheMirroredAmount()
    {
        var (v, t) = Sphere(Vector3.zero);
        var sculpt = new MeshSculpt(v, t);                                             // mirror is on by default
        Vector3 at = OnSphere(0.7f, 0.2f, 0.5f);

        sculpt.Sweep(at, -1, 0.4f, new Vector3(0.1f, 0.3f, 0.05f), at, 20f);
        sculpt.Dent(at, -1, 0.3f, 0.1f);

        var after = sculpt.Vertices;
        int moved = 0;
        for (int i = 0; i < v.Length; i++)
        {
            var m = new Vector3(-v[i].x, v[i].y, v[i].z);
            int j = Nearest(v, m);
            Vector3 di = after[i] - v[i], dj = after[j] - v[j];
            if (di.sqrMagnitude > 1e-8f) moved++;
            Assert.That((dj - new Vector3(-di.x, di.y, di.z)).magnitude, Is.LessThan(1e-4f), $"vertex {j} is not the mirror of vertex {i}");
        }
        Assert.That(moved, Is.GreaterThan(10), "the stroke moved vertices");
    }

    [Test]
    public void Mirror_AStrokeOnThePlaneMovesItOnce()
    {
        var (v, t) = Sphere(Vector3.zero);
        var sculpt = new MeshSculpt(v, t);
        Vector3 at = new Vector3(0f, 0f, -1f);                                         // on the mirror plane
        int grabbed = Nearest(v, at);

        sculpt.Sweep(at, -1, 0.4f, new Vector3(0f, 0f, -0.2f), Vector3.up, 0f);

        Vector3 moved = sculpt.Vertices[grabbed] - v[grabbed];
        Assert.That(moved.z, Is.EqualTo(-0.2f).Within(0.02f), "the point under the tool follows it once, not twice");
        Assert.That(Mathf.Abs(moved.x), Is.LessThan(1e-5f), "and stays on the plane");
    }

    [Test]
    public void BaseLock_KeepsTheBottomStill()
    {
        var (v, t) = Sphere(Vector3.zero);
        var sculpt = new MeshSculpt(v, t) { BaseLock = 0.4f };                        // the lowest point is at y = -1
        Vector3 at = OnSphere(0f, -0.8f, 0.6f);

        sculpt.Sweep(at, -1, 0.6f, new Vector3(0f, -0.3f, 0.2f), Vector3.up, 25f);
        sculpt.Dent(at, -1, 0.6f, 0.15f);
        sculpt.Smooth(at, -1, 0.6f, 0.8f);

        var after = sculpt.Vertices;
        int locked = 0, moved = 0;
        for (int i = 0; i < v.Length; i++)
        {
            if (v[i].y < -0.6f) { locked++; Assert.That(after[i], Is.EqualTo(v[i]), $"locked vertex {i} moved"); }
            else if (after[i] != v[i]) moved++;
        }
        Assert.That(locked, Is.GreaterThan(0));
        Assert.That(moved, Is.GreaterThan(0), "vertices above the lock still move");
    }

    [Test]
    public void BaseLock_GoesByTheOriginalHeight()
    {
        var (v, t) = Sphere(Vector3.zero);
        var sculpt = new MeshSculpt(v, t) { BaseLock = 0.4f, Mirror = false };      // locked: y < -0.6 in the mesh as given
        Vector3 at = OnSphere(0.7f, -0.45f, -0.55f);
        int k = Nearest(v, at);
        Assume.That(v[k].y, Is.GreaterThan(-0.6f));

        sculpt.Sweep(at, -1, 0.3f, new Vector3(0f, -0.3f, 0f), Vector3.up, 0f);
        var mid = sculpt.Vertices;
        Assert.That(mid[k].y, Is.LessThan(-0.6f), "swept below the lock height");
        sculpt.Sweep(mid[k], -1, 0.3f, new Vector3(0f, 0.3f, 0f), Vector3.up, 0f);

        var after = sculpt.Vertices;
        Assert.That(after[k].y, Is.GreaterThan(mid[k].y + 0.1f), "a point that started above the lock is not locked by its new height");
        for (int i = 0; i < v.Length; i++)
            if (v[i].y < -0.6f) Assert.That(after[i], Is.EqualTo(v[i]), $"locked vertex {i} moved");
    }

    [Test]
    public void Dent_OnAnOpenMesh_PushesIn_AndKeepsTheSweptVolume()
    {
        var (v, t) = Grid();
        var sculpt = new MeshSculpt(v, t) { Mirror = false };
        Assert.That(sculpt.Closed, Is.False);
        int centre = Nearest(v, Vector3.zero);

        sculpt.Dent(Vector3.zero, -1, 0.4f, 0.1f);

        var after = sculpt.Vertices;
        Assert.That(after[centre].y, Is.LessThan(-0.05f), "the centre goes in, away from the front faces");
        Assert.That(after.Max(p => p.y), Is.GreaterThan(1e-4f), "a rim comes out");
        float net = after.Sum(p => p.y), gross = after.Sum(p => Mathf.Abs(p.y));     // equal cells: Σ y is the volume under the plane
        Assert.That(Mathf.Abs(net), Is.LessThan(0.01f * gross), "the volume between the old and the new surface is kept");
        for (int i = 0; i < v.Length; i++)
            if (Mathf.Abs(v[i].x) > 0.9f || Mathf.Abs(v[i].z) > 0.9f) Assert.That(after[i], Is.EqualTo(v[i]), $"vertex {i} far from the stroke moved");
    }

    [Test]
    public void Smooth_LowersTheNoise()
    {
        var (v, t) = Sphere(Vector3.zero);
        for (int i = 0; i < v.Length; i++)                                             // noise from the position: equal on welded copies
            v[i] *= 1f + 0.03f * Mathf.Sin(37f * v[i].x + 11f * v[i].y) * Mathf.Cos(29f * v[i].z);
        var sculpt = new MeshSculpt(v, t);

        float Deviation(Vector3[] p)
        {
            float mean = p.Average(q => q.magnitude);
            return p.Average(q => Mathf.Abs(q.magnitude - mean));
        }
        float before = Deviation(v);
        for (int k = 0; k < 3; k++) sculpt.Smooth(new Vector3(0f, 0f, 1f), -1, 4f, 0.5f);

        Assert.That(Deviation(sculpt.Vertices), Is.LessThan(0.5f * before));
    }
}
