using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;

namespace Architecture4D.Core.Model;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WallLocationLine { Centerline, ExteriorFace, InteriorFace }

/// <summary>
/// A straight wall built from a layered assembly (WALL-01/02). The exterior face is on the left of
/// the direction it was drawn (draw clockwise in plan and the exterior faces out), unless flipped.
/// Ends that meet other walls are mitred (L) or trimmed to the face (T); hosted doors and windows
/// cut their rough openings through every layer.
/// </summary>
public sealed class Wall : Element
{
    public Vec2 Start { get; set; }
    public Vec2 End { get; set; }
    public string Assembly { get; set; } = "Interior - 2x4 Partition";
    public WallLocationLine LocationLine { get; set; } = WallLocationLine.Centerline;
    public double BaseOffset { get; set; }
    /// <summary>Unconnected height (feet), used when <see cref="TopLevelId"/> is not set.</summary>
    public double Height { get; set; } = 9;
    public Guid? TopLevelId { get; set; }
    public double TopOffset { get; set; }
    public bool Flipped { get; set; }
    public bool Structural { get; set; }
    /// <summary>Stud spacing on centres, in inches (WALL-03); used when the assembly is wood studs.</summary>
    public double StudSpacing { get; set; } = 16;
    /// <summary>Studs taken out in the framing view: their positions along the wall (feet from its start).</summary>
    public List<double> StudsRemoved { get; set; } = new();
    /// <summary>Studs added in the framing view, at their positions along the wall.</summary>
    public List<double> StudsAdded { get; set; } = new();
    /// <summary>Shows the frame in 3D in place of the stud layer (with the cavity insulation between the studs, unless that is hidden).</summary>
    public bool ShowFraming { get; set; }
    /// <summary>
    /// Layers of the assembly (by position, exterior first) left out of the 3D view, so the frame,
    /// the waterproofing or any other layer can be seen on its own. Plans and quantities keep them.
    /// </summary>
    public List<int> HiddenLayers { get; set; } = new();

    public override Category Category => Category.Walls;

    [JsonIgnore] public double Length => Start.DistanceTo(End);
    [JsonIgnore] public Vec2 Direction => (End - Start).Normalized();
    /// <summary>Toward the exterior face.</summary>
    [JsonIgnore] public Vec2 ExteriorNormal => Flipped ? -Direction.Perp : Direction.Perp;

    public double BaseElevation(Project p) => p.LevelElevation(LevelId) + BaseOffset;

    public double ResolvedHeight(Project p)
    {
        if (TopLevelId is { } top && p.Level(top) is { } tl)
            return tl.Elevation + TopOffset - BaseElevation(p);
        return Height;
    }

    public double Thickness(Project p) => p.Assembly(Assembly)?.Thickness ?? 0.5;

    /// <summary>Offset (along the exterior normal) of the exterior face from the drawn line.</summary>
    public double ExteriorFaceOffset(Project p)
    {
        double t = Thickness(p);
        return LocationLine switch { WallLocationLine.ExteriorFace => 0, WallLocationLine.InteriorFace => t, _ => t / 2 };
    }

    /// <summary>Offset of the wall's centre of thickness from the drawn line (along the exterior normal).</summary>
    public double CenterOffset(Project p) => ExteriorFaceOffset(p) - Thickness(p) / 2;

    public override IEnumerable<Guid> DependsOn(Project p)
    {
        // a wall's ends depend on the walls it joins, and its openings on what it hosts
        foreach (var (other, _) in WallJoins.JoinedAt(this, p, atStart: true)) yield return other.Id;
        foreach (var (other, _) in WallJoins.JoinedAt(this, p, atStart: false)) yield return other.Id;
        foreach (var f in p.Elements.OfType<FamilyInstance>().Where(f => f.HostId == Id)) yield return f.Id;
        foreach (var sf in p.Elements.OfType<Storefront>().Where(x => x.HostId == Id)) yield return sf.Id;
        if (TopLevelId is { } t) yield return t;
    }

