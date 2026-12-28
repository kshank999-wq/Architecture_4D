using System.Globalization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Mep;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Views;

/// <summary>
/// A wall cut through top to bottom at a point along it, with what runs inside: every layer at its thickness, the
/// plates, the floor and ceiling lines, and the pipes, duct and cable in the cavity - a run along the wall cut
/// through as a circle, one up the wall as a band - and the boxes and devices on its faces, each named. A wet
/// wall shows its supplies, waste and vent; an electrical wall its boxes and cable.
/// </summary>
public static class WallSystemsSection
{
    public static SectionDrawing Build(Document doc, Wall wall, double along)
    {
        var p = doc.Project;
        doc.Geometry(wall);
        var d = new SectionDrawing();
        var asm = p.Assembly(wall.Assembly);
        double h = wall.ResolvedHeight(p) * 12, ext = wall.ExteriorFaceOffset(p), thick = wall.Thickness(p) * 12;
        string Color(string m) => p.Material(m)?.Color ?? "#BFBFBF";
        // the layers, exterior on the left
        double x = 0;
        int studLayer = -1;
        var layers = asm?.Layers ?? new List<AssemblyLayer>();
        for (int i = 0; i < layers.Count; i++)
        {
            var l = layers[i];
            double w = l.Thickness * 12;
            if (l.Function == LayerFunction.Structure) studLayer = i;
            d.Add(new SectionRect(x, 0, x + w, h, l.Function == LayerFunction.Structure ? "#FFFFFF" : Color(l.Material)));
            x += w;
        }
        // plates in the stud layer
        if (studLayer >= 0)
        {
            double s0 = layers.Take(studLayer).Sum(l => l.Thickness) * 12, s1 = s0 + layers[studLayer].Thickness * 12;
            d.Add(new SectionRect(s0, 0, s1, 1.5, Color("Wood Stud")));
            d.Add(new SectionRect(s0, h - 3, s1, h - 1.5, Color("Wood Stud")));
            d.Add(new SectionRect(s0, h - 1.5, s1, h, Color("Wood Stud")));
            WallSection.X(d, s0, 0, s1, 1.5); WallSection.X(d, s0, h - 3, s1, h - 1.5); WallSection.X(d, s0, h - 1.5, s1, h);
            d.Add(new SectionText((s0 + s1) / 2, h * 0.92, "STUD CAVITY", 6, TextAnchor.Center));
        }
        // floor and ceiling
        d.Add(new SectionLine(-24, 0, thick + 24, 0, "#202020", 1.6));
        var ceiling = p.Elements.OfType<Ceiling>().Where(c => c.LevelId == wall.LevelId).Select(c => doc.Geometry(c).Quantities.GetValueOrDefault("Height") * 12).Where(z => z > 0 && z < h).DefaultIfEmpty(0).Max();
        if (ceiling > 0) d.Add(new SectionLine(thick, ceiling, thick + 24, ceiling, "#202020", 1.0));
        d.Add(new SectionText(-22, -6, "EXTERIOR", 7, TextAnchor.Left, true));
        d.Add(new SectionText(thick + 2, -6, "INTERIOR", 7, TextAnchor.Left, true));

        // what is in the wall at this point
        var notes = new List<(double x, double y, string text)>();
        var fr = wall.LastFrame;
        double baseZ = wall.BaseElevation(p);
        (double u, double o, double z) Local(Vec3 q) => fr?.Local(q) ?? ((q.XY - wall.Start).Dot(wall.Direction), (q.XY - wall.Start).Dot(wall.ExteriorNormal), q.Z - baseZ);
        double X(double o) => (ext - o) * 12;
        foreach (var r in p.Elements.OfType<MepRun>())
        {
            var pts = r.ModelPoints(p);
            double rad = r.Radius * 12;
            string label = $"{(r.Rectangular ? $"{r.DuctWidth:0}x{r.DuctHeight:0}" : MepCatalog.SizeName(r.Size, r.Spec.Kind))} {r.Spec.Name} {MepCatalog.Abbrev(r.System)}";
            for (int i = 1; i < pts.Count; i++)
            {
                var a = Local(pts[i - 1]); var b = Local(pts[i]);
                // it has to be inside the wall's thickness
                bool inside(double o) => X(o) > -rad && X(o) < thick + rad;
                if (Math.Abs(a.u - b.u) > 1e-6 && (a.u - along) * (b.u - along) <= 0)
                {
                    double t = (along - a.u) / (b.u - a.u);
                    double o = a.o + (b.o - a.o) * t, z = a.z + (b.z - a.z) * t;
                    if (!inside(o) || z < 0 || z * 12 > h) continue;
                    double cx = X(o), cy = z * 12;
                    for (int k = 0; k < 16; k++)
                    {
                        double a0 = k * Math.PI / 8, a1 = (k + 1) * Math.PI / 8;
                        d.Add(new SectionLine(cx + rad * Math.Cos(a0), cy + rad * Math.Sin(a0), cx + rad * Math.Cos(a1), cy + rad * Math.Sin(a1), MepCatalog.Color(r.System), 1.4));
                    }
                    notes.Add((cx, cy, label));
                }
                else if (Math.Abs(a.u - along) < rad / 12 + 1.0 / 12 && Math.Abs(b.u - along) < rad / 12 + 1.0 / 12 && inside(a.o))
                {
                    // up or down the wall at this point: a band
                    double cx = X(a.o), y0 = Math.Max(0, Math.Min(a.z, b.z) * 12), y1 = Math.Min(h, Math.Max(a.z, b.z) * 12);
                    if (y1 - y0 < 0.5) continue;
                    d.Add(new SectionLine(cx - rad, y0, cx - rad, y1, MepCatalog.Color(r.System), 1.4));
                    d.Add(new SectionLine(cx + rad, y0, cx + rad, y1, MepCatalog.Color(r.System), 1.4));
                    notes.Add((cx, (y0 + y1) / 2, label));
                }
            }
        }
        foreach (var dev in p.Elements.OfType<MepDevice>().Where(v => v.HostId == wall.Id))
        {
            var m = dev.Placement(p);
            var c = Local(m.TransformPoint(Vec3.Zero));
            var (bw, bd, bh) = dev.Box;
            if (Math.Abs(c.u - along) > bw / 2 + 0.25) continue;
            double cx = X(c.o), cy = c.z * 12;
            d.Add(new SectionRect(cx - bd * 6, cy - bh * 6, cx + bd * 6, cy + bh * 6, "#2F6FD0"));
            notes.Add((cx, cy, $"{Words(dev.Kind.ToString())} in its box at {CutList(c.z)} to centre"));
        }
        // fixtures backing onto the wall: their rough-ins
        foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.PlumbingFixtures))
            foreach (var pc in FixtureConnectors.Placed(p, fi))
            {
                var c = Local(pc.At);
                if (Math.Abs(c.u - along) > 0.6 || X(c.o) < -6 || X(c.o) > thick + 30) continue;
                notes.Add((X(c.o), c.z * 12, $"{fi.Family.Replace("Plumbing - ", "")} {pc.Connector.Name.ToLowerInvariant()} rough-in at {CutList(c.z)}"));
            }
        // labels down the right
        double labelX = thick + 30, step = 3.2;
        double y = h - 4;
        for (int i = 0; i < layers.Count; i++)
        {
            double mid = layers.Take(i).Sum(l => l.Thickness) * 12 + layers[i].Thickness * 6;
            d.Add(new SectionLine(mid, h, mid, h + 6 + (layers.Count - i) * step, "#9A9A9A", 0.5, true));
            d.Add(new SectionLine(mid, h + 6 + (layers.Count - i) * step, labelX - 1, h + 6 + (layers.Count - i) * step, "#9A9A9A", 0.5, true));
            d.Add(new SectionText(labelX, h + 6 + (layers.Count - i) * step, $"{layers[i].DisplayName} - {WallSection.Inches(layers[i].Thickness * 12)}", 8));
        }
        foreach (var (nx, ny, text) in notes.OrderByDescending(n => n.y))
        {
            double ty = Math.Min(y, ny);
            d.Add(new SectionLine(nx, ny, labelX - 1, ty, "#707070", 0.6));
            d.Add(new SectionText(labelX, ty, text, 8));
            y = ty - step;
        }
        if (notes.Count == 0) d.Add(new SectionText(labelX, h / 2, "NOTHING RUNS IN THE WALL HERE", 8));
        d.Add(new SectionLine(0, -10, thick, -10, "#202020", 0.8));
        d.Add(new SectionText(thick / 2, -13, WallSection.Inches(thick), 8, TextAnchor.Center, true));
        return d;

        static string CutList(double ft) => Framing.CutList.Length16(ft).Replace("'-", "'-");
        static string Words(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) && char.IsLower(s[i - 1]) ? " " + char.ToLowerInvariant(c) : c.ToString()));
    }

    /// <summary>The section as a labelled linework detail at 1" = 1'-0".</summary>
    public static Details.Detail Detail(Document doc, Wall wall, double along) =>
        Details.Detail.FromDrawing(Build(doc, wall, along), $"Wall Systems Section - {wall.Name} at {Framing.CutList.Length16(along)}", Details.StandardDetails.WallSections, $"Wall: {wall.Name}", 1);
}
