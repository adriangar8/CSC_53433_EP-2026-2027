using System.Collections.Generic;
using UnityEngine;

// Everything about one road before it touches the terrain: centreline samples, the height and shape
// at each sample, and the bridge spans. Coordinates are terrain-local metres.
public class AncientRoadPlan
{
    public bool IsValid;
    public string Error = "";
    public AncientRoadSettings Settings;        // sanitised copy used for this road
    public AncientRoadNoise Noise;

    public Vector2[] Points;                    // centreline, (x, z)
    public float[] S;                           // arc length of each sample
    public float[] Ground;                      // terrain height along the road before building
    public float[] Design;                      // road height (carriageway edge level; deck level on bridges)
    public float[] HalfLeft, HalfRight;         // carriageway half widths
    public float[] RutOffset;
    public float[] DitchScale;                  // 0 on embankments and near bridges
    public List<AncientRoadSpan> Spans = new List<AncientRoadSpan>();
    public List<string> Warnings = new List<string>();
    public float Length;
    public float GradeLimit;                    // the grade actually used (>= Max Grade on very steep ground)
    public int RejectedPins;

    public bool IsBridgeSegment(int i)
    {
        foreach (var span in Spans)
            if (i >= span.start && i < span.end)
                return true;
        return false;
    }

    // Largest distance from the centreline to the outer ditch edge (before widening for a coarse grid)
    public float MaxFormationHalfWidth
    {
        get
        {
            float max = 0;
            for (int i = 0; i < Points.Length; i++)
                max = Mathf.Max(max, Mathf.Max(HalfLeft[i], HalfRight[i]));
            return max + Settings.shoulderWidth + Settings.ditchWidth;
        }
    }

    public float DistanceToCentre(float x, float z)
    {
        var p = new Vector2(x, z);
        float best = float.PositiveInfinity;
        for (int i = 0; i + 1 < Points.Length; i++)
        {
            Vector2 ab = Points[i + 1] - Points[i];
            float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - Points[i], ab) / ab.sqrMagnitude) : 0;
            best = Mathf.Min(best, (p - Points[i] - ab * t).sqrMagnitude);
        }
        return Mathf.Sqrt(best);
    }

    // The record to persist; origin = the terrain's world position
    public AncientRoadRecord ToRecord(int id, Vector3 origin = default)
    {
        int n = Points.Length;
        var record = new AncientRoadRecord
        {
            id = id,
            seed = Settings.seed,
            crown = Settings.crownHeight,
            length = Length,
            points = new Vector3[n],
            halfWidths = new float[n],
        };
        for (int i = 0; i < n; i++)
        {
            record.points[i] = origin + new Vector3(Points[i].x, Design[i] + Settings.crownHeight, Points[i].y);
            record.halfWidths[i] = 0.5f * (HalfLeft[i] + HalfRight[i]);
        }
        foreach (var span in Spans)
            record.bridges.Add(new AncientRoadBridgeSite
            {
                roadId = id,
                start = record.points[span.start],
                end = record.points[span.end],
                width = Settings.width,
                length = S[span.end] - S[span.start],
                waterLevel = origin.y + Settings.waterLevel,
                complete = span.complete,
                startIndex = span.start,
                endIndex = span.end,
            });
        return record;
    }
}

// Stroke -> plan: clean, join to existing roads, route around obstacles, smooth with a spline,
// meander, vary the width, then compute the longitudinal profile.
public static class AncientRoadPlanner
{
    const float MinimumLength = 3f;
    static readonly float SteepestGrade = Mathf.Tan(25f * Mathf.Deg2Rad);

    // stroke: points (x, z) in terrain-local metres, in drawing order
    // existing: roads already built, in the same coordinates (may be null)
    public static AncientRoadPlan Plan(IList<Vector2> stroke, AncientRoadSettings settings, AncientRoadGrid ground,
                                       IList<AncientRoadRecord> existing)
    {
        var s = settings.Sanitized();
        var plan = new AncientRoadPlan { Settings = s, Noise = new AncientRoadNoise(s.seed) };
        var noise = plan.Noise;

        // 1. Clean the stroke: finite, inside the terrain, no repeated points
        var raw = new List<Vector2>();
        foreach (var q in stroke)
        {
            if (float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsInfinity(q.x) || float.IsInfinity(q.y))
                continue;
            Vector2 p = Inside(q, ground);
            if (raw.Count == 0 || Vector2.Distance(raw[raw.Count - 1], p) > 0.1f)
                raw.Add(p);
        }
        if (AncientRoadSpline.Length(raw) < MinimumLength)
        {
            plan.Error = "Stroke too short: drag at least " + MinimumLength + " m.";
            return plan;
        }

        // 2. Join the ends to existing roads
        var endPins = new float?[2];
        if (existing != null && existing.Count > 0 && s.junctionSnap > 0)
        {
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : raw.Count - 1;
                if (AncientRoadQueries.TryFindNearest(existing, new Vector3(raw[i].x, 0, raw[i].y), out var hit)
                    && hit.distance <= s.junctionSnap)
                {
                    raw[i] = new Vector2(hit.point.x, hit.point.z);
                    endPins[end] = hit.point.y - hit.road.crown;
                }
            }
        }