    public override ElementGeometry Generate(RegenContext ctx)
    {
        var p = ctx.Project;
        var g = new ElementGeometry();
        double len = Length;
        if (len < 1.0 / 96)
        {
            g.Warnings.Add("wall is shorter than 1/8\" and was not built");
            return g;
        }
        var asm = p.Assembly(Assembly);
        if (asm == null || asm.Layers.Count == 0)
        {
            g.Warnings.Add($"assembly '{Assembly}' was not found; a 6\" generic wall is shown");
            asm = new AssemblyType { Name = "Generic", Layers = { new AssemblyLayer("Default", 0.5, LayerFunction.Structure) } };
        }
        double z0 = BaseElevation(p), h = ResolvedHeight(p);
        if (h <= 1e-6)
        {
            g.Warnings.Add("wall height is zero or negative (top level below base?)");
            return g;
        }

        var dir = Direction; var n = ExteriorNormal;
        double extFace = ExteriorFaceOffset(p);
        var startLine = WallJoins.EndLine(this, p, atStart: true, g.Warnings);
        var endLine = WallJoins.EndLine(this, p, atStart: false, g.Warnings);

        // openings in wall coordinates: u along the wall from Start, z above the wall base
        var holes = new List<(double u0, double u1, double z0, double z1)>();
        foreach (var fi in ctx.Hosted(Id))
        {
            var fam = ctx.Library.Find(fi.Family);
            if (fam?.Opening == null) continue;
            var rp = ctx.Params(fi, fam, fi.HostContext(this, p));
            double w = Families.FamilyGeometry.Num(fam.Opening.Width, rp);
            double oh = Families.FamilyGeometry.Num(fam.Opening.Height, rp);
            double sill = Families.FamilyGeometry.Num(fam.Opening.Sill, rp);
            double u0 = fi.OffsetAlongHost - w / 2, u1 = fi.OffsetAlongHost + w / 2;
            if (u0 < -1e-6 || u1 > len + 1e-6) g.Warnings.Add($"{fi.Family} '{fi.Mark ?? fi.TypeName}' runs past the end of the wall");
            double hz0 = Math.Max(0, sill), hz1 = Math.Min(h, sill + oh);
            if (sill + oh > h + 1e-6) g.Warnings.Add($"{fi.Family} '{fi.Mark ?? fi.TypeName}' is taller than the wall");
            u0 = Math.Clamp(u0, 0, len); u1 = Math.Clamp(u1, 0, len);
            if (u1 - u0 > 1e-6 && hz1 - hz0 > 1e-6) holes.Add((u0, u1, hz0, hz1));
        }
        // storefronts set into the wall cut their whole frame out
        foreach (var sf in p.Elements.OfType<Storefront>().Where(x => x.HostId == Id))
        {
            double u0 = sf.OffsetAlongHost - sf.Width / 2, u1 = sf.OffsetAlongHost + sf.Width / 2;
            if (u0 < -1e-6 || u1 > len + 1e-6) g.Warnings.Add($"storefront '{sf.Mark ?? sf.Name}' runs past the end of the wall");
            double hz0 = Math.Max(0, sf.SillHeight), hz1 = Math.Min(h, sf.SillHeight + sf.Height);
            if (sf.SillHeight + sf.Height > h + 1e-6) g.Warnings.Add($"storefront '{sf.Mark ?? sf.Name}' is taller than the wall");
            u0 = Math.Clamp(u0, 0, len); u1 = Math.Clamp(u1, 0, len);
            if (u1 - u0 > 1e-6 && hz1 - hz0 > 1e-6) holes.Add((u0, u1, hz0, hz1));
        }
        for (int a = 0; a < holes.Count; a++)
            for (int b = a + 1; b < holes.Count; b++)
                if (holes[a].u0 < holes[b].u1 - 1e-6 && holes[b].u0 < holes[a].u1 - 1e-6 &&
                    holes[a].z0 < holes[b].z1 - 1e-6 && holes[b].z0 < holes[a].z1 - 1e-6)
                    g.Warnings.Add("two openings in this wall overlap");

        var breaks = new SortedSet<double> { 0, len };
        foreach (var hl in holes) { breaks.Add(hl.u0); breaks.Add(hl.u1); }
        var us = breaks.ToList();

        // layer offsets from the exterior face inward
        var layerOffsets = new List<(AssemblyLayer layer, double o0, double o1)>();
        int studLayer = asm.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
        double o = extFace;
        foreach (var layer in asm.Layers)
        {
            layerOffsets.Add((layer, o, o - layer.Thickness));
            o -= layer.Thickness;
        }

        // point at (u along the wall, o across it); u = 0 / len snap to the end lines
        Vec2 At(double u, double off, bool snapStart, bool snapEnd)
        {
            var onOffset = Start + n * off;
            if (snapStart && startLine is { } sl) return Intersect(onOffset, dir, sl.point, sl.dir) ?? onOffset + dir * u;
            if (snapEnd && endLine is { } el) return Intersect(onOffset, dir, el.point, el.dir) ?? onOffset + dir * u;
            return onOffset + dir * u;
        }

        // the frame of a stud wall: its takeoff always, and in 3D when asked for
        var frame = Frame(p, holes, h, len, layerOffsets, At, asm, g, studLayer);
        bool framed = ShowFraming && frame != null;
        bool Shown(int i) => !HiddenLayers.Contains(i) && !(framed && i == studLayer);

        const double cutHeight = 4.0; // plan cut plane above the wall base
        double grossArea = len * h, openingArea = 0;
        for (int k = 0; k + 1 < us.Count; k++)
        {
            double ua = us[k], ub = us[k + 1];
            if (ub - ua < 1e-6) continue;
            double mid = (ua + ub) / 2;
            var blocked = holes.Where(hl => hl.u0 <= mid && mid <= hl.u1).Select(hl => (hl.z0, hl.z1)).OrderBy(r => r.z0).ToList();
            var solid = new List<(double, double)>();
            double zc = 0;
            foreach (var (b0, b1) in blocked)
            {
                if (b0 > zc + 1e-6) solid.Add((zc, b0));
                zc = Math.Max(zc, b1);
            }
            if (h > zc + 1e-6) solid.Add((zc, h));
            foreach (var (b0, b1) in blocked) openingArea += (ub - ua) * (b1 - b0);

            bool s = k == 0, e = k + 2 == us.Count;
            for (int li = 0; li < layerOffsets.Count; li++)
            {
                var (layer, o0, o1) = layerOffsets[li];
                if (layer.Thickness < 1e-9) continue;
                var quad = new List<Vec2> { At(ua, o0, s, false), At(ub, o0, false, e), At(ub, o1, false, e), At(ua, o1, s, false) };
                bool shown = Shown(li);
                foreach (var (sz0, sz1) in solid)
                {
                    if (shown) g.For(layer.Material).AddExtrusion(quad, z0 + sz0, z0 + sz1);
                    if (sz0 <= cutHeight && cutHeight <= sz1)
                        g.Plan.Add(new PlanCurve(quad, true, layer.Function == LayerFunction.Structure ? PlanStyle.Cut : PlanStyle.Projection));
                }
            }
        }

        double netArea = grossArea - openingArea;
        g.Quantities["Length"] = len;
        g.Quantities["Height"] = h;
        g.Quantities["Gross Area"] = grossArea;
        g.Quantities["Opening Area"] = openingArea;
        g.Quantities["Net Area"] = netArea;
        g.Quantities["Volume"] = netArea * asm.Thickness;
        foreach (var (layer, _, _) in layerOffsets)
            g.AddQuantity($"Volume: {layer.Material}", netArea * layer.Thickness);
        // finish faces, for paint and wallcovering takeoff (QTO-02)
        g.Quantities["Exterior Face Area"] = netArea;
        g.Quantities["Interior Face Area"] = netArea;
        return g;
    }

