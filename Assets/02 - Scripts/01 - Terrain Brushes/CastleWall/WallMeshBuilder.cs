using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the low-poly geometry of a planned wall. The stone is weathered by displacing every vertex with a 3D
/// fractal noise of its position, so faces that share an edge stay joined.
/// </summary>
public sealed class WallMeshBuilder
{
    readonly WallMeshData mesh = new WallMeshData();
    readonly WallSettings s;
    readonly Vector3 origin;
    WallPart part;

    WallMeshBuilder(WallSettings settings, Vector3 origin)
    {
        s = settings;
        this.origin = origin;
    }

    /// <param name="origin">World position of the object that will hold the mesh.</param>
    /// <param name="towers">False when a prefab stands in for the towers.</param>
    /// <param name="gatehouses">False when a prefab stands in for the gates.</param>
    public static WallMeshData Build(WallPlan plan, WallSettings settings, Vector3 origin, bool towers = true, bool gatehouses = true)
    {
        var b = new WallMeshBuilder(settings.Sanitized(), origin);
        foreach (var run in plan.runs)
            foreach (var panel in run.panels) b.Panel(panel);
        if (towers)
            foreach (var tower in plan.towers) b.Tower(tower);
        if (gatehouses)
            foreach (var gate in plan.gates)
                if (!gate.breach) b.Gatehouse(gate);
        return b.mesh;
    }

    // ------------------------------------------------------------------ primitives

