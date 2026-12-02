using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Everything a user drew: enough, with the settings, to rebuild a wall exactly.</summary>
[Serializable]
public class WallBlueprint
{
    /// <summary>Corner points of the clean line, world (x, z).</summary>
    public List<Vector2> points = new List<Vector2>();
    public bool closed;
    /// <summary>Gate positions as arc length along the line.</summary>
    public List<float> gates = new List<float>();
    /// <summary>False until the first build, which adds the automatic gates.</summary>
    public bool gatesInitialised;
    /// <summary>Painted local changes of the fractal amplitude.</summary>
    public List<WallDab> dabs = new List<WallDab>();

    public static WallBlueprint From(WallPolyline path) => new WallBlueprint { points = new List<Vector2>(path.Points), closed = path.Closed };

    public WallPolyline Path() => new WallPolyline(points, closed);

    public WallBlueprint Clone() => new WallBlueprint
    {
        points = new List<Vector2>(points),
        closed = closed,
        gates = new List<float>(gates),
        gatesInitialised = gatesInitialised,
        dabs = new List<WallDab>(dabs),
    };

    /// <summary>Adds a gate near a point; false when there is no room for it.</summary>
    public bool AddGate(Vector2 at, WallSettings settings)
    {
        var s = settings.Sanitized();
        var path = Path();
        var wanted = new List<float>(gates) { path.Project(at, out _) };
        var resolved = new List<float>();
        WallGatePlanner.Resolve(path, wanted, 0, s, null, new List<string>(), resolved);
        if (resolved.Count != wanted.Count) return false;
        gates = resolved;
        return true;
    }

    /// <summary>Removes the gate nearest to a point. A closed town keeps at least one.</summary>
    public bool RemoveGate(Vector2 at, WallSettings settings, float reach = 200f)
    {
        if (gates.Count == 0 || (closed && gates.Count == 1)) return false;
        var path = Path();
        int best = -1;
        float bestDistance = reach;
        for (int i = 0; i < gates.Count; i++)
        {
            float d = (path.PointAt(gates[i]) - at).magnitude;
            if (d <= bestDistance) { bestDistance = d; best = i; }
        }
        if (best < 0) return false;
        gates.RemoveAt(best);
        return true;
    }

    /// <summary>Adds to the fractal amplitude around a point; dabs painted at the same spot are merged.</summary>
    public void AddDab(Vector2 centre, float radius, float delta, float minimum = -30f, float maximum = 30f)
    {
        for (int i = dabs.Count - 1; i >= 0; i--)
        {
            var d = dabs[i];
            if ((d.centre - centre).magnitude > radius * 0.35f || Mathf.Abs(d.radius - radius) > 0.5f) continue;
            d.delta = Mathf.Clamp(d.delta + delta, minimum, maximum);
            if (Mathf.Abs(d.delta) < 1e-3f) dabs.RemoveAt(i);
            else dabs[i] = d;
            return;
        }
        dabs.Add(new WallDab { centre = centre, radius = radius, delta = Mathf.Clamp(delta, minimum, maximum) });
    }
}

/// <summary>A stretch of wall body between two joints.</summary>
public sealed class WallPanel
{
    public Vector2 a, b;
    /// <summary>Offset of the faces per metre of lateral distance, at each end (mitred joints).</summary>
    public Vector2 miterA, miterB;
    /// <summary>Arc length of the ends along the wall line.</summary>
    public float sA, sB;
    /// <summary>World heights of the walkway and of the foot at each end.</summary>
    public float topA, topB, bottomA, bottomB;
    /// <summary>The end face is visible (a free end or a step).</summary>
    public bool capA = true, capB = true;
    public bool onGate;
}

/// <summary>Panels that touch each other, with no opening between them.</summary>
public sealed class WallRun
{
    public List<WallPanel> panels = new List<WallPanel>();
    public bool closed;
}

public enum WallTowerKind { Gate, Corner, End, Interval }

