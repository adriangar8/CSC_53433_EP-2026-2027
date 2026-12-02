using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One opening in a wall, on a straight piece of the wall line.</summary>
[Serializable]
public struct WallGate
{
    /// <summary>Middle of the opening on the ground plane (x, z).</summary>
    public Vector2 centre;
    /// <summary>Unit direction along the wall.</summary>
    public Vector2 tangent;
    /// <summary>Unit direction through the gate, towards the outside.</summary>
    public Vector2 outward;
    /// <summary>Clear width of the opening, in metres.</summary>
    public float width;
    /// <summary>Radius of the two flank towers; for a plain breach, the half thickness of the wall.</summary>
    public float flankRadius;
    /// <summary>A plain gap without a gatehouse.</summary>
    public bool breach;
    /// <summary>World height of the ground in the middle of the opening.</summary>
    public float ground;

    /// <summary>Distance from the centre to where the wall body stops on either side.</summary>
    public float CutHalf => width * 0.5f + flankRadius;
    /// <summary>Half length of the straight piece of line reserved for this gate.</summary>
    public float ChordHalf => width * 0.5f + 2f * flankRadius + 0.2f;
    /// <summary>Half depth of the passage that must stay free, in front of and behind the gate.</summary>
    public const float ApproachDepth = 4.5f;

    /// <summary>Distance from the segment ab to the passage through this gate (0 when it runs into it).</summary>
    public float PassageDistance(Vector2 a, Vector2 b)
    {
        Vector2 p = Local(a), q = Local(b);
        float x = width * 0.5f, y = ApproachDepth;
        if (Mathf.Abs(p.x) <= x && Mathf.Abs(p.y) <= y) return 0f;
        var c0 = new Vector2(-x, -y);
        var c1 = new Vector2(x, -y);
        var c2 = new Vector2(x, y);
        var c3 = new Vector2(-x, y);
        return Mathf.Min(Mathf.Min(WallMath.SegmentDistance(p, q, c0, c1), WallMath.SegmentDistance(p, q, c1, c2)),
                         Mathf.Min(WallMath.SegmentDistance(p, q, c2, c3), WallMath.SegmentDistance(p, q, c3, c0)));
    }

    Vector2 Local(Vector2 p) => new Vector2(Vector2.Dot(p - centre, tangent), Vector2.Dot(p - centre, outward));
}

/// <summary>The drawn line with its gates cut in as straight segments; the fractal deformation starts from it.</summary>
public sealed class WallBaseLine
{
    public Vector2[] points;
    public bool closed;
    /// <summary>Per segment: it is the straight chord of a gate.</summary>
    public bool[] gateSegment;
    /// <summary>Per point: a drawn corner that deserves a tower.</summary>
    public bool[] corner;
    public List<WallGate> gates = new List<WallGate>();
    public int SegmentCount => closed ? points.Length : points.Length - 1;
}

/// <summary>Chooses where gates go and cuts them into the line.</summary>
public static class WallGatePlanner
{
    struct Placement
    {
        public float s, half;
        public WallGate gate;
        public bool straight;
    }

