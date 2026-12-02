using System.Collections.Generic;
using UnityEngine;

/// <summary>An open or closed line on the ground, addressed by arc length s in metres.</summary>
public sealed class WallPolyline
{
    public readonly Vector2[] Points;
    public readonly bool Closed;
    public readonly float Length;
    readonly float[] cumulative; // arc length at the start of each segment, then the total

    public WallPolyline(IList<Vector2> points, bool closed)
    {
        Points = new Vector2[points.Count];
        points.CopyTo(Points, 0);
        Closed = closed && Points.Length >= 3;
        cumulative = new float[SegmentCount + 1];
        for (int i = 0; i < SegmentCount; i++) cumulative[i + 1] = cumulative[i] + (End(i) - Start(i)).magnitude;
        Length = cumulative[SegmentCount];
    }

    public int SegmentCount => Closed ? Points.Length : Mathf.Max(0, Points.Length - 1);
    public Vector2 Start(int i) => Points[i];
    public Vector2 End(int i) => Points[(i + 1) % Points.Length];
    public float SegmentStartS(int i) => cumulative[i];
    public float SegmentLength(int i) => cumulative[i + 1] - cumulative[i];
    public Vector2 SegmentDirection(int i) => (End(i) - Start(i)).normalized;

    /// <summary>Wraps s around a closed line, clamps it on an open one.</summary>
    public float WrapS(float s) => Length <= 0f ? 0f : Closed ? Mathf.Repeat(s, Length) : Mathf.Clamp(s, 0f, Length);

    public int SegmentAt(float s, out float t)
    {
        s = WrapS(s);
        int lo = 0, hi = SegmentCount - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (cumulative[mid] <= s) lo = mid;
            else hi = mid - 1;
        }
        float len = SegmentLength(lo);
        t = len > 1e-6f ? Mathf.Clamp01((s - cumulative[lo]) / len) : 0f;
        return lo;
    }

    public Vector2 PointAt(float s)
    {
        if (SegmentCount == 0) return Points.Length > 0 ? Points[0] : default;
        int i = SegmentAt(s, out float t);
        return Vector2.Lerp(Start(i), End(i), t);
    }

    public Vector2 TangentAt(float s) => SegmentDirection(SegmentAt(s, out _));

    /// <summary>Arc length of the point of the line nearest to p, and its distance.</summary>
    public float Project(Vector2 p, out float distance)
    {
        distance = float.MaxValue;
        float s = 0f;
        for (int i = 0; i < SegmentCount; i++)
        {
            float d = WallMath.DistanceToSegment(p, Start(i), End(i), out float t);
            if (d < distance) { distance = d; s = cumulative[i] + t * SegmentLength(i); }
        }
        return s;
    }

    /// <summary>True when two segments that are not neighbours cross or touch.</summary>
    public bool HasSelfIntersection() => WallStroke.FindCrossing(Points, Closed, out _, out _, out _);

    /// <summary>Turn angle at vertex i in degrees (0 = straight; 0 at the ends of an open line).</summary>
    public float TurnAngle(int i)
    {
        int n = Points.Length;
        if (!Closed && (i <= 0 || i >= n - 1)) return 0f;
        return Vector2.Angle(Points[i] - Points[(i + n - 1) % n], Points[(i + 1) % n] - Points[i]);
    }
}

/// <summary>Turns the raw points of a dragged stroke into a clean wall line.</summary>
public static class WallStroke
{
    const float MaxTurn = 150f; // sharper turns would fold the wall onto itself
    const float MinArea = 25f;

