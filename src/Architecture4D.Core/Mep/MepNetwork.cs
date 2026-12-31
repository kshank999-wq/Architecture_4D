using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Mep;

/// <summary>One joint of the systems: a bend, a tee or wye, a coupling or reducer, a run on a fixture or device, or an open end.</summary>
public sealed record MepJoint(string Type, MepSystem System, string Size, Vec3 At, Guid RunId, Guid? OtherId, string Other, bool Problem, string Note = "");

/// <summary>A conflict, or a hole bored for a run through framing, found by <see cref="MepNetwork.Check"/>.</summary>
public sealed record MepIssue(bool Conflict, string Kind, Guid ElementId, Guid? OtherId, string Other, Vec3 At, string Description);

/// <summary>
/// How the MEP systems are put together and where they run into the building: every joint (bends at each turn,
/// tees and wyes where a run ends on another, couplings and reducers end to end, runs on fixture and device
/// connectors, open ends), and every place a run goes through framing - studs, plates, headers, joists - with
/// the hole it needs against the limits for boring, and every conflict with beams, columns and other runs.
/// The boring limits are the common framing rules (IRC R602.6 and R502.8), given as a sample: check the code adopted.
/// </summary>
public static class MepNetwork
{
    public const double Reach = 3.0 / 12;   // a run's end within 3" of a connector or another run joins it

    public static IEnumerable<PlacedConnector> Connectors(Project p) =>
        p.Elements.OfType<MepDevice>().SelectMany(d => d.Placed(p))
         .Concat(p.Elements.OfType<FamilyInstance>().SelectMany(fi => FixtureConnectors.Placed(p, fi)));

    private static bool Compatible(MepSystem a, MepSystem b) =>
        a == b || (a is MepSystem.Sanitary or MepSystem.Vent && b is MepSystem.Sanitary or MepSystem.Vent)
               || (a is MepSystem.Power or MepSystem.Lighting && b is MepSystem.Power or MepSystem.Lighting);