    /// <summary>
    /// Lays out the frame (WALL-03) when the assembly is wood studs: adds its members to the cut
    /// list and quantities, and to the 3D model when <see cref="ShowFraming"/> is on.
    /// </summary>
    private Framing.WallFrame? Frame(Project p, List<(double u0, double u1, double z0, double z1)> holes, double h, double len,
                                     List<(AssemblyLayer layer, double o0, double o1)> layers, Func<double, double, bool, bool, Vec2> at,
                                     AssemblyType asm, ElementGeometry g, int studLayer)
    {
        if (Framing.WallFraming.StudDepth(asm) is not { } depth) return null;
        var studs = layers.First(l => l.layer.Function == LayerFunction.Structure);
        var opt = Framing.FrameOptions.From(asm.Framing);
        double mid = (studs.o0 + studs.o1) / 2;
        var dir = Direction;
        double U(Vec2 q) => (q - Start).Dot(dir);
        double uS = U(at(0, mid, true, false)), uE = U(at(len, mid, false, true));
        bool Corner(bool atStart) => WallJoins.JoinedAt(this, p, atStart).Any(j => j.kind == WallJoins.JoinKind.L && Math.Abs(j.other.Direction.Dot(dir)) < 0.9999);
        // walls whose end lands on this wall's run
        var tees = new List<(double u, double depth)>();
        foreach (var o in p.Elements.OfType<Wall>())
        {
            if (o.Id == Id || o.LevelId != LevelId) continue;
            foreach (bool oStart in new[] { true, false })
                if (WallJoins.JoinedAt(o, p, oStart).Any(j => j.other.Id == Id && j.kind == WallJoins.JoinKind.T))
                {
                    var oAsm = p.Assembly(o.Assembly);
                    double oDepth = Framing.WallFraming.StudDepth(oAsm) ?? o.Thickness(p);
                    // the tee's stud layer centre, along this wall
                    double oc = o.CenterOffset(p);
                    if (oAsm != null)
                    {
                        double off = o.ExteriorFaceOffset(p);
                        foreach (var l in oAsm.Layers) { if (l.Function == LayerFunction.Structure) { oc = off - l.Thickness / 2; break; } off -= l.Thickness; }
                    }
                    var foot = (oStart ? o.Start : o.End) + o.ExteriorNormal * oc;
                    tees.Add((U(foot), oDepth));
                }
        }
        var openings = holes.Select(x => new Framing.FrameOpening(x.u0, x.u1, x.z0, x.z1)).ToList();
        double spacing = asm.Framing?.Spacing ?? StudSpacing;
        var frame = Framing.WallFraming.Layout(Math.Min(uS, uE), Math.Max(uS, uE), h, depth, spacing / 12, openings, Corner(true), Corner(false), tees, opt);
        g.Warnings.AddRange(frame.Warnings.Select(w => "framing: " + w));
        Framing.WallFraming.ApplyEdits(frame, StudsRemoved, StudsAdded, opt, h);

        double z0 = BaseElevation(p);
        var n = ExteriorNormal;
        LastFrame = new FrameInModel(frame, Start, dir, n, studs.o0, studs.o1, z0);
        double bf = 0;
        List<Vec2> Quad(double u0, double u1) => new() { Start + dir * u0 + n * studs.o0, Start + dir * u1 + n * studs.o0, Start + dir * u1 + n * studs.o1, Start + dir * u0 + n * studs.o1 };
        foreach (var m in frame.Members)
        {
            if (!opt.Steel) bf += Framing.WallFraming.BoardFeet(m, depth);
            g.CutList.Add(new CutPart(Framing.WallFraming.PartName(m.Kind), m.Size, m.Length, m.Horizontal ? m.Z1 - m.Z0 : m.U1 - m.U0, depth, 1, Mark ?? Name));
            if (!ShowFraming) continue;
            string material = opt.Steel ? "Steel Stud"
                : m.Size.StartsWith("PT ") ? "Wood - Pressure Treated"
                : m.Kind == Framing.MemberKind.Header ? "Wood - Pine" : "Wood Stud";
            g.For(material).AddExtrusion(Quad(m.U0, m.U1), z0 + m.Z0, z0 + m.Z1);
        }
        // the cavity between the members, filled with the stud layer's insulation
        if (ShowFraming && !HiddenLayers.Contains(studLayer) && studs.layer.Material.StartsWith("Insulation", StringComparison.OrdinalIgnoreCase))
            foreach (var (u0, u1, c0, c1) in Cavities(frame, holes, h))
                g.For(studs.layer.Material).AddExtrusion(Quad(u0, u1), z0 + c0, z0 + c1);

        g.Quantities["Studs"] = frame.Members.Count(m => !m.Horizontal);
        g.Quantities["Plates (LF)"] = frame.Members.Where(m => m.Kind is Framing.MemberKind.BottomPlate or Framing.MemberKind.TopPlate).Sum(m => m.Length);
        if (!opt.Steel) g.Quantities["Framing (BF)"] = bf;
        if (frame.Anchors.Count > 0) g.Quantities[opt.Steel ? "Track pins" : "Anchor bolts"] = frame.Anchors.Count;
        return frame;
    }