    static Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);

    void Begin(string name, Vector3 centre)
    {
        part = new WallPart { name = name, centre = centre - origin, vertexStart = mesh.vertices.Count };
    }

    void End()
    {
        part.vertexCount = mesh.vertices.Count - part.vertexStart;
        if (part.vertexCount > 0) mesh.parts.Add(part);
    }

    Vector3 Weather(Vector3 p)
    {
        if (s.weathering <= 0f) return p;
        Vector3 q = p / 1.3f;
        return p + s.weathering * new Vector3(WallNoise.Fbm3(q, s.seed + 1, 2, 0.5f),
                                              0.5f * WallNoise.Fbm3(q, s.seed + 2, 2, 0.5f),
                                              WallNoise.Fbm3(q, s.seed + 3, 2, 0.5f)) * 1.5f;
    }

    /// <summary>Adds a triangle facing the side that <paramref name="outward"/> points to.</summary>
    void Triangle(WallSurface surface, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) (b, c) = (c, b);
        Vector3 va = Weather(a) - origin, vb = Weather(b) - origin, vc = Weather(c) - origin;
        Vector3 normal = Vector3.Cross(vb - va, vc - va);
        float size = Mathf.Sqrt(normal.x * normal.x + normal.y * normal.y + normal.z * normal.z);
        if (size < 1e-5f) return; // degenerate
        normal /= size;
        int i = mesh.vertices.Count;
        mesh.vertices.Add(va); mesh.vertices.Add(vb); mesh.vertices.Add(vc);
        mesh.normals.Add(normal); mesh.normals.Add(normal); mesh.normals.Add(normal);
        var list = mesh.triangles[(int)surface];
        list.Add(i); list.Add(i + 1); list.Add(i + 2);
    }

    /// <summary>The quad p00 p10 p11 p01, cut into nu x nv facets with varying diagonals.</summary>
    void Face(WallSurface surface, Vector3 p00, Vector3 p10, Vector3 p11, Vector3 p01, Vector3 outward, int nu = 1, int nv = 1)
    {
        Vector3 Point(int u, int v) =>
            Vector3.Lerp(Vector3.Lerp(p00, p10, u / (float)nu), Vector3.Lerp(p01, p11, u / (float)nu), v / (float)nv);
        for (int v = 0; v < nv; v++)
            for (int u = 0; u < nu; u++)
            {
                Vector3 a = Point(u, v), b = Point(u + 1, v), c = Point(u + 1, v + 1), d = Point(u, v + 1);
                Vector3 m = (a + c) * 0.5f;
                bool flip = (nu > 1 || nv > 1) && WallNoise.Hash01(Mathf.RoundToInt(m.x * 10f), Mathf.RoundToInt(m.y * 10f), Mathf.RoundToInt(m.z * 10f), s.seed) < 0.5f;
                if (flip)
                {
                    Triangle(surface, a, b, d, outward);
                    Triangle(surface, b, c, d, outward);
                }
                else
                {
                    Triangle(surface, a, b, c, outward);
                    Triangle(surface, a, c, d, outward);
                }
            }
    }

    /// <summary>A convex solid between two rings with the same number of corners, as one part.</summary>
    void Solid(string name, WallSurface sides, Vector3[] low, Vector3[] high, WallSurface? top, bool bottom)
    {
        int n = low.Length;
        Vector3 lowCentre = Vector3.zero, highCentre = Vector3.zero;
        for (int i = 0; i < n; i++) { lowCentre += low[i] / n; highCentre += high[i] / n; }
        Vector3 centre = (lowCentre + highCentre) * 0.5f;
        Begin(name, centre);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 mid = (low[i] + low[j] + high[i] + high[j]) * 0.25f;
            Vector3 along = (low[j] - low[i]) + (high[j] - high[i]);
            Vector3 outward = Vector3.Cross(along, Vector3.up);
            if (Vector3.Dot(outward, mid - centre) < 0f) outward = -outward;
            Face(sides, low[i], low[j], high[j], high[i], outward);
        }
        for (int i = 1; i + 1 < n; i++)
        {
            if (top.HasValue) Triangle(top.Value, high[0], high[i], high[i + 1], Vector3.up);
            if (bottom) Triangle(sides, low[0], low[i], low[i + 1], Vector3.down);
        }
        End();
    }

    /// <summary>A box with its length along a direction on the ground.</summary>
    void Box(string name, WallSurface surface, Vector2 centre, Vector2 along, float length, float depth, float y0, float y1, bool bottom = false)
    {
        Vector2 u = along * (length * 0.5f), v = WallMath.Outward(along) * (depth * 0.5f);
        Vector2[] plan = { centre - u - v, centre + u - v, centre + u + v, centre - u + v };
        var low = new Vector3[4];
        var high = new Vector3[4];
        for (int i = 0; i < 4; i++) { low[i] = At(plan[i], y0); high[i] = At(plan[i], y1); }
        Solid(name, surface, low, high, surface, bottom);
    }

    // ------------------------------------------------------------------ wall body

    void Panel(WallPanel p)
    {
        Vector2 d = (p.b - p.a).normalized, n = WallMath.Outward(d);
        float footHalf = s.HalfBase, topHalf = s.thickness * 0.5f;
        float length = (p.b - p.a).magnitude;
        // Constant facet counts across the thickness and the height keep neighbouring panels joined.
        int nu = Mathf.Max(1, Mathf.CeilToInt(length / s.facetSize));
        int nv = Mathf.Max(1, Mathf.CeilToInt((s.height + s.footing) / s.facetSize));
        int nw = Mathf.Max(1, Mathf.CeilToInt(s.thickness / s.facetSize));

        Vector3 oa = At(p.a + p.miterA * footHalf, p.bottomA), ob = At(p.b + p.miterB * footHalf, p.bottomB);
        Vector3 ia = At(p.a - p.miterA * footHalf, p.bottomA), ib = At(p.b - p.miterB * footHalf, p.bottomB);
        Vector3 oat = At(p.a + p.miterA * topHalf, p.topA), obt = At(p.b + p.miterB * topHalf, p.topB);
        Vector3 iat = At(p.a - p.miterA * topHalf, p.topA), ibt = At(p.b - p.miterB * topHalf, p.topB);

        Vector2 mid = (p.a + p.b) * 0.5f;
        var stone = WallNoise.Hash01(Mathf.RoundToInt(mid.x * 3f), Mathf.RoundToInt(mid.y * 3f), s.seed, 17) < 0.3f
            ? WallSurface.StoneShade : WallSurface.Stone;
        Begin("panel", (oa + ob + ia + ib + oat + obt + iat + ibt) / 8f);
        Face(stone, oa, ob, obt, oat, At(n, 0f), nu, nv);
        Face(stone, ib, ia, iat, ibt, At(-n, 0f), nu, nv);
        Face(WallSurface.Walkway, oat, obt, ibt, iat, Vector3.up, nu, nw);
        if (p.capA) Face(stone, ia, oa, oat, iat, At(-d, 0f), nw, nv);
        if (p.capB) Face(stone, ob, ib, ibt, obt, At(d, 0f), nw, nv);
        End();

        // Parapet along the outer edge.
        float inner = topHalf - s.parapetThickness;
        Vector2 a0 = p.a + p.miterA * topHalf, b0 = p.b + p.miterB * topHalf;
        Vector2 b1 = p.b + p.miterB * inner, a1 = p.a + p.miterA * inner;
        float h = s.parapetHeight;
        Vector3[] low = { At(a0, p.topA), At(b0, p.topB), At(b1, p.topB), At(a1, p.topA) };
        Vector3[] high = { At(a0, p.topA + h), At(b0, p.topB + h), At(b1, p.topB + h), At(a1, p.topA + h) };
        Solid("parapet", stone, low, high, WallSurface.Walkway, false);

        // Merlons, evenly spread over the panel.
        int count = Mathf.Max(1, Mathf.FloorToInt((length + s.merlonGap) / (s.merlonWidth + s.merlonGap)));
        float spacing = length / count, width = Mathf.Min(s.merlonWidth, spacing * 0.65f);
        for (int k = 0; k < count; k++)
        {
            float t = (k + 0.5f) / count;
            Vector2 c = Vector2.Lerp(p.a, p.b, t) + n * (topHalf - s.parapetThickness * 0.5f);
            Merlon(c, d, width, s.parapetThickness, Mathf.Lerp(p.topA, p.topB, t) + h - Mathf.Abs(p.topB - p.topA) * width / length * 0.5f);
        }
    }

    void Merlon(Vector2 c, Vector2 along, float width, float depth, float y)
    {
        int x = Mathf.RoundToInt(c.x * 7f), z = Mathf.RoundToInt(c.y * 7f);
        if (WallNoise.Hash01(x, z, s.seed, 41) < s.damage * 0.35f) return; // fallen
        float height = s.merlonHeight;
        if (WallNoise.Hash01(x, z, s.seed, 43) < s.damage * 0.5f) height *= 0.3f + 0.5f * WallNoise.Hash01(x, z, s.seed, 47);
        Box("merlon", WallSurface.Stone, c, along, width, depth, y, y + height);
    }

    // ------------------------------------------------------------------ towers

    Vector3[] Ring(WallTower t, float radius, float y)
    {
        var ring = new Vector3[s.towerSides];
        for (int k = 0; k < ring.Length; k++)
        {
            float a = t.angle + 2f * Mathf.PI * k / ring.Length;
            ring[k] = At(t.centre + radius * new Vector2(Mathf.Cos(a), Mathf.Sin(a)), y);
        }
        return ring;
    }

    /// <summary>One band of a tower's side, cut into facets.</summary>
    void Drum(string name, Vector3[] low, Vector3[] high)
    {
        Vector3 centre = Vector3.zero;
        for (int k = 0; k < low.Length; k++) centre += (low[k] + high[k]) / (2f * low.Length);
        Begin(name, centre);
        int nv = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(high[0].y - low[0].y) / s.facetSize));
        int nu = Mathf.Max(1, Mathf.CeilToInt((low[1] - low[0]).magnitude / s.facetSize));
        for (int k = 0; k < low.Length; k++)
        {
            int j = (k + 1) % low.Length;
            Vector3 outward = (low[k] + low[j]) * 0.5f - centre;
            outward.y = 0f;
            Face(WallSurface.Stone, low[k], low[j], high[j], high[k], outward, nu, nv);
        }
        End();
    }

    void Tower(WallTower t)
    {
        float foot = t.radius, shaft = Mathf.Max(foot - Mathf.Max(s.batter, 0.2f), 0.5f);
        float plinth = Mathf.Min(t.ground + 1.2f, t.top - 1f);
        float corbel = t.top - 0.45f;
        Drum("tower foot", Ring(t, foot, t.bottom), Ring(t, shaft, plinth));
        Drum("tower shaft", Ring(t, shaft, plinth), Ring(t, shaft, corbel));
        Solid("tower corbel", WallSurface.StoneShade, Ring(t, foot, corbel), Ring(t, foot, t.top), WallSurface.Walkway, true);

        // Arrow slits.
        float slitY = t.ground + (t.top - t.ground) * 0.5f;
        for (int k = 0; k < s.towerSides; k += 2)
        {
            float a = t.angle + 2f * Mathf.PI * (k + 0.5f) / s.towerSides;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float apothem = shaft * Mathf.Cos(Mathf.PI / s.towerSides);
            Box("slit", WallSurface.Wood, t.centre + dir * apothem, new Vector2(-dir.y, dir.x), 0.18f, 0.1f, slitY, slitY + 0.9f, true);
        }

        if (t.roofed) Roof(t);
        else
        {
            var outer = Ring(t, foot, 0f);
            var inner = Ring(t, foot - s.parapetThickness, 0f);
            float y0 = t.top, y1 = t.top + s.parapetHeight;
            for (int k = 0; k < s.towerSides; k++)
            {
                int j = (k + 1) % s.towerSides;
                Vector3[] plan = { outer[k], outer[j], inner[j], inner[k] };
                var low = new Vector3[4];
                var high = new Vector3[4];
                for (int i = 0; i < 4; i++) { low[i] = new Vector3(plan[i].x, y0, plan[i].z); high[i] = new Vector3(plan[i].x, y1, plan[i].z); }
                Solid("tower parapet", WallSurface.Stone, low, high, WallSurface.Walkway, false);
                Vector3 side = (outer[j] - outer[k] + inner[j] - inner[k]) * 0.5f;
                Vector3 c = (outer[k] + outer[j] + inner[j] + inner[k]) * 0.25f;
                Vector2 along = new Vector2(side.x, side.z).normalized;
                Merlon(new Vector2(c.x, c.z), along, Mathf.Min(s.merlonWidth, side.magnitude * 0.55f), s.parapetThickness * 0.9f, y1);
            }
        }
    }

    void Roof(WallTower t)
    {
        var eave = Ring(t, t.radius + 0.35f, t.top + 0.02f);
        float height = s.roofHeight * (0.9f + 0.25f * WallNoise.Hash01(Mathf.RoundToInt(t.centre.x), Mathf.RoundToInt(t.centre.y), s.seed, 53));
        Vector3 apex = At(t.centre, t.top + height);
        Vector3 centre = At(t.centre, t.top + height * 0.25f);
        Begin("roof", centre);
        for (int k = 0; k < eave.Length; k++)
        {
            Vector3 a = eave[k], b = eave[(k + 1) % eave.Length];
            Triangle(WallSurface.Roof, a, b, apex, (a + b + apex) / 3f - centre);
        }
        for (int k = 1; k + 1 < eave.Length; k++) Triangle(WallSurface.Wood, eave[0], eave[k], eave[k + 1], Vector3.down);
        End();
        // A pennant in the kingdom's roof colour.
        Box("pole", WallSurface.Wood, t.centre, Vector2.right, 0.1f, 0.1f, apex.y - 0.3f, apex.y + 1.4f);
        Box("pennant", WallSurface.Roof, t.centre + new Vector2(0.5f, 0f), Vector2.right, 0.9f, 0.05f, apex.y + 0.85f, apex.y + 1.35f, true);
    }

    // ------------------------------------------------------------------ gatehouse

    void Gatehouse(WallGate g)
    {
        float level = s.stepHeight > 0f ? Mathf.Round(g.ground / s.stepHeight) * s.stepHeight : g.ground;
        float under = g.ground + s.gateHeight;
        float over = Mathf.Max(level + s.height, under + 1.2f);
        float depth = s.thickness + 0.3f;
        Box("lintel", WallSurface.Stone, g.centre, g.tangent, 2f * g.CutHalf, depth, under, over, true);

        float length = g.width + 0.4f;
        int count = Mathf.Max(2, Mathf.FloorToInt((length + s.merlonGap) / (s.merlonWidth + s.merlonGap)));
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 edge = g.centre + g.outward * (side * (depth * 0.5f - s.parapetThickness * 0.5f));
            Box("gate parapet", WallSurface.StoneShade, edge, g.tangent, length, s.parapetThickness, over, over + s.parapetHeight);
            for (int k = 0; k < count; k++)
                Merlon(edge + g.tangent * (length * ((k + 0.5f) / count - 0.5f)), g.tangent,
                       Mathf.Min(s.merlonWidth, length / count * 0.65f), s.parapetThickness, over + s.parapetHeight);
        }

        // Corbelled arch: a wedge in each upper corner of the passage.
        float wedge = Mathf.Min(1f, g.width * 0.22f);
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 jamb = g.centre + g.tangent * (side * g.width * 0.5f);
            Vector2 inward = g.tangent * (-side * wedge);
            Vector2 across = g.outward * (depth * 0.45f);
            Vector3[] front = { At(jamb + across, under - 0.7f), At(jamb + across, under), At(jamb + inward + across, under) };
            Vector3[] back = { At(jamb - across, under - 0.7f), At(jamb - across, under), At(jamb + inward - across, under) };
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < 3; i++) centre += (front[i] + back[i]) / 6f;
            Begin("arch", centre);
            Triangle(WallSurface.StoneShade, front[0], front[1], front[2], At(g.outward, 0f));
            Triangle(WallSurface.StoneShade, back[0], back[1], back[2], At(-g.outward, 0f));
            for (int i = 0; i < 3; i++)
            {
                int j = (i + 1) % 3;
                Vector3 mid = (front[i] + front[j] + back[i] + back[j]) * 0.25f;
                Vector3 normal = Vector3.Cross(front[j] - front[i], back[i] - front[i]);
                if (Vector3.Dot(normal, mid - centre) < 0f) normal = -normal;
                Face(WallSurface.StoneShade, front[i], front[j], back[j], back[i], normal);
            }
            End();
        }

        // The raised portcullis.
        int bars = Mathf.Max(2, Mathf.FloorToInt(g.width / 0.65f));
        Vector2 plane = g.centre + g.outward * (depth * 0.25f);
        for (int k = 0; k < bars; k++)
            Box("portcullis bar", WallSurface.Wood, plane + g.tangent * (g.width * ((k + 0.5f) / bars - 0.5f)), g.tangent,
                0.12f, 0.12f, under - 0.4f, under + 0.05f, true);
        Box("portcullis beam", WallSurface.Wood, plane, g.tangent, g.width * 0.96f, 0.14f, under - 0.2f, under - 0.08f, true);
    }
}