public sealed class WallTower
{
    public Vector2 centre;
    /// <summary>Radius at the foot; nothing of the tower reaches further at ground level.</summary>
    public float radius;
    /// <summary>World heights of the foot, the ground and the platform.</summary>
    public float bottom, ground, top;
    /// <summary>Rotation of the polygon, radians.</summary>
    public float angle;
    public bool roofed;
    public WallTowerKind kind;
}

/// <summary>The wall in three dimensions, ready to be turned into a mesh.</summary>
public sealed class WallPlan
{
    public WallLine line;
    public List<WallRun> runs = new List<WallRun>();
    public List<WallTower> towers = new List<WallTower>();
    public List<WallGate> gates = new List<WallGate>();
    public WallFootprint footprint = new WallFootprint();
    public List<string> warnings = new List<string>();
}

/// <summary>The flat part of a plan: gates and the deformed line.</summary>
public sealed class WallLayout
{
    public WallBaseLine baseLine;
    public WallLine line;
    public WallSettings settings;
    public List<string> warnings = new List<string>();
}

public sealed class WallBuildResult
{
    public WallLayout layout;
    public WallPlan plan;
    public WallTerrainPatch patch;
    /// <summary>Share of a closed town's inside that can be reached from outside (1 for open walls).</summary>
    public float reachableShare = 1f;
}

public static class WallPlanner
{
    /// <summary>
    /// Gates and fractal line. Writes the placed gates back into the blueprint.
    /// </summary>
    /// <param name="ground">World ground height at a point, or null.</param>
    public static WallLayout Layout(WallBlueprint blueprint, WallSettings settings, Func<Vector2, float> ground)
    {
        var s = settings.Sanitized();
        var layout = new WallLayout { settings = s };
        var path = blueprint.Path();
        int minimum = !path.Closed ? 0 : blueprint.gatesInitialised ? 1 : s.autoGates;
        var resolved = new List<float>();
        layout.baseLine = WallGatePlanner.Resolve(path, blueprint.gates, minimum, s, ground, layout.warnings, resolved);
        blueprint.gates = resolved;
        blueprint.gatesInitialised = true;
        layout.line = WallFractal.Deform(layout.baseLine, s, blueprint.dabs, layout.warnings);
        return layout;
    }

    /// <summary>The whole job: layout, earthworks on the grid, heights and towers, walkability check.</summary>
    public static WallBuildResult Build(WallBlueprint blueprint, WallSettings settings, IWallHeightGrid grid)
    {
        var layout = Layout(blueprint, settings, p => WallGridUtil.Sample(grid, p));
        var s = layout.settings;
        var result = new WallBuildResult { layout = layout };
        result.patch = s.shapeTerrain
            ? WallEarthworks.Shape(grid, layout.line, s, layout.warnings)
            : new WallTerrainPatch { resolutionX = grid.ResolutionX, resolutionZ = grid.ResolutionZ };
        result.plan = Raise(layout, grid);
        if (layout.line.closed)
        {
            result.reachableShare = WallReachability.Share(grid, layout.line, result.plan.footprint, s);
            if (result.reachableShare < 0.8f)
                result.plan.warnings.Add("Only " + (result.reachableShare * 100f).ToString("0") +
                    " % of the inside can be walked to from outside: add a gate or check slopes and water.");
        }
        return result;
    }

    static float Quantise(float h, float step) => step > 0f ? Mathf.Round(h / step) * step : h;

