using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;
using static Architecture4D.Core.Interop.Ifc.StepFile;

namespace Architecture4D.Core.Interop.Ifc;

/// <summary>What an IFC file gave: its elements ready to add, its storeys, and how it was read.</summary>
public sealed class IfcImportResult
{
    public string Source { get; init; } = "";
    public string Schema { get; init; } = "";
    public List<ImportedElement> Elements { get; } = new();
    /// <summary>The storeys by name, their elevation in model feet; elements point at them by index.</summary>
    public List<(string name, double elevation)> Storeys { get; } = new();
    public Dictionary<ImportedElement, int> StoreyOf { get; } = new();
    public double FeetPerUnit { get; set; } = 1;
    public string UnitName { get; set; } = "";
    /// <summary>True when the file placed itself on the survey (IfcMapConversion).</summary>
    public bool Georeferenced { get; set; }
    public List<string> Notes { get; } = new();
    public Dictionary<string, int> Unread { get; } = new();
    /// <summary>
    /// The survey placement a project with none takes from the file: an empty project whose survey
    /// point was never set adopts the model's, so the model lands at its origin rather than miles away.
    /// </summary>
    public ProjectLocation? Adopt { get; set; }
}

/// <summary>
/// Reads an IFC model from ArchiCAD, Revit, Vectorworks, Allplan or any other program that writes
/// IFC 2x3 or 4, into elements of this model: walls, slabs, roofs, doors, windows, stairs, railings,
/// columns, beams, coverings, furniture and fixtures, with their storeys, types, names and colours.
///
/// - Units are the file's own (IfcUnitAssignment): millimetres, metres, feet or inches become feet.
/// - Placement: through IfcMapConversion to survey coordinates, and through the project's survey
///   point into the model, when the file has one. Otherwise the file's origin is put on the model's
///   origin, and a two-point placement lines it up afterwards.
/// - Shapes: swept solids (rectangle, circle, I, arbitrary and with-voids profiles), faceted and
///   shell breps, triangulated and polygonal face sets, mapped items, boolean clipping with half
///   spaces, CSG blocks and swept disks. Openings (IfcRelVoidsElement) are cut from their hosts.
/// What cannot be read is counted and reported, never guessed.
/// </summary>
public sealed class IfcImport
{
    private readonly StepFile _f;
    private readonly Project _p;
    private double _unit = 1;            // feet per file length unit
    private double _angle = 1;           // radians per file plane angle unit
    private Func<Vec3, Vec3> _toModel;   // file world (feet) to model feet
    private readonly Dictionary<int, Mat4> _placements = new();
    private readonly Dictionary<int, string> _itemColor = new();
    private readonly Dictionary<int, string> _materialColor = new();
    private readonly IfcImportResult _r;

    private IfcImport(StepFile f, Project p, string source)
    {
        _f = f; _p = p;
        _r = new IfcImportResult { Source = source, Schema = f.Schema };
        _toModel = v => v;
    }

    public static IfcImportResult Read(string text, Project p, string source) => Read(StepFile.Parse(text), p, source);

    public static IfcImportResult Read(StepFile f, Project p, string source)
    {
        var imp = new IfcImport(f, p, source);
        imp.Run();
        return imp._r;
    }

    // ================================================================== the elements
    private static readonly Dictionary<string, Category> Classes = new()
    {
        ["IFCWALL"] = Category.Walls, ["IFCWALLSTANDARDCASE"] = Category.Walls, ["IFCWALLELEMENTEDCASE"] = Category.Walls,
        ["IFCCURTAINWALL"] = Category.Walls, ["IFCSLAB"] = Category.Floors, ["IFCSLABSTANDARDCASE"] = Category.Floors,
        ["IFCROOF"] = Category.Roofs, ["IFCDOOR"] = Category.Doors, ["IFCDOORSTANDARDCASE"] = Category.Doors,
        ["IFCWINDOW"] = Category.Windows, ["IFCWINDOWSTANDARDCASE"] = Category.Windows,
        ["IFCSTAIR"] = Category.Stairs, ["IFCSTAIRFLIGHT"] = Category.Stairs, ["IFCRAMP"] = Category.Stairs, ["IFCRAMPFLIGHT"] = Category.Stairs,
        ["IFCRAILING"] = Category.Railings, ["IFCCOLUMN"] = Category.Columns, ["IFCCOLUMNSTANDARDCASE"] = Category.Columns,
        ["IFCBEAM"] = Category.StructuralFraming, ["IFCBEAMSTANDARDCASE"] = Category.StructuralFraming, ["IFCMEMBER"] = Category.StructuralFraming,
        ["IFCPLATE"] = Category.Windows, ["IFCCOVERING"] = Category.GenericModels, ["IFCFOOTING"] = Category.GenericModels,
        ["IFCFURNISHINGELEMENT"] = Category.Furniture, ["IFCFURNITURE"] = Category.Furniture, ["IFCSYSTEMFURNITUREELEMENT"] = Category.Casework,
        ["IFCSANITARYTERMINAL"] = Category.PlumbingFixtures, ["IFCFLOWTERMINAL"] = Category.PlumbingFixtures,
        ["IFCLIGHTFIXTURE"] = Category.LightingFixtures, ["IFCBUILDINGELEMENTPROXY"] = Category.GenericModels,
        ["IFCCHIMNEY"] = Category.GenericModels, ["IFCSHADINGDEVICE"] = Category.GenericModels, ["IFCDISCRETEACCESSORY"] = Category.GenericModels,
    };

    private static readonly Dictionary<Category, string> DefaultColor = new()
    {
        [Category.Walls] = "#D9D4C8", [Category.Floors] = "#B8B2A6", [Category.Roofs] = "#6E6A66", [Category.Doors] = "#A0764A",
        [Category.Windows] = "#9CC8E8", [Category.Stairs] = "#C8C0B0", [Category.Railings] = "#5A5A5A", [Category.Columns] = "#C0C0C0",
        [Category.StructuralFraming] = "#B08850", [Category.Furniture] = "#B09070", [Category.Ceilings] = "#F0F0EC",
    };

