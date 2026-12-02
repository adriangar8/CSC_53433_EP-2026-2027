using System.Collections.Generic;
using UnityEngine;

// A height the road must have at one centreline sample (junction with another road, end of the road)
public struct AncientRoadPin
{
    public int index;
    public float height;

    public AncientRoadPin(int index, float height)
    {
        this.index = index;
        this.height = height;
    }
}

// A stretch of the centreline carried by a bridge: from abutment sample "start" to abutment "end"
public class AncientRoadSpan
{
    public int start, end;
    public bool complete;
}

public class AncientRoadProfileResult
{
    public float[] design;                                    // height of the carriageway edges
    public List<AncientRoadSpan> spans = new List<AncientRoadSpan>();
    public List<string> warnings = new List<string>();
    public int rejectedPins;
    public float cutShare;                                    // the cut / fill mix that was used
}

// The longitudinal profile: from the ground height along the centreline to the road height.
//
//   1. water crossings become bridge decks (straight, high enough above the water)
//   2. Gaussian smoothing:      g_s = g * N(0, sigma)
//   3. grade limit G with cut and fill:
//        U(s) = min over t of ( g_s(t) + G |s - t| )     highest G-Lipschitz curve below the ground (all cut)
//        L(s) = max over t of ( g_s(t) - G |s - t| )     lowest  G-Lipschitz curve above the ground (all fill)
//        z    = b U + (1 - b) L                          also G-Lipschitz, for any b in [0, 1]
//      auto balance: b = F / (C + F) with C = sum(g_s - U), F = sum(L - g_s), so that sum(z - g_s) = 0
//   4. pins p_k (bridges, junctions, ends): clamp z between
//        max_k ( p_k - G |s - s_k| )   and   min_k ( p_k + G |s - s_k| )
//      which keeps the grade limit. A pin that no road of grade G can reach together with the earlier
//      ones is rejected.
public static class AncientRoadProfile
{
    // Gaussian filter of evenly spaced samples. The signal is continued beyond each end by point
    // reflection (2 z_end - z), so the end values and straight slopes are preserved.
    public static float[] Smooth(float[] z, float step, float sigma)
    {
        int n = z.Length;
        var result = (float[])z.Clone();
        if (sigma <= 0 || step <= 0 || n < 3)
            return result;
        int radius = Mathf.Min(n - 1, Mathf.CeilToInt(3 * sigma / step));
        var weight = new float[radius + 1];
        for (int k = 0; k <= radius; k++)
            weight[k] = Mathf.Exp(-0.5f * (k * step / sigma) * (k * step / sigma));
        for (int i = 0; i < n; i++)
        {
            double sum = 0, total = 0;
            for (int k = -radius; k <= radius; k++)
            {
                int j = i + k;
                float value;
                if (j < 0)
                    value = 2 * z[0] - z[-j];
                else if (j >= n)
                    value = 2 * z[n - 1] - z[2 * (n - 1) - j];
                else
                    value = z[j];
                float w = weight[Mathf.Abs(k)];
                sum += w * value;
                total += w;
            }
            result[i] = (float)(sum / total);
        }
        return result;
    }

    // Step 3 above. Two passes (forward, backward) compute each envelope in linear time.
    public static float[] LimitGrade(float[] z, float[] s, float maxGrade, bool autoBalance, float cutShare, out float usedShare)
    {
        int n = z.Length;
        var lower = (float[])z.Clone();   // U: cut envelope
        var upper = (float[])z.Clone();   // L: fill envelope
        for (int i = 1; i < n; i++)
        {
            float rise = maxGrade * (s[i] - s[i - 1]);
            lower[i] = Mathf.Min(lower[i], lower[i - 1] + rise);
            upper[i] = Mathf.Max(upper[i], upper[i - 1] - rise);
        }
        for (int i = n - 2; i >= 0; i--)
        {
            float rise = maxGrade * (s[i + 1] - s[i]);
            lower[i] = Mathf.Min(lower[i], lower[i + 1] + rise);
            upper[i] = Mathf.Max(upper[i], upper[i + 1] - rise);
        }
        usedShare = Mathf.Clamp01(cutShare);
        if (autoBalance)
        {
            double cut = 0, fill = 0;
            for (int i = 0; i < n; i++)
            {
                cut += z[i] - lower[i];
                fill += upper[i] - z[i];
            }
            usedShare = cut + fill > 1e-6 ? (float)(fill / (cut + fill)) : 0.5f;
        }
        var result = new float[n];
        for (int i = 0; i < n; i++)
            result[i] = upper[i] + (lower[i] - upper[i]) * usedShare;
        return result;
    }