    /// <summary>Gives the layout its heights, panels, towers and blocking footprint.</summary>
    public static WallPlan Raise(WallLayout layout, IWallHeightGrid grid)
    {
        var s = layout.settings;
        var line = layout.line;
        var path = line.ToPolyline();
        var plan = new WallPlan { line = line };
        plan.warnings.AddRange(layout.warnings);
        plan.footprint.halfWidth = s.HalfBase;
        float Ground(Vector2 p) => WallGridUtil.Sample(grid, p);

        foreach (var g in line.gates)
        {
            var gate = g;
            gate.ground = Ground(gate.centre);
            plan.gates.Add(gate);
        }

        var runs = Panels(plan, path, s, Ground, out var waterEnds);
        plan.runs = runs;
        foreach (var run in runs) Joints(run, s);
        Towers(plan, path, s, Ground, waterEnds);

        foreach (var run in runs)
        {
            // Collinear panels share one footprint segment.
            int start = 0;
            for (int i = 0; i < run.panels.Count; i++)
            {
                var first = run.panels[start];
                bool last = i == run.panels.Count - 1;
                if (!last && WallMath.DistanceToSegment(run.panels[i].b, first.a, run.panels[i + 1].b, out _) < 1e-3f) continue;
                plan.footprint.AddSegment(first.a, run.panels[i].b);
                start = i + 1;
            }
        }
        foreach (var t in plan.towers) plan.footprint.AddDisc(t.centre, t.radius);

        foreach (var gate in plan.gates)
        {
            bool blocked = false;
            float half = gate.width * 0.5f - s.agentRadius - 0.05f;
            for (float u = -half; u <= half && !blocked; u += 0.5f)
                for (float v = -4f; v <= 4f && !blocked; v += 0.5f)
                    blocked = plan.footprint.Blocks(gate.centre + gate.tangent * u + gate.outward * v, s.agentRadius);
            if (blocked) plan.warnings.Add("The gate at " + gate.centre + " is partly blocked by another part of the wall.");
        }
        return plan;
    }

    static List<WallRun> Panels(WallPlan plan, WallPolyline path, WallSettings s, Func<Vector2, float> ground, out List<Vector2> waterEnds)
    {
        var panels = new List<WallPanel>(); // null marks a break
        var ends = new List<Vector2>(); // a local function cannot capture an out parameter
        waterEnds = ends;
        int wet = 0;
        bool previousWet = false;

        void Piece(Vector2 a, Vector2 b, float sa, WallGate? gate)
        {
            float length = (b - a).magnitude;
            if (length < 0.05f) return;
            int n = Mathf.Max(1, Mathf.CeilToInt(length / s.panelLength - 0.05f));
            for (int k = 0; k < n; k++)
            {
                var panel = new WallPanel
                {
                    a = Vector2.Lerp(a, b, k / (float)n),
                    b = Vector2.Lerp(a, b, (k + 1) / (float)n),
                    sA = sa + length * k / n,
                    sB = sa + length * (k + 1) / n,
                    onGate = gate.HasValue,
                };
                Vector2 mid = (panel.a + panel.b) * 0.5f;
                float low = Mathf.Min(ground(panel.a), Mathf.Min(ground(mid), ground(panel.b)));
                if (low < s.waterLevel)
                {
                    wet++;
                    if (s.waterMode == WallWaterMode.Skip)
                    {
                        if (!previousWet && panels.Count > 0 && panels[panels.Count - 1] != null) ends.Add(panels[panels.Count - 1].b);
                        panels.Add(null);
                        previousWet = true;
                        continue;
                    }
                }
                if (previousWet) ends.Add(panel.a);
                previousWet = false;
                Heights(panel, s, ground, gate);
                panels.Add(panel);
            }
        }

        for (int i = 0; i < path.SegmentCount; i++)
        {
            Vector2 a = path.Start(i), b = path.End(i);
            if (!plan.line.gateSegment[i]) { Piece(a, b, path.SegmentStartS(i), null); continue; }
            WallGate gate = plan.gates[0];
            foreach (var g in plan.gates)
                if ((g.centre - (a + b) * 0.5f).sqrMagnitude < (gate.centre - (a + b) * 0.5f).sqrMagnitude) gate = g;
            Vector2 cut = gate.tangent * gate.CutHalf;
            Piece(a, gate.centre - cut, path.SegmentStartS(i), gate);
            panels.Add(null);
            previousWet = false;
            Piece(gate.centre + cut, b, path.SegmentStartS(i) + (gate.centre + cut - a).magnitude, gate);
        }

        if (wet > 0)
            plan.warnings.Add(wet + (s.waterMode == WallWaterMode.Skip
                ? " wall panel(s) over water were left out."
                : " wall panel(s) stand in water (below the water level)."));

        var runs = new List<WallRun>();
        WallRun run = null;
        foreach (var p in panels)
        {
            if (p == null) { run = null; continue; }
            if (run == null) runs.Add(run = new WallRun());
            run.panels.Add(p);
        }
        if (path.Closed && runs.Count > 0)
        {
            bool unbroken = !panels.Contains(null);
            if (unbroken) runs[0].closed = true;
            else if (runs.Count > 1 && panels[0] != null && panels[panels.Count - 1] != null)
            {
                // The last stretch continues into the first one.
                runs[runs.Count - 1].panels.AddRange(runs[0].panels);
                runs.RemoveAt(0);
            }
        }
        return runs;
    }