    public static List<MepJoint> Joints(Document doc)
    {
        var p = doc.Project;
        var runs = p.Elements.OfType<MepRun>().ToList();
        var paths = runs.ToDictionary(r => r.Id, r => r.ModelPoints(p));
        var connectors = Connectors(p).ToList();
        var used = new HashSet<(Guid, string)>();
        var joints = new List<MepJoint>();
        foreach (var r in runs)
        {
            var pts = paths[r.Id];
            if (pts.Count < 2) continue;
            string size = r.Rectangular ? $"{r.DuctWidth:0}x{r.DuctHeight:0}" : MepCatalog.SizeName(r.Size, r.Spec.Kind);
            foreach (var f in r.Fittings(p))
                joints.Add(new MepJoint(f.Type, r.System, size, f.At, r.Id, null, "", !f.Standard, f.Standard ? "" : $"{r.Spec.Name} has no {f.Degrees:0.#}° fitting"));
            foreach (bool start in new[] { true, false })
            {
                var end = start ? pts[0] : pts[^1];
                // on a fixture or device connector
                var c = connectors.Where(x => Compatible(x.Connector.System, r.System) && x.At.DistanceTo(end) <= Reach).OrderBy(x => x.At.DistanceTo(end)).FirstOrDefault();
                // a run it sits right on wins over a connector further off (a vent rising from a trap arm beside the fixture)
                if (c != null)
                {
                    double onRun = runs.Where(o => o.Id != r.Id && Compatible(o.System, r.System) && paths[o.Id].Count > 1)
                        .SelectMany(o => Enumerable.Range(1, paths[o.Id].Count - 1).Select(i => Closest(paths[o.Id][i - 1], paths[o.Id][i], end).dist))
                        .DefaultIfEmpty(double.MaxValue).Min();
                    if (onRun < c.At.DistanceTo(end) - 1e-6) c = null;
                }
                if (c != null)
                {
                    used.Add((c.ElementId, c.Connector.Name));
                    bool sizeOk = Math.Abs(c.Connector.Size - r.Size) < 1e-6 || r.Spec.Kind is MepKind.Cable or MepKind.Duct;
                    string type = r.Spec.Kind == MepKind.Pipe ? (c.Connector.System == MepSystem.Sanitary ? "trap adapter" : sizeOk ? "stub-out" : "reducing adapter") : r.Spec.Kind == MepKind.Duct ? "boot / collar" : "box connector";
                    joints.Add(new MepJoint(type, r.System, size, end, r.Id, c.ElementId, $"{c.Element} {c.Connector.Name}", false, sizeOk ? "" : $"connector is {MepCatalog.SizeName(c.Connector.Size, r.Spec.Kind)}"));
                    continue;
                }
                // end to end with another run, or onto the middle of one
                MepJoint? join = null;
                foreach (var o in runs)
                {
                    if (o.Id == r.Id || !Compatible(o.System, r.System)) continue;
                    var op = paths[o.Id];
                    if (op.Count < 2) continue;
                    double dEnd = Math.Min(op[0].DistanceTo(end), op[^1].DistanceTo(end));
                    double dSeg = Enumerable.Range(1, op.Count - 1).Min(i => Closest(op[i - 1], op[i], end).dist);
                    if (dEnd <= Reach && dEnd <= dSeg + 1e-6)
                    {
                        if (string.CompareOrdinal(r.Id.ToString(), o.Id.ToString()) > 0) { join = new MepJoint("", r.System, size, end, r.Id, o.Id, "", false); break; } // counted from the other run
                        bool same = Math.Abs(o.Size - r.Size) < 1e-6;
                        // the two runs' directions away from the joint: in line is a coupling, else the bend between them
                        var mine = start ? (pts[1] - pts[0]).Normalized() : (pts[^2] - pts[^1]).Normalized();
                        var theirs = op[0].DistanceTo(end) <= Reach ? (op[1] - op[0]).Normalized() : (op[^2] - op[^1]).Normalized();
                        double turn = 180 - Math.Acos(Math.Clamp(mine.Dot(theirs), -1, 1)) * 180 / Math.PI;
                        if (turn > 3)
                        {
                            var bend = MepCatalog.Bend(r.Spec, turn);
                            join = new MepJoint(bend is { } bd ? MepCatalog.BendName(r.Spec.Kind, bd) + (same ? "" : ", reducing") : $"{turn:0.#}° (no such fitting)", r.System, size, end, r.Id, o.Id, o.Name, bend == null && r.Spec.Kind != MepKind.Cable);
                            break;
                        }
                        join = new MepJoint(same ? "coupling" : "reducer", r.System, same ? size : $"{size} x {MepCatalog.SizeName(o.Size, o.Spec.Kind)}", end, r.Id, o.Id, o.Name, false);
                        break;
                    }
                    for (int i = 1; i < op.Count; i++)
                    {
                        var (dist, at) = Closest(op[i - 1], op[i], end);
                        if (dist > Math.Max(Reach, o.Radius + 1.0 / 12)) continue;
                        bool dwv = r.System is MepSystem.Sanitary or MepSystem.Vent;
                        var branch = start ? (pts[1] - pts[0]).Normalized() : (pts[^2] - pts[^1]).Normalized();
                        var main = (op[i] - op[i - 1]).Normalized();
                        double ang = Math.Acos(Math.Clamp(Math.Abs(branch.Dot(main)), 0, 1)) * 180 / Math.PI;
                        string type = r.System == MepSystem.Vent && o.System == MepSystem.Sanitary ? "vent tee" : dwv ? (Math.Abs(ang - 45) < 5 ? "wye" : Math.Abs(branch.Z) > 0.7 ? "sanitary tee (vertical)" : "combo wye and 1/8 bend")
                                    : r.Spec.Kind == MepKind.Duct ? "takeoff" : r.Spec.Kind == MepKind.Pipe ? "tee" : "junction";
                        join = new MepJoint(type, r.System, $"{MepCatalog.SizeName(o.Size, o.Spec.Kind)} x {size}", at, r.Id, o.Id, o.Name, false);
                        break;
                    }
                    if (join != null) break;
                }
                if (join != null) { if (join.Type.Length > 0) joints.Add(join); continue; }
                // a vent's top end goes out through the roof
                if (r.System == MepSystem.Vent && end.Z >= pts.Max(q => q.Z) - 1e-6 && end.Z > p.LevelElevation(r.LevelId) + 8)
                    joints.Add(new MepJoint("vent through roof (flashing boot)", r.System, size, end, r.Id, null, "", false));
                else joints.Add(new MepJoint("open end", r.System, size, end, r.Id, null, "", true, "cap it or connect it"));
            }
        }
        foreach (var c in connectors)
            if (!used.Contains((c.ElementId, c.Connector.Name)))
                joints.Add(new MepJoint("connector not connected", c.Connector.System, MepCatalog.SizeName(c.Connector.Size, MepCatalog.KindOf(c.Connector.System)), c.At, Guid.Empty, c.ElementId, $"{c.Element} {c.Connector.Name}", false, "nothing runs to it yet"));
        return joints;
    }