    /// <summary>
    /// The empty bays of a frame, as boxes in wall coordinates: everything between the end studs and
    /// the plates that no member or opening fills. Swept along the wall between member edges, so
    /// every member either covers a strip completely or misses it.
    /// </summary>
    /// <summary>The frame from the last regeneration, placed in the model: for MEP to go through and the framing view.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public FrameInModel? LastFrame { get; private set; }

    public override void KeepRuntimeFrom(Element previous) { if (previous is Wall w) LastFrame = w.LastFrame; }

    /// <summary>A wall frame and where it sits: along the wall from its start, across from the wall line (o0..o1), up from its base.</summary>
    public sealed record FrameInModel(Framing.WallFrame Frame, Vec2 Start, Vec2 Dir, Vec2 Normal, double O0, double O1, double BaseZ)
    {
        /// <summary>A member's solid corners in the model: min and max of its box, in the wall's own axes, as model points.</summary>
        public (Vec3 a, Vec3 b) Axis(Framing.FrameMember m)
        {
            // the member's centre line: along the wall for plates and headers, up for studs
            double mid = (O0 + O1) / 2;
            var across = Normal * mid;
            if (m.U1 - m.U0 > m.Z1 - m.Z0)
                return ((Start + Dir * m.U0 + across).At(BaseZ + (m.Z0 + m.Z1) / 2), (Start + Dir * m.U1 + across).At(BaseZ + (m.Z0 + m.Z1) / 2));
            double u = (m.U0 + m.U1) / 2;
            return ((Start + Dir * u + across).At(BaseZ + m.Z0), (Start + Dir * u + across).At(BaseZ + m.Z1));
        }
        /// <summary>A point of the model in the wall's axes: along, across from the wall line, up from the base.</summary>
        public (double u, double o, double z) Local(Vec3 q) => ((q.XY - Start).Dot(Dir), (q.XY - Start).Dot(Normal), q.Z - BaseZ);
    }