        // 3. Smooth path: de-jitter, control points, terrain routing, spline, bend limit, meander
        var dense = AncientRoadSpline.MovingAverage(AncientRoadSpline.Resample(raw, 1f), 3);
        var controls = AncientRoadSpline.Resample(dense, s.controlSpacing);
        controls = AncientRoadRouter.Route(controls, ground, s);
        var path = AncientRoadSpline.CatmullRom(controls, s.sampleStep);
        int span = Mathf.Max(1, Mathf.RoundToInt(2f / s.sampleStep));
        AncientRoadSpline.LimitCurvature(path, s.minRadius, span);
        path = AncientRoadSpline.Resample(path, s.sampleStep);
        if (s.wanderAmplitude > 0)
        {
            float total = AncientRoadSpline.Length(path);
            var moved = new List<Vector2>(path);
            float walked = 0;
            for (int i = 1; i + 1 < path.Count; i++)
            {
                walked += Vector2.Distance(path[i - 1], path[i]);
                Vector2 tangent = (path[i + 1] - path[i - 1]).normalized;
                var normal = new Vector2(-tangent.y, tangent.x);
                float taper = AncientRoadMath.SmoothStep(0, 8, walked) * AncientRoadMath.SmoothStep(0, 8, total - walked);
                float n1 = noise.Noise(path[i].x / s.wanderWavelength + 13.7f, path[i].y / s.wanderWavelength + 41.3f);
                moved[i] = path[i] + normal * (s.wanderAmplitude * taper * n1);
            }
            path = moved;
        }
        for (int i = 0; i < path.Count; i++)
            path[i] = Inside(path[i], ground);
        path = AncientRoadSpline.Resample(path, s.sampleStep);

        int count = path.Count;
        plan.Points = path.ToArray();
        plan.S = new float[count];
        for (int i = 1; i < count; i++)
            plan.S[i] = plan.S[i - 1] + Vector2.Distance(path[i - 1], path[i]);
        plan.Length = plan.S[count - 1];

        // 4. Width, edges and rut wander: coherent noise of the world position
        plan.HalfLeft = new float[count];
        plan.HalfRight = new float[count];
        plan.RutOffset = new float[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 p = path[i];
            float half = 0.5f * s.width;
            float w = half * (1 + s.widthVariation * noise.Noise(p.x / s.widthWavelength, p.y / s.widthWavelength));
            float left = w + s.edgeNoise * noise.Noise(p.x / s.edgeWavelength + 31.7f, p.y / s.edgeWavelength);
            float right = w + s.edgeNoise * noise.Noise(p.x / s.edgeWavelength, p.y / s.edgeWavelength + 57.3f);
            plan.HalfLeft[i] = Mathf.Max(0.5f * half, left);
            plan.HalfRight[i] = Mathf.Max(0.5f * half, right);
            plan.RutOffset[i] = 0.18f * noise.Noise(p.x / 6f + 71.1f, p.y / 6f + 3.9f);
        }