    /// <summary>The nearest point of a segment to a point.</summary>
    public static (double dist, Vec3 at) Closest(Vec3 a, Vec3 b, Vec3 q)
    {
        var ab = b - a;
        double t = Math.Clamp((q - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1);
        var at = a + ab * t;
        return (at.DistanceTo(q), at);
    }

    /// <summary>The nearest points of two segments.</summary>
    public static (double dist, Vec3 at) Between(Vec3 p1, Vec3 q1, Vec3 p2, Vec3 q2)
    {
        var d1 = q1 - p1; var d2 = q2 - p2; var r = p1 - p2;
        double a = d1.Dot(d1), e = d2.Dot(d2), f = d2.Dot(r), s, t;
        if (a < 1e-12 && e < 1e-12) return (p1.DistanceTo(p2), p1);
        if (a < 1e-12) { s = 0; t = Math.Clamp(f / e, 0, 1); }
        else
        {
            double c = d1.Dot(r);
            if (e < 1e-12) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
            else
            {
                double b = d1.Dot(d2), den = a * e - b * b;
                s = den > 1e-12 ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
                else if (t > 1) { t = 1; s = Math.Clamp((b - c) / a, 0, 1); }
            }
        }
        var c1 = p1 + d1 * s; var c2 = p2 + d2 * t;
        return (c1.DistanceTo(c2), c1);
    }

    /// <summary>
    /// Where runs meet the structure and each other. A run through a stud needs a bored hole no wider than 40%
    /// of the stud (60% in a wall that bears nothing) with 5/8" left at each face; through a joist, no wider than
    /// a third of its depth and 2" from its edges; never through a header, beam or column; and two runs may not
    /// occupy the same space.
    /// </summary>
    public static List<MepIssue> Check(Document doc)
    {
        var p = doc.Project;
        var issues = new List<MepIssue>();
        var runs = p.Elements.OfType<MepRun>().ToList();
        foreach (var (e, _) in doc.All()) { } // regenerate, so walls hold their frames
        var joints = Joints(doc);
        foreach (var r in runs)
        {
            var pts = r.ModelPoints(p);
            double hole = (2 * r.Radius) + 0.25 / 12;
            foreach (var w in p.Elements.OfType<Wall>())
            {
                if (w.LastFrame is not { } fr) continue;
                bool bearing = p.Assembly(w.Assembly)?.Name.Contains("Exterior", StringComparison.OrdinalIgnoreCase) == true;
                double depth = fr.Frame.StudDepth;
                foreach (var m in fr.Frame.Members)
                {
                    for (int i = 1; i < pts.Count; i++)
                    {
                        var (ma, mb) = fr.Axis(m);
                        double half = Math.Min(m.U1 - m.U0, m.Z1 - m.Z0) / 2;
                        var (dist, at) = Between(pts[i - 1], pts[i], ma, mb);
                        if (dist > r.Radius + half) continue;
                        // across the wall the run must be inside the stud depth to bore through it
                        var (_, o, _) = fr.Local(at);
                        if (o < Math.Min(fr.O0, fr.O1) - r.Radius || o > Math.Max(fr.O0, fr.O1) + r.Radius) continue;
                        string what = Framing.WallFraming.PartName(m.Kind).ToLowerInvariant();
                        if (m.Kind is Framing.MemberKind.Header)
                        {
                            issues.Add(new MepIssue(true, "through a header", r.Id, w.Id, w.Name, at, $"{r.Name} runs through the {m.Size} header of {w.Name}: route it above or below, headers are not bored"));
                            continue;
                        }
                        bool plate = m.Kind is Framing.MemberKind.TopPlate or Framing.MemberKind.BottomPlate;
                        double limit = plate ? depth * 0.5 : depth * (bearing ? 0.4 : 0.6);
                        double edge = (depth - hole) / 2;
                        bool ok = hole <= limit + 1e-9 && edge >= 0.625 / 12 - 1e-9;
                        string desc = $"{F(hole * 12)}\" hole through the {what} ({m.Size}) of {w.Name}" + (ok ? "" : plate ? $": over half the plate's width - a steel strap ties the plate across it" : $": over {(bearing ? 40 : 60)}% of a {F(depth * 12)}\" stud{(edge < 0.625 / 12 ? ", or under 5/8\" from the face" : "")} - use a stud shoe or move it");
                        issues.Add(new MepIssue(!ok && !plate, ok ? "bored hole" : plate ? "plate strap" : "hole too big", r.Id, w.Id, w.Name, at, desc));
                    }
                }
            }
            // floor joists: a run crossing them inside their depth
            foreach (var f in p.Elements.OfType<Floor>())
            {
                if (f.Joists(p) is not { } size || Framing.Joists.Depth(size) is not { } jd) continue;
                var asm = p.Assembly(f.Assembly);
                double top = p.LevelElevation(f.LevelId) + f.Offset - (asm?.Layers.TakeWhile(l => l.Function != LayerFunction.Structure).Sum(l => l.Thickness) ?? 0);
                double bottom = top - jd / 12;
                double dir = f.JoistDirection >= 0 ? f.JoistDirection : Framing.Joists.AutoDirection(f.Boundary);
                foreach (var j in Framing.Joists.Lay(f.Boundary, f.Holes.Select(h => (IReadOnlyList<Vec2>)h).ToList(), f.JoistSpacing, dir).Where(j => !j.Rim))
                {
                    var ja = j.A.At((top + bottom) / 2); var jb = j.B.At((top + bottom) / 2);
                    for (int i = 1; i < pts.Count; i++)
                    {
                        var (dist, at) = Between(pts[i - 1], pts[i], ja, jb);
                        if (dist > r.Radius + jd / 24) continue;
                        if (at.Z > top + 1e-6 || at.Z < bottom - 1e-6) continue;
                        // a vertical run beside a joist goes through the subfloor, not the joist
                        var seg = (pts[i] - pts[i - 1]).Normalized();
                        if (Math.Abs(seg.Z) > 0.9 && new Vec2(at.X, at.Y).DistanceTo(Closest2(j.A, j.B, at.XY)) > 0.75 / 12 + r.Radius) continue;
                        bool ok = hole <= jd / 12 / 3 + 1e-9 && Math.Min(top - (at.Z + hole / 2), (at.Z - hole / 2) - bottom) >= 2.0 / 12 - 1e-9;
                        issues.Add(new MepIssue(!ok, ok ? "bored hole" : "joist hole too big", r.Id, f.Id, f.Name, at,
                            ok ? $"{F(hole * 12)}\" hole through a {size} joist of {f.Name}" : $"{F(hole * 12)}\" hole through a {size} joist of {f.Name}: over 1/3 of its depth or within 2\" of an edge - drop below the joists or run parallel"));
                    }
                }
            }
            // beams and columns: never through
            foreach (var (e, g) in doc.All())
            {
                if (e.Category is not (Category.StructuralFraming or Category.Columns)) continue;
                var b = g.Bounds();
                if (b.IsEmpty) continue;
                for (int i = 1; i < pts.Count; i++)
                    if (SegmentHitsBox(pts[i - 1], pts[i], b, r.Radius))
                    { issues.Add(new MepIssue(true, "through structure", r.Id, e.Id, e.Name, (pts[i - 1] + pts[i]) / 2, $"{r.Name} runs through {e.Name}")); break; }
            }
        }
        // runs into each other, other than where they join
        for (int a = 0; a < runs.Count; a++)
            for (int b = a + 1; b < runs.Count; b++)
            {
                var ra = runs[a]; var rb = runs[b];
                if (ra.Spec.Kind == MepKind.Cable && rb.Spec.Kind == MepKind.Cable) continue; // cables share bored holes and boxes
                var pa = ra.ModelPoints(p); var pb = rb.ModelPoints(p);
                for (int i = 1; i < pa.Count; i++)
                    for (int k = 1; k < pb.Count; k++)
                    {
                        var (dist, at) = Between(pa[i - 1], pa[i], pb[k - 1], pb[k]);
                        if (dist >= ra.Radius + rb.Radius) continue;
                        if (joints.Any(j => ((j.RunId == ra.Id && j.OtherId == rb.Id) || (j.RunId == rb.Id && j.OtherId == ra.Id)) && j.At.DistanceTo(at) < 0.75)) continue;
                        issues.Add(new MepIssue(true, "runs cross", ra.Id, rb.Id, rb.Name, at, $"{ra.Name} ({MepCatalog.Abbrev(ra.System)}) and {rb.Name} ({MepCatalog.Abbrev(rb.System)}) occupy the same space: offset one"));
                        i = pa.Count; break;
                    }
            }
        // gravity runs that do not fall, turns no fitting makes
        foreach (var j in joints.Where(j => j.Problem && j.Type == "open end"))
            issues.Add(new MepIssue(true, "open end", j.RunId, null, "", j.At, $"{p.Find<Element>(j.RunId)?.Name}: an open {MepCatalog.Abbrev(j.System)} end - cap it or connect it"));
        foreach (var r in runs)
            foreach (var w in doc.Geometry(r).Warnings)
                issues.Add(new MepIssue(true, w.Contains("needs") ? "slope" : "fitting angle", r.Id, null, "", r.ModelPoints(p).FirstOrDefault(), $"{r.Name}: {w}"));
        return issues;

        static Vec2 Closest2(Vec2 a, Vec2 b, Vec2 q) { var ab = b - a; double t = Math.Clamp((q - a).Dot(ab) / Math.Max(ab.Dot(ab), 1e-12), 0, 1); return a + ab * t; }
    }

    private static bool SegmentHitsBox(Vec3 a, Vec3 b, Box3 box, double r)
    {
        var min = box.Min - new Vec3(r, r, r); var max = box.Max + new Vec3(r, r, r);
        double t0 = 0, t1 = 1;
        var d = b - a;
        for (int k = 0; k < 3; k++)
        {
            double s = k == 0 ? a.X : k == 1 ? a.Y : a.Z, dd = k == 0 ? d.X : k == 1 ? d.Y : d.Z;
            double lo = k == 0 ? min.X : k == 1 ? min.Y : min.Z, hi = k == 0 ? max.X : k == 1 ? max.Y : max.Z;
            if (Math.Abs(dd) < 1e-12) { if (s < lo || s > hi) return false; continue; }
            double u0 = (lo - s) / dd, u1 = (hi - s) / dd;
            if (u0 > u1) (u0, u1) = (u1, u0);
            t0 = Math.Max(t0, u0); t1 = Math.Min(t1, u1);
            if (t0 > t1) return false;
        }
        return true;
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