    static float Ruin(float at, WallSettings s) => Mathf.Max(0f, WallNoise.Fbm1(at / 5f, s.seed + 911, 3, 0.6f)) * s.damage * 2f;

    static void Heights(WallPanel p, WallSettings s, Func<Vector2, float> ground, WallGate? gate)
    {
        Vector2 across = WallMath.Outward((p.b - p.a).normalized) * s.HalfBase;
        float low = float.MaxValue, centre = 0f;
        for (int k = 0; k <= 2; k++)
        {
            Vector2 q = Vector2.Lerp(p.a, p.b, k * 0.5f);
            float c = ground(q);
            centre += c / 3f;
            low = Mathf.Min(low, Mathf.Min(c, Mathf.Min(ground(q + across), ground(q - across))));
        }
        if (s.stepHeight > 0f || gate.HasValue)
        {
            float level = gate.HasValue ? Quantise(gate.Value.ground, s.stepHeight) : Quantise(centre, s.stepHeight);
            float ruin = gate.HasValue ? 0f : Mathf.Floor(Ruin((p.sA + p.sB) * 0.5f, s) * 4f) / 4f;
            p.topA = p.topB = level + s.height - ruin;
        }
        else
        {
            p.topA = ground(p.a) + s.height - Ruin(p.sA, s);
            p.topB = ground(p.b) + s.height - Ruin(p.sB, s);
        }
        p.bottomA = p.bottomB = low - s.footing;
        p.topA = Mathf.Max(p.topA, p.bottomA + 1f);
        p.topB = Mathf.Max(p.topB, p.bottomB + 1f);
    }

    /// <summary>Mitres the joints of a run and hides the end faces that touch an identical neighbour.</summary>
    static void Joints(WallRun run, WallSettings s)
    {
        int n = run.panels.Count;
        foreach (var p in run.panels) p.miterA = p.miterB = WallMath.Outward((p.b - p.a).normalized);
        for (int i = 0; i < n; i++)
        {
            if (i == n - 1 && !run.closed) break;
            var p = run.panels[i];
            var q = run.panels[(i + 1) % n];
            if ((p.b - q.a).magnitude > 0.01f) continue;
            Vector2 n1 = p.miterB, n2 = WallMath.Outward((q.b - q.a).normalized);
            float cos = Vector2.Dot(n1, n2);
            Vector2 miter = (n1 + n2) / Mathf.Max(1f + cos, 0.2f);
            // Neither too long, nor so skewed that a short panel turns inside out.
            float skew = 0.45f * Mathf.Min((p.b - p.a).magnitude, (q.b - q.a).magnitude) / s.HalfBase;
            float limit = Mathf.Min(2f, Mathf.Sqrt(1f + skew * skew));
            if (miter.magnitude > limit) miter = miter.normalized * limit;
            p.miterB = q.miterA = miter;
            bool same = Mathf.Abs(p.topB - q.topA) < 1e-3f && Mathf.Abs(p.bottomB - q.bottomA) < 1e-3f;
            if (same) p.capB = q.capA = false;
        }
    }