        // 5. Ground along the road, water, and the longitudinal profile
        plan.Ground = new float[count];
        var wet = new bool[count];
        int wetCount = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 tangent = (path[Mathf.Min(count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
            var normal = new Vector2(-tangent.y, tangent.x) * (0.5f * s.width + s.shoulderWidth);
            float centre = ground.Sample(path[i].x, path[i].y);
            float l = ground.Sample(path[i].x + normal.x, path[i].y + normal.y);
            float r = ground.Sample(path[i].x - normal.x, path[i].y - normal.y);
            wet[i] = s.useWaterLevel && centre < s.waterLevel;
            if (wet[i])
                wetCount++;
            // Average across the road (better cut / fill on hillsides), ignoring samples in the water
            if (s.useWaterLevel && l < s.waterLevel)
                l = centre;
            if (s.useWaterLevel && r < s.waterLevel)
                r = centre;
            plan.Ground[i] = 0.5f * centre + 0.25f * (l + r);
        }
        if (wetCount == count)
        {
            plan.Error = "The whole stroke is below the water level (" + s.waterLevel.ToString("0.##") +
                         " m above the terrain base). Raise the ground, lower the water level, or untick Use Water Level.";
            return plan;
        }

        var pins = new List<AncientRoadPin>();
        // junctions at the ends first, then crossings, then "end at ground level"
        if (endPins[0].HasValue)
            pins.Add(new AncientRoadPin(0, endPins[0].Value));
        if (endPins[1].HasValue)
            pins.Add(new AncientRoadPin(count - 1, endPins[1].Value));
        int junctionPins = pins.Count;
        if (existing != null && existing.Count > 0)
            for (int i = 0; i < count; i++)
                if (AncientRoadQueries.TryFindNearest(existing, new Vector3(path[i].x, 0, path[i].y), out var hit)
                    && hit.distance <= 0.75f * hit.halfWidth && !hit.road.IsBridgeSegment(hit.segment))
                    pins.Add(new AncientRoadPin(i, hit.point.y - hit.road.crown));
        int crossingPins = pins.Count - junctionPins;
        if (!endPins[0].HasValue && !wet[0])
            pins.Add(new AncientRoadPin(0, plan.Ground[0]));
        if (!endPins[1].HasValue && !wet[count - 1])
            pins.Add(new AncientRoadPin(count - 1, plan.Ground[count - 1]));

        // If the grade limit would need cuttings or embankments deeper than allowed, the ground is
        // simply too steep for it: raise the limit step by step (the road stays walkable).
        var solving = (AncientRoadSettings)s.Sanitized();
        AncientRoadProfileResult profile;
        float biggest;
        while (true)
        {
            profile = AncientRoadProfile.Solve(plan.Ground, plan.S, wet, pins, solving);
            biggest = LargestEarthwork(plan.Ground, profile);
            if (biggest <= s.maxEarthwork || solving.maxGrade >= SteepestGrade)
                break;
            solving.maxGrade = Mathf.Min(SteepestGrade, solving.maxGrade * 1.15f);
        }
        plan.GradeLimit = solving.maxGrade;
        if (plan.GradeLimit > s.maxGrade + 1e-4f)
            plan.Warnings.Add("Steep ground: grade limit raised from " + (100 * s.maxGrade).ToString("0") + " % to " +
                              (100 * plan.GradeLimit).ToString("0") + " % to keep earthworks near " + s.maxEarthwork.ToString("0.#") + " m.");
        plan.Design = profile.design;
        plan.Spans = profile.spans;
        plan.Warnings.AddRange(profile.warnings);
        plan.RejectedPins = profile.rejectedPins;
        for (int k = 0; k < junctionPins; k++)
        {
            if (Mathf.Abs(plan.Design[pins[k].index] - pins[k].height) > 0.1f)
                plan.Warnings.Add("A junction could not meet the older road within the maximum grade.");
        }
        if (profile.rejectedPins > 0 && crossingPins > 0)
            plan.Warnings.Add(profile.rejectedPins + " height constraints could not be met within the maximum grade.");

        // 6. Ditches only make sense in cuttings and on level ground
        plan.DitchScale = new float[count];
        for (int i = 0; i < count; i++)
        {
            Vector2 p = path[i];
            float scale = Mathf.Clamp(0.85f + 0.5f * noise.Noise(p.x / 7f + 5.5f, p.y / 7f + 91.9f), 0.35f, 1f);
            float fill = plan.Design[i] - plan.Ground[i];
            scale *= 1 - AncientRoadMath.SmoothStep(0.3f, 1.2f, fill);
            foreach (var bridge in plan.Spans)
            {
                float gap = Mathf.Max(plan.S[bridge.start] - plan.S[i], plan.S[i] - plan.S[bridge.end]);
                scale *= AncientRoadMath.SmoothStep(0f, 5f, gap);
            }
            plan.DitchScale[i] = scale;
        }
        if (biggest > s.maxEarthwork + 0.5f)
            plan.Warnings.Add("Large earthworks (up to " + biggest.ToString("0.0") +
                              " m): draw around the obstacle, or raise Max Grade / Route Corridor.");

        plan.IsValid = true;
        return plan;
    }

    // Largest cut or fill along the centreline, bridges excluded
    static float LargestEarthwork(float[] ground, AncientRoadProfileResult profile)
    {
        float largest = 0;
        for (int i = 0; i < ground.Length; i++)
        {
            bool bridged = false;
            foreach (var span in profile.spans)
                bridged |= i >= span.start && i <= span.end;
            if (!bridged)
                largest = Mathf.Max(largest, Mathf.Abs(profile.design[i] - ground[i]));
        }
        return largest;
    }

    static Vector2 Inside(Vector2 p, AncientRoadGrid ground)
    {
        return new Vector2(Mathf.Clamp(p.x, 0, ground.SizeX), Mathf.Clamp(p.y, 0, ground.SizeZ));
    }
}