    private void Run()
    {
        ReadUnits();
        ReadPlacementOnSurvey();
        ReadColours();

        // what each element is in: storeys, through containment and aggregation
        var storeyOf = new Dictionary<int, int>();
        var storeyEntities = _f.OfType("IFCBUILDINGSTOREY").ToList();
        foreach (var s in storeyEntities.OrderBy(StoreyElevation))
        {
            _r.Storeys.Add((Str(s.Args[2]) is { Length: > 0 } name ? name : $"Storey {_r.Storeys.Count + 1}", _toModel(new Vec3(0, 0, StoreyElevation(s)) * _unit).Z));
            storeyOf[s.Id] = _r.Storeys.Count - 1;
        }
        var container = new Dictionary<int, int>();
        foreach (var rel in _f.OfType("IFCRELCONTAINEDINSPATIALSTRUCTURE"))
            if (rel.Args.Count > 5 && rel.Args[5] is StepRef st && storeyOf.TryGetValue(st.Id, out int si))
                foreach (var e in List(rel.Args[4])) if (e is StepRef er) container[er.Id] = si;
        var parentOf = new Dictionary<int, int>();
        foreach (var rel in _f.OfType("IFCRELAGGREGATES"))
            if (rel.Args.Count > 5 && rel.Args[4] is StepRef whole)
                foreach (var part in List(rel.Args[5])) if (part is StepRef pr) parentOf[pr.Id] = whole.Id;

        // types, openings
        var typeName = new Dictionary<int, string>();
        foreach (var rel in _f.OfType("IFCRELDEFINESBYTYPE"))
            if (rel.Args.Count > 5 && _f.Get(rel.Args[5]) is { } type && Str(type.Args[2]) is { Length: > 0 } tn)
                foreach (var e in List(rel.Args[4])) if (e is StepRef er) typeName[er.Id] = tn;
        var openings = new Dictionary<int, List<StepEntity>>();
        foreach (var rel in _f.OfType("IFCRELVOIDSELEMENT"))
            if (rel.Args.Count > 5 && rel.Args[4] is StepRef host && _f.Get(rel.Args[5]) is { } op)
                (openings.TryGetValue(host.Id, out var l) ? l : openings[host.Id] = new()).Add(op);
        var materialOf = new Dictionary<int, string>();
        foreach (var rel in _f.OfType("IFCRELASSOCIATESMATERIAL"))
            if (rel.Args.Count > 5 && MaterialColour(_f.Get(rel.Args[5]), 0) is { } mc)
                foreach (var e in List(rel.Args[4])) if (e is StepRef er) materialOf[er.Id] = mc;

        // the elements whose parts carry the geometry give the parts their category and storey
        Category? CategoryOf(StepEntity e)
        {
            if (!Classes.TryGetValue(e.Type, out var c)) return null;
            string predefined = e.Args.Count > 8 ? Str(e.Args[8]) ?? "" : "";
            if (e.Type.StartsWith("IFCSLAB") && predefined == "ROOF") return Category.Roofs;
            if (e.Type == "IFCCOVERING") return predefined == "CEILING" ? Category.Ceilings : predefined == "ROOFING" ? Category.Roofs : Category.GenericModels;
            return c;
        }

        int read = 0;
        foreach (var e in _f.Entities.Values)
        {
            if (CategoryOf(e) is not { } cat) continue;
            // a part of a roof is roof, of a stair is stair
            int top = e.Id;
            for (int guard = 0; parentOf.TryGetValue(top, out var up) && guard < 8; guard++)
            {
                if (_f[up] is { } parent && CategoryOf(parent) is { } pc && parent.Type is "IFCROOF" or "IFCSTAIR" or "IFCRAMP" or "IFCCURTAINWALL" or "IFCRAILING") cat = pc;
                top = up;
            }
            var mesh = ElementMesh(e);
            if (mesh == null || mesh.IsEmpty)
            {
                // an assembly whose parts have the shape is not missing anything
                if (!parentOf.ContainsValue(e.Id)) Count("no readable shape: " + e.Type);
                continue;
            }
            if (openings.TryGetValue(e.Id, out var ops))
                foreach (var op in ops)
                    if (ElementMesh(op) is { IsEmpty: false } hole)
                    {
                        try { mesh = Csg.Subtract(mesh, hole); }
                        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or StackOverflowException) { Count("an opening that could not be cut"); }
                    }

            // in model feet, relative to its own lowest corner so it moves as one
            var model = new Mesh();
            foreach (var v in mesh.Positions) model.Positions.Add(_toModel(v * _unit));
            model.Indices.AddRange(mesh.Indices);
            if (model.Volume() < 0) Flip(model);
            var b = model.Bounds();
            var origin = new Vec3(b.Min.X, b.Min.Y, b.Min.Z);
            var ie = new ImportedElement
            {
                ImportedCategory = cat,
                SourceClass = e.Type,
                GlobalId = Str(e.Args[0]),
                Name = Str(e.Args.Count > 2 ? e.Args[2] : null) ?? "",
                TypeName = typeName.TryGetValue(e.Id, out var tn) ? tn : Str(e.Args.Count > 4 ? e.Args[4] : null) ?? "",
                Mark = Str(e.Args.Count > 7 ? e.Args[7] : null),
                Source = _r.Source,
                Origin = origin,
                Color = ColourOf(e, materialOf, top) ?? (DefaultColor.TryGetValue(cat, out var dc) ? dc : "#BFBFBF"),
            };
            foreach (var v in model.Positions) { var d = v - origin; ie.Positions.Add(d.X); ie.Positions.Add(d.Y); ie.Positions.Add(d.Z); }
            ie.Indices.AddRange(model.Indices);
            int s2 = container.TryGetValue(e.Id, out var cs) ? cs : container.TryGetValue(top, out var ct) ? ct : NearestStorey(b.Min.Z);
            _r.Elements.Add(ie);
            if (s2 >= 0) _r.StoreyOf[ie] = s2;
            read++;
        }
        _r.Notes.Add($"{read} elements read from {_r.Source} ({_r.Schema}), lengths in {_r.UnitName}");
        _r.Notes.Add(_r.Adopt != null
            ? $"placed on the survey by the file's map conversion; the project had no survey point and takes the file's (E {_r.Adopt.SurveyPointOfOrigin.X:0.###}, N {_r.Adopt.SurveyPointOfOrigin.Y:0.###})"
            : _r.Georeferenced
            ? "placed on the survey by the file's map conversion"
            : "the file is not placed on a map: its origin is on the model's origin; place it by two points");
        foreach (var (what, n) in _r.Unread.OrderByDescending(x => x.Value)) _r.Notes.Add($"{n} × {what}");
    }

    private int NearestStorey(double z)
    {
        int best = -1;
        for (int i = 0; i < _r.Storeys.Count; i++) if (_r.Storeys[i].elevation <= z + 0.5) best = i;
        return best >= 0 ? best : _r.Storeys.Count > 0 ? 0 : -1;
    }

    private void Count(string what) => _r.Unread[what] = _r.Unread.GetValueOrDefault(what) + 1;

    private static void Flip(Mesh m)
    {
        for (int t = 0; t + 2 < m.Indices.Count; t += 3) (m.Indices[t + 1], m.Indices[t + 2]) = (m.Indices[t + 2], m.Indices[t + 1]);
    }

    private double StoreyElevation(StepEntity s)
    {
        if (s.Args.Count > 5 && _f.Get(s.Args[5]) is { } lp) return Placement(lp).TransformPoint(Vec3.Zero).Z;
        return s.Args.Count > 9 ? Num(s.Args[9]) : 0;
    }

    // ================================================================== units and placement
    private void ReadUnits()
    {
        var project = _f.OfType("IFCPROJECT").FirstOrDefault();
        var assignment = project != null && project.Args.Count > 8 ? _f.Get(project.Args[8]) : _f.OfType("IFCUNITASSIGNMENT").FirstOrDefault();
        _unit = 1 / 0.3048; _r.UnitName = "metres (the file does not say)";
        if (assignment == null) return;
        foreach (var u in List(assignment.Args[0]).Select(_f.Get))
        {
            if (u == null) continue;
            string kind = Str(u.Args.Count > 1 ? u.Args[1] : null) ?? "";
            if (kind == "LENGTHUNIT") { _unit = FeetPer(u); _r.UnitName = UnitName(u); }
            if (kind == "PLANEANGLEUNIT") _angle = RadiansPer(u);
        }
    }

    private static double Prefix(string? p) => p switch
    {
        "MILLI" => 1e-3, "CENTI" => 1e-2, "DECI" => 1e-1, "KILO" => 1e3, "MICRO" => 1e-6, _ => 1,
    };

    /// <summary>Feet per unit of a length unit entity.</summary>
    private double FeetPer(StepEntity u)
    {
        if (u.Type == "IFCSIUNIT") return Prefix(Str(u.Args[2])) / 0.3048;
        if (u.Type == "IFCCONVERSIONBASEDUNIT" || u.Type == "IFCCONVERSIONBASEDUNITWITHOFFSET")
        {
            string name = (Str(u.Args[2]) ?? "").ToUpperInvariant();
            if (name.Contains("FOOT") || name == "FT") return 1;
            if (name.Contains("INCH") || name == "IN") return 1.0 / 12;
            if (_f.Get(u.Args[3]) is { } mwu) return Num(mwu.Args[0]) * (_f.Get(mwu.Args[1]) is { } baseUnit ? FeetPer(baseUnit) : 1 / 0.3048);
        }
        return 1 / 0.3048;
    }

    private string UnitName(StepEntity u) => u.Type == "IFCSIUNIT"
        ? ((Str(u.Args[2]) ?? "") + (Str(u.Args[3]) ?? "METRE")).ToLowerInvariant().Replace("millimetre", "millimetres").Replace("metre", "metres").Replace("metress", "metres")
        : (Str(u.Args[2]) ?? "converted unit").ToLowerInvariant();

    private double RadiansPer(StepEntity u)
    {
        if (u.Type == "IFCSIUNIT") return 1;
        if (_f.Get(u.Args[3]) is { } mwu) return Num(mwu.Args[0]);
        return Math.PI / 180;
    }

    /// <summary>
    /// IfcMapConversion: the file's world in map coordinates, E = Eastings + s·(x·cos − y·sin) and so
    /// on, in the target CRS's map unit, then into survey feet and through the project's survey point.
    /// </summary>
    private void ReadPlacementOnSurvey()
    {
        var mc = _f.OfType("IFCMAPCONVERSION").FirstOrDefault();
        if (mc == null) { _toModel = v => v; return; }
        double e0 = Num(mc.Args[2]), n0 = Num(mc.Args[3]), h0 = Num(mc.Args[4]);
        double ax = NumOrNull(mc.Args.Count > 5 ? mc.Args[5] : null) ?? 1, ay = NumOrNull(mc.Args.Count > 6 ? mc.Args[6] : null) ?? 0;
        double len = Math.Sqrt(ax * ax + ay * ay); if (len < 1e-12) { ax = 1; ay = 0; len = 1; }
        double c = ax / len, s = ay / len;
        double mapFeet = _unit;
        if (_f.Get(mc.Args[1]) is { } crs && crs.Args.Count > 6 && _f.Get(crs.Args[6]) is { } mapUnit) mapFeet = FeetPer(mapUnit);
        double? scale = NumOrNull(mc.Args.Count > 7 ? mc.Args[7] : null);
        // map units per file unit; the file usually omits it when they agree, so work it out when they do not
        double k = scale ?? _unit / mapFeet;
        var loc = _p.Location;
        bool unset = loc.SurveyPointOfOrigin == Vec3.Zero && loc.AngleToNorth == 0 && !_p.Elements.Any(e => e is not Room);
        if (unset)
        {
            loc = new ProjectLocation
            {
                SurveyPointOfOrigin = new Vec3(e0 * mapFeet, n0 * mapFeet, h0 * mapFeet),
                AngleToNorth = Math.Atan2(s, c) * 180 / Math.PI,
                CoordinateSystem = _f.Get(mc.Args[1]) is { } crsN ? Str(crsN.Args[0]) ?? "Unspecified" : "Unspecified",
                VerticalDatum = _p.Location.VerticalDatum,
            };
            _r.Adopt = loc;
        }
        _toModel = vFeet =>
        {
            var v = vFeet / _unit; // back to file units
            double e = e0 + k * (v.X * c - v.Y * s), n = n0 + k * (v.X * s + v.Y * c), h = h0 + k * v.Z;
            return loc.FromSurvey(new Vec3(e * mapFeet, n * mapFeet, h * mapFeet));
        };
        _r.Georeferenced = true;
    }

    private Mat4 Placement(StepEntity lp)
    {
        if (_placements.TryGetValue(lp.Id, out var m)) return m;
        _placements[lp.Id] = Mat4.Identity; // guards a placement that refers to itself
        if (lp.Type == "IFCLOCALPLACEMENT")
        {
            var rel = _f.Get(lp.Args.Count > 1 ? lp.Args[1] : null) is { } a ? Axis(a) : Mat4.Identity;
            m = _f.Get(lp.Args[0]) is { } parent ? Placement(parent) * rel : rel;
        }
        else m = Mat4.Identity; // grid placements are rare in building models
        _placements[lp.Id] = m;
        return m;
    }

    private Vec3 Point(StepEntity? e)
    {
        if (e == null) return Vec3.Zero;
        var c = List(e.Args[0]);
        return new Vec3(c.Count > 0 ? Num(c[0]) : 0, c.Count > 1 ? Num(c[1]) : 0, c.Count > 2 ? Num(c[2]) : 0);
    }

    private Vec3 Direction(StepEntity? e, Vec3 fallback)
    {
        if (e == null) return fallback;
        var v = Point(e);
        return v.Length < 1e-12 ? fallback : v.Normalized();
    }

    /// <summary>IfcAxis2Placement3D / 2D as a matrix (columns x, y, z, origin).</summary>
    private Mat4 Axis(StepEntity a)
    {
        var o = Point(_f.Get(a.Args[0]));
        if (a.Type == "IFCAXIS2PLACEMENT2D")
        {
            var x2 = Direction(_f.Get(a.Args.Count > 1 ? a.Args[1] : null), Vec3.UnitX);
            x2 = new Vec3(x2.X, x2.Y, 0).Normalized();
            return Mat4.FromColumns(x2, new Vec3(-x2.Y, x2.X, 0), Vec3.UnitZ, o);
        }
        var z = Direction(_f.Get(a.Args.Count > 1 ? a.Args[1] : null), Vec3.UnitZ);
        var x = Direction(_f.Get(a.Args.Count > 2 ? a.Args[2] : null), Math.Abs(z.X) > 0.9 ? Vec3.UnitY : Vec3.UnitX);
        x = (x - z * x.Dot(z)).Normalized();
        if (x.Length < 1e-9) x = (Math.Abs(z.X) > 0.9 ? Vec3.UnitY : Vec3.UnitX);
        var y = z.Cross(x);
        return Mat4.FromColumns(x, y, z, o);
    }

    // ================================================================== colours
    private void ReadColours()
    {
        foreach (var si in _f.OfType("IFCSTYLEDITEM"))
            if (si.Args[0] is StepRef item && StyleColour(List(si.Args[1]), 0) is { } c) _itemColor[item.Id] = c;
        foreach (var mdr in _f.OfType("IFCMATERIALDEFINITIONREPRESENTATION"))
        {
            if (mdr.Args.Count < 4 || mdr.Args[3] is not StepRef mat) continue;
            foreach (var rep in List(mdr.Args[2]).Select(_f.Get))
                if (rep != null && rep.Args.Count > 3)
                    foreach (var it in List(rep.Args[3]).Select(_f.Get))
                        if (it is { Type: "IFCSTYLEDITEM" } && StyleColour(List(it.Args[1]), 0) is { } c) { _materialColor[mat.Id] = c; break; }
        }
    }

    private string? StyleColour(List<object?> styles, int depth)
    {
        if (depth > 4) return null;
        foreach (var s in styles.Select(_f.Get))
        {
            if (s == null) continue;
            switch (s.Type)
            {
                case "IFCPRESENTATIONSTYLEASSIGNMENT":
                    if (StyleColour(List(s.Args[0]), depth + 1) is { } c1) return c1;
                    break;
                case "IFCSURFACESTYLE":
                    if (StyleColour(List(s.Args[2]), depth + 1) is { } c2) return c2;
                    break;
                case "IFCSURFACESTYLERENDERING":
                case "IFCSURFACESTYLESHADING":
                    if (_f.Get(s.Args[0]) is { Type: "IFCCOLOURRGB" } rgb)
                    {
                        int R(object? v) => (int)Math.Round(Math.Clamp(Num(v), 0, 1) * 255);
                        return $"#{R(rgb.Args[1]):X2}{R(rgb.Args[2]):X2}{R(rgb.Args[3]):X2}";
                    }
                    break;
            }
        }
        return null;
    }

    /// <summary>The colour of a material association: the first IfcMaterial with a style, through layer sets, lists and constituents.</summary>
    private string? MaterialColour(StepEntity? m, int depth)
    {
        if (m == null || depth > 5) return null;
        switch (m.Type)
        {
            case "IFCMATERIAL": return _materialColor.TryGetValue(m.Id, out var c) ? c : null;
            case "IFCMATERIALLAYERSETUSAGE": return MaterialColour(_f.Get(m.Args[0]), depth + 1);
            case "IFCMATERIALLAYERSET":
            case "IFCMATERIALLIST":
            case "IFCMATERIALCONSTITUENTSET":
            case "IFCMATERIALPROFILESET":
                foreach (var x in List(m.Type == "IFCMATERIALCONSTITUENTSET" || m.Type == "IFCMATERIALPROFILESET" ? m.Args[2] : m.Args[0]).Select(_f.Get))
                    if (MaterialColour(x, depth + 1) is { } c1) return c1;
                return null;
            case "IFCMATERIALLAYER":
            case "IFCMATERIALCONSTITUENT":
            case "IFCMATERIALPROFILE":
                return MaterialColour(_f.Get(m.Type == "IFCMATERIALLAYER" ? m.Args[0] : m.Args[2]), depth + 1);
            case "IFCMATERIALPROFILESETUSAGE":
                return MaterialColour(_f.Get(m.Args[0]), depth + 1);
            default: return null;
        }
    }

    private string? ColourOf(StepEntity e, Dictionary<int, string> materialOf, int top)
    {
        // a colour on the shape itself wins, then the element's material, then its assembly's
        if (BodyItems(e).Select(i => _itemColor.TryGetValue(i.Id, out var c) ? c : MappedColour(i)).FirstOrDefault(c => c != null) is { } shape) return shape;
        if (materialOf.TryGetValue(e.Id, out var m)) return m;
        return materialOf.TryGetValue(top, out var mt) ? mt : null;
    }

    private string? MappedColour(StepEntity item)
    {
        if (item.Type != "IFCMAPPEDITEM" || _f.Get(item.Args[0]) is not { } map || _f.Get(map.Args[1]) is not { } rep || rep.Args.Count < 4) return null;
        foreach (var it in List(rep.Args[3]).Select(_f.Get))
            if (it != null && _itemColor.TryGetValue(it.Id, out var c)) return c;
        return null;
    }

    // ================================================================== geometry
    private IEnumerable<StepEntity> BodyItems(StepEntity e)
    {
        if (e.Args.Count < 7 || _f.Get(e.Args[6]) is not { } pds) yield break;
        var reps = List(pds.Args.Count > 2 ? pds.Args[2] : null).Select(_f.Get).Where(r => r != null && r.Args.Count > 3).ToList();
        var body = reps.FirstOrDefault(r => Str(r!.Args[1]) is "Body" or "Facetation")
                   ?? reps.FirstOrDefault(r => Str(r!.Args[1]) is not ("Axis" or "FootPrint" or "Box" or "Annotation" or "Profile" or "Plan"));
        if (body == null) yield break;
        foreach (var it in List(body.Args[3]).Select(_f.Get)) if (it != null) yield return it;
    }

    /// <summary>An element's shape in the file's world, in file units.</summary>
    private Mesh? ElementMesh(StepEntity e)
    {
        var at = e.Args.Count > 5 && _f.Get(e.Args[5]) is { } lp ? Placement(lp) : Mat4.Identity;
        var all = new Mesh();
        foreach (var item in BodyItems(e))
        {
            Mesh? m;
            try { m = Item(item, 0); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException or InvalidCastException or NullReferenceException)
            {
                Count($"{item.Type} that could not be read ({ex.GetType().Name})");
                continue;
            }
            if (m == null) continue;
            Append(all, m, at);
        }
        return all;
    }

    private static void Append(Mesh into, Mesh m, Mat4 t)
    {
        int start = into.Positions.Count;
        foreach (var v in m.Positions) into.Positions.Add(t.TransformPoint(v));
        bool mirror = t.Det3 < 0;
        for (int i = 0; i + 2 < m.Indices.Count; i += 3)
        {
            into.Indices.Add(start + m.Indices[i]);
            into.Indices.Add(start + m.Indices[mirror ? i + 2 : i + 1]);
            into.Indices.Add(start + m.Indices[mirror ? i + 1 : i + 2]);
        }
    }

    private Mesh? Item(StepEntity it, int depth)
    {
        if (depth > 12) return null;
        switch (it.Type)
        {
            case "IFCEXTRUDEDAREASOLID":
            case "IFCEXTRUDEDAREASOLIDTAPERED":
            {
                var rings = Profile(_f.Get(it.Args[0]));
                if (rings == null) return null;
                var pos = _f.Get(it.Args[1]) is { } ax ? Axis(ax) : Mat4.Identity;
                var dir = Direction(_f.Get(it.Args[2]), Vec3.UnitZ);
                double depthLen = Num(it.Args[3]);
                var m = Extrude(rings, dir * depthLen);
                var o = new Mesh();
                Append(o, m, pos);
                return o;
            }
            case "IFCFACETEDBREP":
            case "IFCFACETEDBREPWITHVOIDS":
            case "IFCADVANCEDBREP":
                return Shell(_f.Get(it.Args[0]));
            case "IFCSHELLBASEDSURFACEMODEL":
            {
                var o = new Mesh();
                foreach (var s in List(it.Args[0]).Select(_f.Get)) if (Shell(s) is { } sm) Append(o, sm, Mat4.Identity);
                return o;
            }
            case "IFCFACEBASEDSURFACEMODEL":
            {
                var o = new Mesh();
                foreach (var s in List(it.Args[0]).Select(_f.Get)) if (Shell(s) is { } sm) Append(o, sm, Mat4.Identity);
                return o;
            }
            case "IFCTRIANGULATEDFACESET":
            case "IFCTRIANGULATEDIRREGULARNETWORK":
            {
                var pts = PointList(_f.Get(it.Args[0]));
                var tris = List(it.Args[3]);
                var pn = it.Args.Count > 4 ? List(it.Args[4]).Select(x => (int)Num(x)).ToList() : new List<int>();
                int Idx(object? v) { int k = (int)Num(v) - 1; return pn.Count > 0 && k >= 0 && k < pn.Count ? pn[k] - 1 : k; }
                var m = new Mesh();
                m.Positions.AddRange(pts);
                foreach (var t in tris)
                {
                    var l = List(t);
                    if (l.Count < 3) continue;
                    int a = Idx(l[0]), b = Idx(l[1]), c = Idx(l[2]);
                    if (a < 0 || b < 0 || c < 0 || a >= pts.Count || b >= pts.Count || c >= pts.Count) continue;
                    m.Indices.Add(a); m.Indices.Add(b); m.Indices.Add(c);
                }
                return m;
            }
            case "IFCPOLYGONALFACESET":
            {
                var pts = PointList(_f.Get(it.Args[0]));
                var pn = it.Args.Count > 3 ? List(it.Args[3]).Select(x => (int)Num(x)).ToList() : new List<int>();
                Vec3 P(object? v) { int k = (int)Num(v) - 1; if (pn.Count > 0 && k >= 0 && k < pn.Count) k = pn[k] - 1; return pts[k]; }
                var m = new Mesh();
                foreach (var face in List(it.Args[2]).Select(_f.Get))
                {
                    if (face == null) continue;
                    var outer = List(face.Args[0]).Select(P).ToList();
                    var holes = face.Type == "IFCINDEXEDPOLYGONALFACEWITHVOIDS"
                        ? List(face.Args[1]).Select(h => List(h).Select(P).ToList()).ToList() : new List<List<Vec3>>();
                    Face(m, outer, holes);
                }
                return m;
            }
            case "IFCMAPPEDITEM":
            {
                if (_f.Get(it.Args[0]) is not { } map || _f.Get(map.Args[1]) is not { } rep) return null;
                var origin = _f.Get(map.Args[0]) is { } mo && mo.Type.StartsWith("IFCAXIS2PLACEMENT") ? Axis(mo) : Mat4.Identity;
                var target = _f.Get(it.Args[1]) is { } op ? Operator(op) : Mat4.Identity;
                var o = new Mesh();
                foreach (var sub in List(rep.Args.Count > 3 ? rep.Args[3] : null).Select(_f.Get))
                    if (sub != null && Item(sub, depth + 1) is { } sm) Append(o, sm, target * origin);
                return o;
            }
            case "IFCBOOLEANRESULT":
            case "IFCBOOLEANCLIPPINGRESULT":
            {
                string op = Str(it.Args[0]) ?? "DIFFERENCE";
                var first = Operand(_f.Get(it.Args[1]), depth);
                if (first == null) return null;
                var secondE = _f.Get(it.Args[2]);
                if (op == "UNION") { var o = new Mesh(); Append(o, first, Mat4.Identity); if (Operand(secondE, depth) is { } u) Append(o, u, Mat4.Identity); return o; }
                var second = secondE?.Type is "IFCHALFSPACESOLID" or "IFCPOLYGONALBOUNDEDHALFSPACE" or "IFCBOXEDHALFSPACE"
                    ? HalfSpace(secondE, first.Bounds()) : Operand(secondE, depth);
                if (second == null) return first;
                return op == "INTERSECTION" ? Csg.Intersect(first, second) : Csg.Subtract(first, second);
            }
            case "IFCCSGSOLID":
                return Operand(_f.Get(it.Args[0]), depth);
            case "IFCBLOCK":
            {
                var pos = _f.Get(it.Args[0]) is { } ax ? Axis(ax) : Mat4.Identity;
                var box = Csg.Box(Vec3.Zero, new Vec3(Num(it.Args[1]), Num(it.Args[2]), Num(it.Args[3])));
                var o = new Mesh(); Append(o, box, pos); return o;
            }
            case "IFCSWEPTDISKSOLID":
            case "IFCSWEPTDISKSOLIDPOLYGONAL":
                return Tube(Curve3(_f.Get(it.Args[0])), Num(it.Args[1]));
            default:
                Count("shape kind not read: " + it.Type);
                return null;
        }
    }

    private Mesh? Operand(StepEntity? e, int depth) => e == null ? null : Item(e, depth + 1);

    /// <summary>A half space as a solid big enough to cover <paramref name="around"/>, on the material side.</summary>
    private Mesh? HalfSpace(StepEntity e, Box3 around)
    {
        if (_f.Get(e.Args[0]) is not { Type: "IFCPLANE" } plane || _f.Get(plane.Args[0]) is not { } pa) return null;
        var frame = Axis(pa);
        bool agreement = Str(e.Args[1]) != "F";
        var o = frame.TransformPoint(Vec3.Zero);
        double r = (around.Size.Length + (around.Center - o).Length) * 2 + 1;
        // AgreementFlag TRUE: the plane's normal points away from the material, so the solid is below it
        var box = agreement ? Csg.Box(new Vec3(-r, -r, -2 * r), new Vec3(r, r, 0)) : Csg.Box(new Vec3(-r, -r, 0), new Vec3(r, r, 2 * r));
        var world = new Mesh(); Append(world, box, frame);
        if (e.Type == "IFCPOLYGONALBOUNDEDHALFSPACE" && e.Args.Count > 3 && Curve2(_f.Get(e.Args[3])) is { Count: >= 3 } boundary)
        {
            var at = _f.Get(e.Args[2]) is { } bp ? Axis(bp) : Mat4.Identity;
            var prism = Extrude(new List<List<Vec2>> { boundary }, new Vec3(0, 0, 4 * r));
            var lifted = new Mesh(); Append(lifted, prism, at * Mat4.Translation(new Vec3(0, 0, -2 * r)));
            return Csg.Intersect(world, lifted);
        }
        return world;
    }

    private Mat4 Operator(StepEntity op)
    {
        // IfcCartesianTransformationOperator3D(Axis1, Axis2, LocalOrigin, Scale [, Axis3 [, Scale2, Scale3]])
        var x = Direction(_f.Get(op.Args[0]), Vec3.UnitX);
        var y = Direction(_f.Get(op.Args[1]), Vec3.UnitY);
        var o = Point(_f.Get(op.Args[2]));
        double s = NumOrNull(op.Args.Count > 3 ? op.Args[3] : null) ?? 1;
        var z = op.Args.Count > 4 && _f.Get(op.Args[4]) is { } a3 ? Direction(a3, x.Cross(y)) : x.Cross(y).Normalized();
        double s2 = op.Args.Count > 5 ? NumOrNull(op.Args[5]) ?? s : s, s3 = op.Args.Count > 6 ? NumOrNull(op.Args[6]) ?? s : s;
        return Mat4.FromColumns(x * s, y * s2, z * s3, o);
    }

    private List<Vec3> PointList(StepEntity? e) =>
        e == null ? new List<Vec3>() : List(e.Args[0]).Select(c => { var l = List(c); return new Vec3(Num(l[0]), Num(l[1]), l.Count > 2 ? Num(l[2]) : 0); }).ToList();

    /// <summary>A closed or open shell's faces as triangles.</summary>
    private Mesh? Shell(StepEntity? shell)
    {
        if (shell == null) return null;
        var m = new Mesh();
        foreach (var face in List(shell.Args[0]).Select(_f.Get))
        {
            if (face == null) continue;
            List<Vec3>? outer = null;
            var holes = new List<List<Vec3>>();
            foreach (var bound in List(face.Args[0]).Select(_f.Get))
            {
                if (bound == null || _f.Get(bound.Args[0]) is not { Type: "IFCPOLYLOOP" } loop) continue;
                var pts = List(loop.Args[0]).Select(x => Point(_f.Get(x))).ToList();
                if (Str(bound.Args[1]) == "F") pts.Reverse();
                if (bound.Type == "IFCFACEOUTERBOUND" || outer == null && bound.Type != "IFCFACEBOUND") outer = pts;
                else if (outer == null) outer = pts;
                else holes.Add(pts);
            }
            if (outer != null) Face(m, outer, holes);
        }
        return m;
    }

    /// <summary>A planar face with holes, triangulated in its own plane, keeping its winding.</summary>
    private static void Face(Mesh m, List<Vec3> outer, List<List<Vec3>> holes)
    {
        if (outer.Count < 3) return;
        // Newell normal
        var n = Vec3.Zero;
        for (int i = 0; i < outer.Count; i++) { var a = outer[i]; var b = outer[(i + 1) % outer.Count]; n += new Vec3((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y)); }
        if (n.Length < 1e-15) return;
        n = n.Normalized();
        var u = (Math.Abs(n.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY).Cross(n).Normalized();
        var v = n.Cross(u);
        Vec2 F(Vec3 p) => new(p.Dot(u), p.Dot(v));
        var outer2 = outer.Select(F).ToList();
        var holes2 = holes.Where(h => h.Count >= 3).Select(h => (IReadOnlyList<Vec2>)h.Select(F).ToList()).ToList();
        var all = outer.Concat(holes.Where(h => h.Count >= 3).SelectMany(h => h)).ToList();
        int start = m.Positions.Count;
        m.Positions.AddRange(all);
        List<Polygon.Tri> tris;
        try { tris = Polygon.Triangulate(outer2, holes2); }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { tris = new(); }
        if (tris.Count == 0) for (int i = 1; i + 1 < outer.Count; i++) tris.Add(new Polygon.Tri(0, i, i + 1)); // fan as a last resort
        // the projection keeps the loop's sense, so triangles face along n
        foreach (var t in tris) { m.Indices.Add(start + t.A); m.Indices.Add(start + t.B); m.Indices.Add(start + t.C); }
    }

    /// <summary>A profile's rings, outline first, in the profile's placement.</summary>
    private List<List<Vec2>>? Profile(StepEntity? p)
    {
        if (p == null) return null;
        Mat4 Pos(int i) => p.Args.Count > i && _f.Get(p.Args[i]) is { } a ? Axis(a) : Mat4.Identity;
        List<Vec2> Place(List<Vec2> ring, Mat4 m) => ring.Select(q => m.TransformPoint(q.At(0)).XY).ToList();
        List<Vec2> Rect(double w, double h) => new() { new(-w / 2, -h / 2), new(w / 2, -h / 2), new(w / 2, h / 2), new(-w / 2, h / 2) };
        List<Vec2> Circle(double r) => Enumerable.Range(0, 24).Select(k => new Vec2(r * Math.Cos(k * Math.PI / 12), r * Math.Sin(k * Math.PI / 12))).ToList();
        switch (p.Type)
        {
            case "IFCRECTANGLEPROFILEDEF":
                return new() { Place(Rect(Num(p.Args[3]), Num(p.Args[4])), Pos(2)) };
            case "IFCROUNDEDRECTANGLEPROFILEDEF":
                return new() { Place(Rect(Num(p.Args[3]), Num(p.Args[4])), Pos(2)) };
            case "IFCRECTANGLEHOLLOWPROFILEDEF":
            {
                double w = Num(p.Args[3]), h = Num(p.Args[4]), t = Num(p.Args[5]);
                return new() { Place(Rect(w, h), Pos(2)), Place(Rect(w - 2 * t, h - 2 * t), Pos(2)) };
            }
            case "IFCCIRCLEPROFILEDEF":
                return new() { Place(Circle(Num(p.Args[3])), Pos(2)) };
            case "IFCCIRCLEHOLLOWPROFILEDEF":
                return new() { Place(Circle(Num(p.Args[3])), Pos(2)), Place(Circle(Num(p.Args[3]) - Num(p.Args[4])), Pos(2)) };
            case "IFCISHAPEPROFILEDEF":
            {
                double w = Num(p.Args[3]), d = Num(p.Args[4]), tw = Num(p.Args[5]), tf = Num(p.Args[6]);
                var ring = new List<Vec2>
                {
                    new(-w / 2, -d / 2), new(w / 2, -d / 2), new(w / 2, -d / 2 + tf), new(tw / 2, -d / 2 + tf), new(tw / 2, d / 2 - tf), new(w / 2, d / 2 - tf),
                    new(w / 2, d / 2), new(-w / 2, d / 2), new(-w / 2, d / 2 - tf), new(-tw / 2, d / 2 - tf), new(-tw / 2, -d / 2 + tf), new(-w / 2, -d / 2 + tf),
                };
                return new() { Place(ring, Pos(2)) };
            }
            case "IFCLSHAPEPROFILEDEF": case "IFCTSHAPEPROFILEDEF": case "IFCUSHAPEPROFILEDEF": case "IFCCSHAPEPROFILEDEF": case "IFCZSHAPEPROFILEDEF":
                // drawn as the rectangle they fill: near enough for coordination
                Count("steel profile drawn as its bounding rectangle: " + p.Type);
                return new() { Place(Rect(Num(p.Args[3]), Num(p.Args[4])), Pos(2)) };
            case "IFCARBITRARYCLOSEDPROFILEDEF":
                return Curve2(_f.Get(p.Args[2])) is { Count: >= 3 } closed ? new() { closed } : null;
            case "IFCARBITRARYPROFILEDEFWITHVOIDS":
            {
                if (Curve2(_f.Get(p.Args[2])) is not { Count: >= 3 } bound) return null;
                var rings = new List<List<Vec2>> { bound };
                foreach (var c in List(p.Args[3]).Select(_f.Get)) if (Curve2(c) is { Count: >= 3 } hole) rings.Add(hole);
                return rings;
            }
            case "IFCDERIVEDPROFILEDEF":
            {
                var parent = Profile(_f.Get(p.Args[2]));
                if (parent == null || _f.Get(p.Args[3]) is not { } op) return parent;
                var x = Direction(_f.Get(op.Args[0]), Vec3.UnitX); var y = Direction(_f.Get(op.Args[1]), Vec3.UnitY);
                var o = Point(_f.Get(op.Args[2])); double s = NumOrNull(op.Args.Count > 3 ? op.Args[3] : null) ?? 1;
                var m = Mat4.FromColumns(x * s, y * s, Vec3.UnitZ, o);
                return parent.Select(r => Place(r, m)).ToList();
            }
            default:
                Count("profile not read: " + p.Type);
                return null;
        }
    }

    /// <summary>A 2D curve as points (closed curves without the repeated end).</summary>
    private List<Vec2>? Curve2(StepEntity? c)
    {
        var pts = Curve3(c)?.Select(v => v.XY).ToList();
        if (pts == null || pts.Count == 0) return pts;
        if (pts.Count > 1 && pts[0].DistanceTo(pts[^1]) < 1e-9) pts.RemoveAt(pts.Count - 1);
        return pts;
    }

    private List<Vec3>? Curve3(StepEntity? c)
    {
        if (c == null) return null;
        switch (c.Type)
        {
            case "IFCPOLYLINE":
                return List(c.Args[0]).Select(x => Point(_f.Get(x))).ToList();
            case "IFCINDEXEDPOLYCURVE":
            {
                var pts = PointList(_f.Get(c.Args[0]));
                if (c.Args.Count < 2 || c.Args[1] is not List<object?> segs || segs.Count == 0) return pts;
                var o = new List<Vec3>();
                foreach (var seg in segs)
                {
                    if (seg is not StepTyped st) continue;
                    var idx = List(st.Value).Select(v => (int)Num(v) - 1).Where(k => k >= 0 && k < pts.Count).ToList();
                    if (st.Type == "IFCARCINDEX" && idx.Count == 3) o.AddRange(Arc3(pts[idx[0]], pts[idx[1]], pts[idx[2]]).Skip(o.Count > 0 ? 1 : 0));
                    else foreach (var k in idx) if (o.Count == 0 || (o[^1] - pts[k]).Length > 1e-12) o.Add(pts[k]);
                }
                return o;
            }
            case "IFCCOMPOSITECURVE":
            case "IFCCOMPOSITECURVEONSURFACE":
            {
                var o = new List<Vec3>();
                foreach (var seg in List(c.Args[0]).Select(_f.Get))
                {
                    if (seg == null) continue;
                    var part = Curve3(_f.Get(seg.Args[2]));
                    if (part == null) continue;
                    if (Str(seg.Args[1]) == "F") part.Reverse();
                    foreach (var q in part) if (o.Count == 0 || (o[^1] - q).Length > 1e-9) o.Add(q);
                }
                return o;
            }
            case "IFCTRIMMEDCURVE":
                return Trimmed(c);
            case "IFCCIRCLE":
            {
                var at = _f.Get(c.Args[0]) is { } a ? Axis(a) : Mat4.Identity;
                double r = Num(c.Args[1]);
                return Enumerable.Range(0, 25).Select(k => at.TransformPoint(new Vec3(r * Math.Cos(k * Math.PI / 12), r * Math.Sin(k * Math.PI / 12), 0))).ToList();
            }
            default:
                Count("curve not read: " + c.Type);
                return null;
        }
    }

    private List<Vec3>? Trimmed(StepEntity c)
    {
        var basis = _f.Get(c.Args[0]);
        bool sense = Str(c.Args[3]) != "F";
        Vec3? Cart(object? trim) => List(trim).Select(_f.Get).FirstOrDefault(x => x?.Type == "IFCCARTESIANPOINT") is { } pt ? Point(pt) : null;
        double? Param(object? trim) => List(trim).OfType<StepTyped>().Where(t => t.Type == "IFCPARAMETERVALUE").Select(t => (double?)Num(t.Value)).FirstOrDefault();
        if (basis?.Type == "IFCLINE")
        {
            var p0 = Point(_f.Get(basis.Args[0]));
            Vec3 dir = Vec3.UnitX;
            if (_f.Get(basis.Args[1]) is { } vec) dir = Direction(_f.Get(vec.Args[0]), Vec3.UnitX) * Num(vec.Args[1]);
            var a = Cart(c.Args[1]) ?? p0 + dir * (Param(c.Args[1]) ?? 0);
            var b = Cart(c.Args[2]) ?? p0 + dir * (Param(c.Args[2]) ?? 1);
            return sense ? new List<Vec3> { a, b } : new List<Vec3> { b, a };
        }
        if (basis?.Type == "IFCCIRCLE")
        {
            var at = _f.Get(basis.Args[0]) is { } ax ? Axis(ax) : Mat4.Identity;
            double r = Num(basis.Args[1]);
            var centre = at.TransformPoint(Vec3.Zero);
            var xa = at.TransformDirection(Vec3.UnitX); var ya = at.TransformDirection(Vec3.UnitY);
            double Ang(object? trim)
            {
                if (Cart(trim) is { } q) { var d = q - centre; return Math.Atan2(d.Dot(ya), d.Dot(xa)); }
                return (Param(trim) ?? 0) * _angle;
            }
            double t0 = Ang(c.Args[1]), t1 = Ang(c.Args[2]);
            if (sense) { while (t1 <= t0) t1 += 2 * Math.PI; } else { while (t1 >= t0) t1 -= 2 * Math.PI; }
            int n = Math.Clamp((int)Math.Ceiling(Math.Abs(t1 - t0) / (Math.PI / 12)), 2, 48);
            return Enumerable.Range(0, n + 1).Select(k => { double t = t0 + (t1 - t0) * k / n; return centre + xa * (r * Math.Cos(t)) + ya * (r * Math.Sin(t)); }).ToList();
        }
        Count("trimmed curve on " + (basis?.Type ?? "nothing"));
        return null;
    }

    /// <summary>The arc through three points.</summary>
    private static List<Vec3> Arc3(Vec3 a, Vec3 b, Vec3 c)
    {
        var ab = b - a; var ac = c - a;
        var n = ab.Cross(ac);
        if (n.Length < 1e-12) return new List<Vec3> { a, b, c };
        var centre = a + (n.Cross(ab) * ac.Dot(ac) + ac.Cross(n) * ab.Dot(ab)) / (2 * n.Dot(n));
        var u = (a - centre).Normalized(); var nz = n.Normalized(); var v = nz.Cross(u);
        double r = (a - centre).Length;
        double Ang(Vec3 q) { var d = q - centre; double t = Math.Atan2(d.Dot(v), d.Dot(u)); return t < 0 ? t + 2 * Math.PI : t; }
        double tb = Ang(b), tc = Ang(c);
        if (tc < tb) tc += 2 * Math.PI;
        int k = Math.Clamp((int)Math.Ceiling(tc / (Math.PI / 24)), 2, 64);
        return Enumerable.Range(0, k + 1).Select(i => { double t = tc * i / k; return centre + u * (r * Math.Cos(t)) + v * (r * Math.Sin(t)); }).ToList();
    }

    /// <summary>A profile swept along a vector: caps triangulated with their holes, sides as quads, wound outward.</summary>
    public static Mesh Extrude(List<List<Vec2>> rings, Vec3 sweep)
    {
        var m = new Mesh();
        if (rings.Count == 0 || rings[0].Count < 3) return m;
        var outer = rings[0];
        if (Polygon.SignedArea(outer) < 0) outer = Enumerable.Reverse(outer).ToList();
        var holes = rings.Skip(1).Where(h => h.Count >= 3).Select(h => Polygon.SignedArea(h) > 0 ? Enumerable.Reverse(h).ToList() : h).ToList();
        var all = outer.Concat(holes.SelectMany(h => h)).ToList();
        var tris = Polygon.Triangulate(outer, holes.Select(h => (IReadOnlyList<Vec2>)h).ToList());
        int nAll = all.Count;
        foreach (var q in all) m.Positions.Add(q.At(0));
        foreach (var q in all) m.Positions.Add(q.At(0) + sweep);
        bool up = sweep.Z >= 0 || (sweep.Z == 0 && true);
        foreach (var t in tris)
        {
            // bottom faces down, top faces up (for an upward sweep)
            m.Indices.AddRange(new[] { t.A, t.C, t.B });
            m.Indices.AddRange(new[] { nAll + t.A, nAll + t.B, nAll + t.C });
        }
        int start = 0;
        foreach (var ring in new[] { outer }.Concat(holes))
        {
            for (int i = 0; i < ring.Count; i++)
            {
                int a = start + i, b = start + (i + 1) % ring.Count;
                m.Indices.AddRange(new[] { a, b, nAll + b, a, nAll + b, nAll + a });
            }
            start += ring.Count;
        }
        if (m.Volume() < 0) Flip(m); // swept downward or along a turned axis
        _ = up;
        return m;
    }

    /// <summary>A rail or bar: a tube of eight sides along a polyline.</summary>
    private static Mesh? Tube(List<Vec3>? path, double radius)
    {
        if (path == null || path.Count < 2 || radius <= 0) return null;
        var m = new Mesh();
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var a = path[i]; var b = path[i + 1];
            var d = b - a;
            if (d.Length < 1e-9) continue;
            var ring = Enumerable.Range(0, 8).Select(k => new Vec2(radius * Math.Cos(k * Math.PI / 4), radius * Math.Sin(k * Math.PI / 4))).ToList();
            var z = d.Normalized();
            var x = (Math.Abs(z.Z) < 0.9 ? Vec3.UnitZ : Vec3.UnitX).Cross(z).Normalized();
            var y = z.Cross(x);
            var seg = Extrude(new List<List<Vec2>> { ring }, new Vec3(0, 0, d.Length));
            Append(m, seg, Mat4.FromColumns(x, y, z, a));
        }
        return m;
    }

    // ================================================================== into the project
    /// <summary>
    /// Adds what was read to the project: storeys matched to its levels by elevation (or added),
    /// materials for the colours, and the elements. A model imported from the same file before is
    /// replaced, so importing again after the architect's next export updates it.
    /// </summary>
    public static (int added, int replaced, int levelsAdded) Apply(Project p, IfcImportResult r)
    {
        int replaced = p.Elements.RemoveAll(e => e is ImportedElement ie && string.Equals(ie.Source, r.Source, StringComparison.OrdinalIgnoreCase));
        if (r.Adopt is { } adopt) p.Location = adopt;
        var importId = Guid.NewGuid();
        int levelsAdded = 0;
        var levelFor = new Dictionary<int, Guid>();
        for (int i = 0; i < r.Storeys.Count; i++)
        {
            var (name, elev) = r.Storeys[i];
            var lv = p.Levels.FirstOrDefault(l => Math.Abs(l.Elevation - elev) < 0.05)
                     ?? p.Levels.FirstOrDefault(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && Math.Abs(l.Elevation - elev) < 2);
            if (lv == null)
            {
                lv = new Level { Name = p.Levels.Any(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? $"{name} ({System.IO.Path.GetFileNameWithoutExtension(r.Source)})" : name, Elevation = elev, IsStorey = true };
                p.Levels.Add(lv);
                levelsAdded++;
            }
            levelFor[i] = lv.Id;
        }
        var fallback = p.Levels.OrderBy(l => l.Elevation).First().Id;
        foreach (var e in r.Elements)
        {
            e.ImportId = importId;
            e.LevelId = r.StoreyOf.TryGetValue(e, out var si) && levelFor.TryGetValue(si, out var lid) ? lid : fallback;
            if (p.Material(e.MaterialName) == null)
                p.Materials.Add(new Material { Name = e.MaterialName, Category = "Imported", Color = e.Color });
            p.Elements.Add(e);
        }
        return (r.Elements.Count, replaced, levelsAdded);
    }
}