    /// <param name="path">The clean drawn line.</param>
    /// <param name="requested">Wanted gate positions, as arc length on the path.</param>
    /// <param name="minimum">Add automatic gates up to this many (closed loops).</param>
    /// <param name="ground">World ground height at a point, or null.</param>
    /// <param name="resolved">Receives the arc length of every gate that was placed.</param>
    public static WallBaseLine Resolve(WallPolyline path, IList<float> requested, int minimum, WallSettings s,
                                       Func<Vector2, float> ground, List<string> warnings, List<float> resolved)
    {
        var accepted = new List<Placement>();
        bool breach = !s.towers;
        if (requested != null)
            foreach (float wanted in requested)
            {
                if (TryPlace(path, wanted, s, breach, true, ground, accepted, out var p) || TryPlace(path, wanted, s, true, true, ground, accepted, out p) ||
                    TryPlace(path, wanted, s, true, false, ground, accepted, out p))
                {
                    accepted.Add(p);
                    if (p.gate.breach && !breach) warnings.Add("Not enough room for a gatehouse: a plain breach was cut instead.");
                }
                else warnings.Add("No room (or only water) for the gate at " + path.PointAt(wanted) + ".");
            }

        while (accepted.Count < minimum)
        {
            // Only the first gate may be forced into a cramped place: extra ones are then left out.
            if (!Best(path, s, breach, true, ground, accepted, out var p) && !Best(path, s, true, true, ground, accepted, out p) &&
                (accepted.Count > 0 || !Best(path, s, true, false, ground, accepted, out p))) break;
            accepted.Add(p);
            if (p.gate.breach && !breach) warnings.Add("Not enough room for a gatehouse: a plain breach was cut instead.");
        }

        // A closed town must never be sealed: ignore water as a last resort.
        if (path.Closed && accepted.Count == 0 && minimum > 0)
        {
            if (Best(path, s, true, false, null, accepted, out var p))
            {
                accepted.Add(p);
                warnings.Add("The only possible opening of this loop lies in water.");
            }
            else warnings.Add("The loop is too small or too contorted for an opening: it is sealed.");
        }
        if (path.Closed && accepted.Count < minimum && accepted.Count > 0)
            warnings.Add("Only " + accepted.Count + " of " + minimum + " gates fit on this loop.");

        resolved.Clear();
        foreach (var p in accepted) resolved.Add(p.s);
        return Cut(path, accepted, s);
    }

    static float ArcDistance(WallPolyline path, float a, float b)
    {
        float d = Mathf.Abs(a - b);
        return path.Closed ? Mathf.Min(d, path.Length - d) : d;
    }

    static bool IsCorner(WallPolyline path, int vertex, WallSettings s)
    {
        if (!path.Closed && (vertex <= 0 || vertex >= path.Points.Length - 1)) return false;
        return path.TurnAngle(vertex % path.Points.Length) >= s.cornerAngle;
    }

    /// <param name="strict">Refuse places where the drawn line itself runs into the passage.</param>
    static bool TryPlace(WallPolyline path, float at, WallSettings s, bool breach, bool strict, Func<Vector2, float> ground,
                         List<Placement> others, out Placement placement)
    {
        placement = default;
        var gate = new WallGate { width = s.gateWidth, breach = breach, flankRadius = breach ? s.HalfBase : s.towerRadius };
        float need = 2f * gate.ChordHalf, length = path.Length;
        if (length < need * (path.Closed ? 1.6f : 1f)) return false;
        at = path.WrapS(at);
        if (!path.Closed) at = Mathf.Clamp(at, need * 0.5f, length - need * 0.5f);

        // Preferred: the gate fits on one drawn edge, so the corners (and their towers) survive.
        int i = path.SegmentAt(at, out _);
        float start = path.SegmentStartS(i), edge = path.SegmentLength(i);
        float pad = breach ? 0.3f : s.towerRadius + 0.3f;
        bool endAtStart = !path.Closed && i == 0, endAtEnd = !path.Closed && i == path.SegmentCount - 1;
        float padStart = IsCorner(path, i, s) || (endAtStart && s.endTowers && !breach) ? pad : 0f;
        float padEnd = IsCorner(path, i + 1, s) || (endAtEnd && s.endTowers && !breach) ? pad : 0f;
        float half = need * 0.5f;
        bool straight = edge >= need + padStart + padEnd;
        if (straight) at = Mathf.Clamp(at, start + padStart + half, start + edge - padEnd - half);
        else
        {
            // Otherwise a chord replaces the bent stretch around the position.
            float limit = Mathf.Min(length * (path.Closed ? 0.4f : 0.5f), need * 1.5f);
            while ((path.PointAt(at + half) - path.PointAt(at - half)).magnitude < need - 1e-3f)
            {
                half += 0.25f;
                if (half > limit) return false;
                if (!path.Closed) at = Mathf.Clamp(at, half, length - half);
            }
        }

        float used = 2f * half;
        foreach (var o in others)
        {
            if (ArcDistance(path, at, o.s) < half + o.half + 1f) return false;
            used += 2f * o.half;
        }
        if (path.Closed && used > length * 0.75f) return false;

        Vector2 a = path.PointAt(at - half), b = path.PointAt(at + half);
        gate.tangent = (b - a).normalized;
        gate.outward = WallMath.Outward(gate.tangent);
        gate.centre = (a + b) * 0.5f;
        if (!straight && ChordCrosses(path, at, half, a, b)) return false;
        foreach (var o in others)
            if ((o.gate.centre - gate.centre).magnitude < gate.ChordHalf + o.gate.ChordHalf) return false;
        if (strict && PassageObstructed(path, at, half, gate, s.HalfBase)) return false;
        if (ground != null)
        {
            gate.ground = ground(gate.centre);
            if (s.waterMode == WallWaterMode.Skip)
                for (float u = -1f; u <= 1f; u += 0.5f)
                    if (ground(gate.centre + gate.tangent * (u * gate.CutHalf)) < s.waterLevel) return false;
        }
        placement = new Placement { s = path.WrapS(at), half = half, gate = gate, straight = straight };
        return true;
    }