    static void Towers(WallPlan plan, WallPolyline path, WallSettings s, Func<Vector2, float> ground, List<Vector2> waterEnds)
    {
        if (!s.towers) return;
        float r = s.towerRadius;

        bool Add(Vector2 c, WallTowerKind kind, WallGate? gate)
        {
            float here = ground(c);
            if (s.waterMode == WallWaterMode.Skip && here < s.waterLevel) return false;
            if (kind != WallTowerKind.Gate)
            {
                foreach (var t in plan.towers)
                    if ((t.centre - c).magnitude < t.radius + r + 0.3f) return false;
                // Keep the passage through every gate free.
                foreach (var g in plan.gates)
                {
                    Vector2 rel = c - g.centre;
                    float dx = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(rel, g.tangent)) - g.width * 0.5f);
                    float dy = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(rel, g.outward)) - 5f);
                    if (Mathf.Sqrt(dx * dx + dy * dy) < r + 0.3f) return false;
                }
            }
            float low = here;
            for (int k = 0; k < 8; k++)
                low = Mathf.Min(low, ground(c + r * new Vector2(Mathf.Cos(k * Mathf.PI / 4f), Mathf.Sin(k * Mathf.PI / 4f))));
            float level = Quantise(gate.HasValue ? gate.Value.ground : here, s.stepHeight);
            float top = level + s.height + s.towerExtraHeight * (kind == WallTowerKind.Gate ? 1.15f : 1f);
            foreach (var run in plan.runs)
                foreach (var p in run.panels)
                    if (WallMath.DistanceToSegment(c, p.a, p.b, out _) < r)
                        top = Mathf.Max(top, Mathf.Max(p.topA, p.topB) + s.parapetHeight + 0.6f);
            float at = path.Project(c, out _);
            Vector2 along = gate.HasValue ? gate.Value.tangent : path.TangentAt(at);
            bool roofed = s.roofStyle == WallRoofStyle.Roofed ||
                          (s.roofStyle == WallRoofStyle.Mixed && (kind == WallTowerKind.Gate || WallNoise.Hash01(s.seed, Mathf.RoundToInt(c.x), Mathf.RoundToInt(c.y), 31) < 0.45f));
            plan.towers.Add(new WallTower
            {
                centre = c,
                radius = r,
                ground = here,
                bottom = low - s.footing,
                top = top,
                angle = Mathf.Atan2(along.y, along.x) + Mathf.PI / s.towerSides,
                roofed = roofed,
                kind = kind,
            });
            return true;
        }

        foreach (var gate in plan.gates)
        {
            if (gate.breach) continue;
            Vector2 cut = gate.tangent * gate.CutHalf;
            Add(gate.centre - cut, WallTowerKind.Gate, gate);
            Add(gate.centre + cut, WallTowerKind.Gate, gate);
        }
        var line = plan.line;
        for (int i = 0; i < line.points.Length; i++)
            if (line.corner[i]) Add(line.points[i], WallTowerKind.Corner, null);
        if (!line.closed && s.endTowers)
        {
            Add(line.points[0], WallTowerKind.End, null);
            Add(line.points[line.points.Length - 1], WallTowerKind.End, null);
        }
        foreach (var end in waterEnds) Add(end, WallTowerKind.End, null);

        // Fill the long stretches between the towers already placed.
        var anchors = new List<float>();
        foreach (var t in plan.towers) anchors.Add(path.Project(t.centre, out _));
        if (!path.Closed) { anchors.Add(0f); anchors.Add(path.Length); }
        else if (anchors.Count == 0) anchors.Add(0f);
        anchors.Sort();
        int gaps = path.Closed ? anchors.Count : anchors.Count - 1;
        for (int i = 0; i < gaps; i++)
        {
            float from = anchors[i];
            float to = i + 1 < anchors.Count ? anchors[i + 1] : anchors[0] + path.Length;
            int n = Mathf.RoundToInt((to - from) / s.towerSpacing) - 1;
            for (int k = 1; k <= n; k++)
                Add(path.PointAt(from + (to - from) * k / (n + 1)), WallTowerKind.Interval, null);
        }
    }
}
