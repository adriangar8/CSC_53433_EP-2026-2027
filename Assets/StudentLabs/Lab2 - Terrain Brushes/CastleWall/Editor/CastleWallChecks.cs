using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Checks of the castle wall maths, earthworks and geometry. No scene, asset or engine object is touched:
/// everything runs on plain arrays, so the same code runs inside Unity (CastleWallSelfTest) and in a console.
/// </summary>
public static class CastleWallChecks
{
    static Action<string> log;
    static int passed, failed;

    /// <summary>Runs every check and returns the number of failures.</summary>
    public static int RunAll(Action<string> logger)
    {
        log = logger ?? (_ => { });
        passed = failed = 0;
        Run("settings clamps", SettingsClamps);
        Run("noise", Noise);
        Run("2D geometry", Geometry);
        Run("simplification", Simplification);
        Run("loop closure", Closure);
        Run("self-crossing strokes", CrossingStrokes);
        Run("straight wall at amplitude 0", StraightAtZeroAmplitude);
        Run("determinism", Determinism);
        Run("amplitude bound", AmplitudeBound);
        Run("fuzz: no self-intersection", Fuzz);
        Run("closed loops and gates", ClosedLoopsAndGates);
        Run("walkability on a 1 m grid", Reachability);
        Run("gate editing", GateEditing);
        Run("local fractal deformation", Dabs);
        Run("mesh validity", MeshValidity);
        Run("earthworks", Earthworks);
        Run("bounds safety", BoundsSafety);
        Run("water", Water);
        Run("resolution independence", ResolutionIndependence);
        Run("blocking", Blocking);
        log("checks passed: " + passed + ", failed: " + failed);
        return failed;
    }

    static void Run(string name, Action check)
    {
        int failedBefore = failed, passedBefore = passed;
        try { check(); }
        catch (Exception e) { failed++; log("FAIL " + name + ": exception " + e); }
        log((failed == failedBefore ? "ok   " : "FAIL ") + name + " (" + (passed - passedBefore) + " assertions passed)");
    }

    static void Check(bool condition, string message)
    {
        if (condition) { passed++; return; }
        failed++;
        if (failed <= 60) log("FAIL assertion: " + message);
    }

    // ------------------------------------------------------------------ helpers

    static List<Vector2> StrokeLine(Vector2 a, Vector2 b, float step = 0.6f, float jitter = 0f, int seed = 3)
    {
        var rnd = new System.Random(seed);
        var pts = new List<Vector2>();
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
        Vector2 d = (b - a).normalized, side = new Vector2(-d.y, d.x);
        for (int i = 0; i <= n; i++)
        {
            float j = (i == 0 || i == n) ? 0f : (float)(rnd.NextDouble() * 2 - 1) * jitter;
            pts.Add(Vector2.Lerp(a, b, i / (float)n) + side * j);
        }
        return pts;
    }