    public static IEnumerable<(double u0, double u1, double z0, double z1)> Cavities(Framing.WallFrame frame, List<(double u0, double u1, double z0, double z1)> holes, double height)
    {
        if (frame.Members.Count == 0) yield break;
        double uMin = frame.Members.Min(m => m.U0), uMax = frame.Members.Max(m => m.U1);
        var cuts = new SortedSet<double> { uMin, uMax };
        foreach (var m in frame.Members) { cuts.Add(m.U0); cuts.Add(m.U1); }
        foreach (var hl in holes) { cuts.Add(hl.u0); cuts.Add(hl.u1); }
        var us = cuts.Where(u => u >= uMin - 1e-9 && u <= uMax + 1e-9).ToList();
        for (int i = 0; i + 1 < us.Count; i++)
        {
            double a = us[i], b = us[i + 1];
            if (b - a < 1.0 / 96) continue;
            double mid = (a + b) / 2;
            var full = new List<(double, double)>();
            foreach (var m in frame.Members) if (m.U0 <= mid && mid <= m.U1) full.Add((m.Z0, m.Z1));
            foreach (var hl in holes) if (hl.u0 <= mid && mid <= hl.u1) full.Add((hl.z0, hl.z1));
            double z = 0;
            foreach (var (f0, f1) in full.OrderBy(x => x.Item1))
            {
                if (f0 > z + 1.0 / 96) yield return (a, b, z, f0);
                z = Math.Max(z, f1);
            }
            if (height > z + 1.0 / 96) yield return (a, b, z, height);
        }
    }