    // Runs of wet samples, extended to dry abutments "setback" metres from the water; runs closer
    // together than "mergeGap" share one bridge
    public static List<AncientRoadSpan> FindSpans(bool[] wet, float[] s, float setback, float mergeGap)
    {
        var spans = new List<AncientRoadSpan>();
        int n = wet.Length;
        for (int i = 0; i < n; i++)
        {
            if (!wet[i])
                continue;
            int last = i;
            while (last + 1 < n && wet[last + 1])
                last++;
            int a = Mathf.Max(0, i - 1);
            while (a > 0 && s[i] - s[a] < setback)
                a--;
            int b = Mathf.Min(n - 1, last + 1);
            while (b < n - 1 && s[b] - s[last] < setback)
                b++;
            var previous = spans.Count > 0 ? spans[spans.Count - 1] : null;
            if (previous != null && s[a] - s[previous.end] < mergeGap)
                previous.end = Mathf.Max(previous.end, b);
            else
                spans.Add(new AncientRoadSpan { start = a, end = b });
            i = last;
        }
        foreach (var span in spans)
            span.complete = !wet[span.start] && !wet[span.end];
        return spans;
    }

    // ground: terrain height along the centreline; s: arc length of each sample; wet: under water
    public static AncientRoadProfileResult Solve(float[] ground, float[] s, bool[] wet, List<AncientRoadPin> pins, AncientRoadSettings settings)
    {
        var st = settings.Sanitized();
        int n = ground.Length;
        float G = st.maxGrade;
        var result = new AncientRoadProfileResult();
        var g = (float[])ground.Clone();
        result.spans = FindSpans(wet, s, st.abutmentSetback, 3f);

        // 1. Bridges. Abutment heights: ground level, but at least the deck clearance above the water
        float deck = st.waterLevel + st.deckClearance;
        var abutment = new List<AncientRoadPin>();
        foreach (var span in result.spans)
        {
            bool dryStart = !wet[span.start], dryEnd = !wet[span.end];
            float a = Mathf.Max(dryStart ? ground[span.start] : deck, deck);
            float b = Mathf.Max(dryEnd ? ground[span.end] : deck, deck);
            if (!dryStart)
                a = b;
            if (!dryEnd)
                b = a;
            abutment.Add(new AncientRoadPin(span.start, a));
            abutment.Add(new AncientRoadPin(span.end, b));
            if (!span.complete)
                result.warnings.Add("The road ends in the water at " + s[wet[span.start] ? span.start : span.end].ToString("0") +
                                    " m: incomplete bridge site (draw the stroke on to dry ground on the far bank).");
        }
        // Raise low abutments until every pair can be joined at the maximum grade
        for (int i = 0; i < abutment.Count; i++)
        {
            float h = abutment[i].height;
            foreach (var other in abutment)
                h = Mathf.Max(h, other.height - G * Mathf.Abs(s[abutment[i].index] - s[other.index]));
            abutment[i] = new AncientRoadPin(abutment[i].index, h);
        }
        for (int k = 0; k < result.spans.Count; k++)
        {
            var span = result.spans[k];
            float a = abutment[2 * k].height, b = abutment[2 * k + 1].height;
            float length = Mathf.Max(1e-4f, s[span.end] - s[span.start]);
            for (int i = span.start; i <= span.end; i++)
                g[i] = Mathf.Lerp(a, b, (s[i] - s[span.start]) / length);
        }

        // 2. and 3. Smoothing and grade limit; a second, lighter smoothing rounds the vertical curves
        float step = n > 1 ? (s[n - 1] - s[0]) / (n - 1) : 1;
        float[] smoothed = Smooth(g, step, st.profileSmoothing);
        float[] z = LimitGrade(smoothed, s, G, st.autoCutFillBalance, st.cutShare, out result.cutShare);
        z = Smooth(z, step, 0.5f * st.profileSmoothing);
        if (st.useWaterLevel)
            for (int i = 0; i < n; i++)
                z[i] = Mathf.Max(z[i], st.waterLevel + st.dryMargin);

        // 4. Pins
        var lo = new float[n];
        var hi = new float[n];
        for (int i = 0; i < n; i++)
        {
            lo[i] = float.NegativeInfinity;
            hi[i] = float.PositiveInfinity;
        }
        var onBridge = new bool[n];
        foreach (var span in result.spans)
            for (int i = span.start; i <= span.end; i++)
            {
                onBridge[i] = true;
                AddPin(i, g[i], s, G, lo, hi, true);
            }
        if (pins != null)
            foreach (var pin in pins)
            {
                if (pin.index < 0 || pin.index >= n || onBridge[pin.index])
                    continue;
                if (!AddPin(pin.index, pin.height, s, G, lo, hi, false))
                    result.rejectedPins++;
            }
        for (int i = 0; i < n; i++)
            z[i] = lo[i] <= hi[i] ? Mathf.Clamp(z[i], lo[i], hi[i]) : 0.5f * (lo[i] + hi[i]);

        result.design = z;
        return result;
    }

    static bool AddPin(int index, float height, float[] s, float grade, float[] lo, float[] hi, bool force)
    {
        const float tolerance = 1e-3f;
        if (!force && (height < lo[index] - tolerance || height > hi[index] + tolerance))
            return false;
        if (lo[index] <= hi[index])
            height = Mathf.Clamp(height, lo[index], hi[index]);
        for (int j = 0; j < s.Length; j++)
        {
            float reach = grade * Mathf.Abs(s[j] - s[index]);
            lo[j] = Mathf.Max(lo[j], height - reach);
            hi[j] = Mathf.Min(hi[j], height + reach);
        }
        return true;
    }
}