    static List<Vector2> StrokeThrough(params Vector2[] corners)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i + 1 < corners.Length; i++) pts.AddRange(StrokeLine(corners[i], corners[i + 1]));
        return pts;
    }

    static List<Vector2> SquareStroke(Vector2 c, float half, float gapAtEnd = 2f, bool clockwise = false)
    {
        var a = c + new Vector2(-half, -half);
        var b = c + new Vector2(half, -half);
        var d = c + new Vector2(half, half);
        var e = c + new Vector2(-half, half);
        var end = a + new Vector2(0f, gapAtEnd);
        var pts = StrokeThrough(a, b, d, e, end);
        if (clockwise) for (int i = 0; i < pts.Count; i++) pts[i] = new Vector2(2 * c.x - pts[i].x, pts[i].y);
        return pts;
    }

    static List<Vector2> CircleStroke(Vector2 c, float r, float sweep = 355f)
    {
        var pts = new List<Vector2>();
        for (float a = 0; a <= sweep; a += 3f)
            pts.Add(c + r * new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)));
        return pts;
    }

    static WallArrayGrid Flat(float height = 5f, int res = 257, float size = 192f)
    {
        var g = new WallArrayGrid(res, res, size / (res - 1), size / (res - 1), Vector3.zero, 40f);
        g.Fill((x, z) => height);
        return g;
    }

    static WallArrayGrid Hills(int res = 257, float size = 192f)
    {
        var g = new WallArrayGrid(res, res, size / (res - 1), size / (res - 1), Vector3.zero, 40f);
        g.Fill((x, z) => 6f + 2.5f * Mathf.Sin(x * 0.07f) * Mathf.Cos(z * 0.05f) + 0.03f * x);
        return g;
    }

    static WallBlueprint Blueprint(List<Vector2> stroke, WallSettings s)
    {
        var path = WallStroke.Process(stroke, s);
        return path == null ? null : WallBlueprint.From(path);
    }

    static WallBuildResult BuildOn(WallArrayGrid grid, List<Vector2> stroke, WallSettings s)
    {
        var bp = Blueprint(stroke, s);
        return bp == null ? null : WallPlanner.Build(bp, s, grid);
    }

    static float DistanceToPolyline(Vector2 p, IList<Vector2> pts, bool closed)
    {
        float best = float.MaxValue;
        int n = closed ? pts.Count : pts.Count - 1;
        for (int i = 0; i < n; i++)
            best = Mathf.Min(best, WallMath.DistanceToSegment(p, pts[i], pts[(i + 1) % pts.Count], out _));
        return best;
    }

    static bool GateCorridorClear(WallPlan plan, float agentRadius, out string where)
    {
        foreach (var gate in plan.gates)
        {
            float half = gate.width * 0.5f - agentRadius - 0.02f;
            for (float along = -half; along <= half; along += 0.25f)
                for (float across = -4f; across <= 4f; across += 0.25f)
                {
                    var p = gate.centre + gate.tangent * along + gate.outward * across;
                    if (plan.footprint.Blocks(p, agentRadius)) { where = "gate " + gate.centre + " along " + along + " across " + across; return false; }
                }
        }
        where = "";
        return true;
    }

    // ------------------------------------------------------------------ checks

    static void SettingsClamps()
    {
        var s = new WallSettings { gateWidth = 1f, autoGates = 0, thickness = 3f, towerRadius = 0.5f, amplitude = -2f, depth = 99, foundationHalfWidth = 0f };
        var c = s.Sanitized();
        Check(c.gateWidth >= WallSettings.MinGateWidth, "gate width must be at least 4 m");
        Check(c.autoGates >= 1, "closed loops need at least one automatic gate");
        Check(c.towerRadius > c.thickness * 0.5f + c.batter, "towers must be wider than the wall");
        Check(c.amplitude == 0f, "negative amplitude clamps to 0");
        Check(c.depth <= 6, "depth capped");
        Check(c.foundationHalfWidth > c.thickness * 0.5f + c.batter, "foundation wider than the wall");
        Check(s.gateWidth == 1f, "Sanitized must not change the original");
    }

    static void Noise()
    {
        bool inRange = true, same = true, differs = false;
        float jump = 0f, previous = WallNoise.Value1(0f, 7);
        for (int i = 1; i < 4000; i++)
        {
            float x = i * 0.01f, v = WallNoise.Fbm1(x, 7, 4, 0.5f), u = WallNoise.Value1(x, 7);
            inRange &= v >= -1f && v <= 1f && u >= -1f && u <= 1f;
            same &= Mathf.Abs(v - WallNoise.Fbm1(x, 7, 4, 0.5f)) < 1e-6f; // Mono may keep extra float precision
            differs |= v != WallNoise.Fbm1(x, 8, 4, 0.5f);
            jump = Mathf.Max(jump, Mathf.Abs(u - previous));
            previous = u;
        }
        Check(inRange, "noise stays in [-1, 1]");
        Check(same, "noise is a function of its input and seed");
        Check(differs, "another seed gives other noise");
        Check(jump < 0.05f, "value noise is continuous, largest step " + jump);
        var p = new Vector3(1.3f, -4.2f, 9.9f);
        Check(WallNoise.Value3(p, 1) == WallNoise.Value3(p, 1), "3D noise deterministic");
        Check(Mathf.Abs(WallNoise.Value3(p, 1) - WallNoise.Value3(p + Vector3.one * 0.001f, 1)) < 0.02f, "3D noise continuous");
    }

    static void Geometry()
    {
        Check(WallMath.SegmentsIntersect(new Vector2(0, 0), new Vector2(2, 2), new Vector2(0, 2), new Vector2(2, 0), out var x) && (x - Vector2.one).magnitude < 1e-4f, "crossing segments");
        Check(!WallMath.SegmentsIntersect(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1), out _), "parallel segments");
        Check(Mathf.Abs(WallMath.SegmentDistance(new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1)) - 1f) < 1e-4f, "segment distance");
        var square = new List<Vector2> { new Vector2(0, 0), new Vector2(2, 0), new Vector2(2, 2), new Vector2(0, 2) };
        Check(Mathf.Abs(WallMath.SignedArea(square) - 4f) < 1e-4f, "counter-clockwise area is positive");
        Check(WallMath.PointInPolygon(Vector2.one, square) && !WallMath.PointInPolygon(new Vector2(3, 1), square), "point in polygon");
        var outward = WallMath.Outward(new Vector2(1, 0));
        Check((outward - new Vector2(0, -1)).magnitude < 1e-5f, "outward normal of a counter-clockwise bottom edge points down");
    }

    static void Simplification()
    {
        var noisy = StrokeLine(new Vector2(10, 10), new Vector2(60, 40), 0.5f, 0.6f);
        Check(WallStroke.DouglasPeucker(noisy, 1.5f).Count == 2, "a shaky straight stroke becomes one edge");
        var l = StrokeThrough(new Vector2(10, 10), new Vector2(50, 10), new Vector2(50, 50));
        var simple = WallStroke.DouglasPeucker(l, 1.5f);
        Check(simple.Count == 3 && (simple[1] - new Vector2(50, 10)).magnitude < 1f, "an L keeps its corner, got " + simple.Count);
        var s = new WallSettings();
        Check(WallStroke.Process(new List<Vector2> { new Vector2(1, 1), new Vector2(1.5f, 1) }, s) == null, "a click is not a wall");
        Check(WallStroke.Process(new List<Vector2>(), s) == null, "empty stroke");
        var path = WallStroke.Process(l, s);
        bool longEdges = true;
        for (int i = 0; i < path.SegmentCount; i++) longEdges &= path.SegmentLength(i) >= s.minEdgeLength - 1e-3f;
        Check(longEdges, "no edge shorter than the minimum");
        Check(Mathf.Abs(path.Length - 80f) < 1.5f, "length of the L, got " + path.Length);
        Check((path.PointAt(0f) - new Vector2(10, 10)).magnitude < 0.1f, "PointAt start");
        float at = path.Project(new Vector2(30, 14), out float d);
        Check(Mathf.Abs(at - 20f) < 1f && Mathf.Abs(d - 4f) < 0.5f, "projection on the path: " + at + " " + d);
    }

    static void Closure()
    {
        var s = new WallSettings();
        foreach (bool clockwise in new[] { false, true })
        {
            var p = WallStroke.Process(SquareStroke(new Vector2(60, 60), 20f, 3f, clockwise), s);
            Check(p != null && p.Closed, "square with a 3 m gap closes (clockwise " + clockwise + ")");
            Check(WallMath.SignedArea(p.Points) > 1000f, "closed loops are counter-clockwise, area " + WallMath.SignedArea(p.Points));
            Check(p.Points.Length >= 4 && p.Points.Length <= 6, "square has about 4 corners, got " + p.Points.Length);
        }
        var overshoot = SquareStroke(new Vector2(60, 60), 20f, 0f);
        overshoot.AddRange(StrokeLine(new Vector2(40, 40), new Vector2(46, 40)));
        var o = WallStroke.Process(overshoot, s);
        Check(o != null && o.Closed && !o.HasSelfIntersection(), "overshooting the start still closes cleanly");
        var open = WallStroke.Process(SquareStroke(new Vector2(60, 60), 20f, 20f), s);
        Check(open != null && !open.Closed, "a 20 m gap stays open");
        var circle = WallStroke.Process(CircleStroke(new Vector2(90, 90), 28f), s);
        Check(circle != null && circle.Closed && circle.Points.Length >= 6, "circle closes");
        var tiny = WallStroke.Process(CircleStroke(new Vector2(90, 90), 2f), s);
        Check(tiny == null || !tiny.Closed, "a tiny ring is not a town");
    }

    static void CrossingStrokes()
    {
        var s = new WallSettings();
        var eight = StrokeThrough(new Vector2(20, 20), new Vector2(60, 60), new Vector2(60, 20), new Vector2(20, 60), new Vector2(20, 22));
        var p = WallStroke.Process(eight, s);
        Check(p != null && !p.HasSelfIntersection(), "figure eight is repaired");
        var loop = StrokeThrough(new Vector2(10, 40), new Vector2(80, 40), new Vector2(80, 60), new Vector2(50, 60), new Vector2(50, 20), new Vector2(110, 20));
        p = WallStroke.Process(loop, s);
        Check(p != null && !p.HasSelfIntersection() && !p.Closed, "open stroke with a knot is repaired");
        var back = StrokeThrough(new Vector2(10, 10), new Vector2(70, 10), new Vector2(30, 10.5f));
        p = WallStroke.Process(back, s);
        Check(p != null && !p.HasSelfIntersection(), "retracing the stroke does not double the wall");
    }

    static void StraightAtZeroAmplitude()
    {
        var s = new WallSettings { amplitude = 0f };
        var grid = Flat();
        var r = BuildOn(grid, StrokeLine(new Vector2(30, 30), new Vector2(130, 90), 0.6f, 0.5f), s);
        Check(r.plan.line.points.Length == 2, "straight line keeps 2 points, got " + r.plan.line.points.Length);
        s.deformMode = WallDeformMode.FractalNoise;
        r = BuildOn(Flat(), StrokeLine(new Vector2(30, 30), new Vector2(130, 90)), s);
        Check(r.plan.line.points.Length == 2, "fractal noise at amplitude 0 is straight too");
        foreach (var run in r.plan.runs)
            foreach (var panel in run.panels)
                Check(DistanceToPolyline(panel.a, r.plan.line.points, false) < 1e-3f, "panels lie on the straight line");
        var square = BuildOn(Flat(), SquareStroke(new Vector2(90, 90), 30f), s);
        int gatePoints = square.plan.gates.Count * 2;
        Check(square.plan.line.points.Length <= 5 + gatePoints, "clean square, points " + square.plan.line.points.Length);
    }

    static void Determinism()
    {
        foreach (var mode in new[] { WallDeformMode.MidpointDisplacement, WallDeformMode.FractalNoise })
        {
            var s = new WallSettings { amplitude = 3f, deformMode = mode, seed = 42, moat = true, rampart = true };
            var a = BuildOn(Hills(), SquareStroke(new Vector2(90, 90), 32f), s);
            var b = BuildOn(Hills(), SquareStroke(new Vector2(90, 90), 32f), s);
            bool same = a.plan.line.points.Length == b.plan.line.points.Length;
            for (int i = 0; same && i < a.plan.line.points.Length; i++) same = a.plan.line.points[i] == b.plan.line.points[i];
            Check(same, "same seed, same line (" + mode + ")");
            var ma = WallMeshBuilder.Build(a.plan, s, Vector3.zero);
            var mb = WallMeshBuilder.Build(b.plan, s, Vector3.zero);
            same = ma.vertices.Count == mb.vertices.Count;
            for (int i = 0; same && i < ma.vertices.Count; i++) same = ma.vertices[i] == mb.vertices[i];
            Check(same, "same seed, same mesh (" + mode + ")");
            var other = s.Sanitized();
            other.seed = 43;
            var c = BuildOn(Hills(), SquareStroke(new Vector2(90, 90), 32f), other);
            bool differs = c.plan.line.points.Length != a.plan.line.points.Length;
            for (int i = 0; !differs && i < a.plan.line.points.Length; i++) differs = (a.plan.line.points[i] - c.plan.line.points[i]).magnitude > 0.05f;
            Check(differs, "another seed deforms differently (" + mode + ")");
        }
        var seeded = new WallSettings { amplitude = 3f, seed = 5 };
        var bp = Blueprint(SquareStroke(new Vector2(90, 90), 32f), seeded);
        var grid = Hills();
        var first = WallPlanner.Build(bp, seeded, grid);
        WallEarthworks.Restore(grid, first.patch);
        var again = WallPlanner.Build(bp, seeded, grid);
        bool stable = first.plan.line.points.Length == again.plan.line.points.Length && first.plan.towers.Count == again.plan.towers.Count;
        for (int i = 0; stable && i < first.plan.line.points.Length; i++) stable = (first.plan.line.points[i] - again.plan.line.points[i]).magnitude < 1e-4f;
        Check(stable, "rebuilding the stored blueprint reproduces the wall");
    }

    static void AmplitudeBound()
    {
        var a = new Vector2(20, 90);
        var b = new Vector2(170, 90);
        foreach (var mode in new[] { WallDeformMode.MidpointDisplacement, WallDeformMode.FractalNoise })
            foreach (float amplitude in new[] { 1f, 3f, 6f })
                for (int seed = 1; seed <= 8; seed++)
                {
                    var s = new WallSettings { amplitude = amplitude, deformMode = mode, seed = seed, depth = 5, roughness = 0.8f };
                    var r = BuildOn(Flat(), StrokeLine(a, b), s);
                    float max = 0f;
                    foreach (var p in r.plan.line.points) max = Mathf.Max(max, Mathf.Abs(p.y - 90f));
                    Check(max <= amplitude + 1e-3f, mode + " deviation " + max + " exceeds amplitude " + amplitude);
                    Check(max > amplitude * 0.15f, mode + " seed " + seed + " amplitude " + amplitude + " visibly deforms, got " + max);
                }
        var bastion = new WallSettings { amplitude = 0f, bastionShape = WallBastionShape.Koch, bastionIterations = 2 };
        var k = BuildOn(Flat(), StrokeLine(a, b), bastion);
        Check(k.plan.line.points.Length > 5 && !k.plan.line.ToPolyline().HasSelfIntersection(), "Koch bastions, points " + k.plan.line.points.Length);
        float outwardMost = 0f;
        foreach (var p in k.plan.line.points) outwardMost = Mathf.Min(outwardMost, p.y - 90f);
        Check(outwardMost < -2f, "bastions point outward (right of the stroke)");
        bastion.bastionShape = WallBastionShape.Square;
        var q = BuildOn(Flat(), StrokeLine(a, b), bastion);
        Check(q.plan.line.points.Length > 5 && !q.plan.line.ToPolyline().HasSelfIntersection(), "square bastions");
    }

    static void Fuzz()
    {
        var rnd = new System.Random(1234);
        float R() => (float)rnd.NextDouble();
        int built = 0, crossing = 0, sealedLoops = 0, blockedGates = 0, loops = 0;
        for (int trial = 0; trial < 300; trial++)
        {
            var s = new WallSettings
            {
                seed = trial,
                amplitude = R() * 15f,
                roughness = R(),
                depth = rnd.Next(0, 7),
                deformMode = rnd.Next(2) == 0 ? WallDeformMode.MidpointDisplacement : WallDeformMode.FractalNoise,
                bastionShape = (WallBastionShape)rnd.Next(3),
                bastionIterations = rnd.Next(1, 3),
                bastionSize = 0.2f + R(),
                thickness = 0.8f + R() * 2f,
                towers = rnd.Next(4) != 0,
                autoGates = rnd.Next(1, 4),
                gateWidth = 4f + R() * 3f,
            };
            List<Vector2> stroke;
            int kind = rnd.Next(4);
            if (kind == 0) stroke = SquareStroke(new Vector2(96, 96), 8f + R() * 60f, R() * 5f, rnd.Next(2) == 0);
            else if (kind == 1) stroke = CircleStroke(new Vector2(96, 96), 5f + R() * 70f, 340f + R() * 20f);
            else
            {
                var corners = new List<Vector2>();
                int n = rnd.Next(2, 9);
                for (int i = 0; i < n; i++) corners.Add(new Vector2(R() * 192f, R() * 192f));
                if (kind == 3) corners.Add(corners[0] + new Vector2(1f, 1f));
                stroke = StrokeThrough(corners.ToArray());
            }
            var bp = Blueprint(stroke, s);
            if (bp == null) continue;
            var layout = WallPlanner.Layout(bp, s, null);
            built++;
            if (layout.line.ToPolyline().HasSelfIntersection()) crossing++;
            if (trial % 3 != 0) continue;
            var grid = Flat(5f, 129);
            var r = WallPlanner.Build(Blueprint(stroke, s), s, grid);
            if (!r.plan.line.closed) continue;
            loops++;
            if (r.plan.gates.Count == 0) sealedLoops++;
            if (!GateCorridorClear(r.plan, 0.5f, out var where)) { blockedGates++; if (r.plan.warnings.Count == 0) Check(false, "blocked gate without a warning, trial " + trial + " " + where); }
        }
        Check(built > 200, "most random strokes build, got " + built);
        Check(crossing == 0, crossing + " of " + built + " lines cross themselves");
        Check(loops > 20, "enough closed loops tested: " + loops);
        Check(sealedLoops == 0, sealedLoops + " closed loops without a gate");
        Check(blockedGates <= loops / 20, blockedGates + " of " + loops + " loops have a (reported) blocked gate");
    }

    static void ClosedLoopsAndGates()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var s = new WallSettings { seed = seed, amplitude = (seed % 5) * 1.5f, autoGates = 1 + seed % 3, bastionShape = (WallBastionShape)(seed % 3) };
            var stroke = seed % 2 == 0 ? CircleStroke(new Vector2(96, 96), 26f + seed) : SquareStroke(new Vector2(96, 96), 24f + seed);
            var r = BuildOn(Flat(), stroke, s);
            Check(r.plan.line.closed, "line stays closed, seed " + seed);
            Check(WallMath.SignedArea(r.plan.line.points) > 500f, "loop keeps its orientation, seed " + seed);
            Check(r.plan.gates.Count == s.autoGates, "requested " + s.autoGates + " gates, got " + r.plan.gates.Count + ", seed " + seed);
            foreach (var g in r.plan.gates) Check(g.width >= 4f, "opening width " + g.width);
            Check(GateCorridorClear(r.plan, 0.5f, out var where), "opening is clear, seed " + seed + " " + where);
            if (s.towers)
                foreach (var g in r.plan.gates)
                {
                    int flanks = 0;
                    foreach (var t in r.plan.towers) if (t.kind == WallTowerKind.Gate && (t.centre - g.centre).magnitude < g.width * 0.5f + s.towerRadius + 0.2f) flanks++;
                    Check(flanks == 2, "gatehouse has two flank towers, got " + flanks + ", seed " + seed);
                }
        }
        var open = BuildOn(Flat(), StrokeLine(new Vector2(20, 20), new Vector2(150, 20)), new WallSettings());
        Check(open.plan.gates.Count == 0, "open walls get no automatic gate");
        Check(open.plan.towers.Count >= 4, "end and interval towers on a 130 m wall: " + open.plan.towers.Count);
        // Gates face the target.
        var facing = new WallSettings { amplitude = 0f, gatesFaceTarget = true, gateTarget = new Vector2(190, 96) };
        var f = BuildOn(Flat(), SquareStroke(new Vector2(70, 96), 30f), facing);
        Check(f.plan.gates[0].outward.x > 0.9f, "gate faces the target, outward " + f.plan.gates[0].outward);
        var small = BuildOn(Flat(), SquareStroke(new Vector2(70, 96), 6f), new WallSettings());
        Check(small == null || !small.plan.line.closed || small.plan.gates.Count >= 1, "even a small loop has an opening");
        if (small != null) Check(GateCorridorClear(small.plan, 0.5f, out var w2), "small loop opening is clear " + w2);
    }

    static void Reachability()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var s = new WallSettings { seed = seed, amplitude = 1f + seed * 0.4f, moat = seed % 2 == 0, rampart = seed % 3 == 0, roughness = 0.7f };
            var grid = seed % 4 == 0 ? Hills() : Flat();
            var stroke = seed % 2 == 0 ? CircleStroke(new Vector2(96, 96), 30f) : SquareStroke(new Vector2(96, 96), 34f);
            var r = BuildOn(grid, stroke, s);
            Check(r.reachableShare > 0.9f, "interior reachable on a 1 m grid, seed " + seed + ": " + r.reachableShare);
            // The same wall with the gates filled in is sealed: proves the flood fill really tests the gates.
            var sealedFootprint = r.plan.footprint.Clone();
            foreach (var g in r.plan.gates)
            {
                var half = g.tangent * (g.width * 0.5f + s.towerRadius);
                sealedFootprint.AddSegment(g.centre - half, g.centre + half);
            }
            float sealedShare = WallReachability.Share(grid, r.plan.line, sealedFootprint, s);
            Check(sealedShare < 0.05f, "filled gates seal the town, seed " + seed + ": " + sealedShare);
        }
    }

    static void GateEditing()
    {
        var s = new WallSettings { amplitude = 2f };
        var grid = Flat();
        var bp = Blueprint(SquareStroke(new Vector2(96, 96), 35f), s);
        var a = WallPlanner.Build(bp, s, grid);
        Check(a.plan.gates.Count == 1 && bp.gates.Count == 1, "one automatic gate stored in the blueprint");
        WallEarthworks.Restore(grid, a.patch);
        var other = a.plan.gates[0].centre;
        var opposite = new Vector2(192f - other.x, 192f - other.y);
        Check(bp.AddGate(opposite, s), "gate added by hand");
        var b = WallPlanner.Build(bp, s, grid);
        Check(b.plan.gates.Count == 2, "two gates after adding, got " + b.plan.gates.Count);
        Check(GateCorridorClear(b.plan, 0.5f, out var where), "both clear " + where);
        float nearest = float.MaxValue;
        foreach (var g in b.plan.gates) nearest = Mathf.Min(nearest, (g.centre - opposite).magnitude);
        Check(nearest < 15f, "new gate is near the cursor: " + nearest);
        Check(bp.RemoveGate(opposite, s), "gate removed");
        Check(bp.gates.Count == 1, "one gate left");
        Check(!bp.RemoveGate(other, s), "the last gate of a closed town cannot be removed");
        var openSettings = new WallSettings();
        var openBp = Blueprint(StrokeLine(new Vector2(20, 20), new Vector2(150, 20)), openSettings);
        Check(openBp.AddGate(new Vector2(80, 22), openSettings), "gate on an open wall");
        var o = WallPlanner.Build(openBp, openSettings, Flat());
        Check(o.plan.gates.Count == 1 && Mathf.Abs(o.plan.gates[0].centre.x - 80f) < 1f, "gate where it was placed");
        Check(GateCorridorClear(o.plan, 0.5f, out var w2), "open wall gate clear " + w2);
    }

    static void Dabs()
    {
        var s = new WallSettings { amplitude = 0f };
        var bp = Blueprint(StrokeLine(new Vector2(20, 90), new Vector2(170, 90)), s);
        bp.AddDab(new Vector2(50, 90), 15f, 3f);
        var layout = WallPlanner.Layout(bp, s, null);
        float near = 0f, far = 0f;
        foreach (var p in layout.line.points)
        {
            if (Mathf.Abs(p.x - 50f) < 16f) near = Mathf.Max(near, Mathf.Abs(p.y - 90f));
            if (p.x > 110f) far = Mathf.Max(far, Mathf.Abs(p.y - 90f));
        }
        Check(near > 0.2f && near <= 3f + 1e-3f, "painting deforms the wall under the brush: " + near);
        Check(far < 1e-4f, "and leaves the rest straight: " + far);
        for (int i = 0; i < 50; i++) bp.AddDab(new Vector2(50, 90), 15f, -0.5f);
        layout = WallPlanner.Layout(bp, s, null);
        Check(layout.line.points.Length == 2, "smoothing returns to a straight wall, points " + layout.line.points.Length);
        Check(bp.dabs.Count < 10, "dabs at one spot are merged: " + bp.dabs.Count);
    }

    static void MeshValidity()
    {
        var variants = new List<WallSettings>
        {
            new WallSettings { amplitude = 0f, weathering = 0f, damage = 0f },
            new WallSettings { amplitude = 3f, weathering = 0f, damage = 0f, roofStyle = WallRoofStyle.Roofed },
            new WallSettings { amplitude = 3f, weathering = 0.1f, damage = 0.6f, roofStyle = WallRoofStyle.Crenellated, towerSides = 4 },
            new WallSettings { amplitude = 2f, stepHeight = 0f, moat = true },
            new WallSettings { towers = false, bastionShape = WallBastionShape.Square },
        };
        foreach (var s in variants)
        {
            var r = BuildOn(Hills(), SquareStroke(new Vector2(96, 96), 30f), s);
            var origin = new Vector3(96f, 8f, 96f);
            var m = WallMeshBuilder.Build(r.plan, s, origin);
            int triangles = 0;
            bool indices = true, unit = true, finite = true, winding = true;
            foreach (var sub in m.triangles)
            {
                Check(sub.Count % 3 == 0, "triangle list length");
                triangles += sub.Count / 3;
                for (int i = 0; i + 2 < sub.Count; i += 3)
                {
                    int i0 = sub[i], i1 = sub[i + 1], i2 = sub[i + 2];
                    if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= m.vertices.Count || i1 >= m.vertices.Count || i2 >= m.vertices.Count) { indices = false; continue; }
                    var cross = Vector3.Cross(m.vertices[i1] - m.vertices[i0], m.vertices[i2] - m.vertices[i0]);
                    winding &= Vector3.Dot(cross.normalized, m.normals[i0]) > 0.99f;
                }
            }
            foreach (var n in m.normals) unit &= Mathf.Abs(n.magnitude - 1f) < 1e-2f;
            foreach (var v in m.vertices) finite &= !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z) && v.magnitude < 200f;
            Check(triangles > 500 && triangles < 120000, "low-poly triangle count: " + triangles);
            Check(m.vertices.Count == m.normals.Count, "one normal per vertex");
            Check(indices, "indices in range");
            Check(unit, "unit normals");
            Check(finite, "finite local vertices");
            Check(winding, "normals agree with the clockwise winding");
            if (s.weathering == 0f)
            {
                // Every convex solid must have all its faces looking away from its centre.
                int inward = 0, checkedTriangles = 0;
                foreach (var sub in m.triangles)
                    for (int i = 0; i + 2 < sub.Count; i += 3)
                    {
                        var part = m.PartOf(sub[i]);
                        var mid = (m.vertices[sub[i]] + m.vertices[sub[i + 1]] + m.vertices[sub[i + 2]]) / 3f;
                        checkedTriangles++;
                        if (Vector3.Dot(m.normals[sub[i]], mid - part.centre) <= 0f) inward++;
                    }
                Check(inward == 0, inward + " of " + checkedTriangles + " triangles face inward");
            }
            // Flat shading: no vertex is shared between triangles.
            var used = new HashSet<int>();
            bool shared = false;
            foreach (var sub in m.triangles) foreach (int i in sub) shared |= !used.Add(i);
            Check(!shared, "flat shaded: unshared vertices");
            Check(m.triangles.Length == WallMeshData.SubmeshCount, "submesh count");
            // No geometry blocks the gate passage below the lintel.
            foreach (var g in r.plan.gates)
            {
                int inPassage = 0;
                foreach (var v in m.vertices)
                {
                    var w = v + origin;
                    var rel = new Vector2(w.x, w.z) - g.centre;
                    if (Mathf.Abs(Vector2.Dot(rel, g.tangent)) < g.width * 0.5f - 0.45f && Mathf.Abs(Vector2.Dot(rel, g.outward)) < 3f && w.y < g.ground + 3f) inPassage++;
                }
                Check(inPassage == 0, inPassage + " vertices inside the gate passage");
            }
        }
    }

    static void Earthworks()
    {
        // A slope across the wall: the foundation band must become level across, and undo must restore it exactly.
        var grid = Flat();
        grid.Fill((x, z) => 3f + 0.2f * Mathf.Max(0f, z - 70f) * (z < 110f ? 1f : 0f) + (z >= 110f ? 8f : 0f));
        var before = grid.Copy();
        var s = new WallSettings { amplitude = 0f };
        var r = BuildOn(grid, StrokeLine(new Vector2(30, 90), new Vector2(160, 90)), s);
        float across = Mathf.Abs(WallGridUtil.Sample(grid, new Vector2(95, 92)) - WallGridUtil.Sample(grid, new Vector2(95, 88)));
        float acrossBefore = 0.2f * 4f;
        Check(across < acrossBefore * 0.2f, "foundation is level across: " + across);
        Check(Mathf.Abs(WallGridUtil.Sample(grid, new Vector2(95, 120)) - 11f) < 1e-4f, "far terrain untouched");
        Check(r.patch.cells.Length > 100, "patch records the changed cells");
        WallEarthworks.Restore(grid, r.patch);
        Check(grid.MaxDifference(before) < 1e-5f, "undo restores the terrain: " + grid.MaxDifference(before));

        // Dry moat outside, rampart inside, causeway at the gate.
        var flat = Flat(8f, 385);
        var m = new WallSettings { amplitude = 0f, moat = true, rampart = true, moatDepth = 1.2f, rampartHeight = 1f };
        var bp = Blueprint(SquareStroke(new Vector2(96, 96), 35f), m);
        var town = WallPlanner.Build(bp, m, flat);
        var gate = town.plan.gates[0];
        float moatAt = WallEarthworks.MoatCentre(m);
        Check(Mathf.Abs(WallGridUtil.Sample(flat, gate.centre + gate.outward * moatAt) - 8f) < 0.05f, "causeway: no moat in front of the gate");
        // A point of the bottom edge far from the gate.
        var probe = new Vector2(96, 96);
        Vector2 probeOut = Vector2.zero;
        foreach (var dir in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            if ((96f * Vector2.one + dir * 35f - gate.centre).magnitude > 30f) { probe = 96f * Vector2.one + dir * 35f; probeOut = dir; break; }
        float dip = WallGridUtil.Sample(flat, probe + probeOut * moatAt) - 8f;
        Check(dip < -1.0f && dip >= -1.2001f, "moat depth, got " + dip);
        float bank = WallGridUtil.Sample(flat, probe - probeOut * (m.thickness * 0.5f + m.batter + m.rampartTopWidth * 0.5f)) - 8f;
        Check(bank > 0.8f && bank <= 1.0001f, "rampart height, got " + bank);
        Check(Mathf.Abs(WallEarthworks.CrossSection(0f, 0.75f, 3f) - 1f) < 1e-6f && WallEarthworks.CrossSection(3.75f, 0.75f, 3f) < 1e-6f
              && Mathf.Abs(WallEarthworks.CrossSection(2.25f, 0.75f, 3f) - 0.5f) < 1e-5f, "cross-section formula");
        float steepest = 0f;
        for (float v = -6f; v < 6f; v += 0.01f)
            steepest = Mathf.Max(steepest, Mathf.Abs(WallEarthworks.CrossSection(v + 0.01f, 0.75f, 3f) - WallEarthworks.CrossSection(v, 0.75f, 3f)) / 0.01f);
        Check(Mathf.Abs(steepest - Mathf.PI / 6f) < 0.01f, "bank slope is pi/(2 w): " + steepest);

        // Stepped walls on a slope.
        var slope = Flat();
        slope.Fill((x, z) => 2f + 0.12f * x);
        var st = new WallSettings { amplitude = 0f, stepHeight = 0.5f, damage = 0f };
        var w = BuildOn(slope, StrokeLine(new Vector2(20, 60), new Vector2(170, 60)), st);
        var levels = new HashSet<float>();
        bool quantised = true, buried = true;
        foreach (var run in w.plan.runs)
            foreach (var panel in run.panels)
            {
                float level = panel.topA - st.height;
                quantised &= Mathf.Abs(level / 0.5f - Mathf.Round(level / 0.5f)) < 1e-3f && Mathf.Abs(panel.topA - panel.topB) < 1e-5f;
                levels.Add(Mathf.Round(level * 2f));
                buried &= panel.bottomA < WallGridUtil.Sample(slope, panel.a) && panel.bottomB < WallGridUtil.Sample(slope, panel.b);
            }
        Check(quantised, "stepped tops are level and multiples of the step");
        Check(levels.Count > 10, "the wall climbs in steps: " + levels.Count);
        Check(buried, "wall bottoms are below ground");
    }

    static void BoundsSafety()
    {
        var s = new WallSettings { moat = true, rampart = true, amplitude = 6f };
        foreach (var stroke in new[]
        {
            StrokeThrough(new Vector2(0, 0), new Vector2(192, 0), new Vector2(192, 192)),
            SquareStroke(new Vector2(96, 96), 96f),
            StrokeThrough(new Vector2(-40, -40), new Vector2(230, 20), new Vector2(100, 260)),
            SquareStroke(new Vector2(0, 0), 30f),
        })
        {
            var grid = Flat(1f, 65);
            var r = BuildOn(grid, stroke, s);  // WallArrayGrid throws on any out-of-range index
            Check(r != null, "builds at the edge of the terrain");
            bool clamped = true;
            for (int z = 0; z < grid.ResolutionZ; z++)
                for (int x = 0; x < grid.ResolutionX; x++) clamped &= grid.Get(x, z) >= 0f && grid.Get(x, z) <= grid.MaxHeight;
            Check(clamped, "heights stay within the terrain");
        }
        var offset = new WallArrayGrid(129, 129, 1f, 1f, new Vector3(-64f, 10f, -64f), 20f);
        offset.Fill((x, z) => 5f);
        var o = BuildOn(offset, SquareStroke(new Vector2(0, 0), 30f), new WallSettings());
        Check(o.patch.cells.Length >= 0 && Mathf.Abs(o.plan.runs[0].panels[0].topA - 20f) < 0.6f, "a terrain away from the origin uses world heights: " + o.plan.runs[0].panels[0].topA);
    }

    static void Water()
    {
        // A 20 m wide river bed crossing the middle of the map.
        var grid = Flat();
        grid.Fill((x, z) => Mathf.Abs(x - 96f) < 10f ? 1f : 5f);
        var before = grid.Copy();
        var s = new WallSettings { waterLevel = 2f, waterMode = WallWaterMode.Skip, moat = true };
        var r = BuildOn(grid, StrokeLine(new Vector2(30, 90), new Vector2(160, 90)), s);
        int overWater = 0;
        foreach (var run in r.plan.runs)
            foreach (var p in run.panels) if (Mathf.Abs((p.a.x + p.b.x) * 0.5f - 96f) < 8f) overWater++;
        Check(overWater == 0, "no wall over water, panels " + overWater);
        Check(r.plan.runs.Count >= 2, "the wall is split by the river: " + r.plan.runs.Count);
        Check(r.plan.warnings.Exists(w => w.Contains("water")), "water is reported");
        bool riverKept = true, noNewWater = true;
        for (int z = 0; z < grid.ResolutionZ; z++)
            for (int x = 0; x < grid.ResolutionX; x++)
            {
                if (before.Get(x, z) < 2f) riverKept &= grid.Get(x, z) == before.Get(x, z);
                else noNewWater &= grid.Get(x, z) >= 2f;
            }
        Check(riverKept, "the river bed is not dammed");
        Check(noNewWater, "the dry moat does not dig below the water level");
        Check(!r.plan.footprint.Blocks(new Vector2(96, 90), 0.5f), "nothing blocks in the river");
        s.waterMode = WallWaterMode.WarnOnly;
        var warn = BuildOn(Flat(1f), StrokeLine(new Vector2(30, 90), new Vector2(160, 90)), s);
        Check(warn.plan.runs.Count == 1 && warn.plan.warnings.Exists(w => w.Contains("water")), "warn mode builds and warns");
    }

    static void ResolutionIndependence()
    {
        var s = new WallSettings { amplitude = 2.5f, seed = 9, moat = true };
        var coarseGrid = Hills(129);
        var fineGrid = Hills(1025);
        var coarse = BuildOn(coarseGrid, SquareStroke(new Vector2(96, 96), 35f), s);
        var fine = BuildOn(fineGrid, SquareStroke(new Vector2(96, 96), 35f), s);
        bool same = coarse.plan.line.points.Length == fine.plan.line.points.Length;
        for (int i = 0; same && i < coarse.plan.line.points.Length; i++) same = (coarse.plan.line.points[i] - fine.plan.line.points[i]).magnitude < 0.3f;
        Check(same, "same line at 129 and 1025 samples");
        Check(coarse.plan.towers.Count == fine.plan.towers.Count, "same towers: " + coarse.plan.towers.Count + " / " + fine.plan.towers.Count);
        float difference = 0f;
        for (float x = 45f; x <= 147f; x += 1.7f)
            for (float z = 45f; z <= 147f; z += 1.9f)
                difference = Mathf.Max(difference, Mathf.Abs(WallGridUtil.Sample(coarseGrid, new Vector2(x, z)) - WallGridUtil.Sample(fineGrid, new Vector2(x, z))));
        Check(difference < 0.5f, "same earthworks in metres, largest difference " + difference);
    }

    static void Blocking()
    {
        var s = new WallSettings { amplitude = 0f, towers = false };
        var r = BuildOn(Flat(), StrokeLine(new Vector2(30, 90), new Vector2(160, 90)), s);
        var f = r.plan.footprint;
        float half = s.thickness * 0.5f + s.batter;
        Check(f.Blocks(new Vector2(95, 90), 0f), "the wall centre blocks");
        Check(f.Blocks(new Vector2(95, 90 + half - 0.05f), 0f), "the wall face blocks");
        Check(!f.Blocks(new Vector2(95, 90 + half + 0.1f), 0f), "just outside does not block");
        Check(f.Blocks(new Vector2(95, 90 + half + 0.4f), 0.5f), "an agent radius widens the wall");
        Check(!f.Blocks(new Vector2(95, 120), 0.5f), "far away is free");
        // Every 1 m cell column across the wall holds a blocked cell, at any angle: agents cannot slip through.
        var diag = BuildOn(Flat(), StrokeLine(new Vector2(30, 30), new Vector2(150, 150)), s);
        int crossed = CellsReachedAcross(diag.plan.line.ToPolyline(), diag.plan.footprint);
        Check(crossed == 0, "a diagonal wall cannot be slipped through between 1 m cells: " + crossed);
    }

    /// <summary>4-neighbour flood fill on 1 m cells beside an open wall, away from its ends: how many far-side cells it reaches.</summary>
    static int CellsReachedAcross(WallPolyline line, WallFootprint footprint)
    {
        const int size = 192;
        var seen = new bool[size * size];
        var queue = new Queue<int>();
        bool Allowed(int x, int z, out float side)
        {
            var p = new Vector2(x + 0.5f, z + 0.5f);
            float at = line.Project(p, out float d);
            side = WallMath.Cross(line.TangentAt(at), p - line.PointAt(at));
            return at > 8f && at < line.Length - 8f && d < 8f && !footprint.Blocks(p, 0f);
        }
        for (int z = 0; z < size; z++)
            for (int x = 0; x < size; x++)
                if (Allowed(x, z, out float side) && side > 4f) { seen[z * size + x] = true; queue.Enqueue(z * size + x); }
        int across = 0;
        while (queue.Count > 0)
        {
            int c = queue.Dequeue(), x = c % size, z = c / size;
            foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
            {
                if (nx < 0 || nz < 0 || nx >= size || nz >= size || seen[nz * size + nx] || !Allowed(nx, nz, out float side)) continue;
                seen[nz * size + nx] = true;
                queue.Enqueue(nz * size + nx);
                if (side < -2f) across++;
            }
        }
        return across;
    }
}
