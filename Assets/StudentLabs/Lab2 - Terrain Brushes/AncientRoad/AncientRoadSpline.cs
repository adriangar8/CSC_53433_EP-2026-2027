using System.Collections.Generic;
using UnityEngine;

// Turns a jittery hand-drawn polyline into a smooth centreline (2D, x = world x, y = world z).
public static class AncientRoadSpline
{
    public static float Length(IList<Vector2> points)
    {
        float length = 0;
        for (int i = 1; i < points.Count; i++)
            length += Vector2.Distance(points[i - 1], points[i]);
        return length;
    }

    // Points every "step" metres of arc length along the polyline. Both endpoints are kept exactly,
    // so the step is adjusted slightly to fit a whole number of intervals.
    public static List<Vector2> Resample(IList<Vector2> points, float step)
    {
        var result = new List<Vector2>();
        if (points.Count == 0)
            return result;
        float length = Length(points);
        result.Add(points[0]);
        if (length < 1e-4f)
            return result;
        int intervals = Mathf.Max(1, Mathf.CeilToInt(length / Mathf.Max(step, 0.05f) - 1e-4f));
        float spacing = length / intervals;
        float walked = 0;       // arc length at the start of the current segment
        int segment = 1;
        for (int i = 1; i < intervals; i++)
        {
            float target = i * spacing;
            float segmentLength = Vector2.Distance(points[segment - 1], points[segment]);
            while (segment < points.Count - 1 && walked + segmentLength < target)
            {
                walked += segmentLength;
                segment++;
                segmentLength = Vector2.Distance(points[segment - 1], points[segment]);
            }
            float t = segmentLength > 1e-6f ? (target - walked) / segmentLength : 0;
            result.Add(Vector2.Lerp(points[segment - 1], points[segment], t));
        }
        result.Add(points[points.Count - 1]);
        return result;
    }

    // Moving average over a window of +-radius points; the window shrinks near the ends, so the
    // endpoints do not move. Removes the jitter of a hand-held mouse.
    public static List<Vector2> MovingAverage(IList<Vector2> points, int radius)
    {
        var result = new List<Vector2>(points.Count);
        for (int i = 0; i < points.Count; i++)
        {
            int r = Mathf.Min(radius, Mathf.Min(i, points.Count - 1 - i));
            Vector2 sum = Vector2.zero;
            for (int k = i - r; k <= i + r; k++)
                sum += points[k];
            result.Add(sum / (2 * r + 1));
        }
        return result;
    }

    // Centripetal Catmull-Rom spline through the control points (knot spacing |P(i+1) - P(i)|^0.5,
    // which never forms cusps or loops inside a segment), resampled every "step" metres.
    public static List<Vector2> CatmullRom(IList<Vector2> controls, float step)
    {
        if (controls.Count < 3)
            return Resample(controls, step);

        var dense = new List<Vector2> { controls[0] };
        int n = controls.Count;
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p1 = controls[i], p2 = controls[i + 1];
            // Phantom points beyond the ends, mirrored through the endpoint
            Vector2 p0 = i > 0 ? controls[i - 1] : 2 * p1 - p2;
            Vector2 p3 = i + 2 < n ? controls[i + 2] : 2 * p2 - p1;

            float t1 = Knot(p0, p1);
            float t2 = t1 + Knot(p1, p2);
            float t3 = t2 + Knot(p2, p3);
            int count = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(p1, p2) / (step * 0.25f)));
            for (int k = 1; k <= count; k++)
            {
                float t = t1 + (t2 - t1) * k / count;
                // Barry-Goldman pyramid: repeated linear interpolation
                Vector2 a1 = Mix(p0, p1, 0, t1, t);
                Vector2 a2 = Mix(p1, p2, t1, t2, t);
                Vector2 a3 = Mix(p2, p3, t2, t3, t);
                Vector2 b1 = Mix(a1, a2, 0, t2, t);
                Vector2 b2 = Mix(a2, a3, t1, t3, t);
                dense.Add(Mix(b1, b2, t1, t2, t));
            }
        }
        return Resample(dense, step);
    }

    static float Knot(Vector2 a, Vector2 b)
    {
        return Mathf.Max(1e-3f, Mathf.Sqrt(Vector2.Distance(a, b)));
    }

    static Vector2 Mix(Vector2 a, Vector2 b, float ta, float tb, float t)
    {
        return a + (b - a) * ((t - ta) / (tb - ta));
    }

    // Radius of the circle through three points (large for a straight line)
    public static float CircumRadius(Vector2 a, Vector2 b, Vector2 c)
    {
        float ab = Vector2.Distance(a, b), bc = Vector2.Distance(b, c), ca = Vector2.Distance(c, a);
        float cross = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
        if (cross < 1e-6f)
        {
            // collinear: straight ahead is fine, doubling back is the sharpest possible bend
            return Vector2.Dot(b - a, c - b) >= 0 ? 1e6f : 0f;
        }
        return ab * bc * ca / (2 * cross);
    }

    // Smallest bend radius, measured on points "span" samples apart
    public static float MinRadius(IList<Vector2> points, int span)
    {
        float min = 1e6f;
        for (int i = span; i < points.Count - span; i++)
            min = Mathf.Min(min, CircumRadius(points[i - span], points[i], points[i + span]));
        return min;
    }

    // Widens bends sharper than minRadius by pulling the offending points towards the middle of
    // their neighbours (a local Laplacian smoothing), until no bend is too sharp.
    public static void LimitCurvature(List<Vector2> points, float minRadius, int span)
    {
        int n = points.Count;
        if (minRadius <= 0 || n < 2 * span + 1)
            return;
        var next = new Vector2[n];
        var sharp = new bool[n];
        for (int iteration = 0; iteration < 600; iteration++)
        {
            bool any = false;
            for (int i = 0; i < n; i++)
                sharp[i] = false;
            for (int i = 1; i < n - 1; i++)
            {
                int s = Mathf.Min(span, Mathf.Min(i, n - 1 - i));
                if (CircumRadius(points[i - s], points[i], points[i + s]) < minRadius)
                {
                    any = true;
                    for (int k = Mathf.Max(1, i - s); k <= Mathf.Min(n - 2, i + s); k++)
                        sharp[k] = true;
                }
            }
            if (!any)
                return;
            for (int i = 1; i < n - 1; i++)
                next[i] = sharp[i] ? points[i] * 0.5f + (points[i - 1] + points[i + 1]) * 0.25f : points[i];
            for (int i = 1; i < n - 1; i++)
                points[i] = next[i];
        }
    }
}