    public static List<Vector2> Deduplicate(IList<Vector2> points, float minSpacing)
    {
        var result = new List<Vector2>();
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (float.IsNaN(p.x + p.y) || float.IsInfinity(p.x + p.y)) continue;
            if (result.Count == 0 || (p - result[result.Count - 1]).magnitude >= minSpacing) result.Add(p);
        }
        return result;
    }

    /// <summary>
    /// True when the stroke returns to its start; the overshoot beyond the nearest approach is cut off.
    /// </summary>
    public static bool DetectClosure(List<Vector2> points, float closeDistance, float minPerimeter, out List<Vector2> trimmed)
    {
        trimmed = points;
        if (points.Count < 4) return false;
        var arc = new float[points.Count];
        for (int i = 1; i < points.Count; i++) arc[i] = arc[i - 1] + (points[i] - points[i - 1]).magnitude;
        float total = arc[points.Count - 1];
        int best = -1;
        float bestDistance = closeDistance;
        for (int i = 3; i < points.Count; i++)
        {
            if (arc[i] < Mathf.Max(minPerimeter, total * 0.7f)) continue;
            float d = (points[i] - points[0]).magnitude;
            if (d <= bestDistance) { bestDistance = d; best = i; }
        }
        if (best < 0) return false;
        // Drop the last point when it nearly coincides with the first.
        int count = bestDistance < 0.5f ? best : best + 1;
        trimmed = points.GetRange(0, count);
        return true;
    }

    /// <summary>Douglas-Peucker: keeps the points that stray more than epsilon from the chord.</summary>
    public static List<Vector2> DouglasPeucker(IList<Vector2> points, float epsilon)
    {
        var result = new List<Vector2>();
        if (points.Count < 3) { result.AddRange(points); return result; }
        var keep = new bool[points.Count];
        keep[0] = keep[points.Count - 1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, points.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            int far = -1;
            float max = epsilon;
            for (int i = a + 1; i < b; i++)
            {
                float d = WallMath.DistanceToSegment(points[i], points[a], points[b], out _);
                if (d > max) { max = d; far = i; }
            }
            if (far < 0) continue;
            keep[far] = true;
            stack.Push((a, far));
            stack.Push((far, b));
        }
        for (int i = 0; i < points.Count; i++) if (keep[i]) result.Add(points[i]);
        return result;
    }

    static List<Vector2> SimplifyLoop(List<Vector2> points, float epsilon)
    {
        int far = 0;
        for (int i = 1; i < points.Count; i++)
            if ((points[i] - points[0]).sqrMagnitude > (points[far] - points[0]).sqrMagnitude) far = i;
        var first = DouglasPeucker(points.GetRange(0, far + 1), epsilon);
        var rest = points.GetRange(far, points.Count - far);
        rest.Add(points[0]);
        var second = DouglasPeucker(rest, epsilon);
        for (int i = 1; i < second.Count - 1; i++) first.Add(second[i]);
        // The start of the stroke is arbitrary: drop it if it lies on a straight side.
        if (first.Count > 3 && WallMath.DistanceToSegment(first[0], first[first.Count - 1], first[1], out _) <= epsilon)
            first.RemoveAt(0);
        return first;
    }

    /// <summary>First pair of non-neighbouring segments that cross or touch.</summary>
    public static bool FindCrossing(IList<Vector2> p, bool closed, out int first, out int second, out Vector2 at)
    {
        int n = p.Count, segments = closed ? n : n - 1;
        for (int i = 0; i < segments; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % n];
            for (int j = i + 2; j < segments; j++)
            {
                if (closed && i == 0 && j == segments - 1) continue;
                Vector2 c = p[j], d = p[(j + 1) % n];
                if (Mathf.Max(a.x, b.x) < Mathf.Min(c.x, d.x) - 1e-3f || Mathf.Min(a.x, b.x) > Mathf.Max(c.x, d.x) + 1e-3f ||
                    Mathf.Max(a.y, b.y) < Mathf.Min(c.y, d.y) - 1e-3f || Mathf.Min(a.y, b.y) > Mathf.Max(c.y, d.y) + 1e-3f) continue;
                if (WallMath.SegmentsIntersect(a, b, c, d, out at)) { first = i; second = j; return true; }
            }
        }
        first = second = -1;
        at = default;
        return false;
    }

    static float Deviation(List<Vector2> p, int i, bool closed)
    {
        int n = p.Count;
        if (!closed && (i == 0 || i == n - 1)) return float.MaxValue;
        return WallMath.DistanceToSegment(p[i], p[(i + n - 1) % n], p[(i + 1) % n], out _);
    }

    static bool RemoveShortEdge(List<Vector2> p, bool closed, float minEdge)
    {
        if (p.Count <= (closed ? 3 : 2)) return false;
        int n = p.Count, segments = closed ? n : n - 1;
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % n;
            if ((p[j] - p[i]).magnitude >= minEdge) continue;
            float di = Deviation(p, i, closed), dj = Deviation(p, j, closed);
            p.RemoveAt(di < dj ? i : j);
            return true;
        }
        return false;
    }

    static bool RemoveReversal(List<Vector2> p, bool closed)
    {
        int n = p.Count;
        if (n < 3) return false;
        for (int i = closed ? 0 : 1; i < (closed ? n : n - 1); i++)
        {
            Vector2 incoming = p[i] - p[(i + n - 1) % n], outgoing = p[(i + 1) % n] - p[i];
            if (Vector2.Angle(incoming, outgoing) <= MaxTurn) continue;
            if (closed && n <= 3) return false;
            p.RemoveAt(i);
            return true;
        }
        return false;
    }

    static bool RemoveCrossing(List<Vector2> p, bool closed)
    {
        if (!FindCrossing(p, closed, out int i, out int j, out Vector2 x)) return false;
        // The vertices i+1 .. j form one loop, the others the second one.
        var inner = new List<Vector2> { x };
        for (int k = i + 1; k <= j; k++) inner.Add(p[k]);
        var outer = new List<Vector2>();
        for (int k = 0; k <= i; k++) outer.Add(p[k]);
        outer.Add(x);
        for (int k = j + 1; k < p.Count; k++) outer.Add(p[k]);
        var chosen = closed && Mathf.Abs(WallMath.SignedArea(inner)) > Mathf.Abs(WallMath.SignedArea(outer)) ? inner : outer;
        if (chosen.Count >= p.Count) chosen.RemoveAt(chosen == inner ? 0 : i + 1); // always shrink, so the repair ends
        p.Clear();
        p.AddRange(chosen);
        return true;
    }

    static void Repair(List<Vector2> p, bool closed, float minEdge)
    {
        for (int guard = 0; guard < 2000; guard++)
            if (!RemoveCrossing(p, closed) && !RemoveShortEdge(p, closed, minEdge) && !RemoveReversal(p, closed))
                return;
    }

    /// <summary>The clean wall line of a stroke, or null when the stroke is too short to be a wall.</summary>
    public static WallPolyline Process(IList<Vector2> raw, WallSettings settings)
    {
        var s = settings.Sanitized();
        var points = Deduplicate(raw, 0.25f);
        if (points.Count < 2) return null;
        float length = 0f;
        for (int i = 1; i < points.Count; i++) length += (points[i] - points[i - 1]).magnitude;
        float minLength = Mathf.Max(6f, 2f * s.minEdgeLength);
        if (length < minLength) return null;

        // A closed town must be large enough to hold a gate.
        float minPerimeter = 4f * (s.gateWidth + s.thickness);
        if (DetectClosure(points, s.closeDistance, minPerimeter, out var loop))
        {
            var ring = SimplifyLoop(loop, s.simplifyTolerance);
            Repair(ring, true, s.minEdgeLength);
            if (ring.Count >= 3 && Mathf.Abs(WallMath.SignedArea(ring)) >= MinArea)
            {
                if (WallMath.SignedArea(ring) < 0f) ring.Reverse();
                var closedLine = new WallPolyline(ring, true);
                if (closedLine.Length >= minPerimeter && !closedLine.HasSelfIntersection()) return closedLine;
            }
        }

        var open = DouglasPeucker(points, s.simplifyTolerance);
        Repair(open, false, s.minEdgeLength);
        if (s.flipOutside) open.Reverse();
        var line = new WallPolyline(open, false);
        return line.SegmentCount > 0 && line.Length >= minLength && !line.HasSelfIntersection() ? line : null;
    }
}