    private static Vec2? Intersect(Vec2 p, Vec2 d, Vec2 q, Vec2 e)
    {
        double den = d.Cross(e);
        if (Math.Abs(den) < 1e-9) return null;
        double t = (q - p).Cross(e) / den;
        return p + d * t;
    }
}

/// <summary>How wall ends meet (WALL-02).</summary>
public static class WallJoins
{
    public const double Tolerance = 1.0 / 48; // 1/4"

    public enum JoinKind { L, T }

    /// <summary>Walls joined at one end of <paramref name="w"/>: L where ends meet, T where this end lands on another wall's run.</summary>
    public static IEnumerable<(Wall other, JoinKind kind)> JoinedAt(Wall w, Project p, bool atStart)
    {
        var pt = atStart ? w.Start : w.End;
        foreach (var o in p.Elements.OfType<Wall>())
        {
            if (o.Id == w.Id || o.LevelId != w.LevelId) continue;
            if (o.Start.DistanceTo(pt) < Tolerance || o.End.DistanceTo(pt) < Tolerance) { yield return (o, JoinKind.L); continue; }
            var d = o.End - o.Start; double len2 = d.Dot(d);
            if (len2 < 1e-12) continue;
            double t = (pt - o.Start).Dot(d) / len2;
            if (t <= 0 || t >= 1) continue;
            var foot = o.Start + d * t;
            if (foot.DistanceTo(pt) < Tolerance) yield return (o, JoinKind.T);
        }
    }

    /// <summary>
    /// The line an end of the wall is cut along: the mitre bisector for an L, the other wall's near
    /// face for a T, or null (square end) when free. Ambiguous ends get a warning and a square end.
    /// </summary>
    public static (Vec2 point, Vec2 dir)? EndLine(Wall w, Project p, bool atStart, List<string> warnings)
    {
        var joins = JoinedAt(w, p, atStart).ToList();
        if (joins.Count == 0) return null;
        if (joins.Count > 1)
        {
            warnings.Add($"{joins.Count + 1} walls meet at one end; that end is left square (resolve with a cleanup rule)");
            return null;
        }
        var (o, kind) = joins[0];
        var pt = atStart ? w.Start : w.End;
        var away = atStart ? w.Direction : -w.Direction; // from the joint into this wall

        if (kind == JoinKind.L)
        {
            bool oStartsHere = o.Start.DistanceTo(pt) < Tolerance;
            var awayO = oStartsHere ? o.Direction : -o.Direction;
            double cos = away.Dot(awayO);
            if (cos > Math.Cos(10 * Math.PI / 180))
            {
                warnings.Add("walls meet at under 10°; the corner is left square");
                return null;
            }
            if (cos < -0.9999) return (pt, away.Perp); // straight continuation: square cut, layers continue
            // the mitre runs through the corner of the two exterior faces and the corner of the two interior faces
            var nW = w.ExteriorNormal; var nO = o.ExteriorNormal;
            var extW = pt + nW * w.ExteriorFaceOffset(p); var extO = pt + nO * o.ExteriorFaceOffset(p);
            var intW = extW - nW * w.Thickness(p); var intO = extO - nO * o.Thickness(p);
            var a = LineX(extW, away, extO, awayO); var b = LineX(intW, away, intO, awayO);
            if (a is { } ea && b is { } ib && ea.DistanceTo(ib) > 1e-6) return (ea, (ib - ea).Normalized());
            warnings.Add("could not mitre this corner; the end is left square");
            return null;
        }

        // T: stop at the face of the other wall that faces this one
        // a wall arriving from the exterior side stops at the exterior face, and vice versa
        var nOther = o.ExteriorNormal;
        double faceOffset = away.Dot(nOther) > 0 ? o.ExteriorFaceOffset(p) : o.ExteriorFaceOffset(p) - o.Thickness(p);
        return (o.Start + nOther * faceOffset, o.Direction);
    }

    private static Vec2? LineX(Vec2 p, Vec2 d, Vec2 q, Vec2 e)
    {
        double den = d.Cross(e);
        if (Math.Abs(den) < 1e-9) return null;
        return p + d * ((q - p).Cross(e) / den);
    }
}