    /// <summary>Does the rest of the line come into the passage through the gate?</summary>
    static bool PassageObstructed(WallPolyline path, float at, float half, WallGate gate, float halfBase)
    {
        float rest = path.Length - 2f * half;
        int steps = Mathf.Max(1, Mathf.CeilToInt(rest));
        for (int k = 0; k < steps; k++)
        {
            float from = at + half + rest * k / steps, to = at + half + rest * (k + 1) / steps;
            // An open line does not wrap around its ends.
            if (!path.Closed)
            {
                from = at + half + rest * k / steps;
                if (from >= path.Length) from -= path.Length;
                to = from + rest / steps;
                if (to > path.Length) continue;
            }
            if (gate.PassageDistance(path.PointAt(from), path.PointAt(to)) < halfBase) return true;
        }
        return false;
    }

    /// <summary>Does the chord run into the rest of the line?</summary>
    static bool ChordCrosses(WallPolyline path, float at, float half, Vector2 a, Vector2 b)
    {
        Vector2 inset = (b - a).normalized * 0.05f;
        float from = at + half + 0.1f;
        float span = path.Closed ? path.Length - 2f * half - 0.2f : 0f;
        if (path.Closed) return StretchCrosses(path, from, from + span, a + inset, b - inset);
        return StretchCrosses(path, 0f, at - half - 0.1f, a + inset, b - inset) ||
               StretchCrosses(path, from, path.Length, a + inset, b - inset);
    }

    static bool StretchCrosses(WallPolyline path, float from, float to, Vector2 a, Vector2 b)
    {
        if (to <= from) return false;
        int steps = Mathf.CeilToInt(to - from);
        Vector2 previous = path.PointAt(from);
        for (int k = 1; k <= steps; k++)
        {
            Vector2 next = path.PointAt(from + (to - from) * k / steps);
            if (WallMath.SegmentsIntersect(previous, next, a, b, out _)) return true;
            previous = next;
        }
        return false;
    }

    /// <summary>The best automatic gate: faces the target, sits on a straight, level, dry edge, far from other gates.</summary>
    static bool Best(WallPolyline path, WallSettings s, bool breach, bool strict, Func<Vector2, float> ground, List<Placement> others, out Placement best)
    {
        best = default;
        float bestScore = float.MinValue;
        for (float at = 0f; at < path.Length; at += 1f)
        {
            if (!TryPlace(path, at, s, breach, false, ground, others, out var p)) continue;
            float score = p.straight ? 2f : 2f - 2f * (p.half / p.gate.ChordHalf);
            int i = path.SegmentAt(p.s, out float t);
            score -= 0.3f * Mathf.Abs(t - 0.5f);
            score += Mathf.Min(path.SegmentLength(i), 40f) * 0.01f;
            if (others.Count == 0)
            {
                if (s.gatesFaceTarget) score += 4f * Vector2.Dot(p.gate.outward, (s.gateTarget - p.gate.centre).normalized);
            }
            else
            {
                float nearest = float.MaxValue;
                foreach (var o in others) nearest = Mathf.Min(nearest, ArcDistance(path, p.s, o.s));
                score += 8f * Mathf.Min(1f, nearest * (others.Count + 1) / path.Length);
            }
            if (ground != null)
            {
                Vector2 side = p.gate.tangent * p.gate.CutHalf;
                score -= 0.5f * Mathf.Abs(ground(p.gate.centre + side) - ground(p.gate.centre - side));
                Vector2 through = p.gate.outward * 4f;
                score -= 0.3f * Mathf.Abs(ground(p.gate.centre + through) - ground(p.gate.centre - through));
            }
            // Coarse comparison, so that tiny height differences do not move the gate.
            score = Mathf.Round(score * 20f) / 20f;
            if (score <= bestScore || (strict && PassageObstructed(path, p.s, p.half, p.gate, s.HalfBase))) continue;
            bestScore = score;
            best = p;
        }
        return bestScore > float.MinValue;
    }

    static WallBaseLine Cut(WallPolyline path, List<Placement> gates, WallSettings s)
    {
        var points = new List<Vector2>();
        var corner = new List<bool>();
        var outgoingGate = new List<bool>(); // the segment leaving this point is a gate chord

        void Add(Vector2 p, bool isCorner, bool gate)
        {
            int last = points.Count - 1;
            if (last >= 0 && (points[last] - p).magnitude < 0.05f)
            {
                outgoingGate[last] = gate;
                corner[last] |= isCorner;
                return;
            }
            points.Add(p);
            corner.Add(isCorner);
            outgoingGate.Add(gate);
        }

        var sorted = new List<Placement>(gates);
        sorted.Sort((x, y) => path.WrapS(x.s - x.half).CompareTo(path.WrapS(y.s - y.half)));
        int n = path.Points.Length;

        if (sorted.Count == 0)
            for (int i = 0; i < n; i++) Add(path.Points[i], IsCorner(path, i, s), false);
        else if (path.Closed)
        {
            for (int g = 0; g < sorted.Count; g++)
            {
                var gate = sorted[g];
                var next = sorted[(g + 1) % sorted.Count];
                float end = path.WrapS(gate.s + gate.half);
                float gap = Mathf.Repeat(path.WrapS(next.s - next.half) - end, path.Length);
                Add(path.PointAt(gate.s - gate.half), false, true);
                Add(path.PointAt(end), false, false);
                var between = new List<(float, int)>();
                for (int i = 0; i < n; i++)
                {
                    float d = Mathf.Repeat(path.SegmentStartS(i) - end, path.Length);
                    if (d > 0.05f && d < gap - 0.05f) between.Add((d, i));
                }
                between.Sort();
                foreach (var (_, i) in between) Add(path.Points[i], IsCorner(path, i, s), false);
            }
            // The walk ends where it began: merge a repeated point.
            if (points.Count > 3 && (points[points.Count - 1] - points[0]).magnitude < 0.05f)
            {
                points.RemoveAt(points.Count - 1);
                corner.RemoveAt(corner.Count - 1);
                outgoingGate.RemoveAt(outgoingGate.Count - 1);
            }
        }
        else
        {
            float cursor = -1f;
            int vertex = 0;
            foreach (var gate in sorted)
            {
                float from = gate.s - gate.half, to = gate.s + gate.half;
                for (; vertex < n && PointS(path, vertex) < from - 0.05f; vertex++)
                    if (PointS(path, vertex) > cursor + 0.05f) Add(path.Points[vertex], IsCorner(path, vertex, s), false);
                Add(path.PointAt(from), false, true);
                Add(path.PointAt(to), false, false);
                cursor = to;
            }
            for (; vertex < n; vertex++)
                if (PointS(path, vertex) > cursor + 0.05f) Add(path.Points[vertex], IsCorner(path, vertex, s), false);
        }

        var line = new WallBaseLine { points = points.ToArray(), closed = path.Closed, corner = corner.ToArray() };
        line.gateSegment = new bool[line.SegmentCount];
        for (int i = 0; i < line.gateSegment.Length; i++) line.gateSegment[i] = outgoingGate[i];
        foreach (var p in sorted) line.gates.Add(p.gate);
        return line;
    }

    static float PointS(WallPolyline path, int vertex) => vertex >= path.SegmentCount ? path.Length : path.SegmentStartS(vertex);
}
