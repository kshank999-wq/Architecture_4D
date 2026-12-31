using System.Globalization;
using System.Text;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Families;
using Architecture4D.Core.Model;
using Architecture4D.Core.Openings;

namespace Architecture4D.Core.Export;

/// <summary>
/// IFC4 (ISO 16739) export, the open BIM route to and from Revit, ArchiCAD, Navisworks, Solibri and
/// every model checker (XCH-01, XCH-03). Writes the spatial hierarchy (project → site → building →
/// storeys), each element as its IFC class with tessellated body geometry, colours, its stable id as
/// the GlobalId, openings that host doors and windows, and parameters and quantities as property
/// sets. What it does not carry is listed in <see cref="Losses"/> and returned with the file.
/// </summary>
public sealed class IfcExporter
{
    public static readonly string[] Losses =
    {
        "Geometry is tessellated (IfcTriangulatedFaceSet); parametric profiles and constraints are not exported.",
        "Door and window types are IfcDoorType and IfcWindowType; other family types are flattened to instance property sets.",
        "Door hands (left/right) follow Architecture 4D's convention: unflipped is LEFT. Check them in the receiving program.",
        "Pocket and fixed doors have no IFC4 operation type and are written as USERDEFINED.",
        "Wall layer sets are exported as one body per material rather than IfcMaterialLayerSetUsage.",
        "Host walls are exported already cut; their openings carry the rough-opening box, so arched heads are cut square there.",
        "Annotations, views and sheets are not part of this export.",
    };

    private readonly StringBuilder _sb = new();
    private int _next = 1;
    private readonly CultureInfo _ci = CultureInfo.InvariantCulture;
    private const double M = 1 / Units.Length.FeetPerMetre;

    public static string Export(Document doc, string? author = null)
    {
        var x = new IfcExporter();
        return x.Write(doc, author ?? "Architecture 4D user");
    }

    private int E(string body) { int id = _next++; _sb.Append('#').Append(id).Append('=').Append(body).Append(";\n"); return id; }
    private string R(double v)
    {
        var s = v.ToString("R", _ci);
        return s.Contains('.') || s.Contains('E') ? s : s + ".";
    }
    private static string Ref(int id) => "#" + id;
    private static string List(IEnumerable<int> ids) => "(" + string.Join(",", ids.Select(Ref)) + ")";

    public static string Str(string? s)
    {
        if (s == null) return "$";
        var b = new StringBuilder("'");
        foreach (char c in s)
        {
            if (c == '\'') b.Append("''");
            else if (c == '\\') b.Append("\\\\");
            else if (c < 32 || c > 126) b.Append("\\X2\\").Append(((int)c).ToString("X4")).Append("\\X0\\");
            else b.Append(c);
        }
        return b.Append('\'').ToString();
    }

    private const string Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$";

    /// <summary>The 22-character IFC GlobalId for a GUID (buildingSMART base-64 encoding).</summary>
    public static string GlobalId(Guid g)
    {
        var bytes = g.ToByteArray();
        // RFC 4122 byte order
        var b = new byte[16];
        b[0] = bytes[3]; b[1] = bytes[2]; b[2] = bytes[1]; b[3] = bytes[0];
        b[4] = bytes[5]; b[5] = bytes[4]; b[6] = bytes[7]; b[7] = bytes[6];
        Array.Copy(bytes, 8, b, 8, 8);
        var result = new char[22];
        // first char encodes the top 2 bits, then 7 groups of 3 bytes -> 4 chars
        result[0] = Chars[b[0] >> 6 & 0x3];
        int pos = 1;
        // remaining 126 bits: treat as big integer in 6-bit groups
        var bits = new System.Collections.BitArray(128);
        for (int i = 0; i < 16; i++) for (int k = 0; k < 8; k++) bits[i * 8 + k] = (b[i] >> (7 - k) & 1) == 1;
        for (int c = 0; c < 21; c++)
        {
            int v = 0;
            for (int k = 0; k < 6; k++) v = v << 1 | (bits[2 + c * 6 + k] ? 1 : 0);
            result[pos++] = Chars[v];
        }
        return new string(result);
    }

    private string Write(Document doc, string author)
    {
        var p = doc.Project;
        string now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", _ci);

        int origin = E("IFCCARTESIANPOINT((0.,0.,0.))");
        int zDir = E("IFCDIRECTION((0.,0.,1.))");
        int xDir = E("IFCDIRECTION((1.,0.,0.))");
        int worldAxis = E($"IFCAXIS2PLACEMENT3D({Ref(origin)},{Ref(zDir)},{Ref(xDir)})");
        double a = p.Location.AngleToNorth * Math.PI / 180;
        int north = E($"IFCDIRECTION(({R(-Math.Sin(a))},{R(Math.Cos(a))}))");
        int ctx = E($"IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05,{Ref(worldAxis)},{Ref(north)})");
        int body = E($"IFCGEOMETRICREPRESENTATIONSUBCONTEXT('Body','Model',*,*,*,*,{Ref(ctx)},$,.MODEL_VIEW.,$)");
        int lenUnit = E("IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.)");
        int areaUnit = E("IFCSIUNIT(*,.AREAUNIT.,$,.SQUARE_METRE.)");
        int volUnit = E("IFCSIUNIT(*,.VOLUMEUNIT.,$,.CUBIC_METRE.)");
        int angUnit = E("IFCSIUNIT(*,.PLANEANGLEUNIT.,$,.RADIAN.)");
        int units = E($"IFCUNITASSIGNMENT({List(new[] { lenUnit, areaUnit, volUnit, angUnit })})");
        int project = E($"IFCPROJECT('{GlobalId(p.Id)}',$,{Str(p.Name)},$,$,$,$,({Ref(ctx)}),{Ref(units)})");
        // where the model is on the survey, so another program (Civil Survey 4D, Revit, ArchiCAD) places it there:
        // E = Eastings + x·cos − y·sin, N = Northings + x·sin + y·cos, in metres like the rest of the file
        var sp = p.Location.SurveyPointOfOrigin;
        string crsName = string.IsNullOrWhiteSpace(p.Location.CoordinateSystem) || p.Location.CoordinateSystem == "Unspecified" ? "Project survey" : p.Location.CoordinateSystem;
        int crs = E($"IFCPROJECTEDCRS({Str(crsName)},$,$,$,$,$,{Ref(lenUnit)})");
        E($"IFCMAPCONVERSION({Ref(ctx)},{Ref(crs)},{R(sp.X * M)},{R(sp.Y * M)},{R(sp.Z * M)},{R(Math.Cos(a))},{R(Math.Sin(a))},1.)");

        int sitePl = E($"IFCLOCALPLACEMENT($,{Ref(worldAxis)})");
        int site = E($"IFCSITE('{GlobalId(Derive(p.Id, "site"))}',$,'Site',$,$,{Ref(sitePl)},$,$,.ELEMENT.,$,$,{R(p.Location.SurveyPointOfOrigin.Z * M)},$,$)");
        int bldPl = E($"IFCLOCALPLACEMENT({Ref(sitePl)},{Ref(worldAxis)})");
        int building = E($"IFCBUILDING('{GlobalId(Derive(p.Id, "building"))}',$,{Str(p.Name)},$,$,{Ref(bldPl)},$,$,.ELEMENT.,$,$,$)");
        E($"IFCRELAGGREGATES('{GlobalId(Derive(p.Id, "agg1"))}',$,$,$,{Ref(project)},({Ref(site)}))");
        E($"IFCRELAGGREGATES('{GlobalId(Derive(p.Id, "agg2"))}',$,$,$,{Ref(site)},({Ref(building)}))");

        var storeys = new Dictionary<Guid, int>();
        foreach (var l in p.Levels.OrderBy(l => l.Elevation))
        {
            int pt = E($"IFCCARTESIANPOINT((0.,0.,{R(l.Elevation * M)}))");
            int ax = E($"IFCAXIS2PLACEMENT3D({Ref(pt)},$,$)");
            int pl = E($"IFCLOCALPLACEMENT({Ref(bldPl)},{Ref(ax)})");
            storeys[l.Id] = E($"IFCBUILDINGSTOREY('{GlobalId(l.Id)}',$,{Str(l.Name)},$,$,{Ref(pl)},$,$,.ELEMENT.,{R(l.Elevation * M)})");
        }
        if (storeys.Count > 0)
            E($"IFCRELAGGREGATES('{GlobalId(Derive(p.Id, "agg3"))}',$,$,$,{Ref(building)},{List(storeys.Values)})");

        var styleCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int Style(string matName)
        {
            if (styleCache.TryGetValue(matName, out var s)) return s;
            var mat = p.Material(matName) ?? new Material { Name = matName };
            var (r, g, b) = mat.Rgb();
            int col = E($"IFCCOLOURRGB($,{R(r)},{R(g)},{R(b)})");
            int ren = E($"IFCSURFACESTYLERENDERING({Ref(col)},{R(1 - mat.Opacity)},$,$,$,$,$,$,.NOTDEFINED.)");
            return styleCache[matName] = E($"IFCSURFACESTYLE({Str(matName)},.BOTH.,({Ref(ren)}))");
        }

        string Shape(IReadOnlyDictionary<string, Mesh> meshes)
        {
            var items = new List<int>();
            foreach (var (matName, mesh) in meshes)
            {
                if (mesh.IsEmpty) continue;
                var pts = string.Join(",", mesh.Positions.Select(v => $"({R(v.X * M)},{R(v.Y * M)},{R(v.Z * M)})"));
                int list = E($"IFCCARTESIANPOINTLIST3D(({pts}))");
                var tris = new StringBuilder();
                for (int i = 0; i < mesh.Indices.Count; i += 3)
                {
                    if (i > 0) tris.Append(',');
                    tris.Append('(').Append(mesh.Indices[i] + 1).Append(',').Append(mesh.Indices[i + 1] + 1).Append(',').Append(mesh.Indices[i + 2] + 1).Append(')');
                }
                int fs = E($"IFCTRIANGULATEDFACESET({Ref(list)},$,.T.,({tris}),$)");
                E($"IFCSTYLEDITEM({Ref(fs)},({Ref(Style(matName))}),$)");
                items.Add(fs);
            }
            if (items.Count == 0) return "$";
            int rep = E($"IFCSHAPEREPRESENTATION({Ref(body)},'Body','Tessellation',{List(items)})");
            return Ref(E($"IFCPRODUCTDEFINITIONSHAPE($,$,({Ref(rep)}))"));
        }

        // one IfcDoorType / IfcWindowType per family type, shared by its instances
        var types = new Dictionary<string, int>();
        var typed = new Dictionary<int, List<int>>();
        int? TypeFor(FamilyInstance fi, FamilyDefinition fam, OpeningInfo info)
        {
            if (fi.Category is not (Category.Doors or Category.Windows)) return null;
            string key = fam.Name + "\n" + fi.TypeName;
            if (types.TryGetValue(key, out int t)) return t;
            string gid = GlobalId(Derive(p.Id, "type/" + key)), name = Str($"{fam.Name}:{fi.TypeName}");
            if (fi.Category == Category.Doors)
                t = E($"IFCDOORTYPE('{gid}',$,{name},$,$,$,$,$,$,.DOOR.,.{info.TypeOperation}.,.F.,{Str(info.UserOperation)})");
            else
            {
                var panels = info.Panels.Select((x, i) =>
                    E($"IFCWINDOWPANELPROPERTIES('{GlobalId(Derive(p.Id, $"panel/{key}/{i}"))}',$,{Str($"Panel {i + 1}")},$,.{x.op}.,.{x.pos}.,$,$,$)")).ToList();
                t = E($"IFCWINDOWTYPE('{gid}',$,{name},$,$,{(panels.Count > 0 ? List(panels) : "$")},$,$,$,.WINDOW.,.{info.Partitioning}.,.F.,$)");
            }
            types[key] = t;
            typed[t] = new List<int>();
            return t;
        }

        var contained = new Dictionary<int, List<int>>();
        var spaces = new Dictionary<int, List<int>>();
        var ifcIds = new Dictionary<Guid, int>();
        var placements = new Dictionary<Guid, int>();

        foreach (var (e, g) in doc.All())
        {
            if (!storeys.TryGetValue(e.LevelId, out int storey)) storey = storeys.Values.FirstOrDefault();
            // a door or window made in the creator is exported as its parts; the door itself has no body
            var fiOpen = e as FamilyInstance;
            var famOpen = fiOpen != null ? p.Library.Find(fiOpen.Family) : null;
            var info = fiOpen != null && famOpen != null ? Info(fiOpen, famOpen, p) : null;
            var parts = info?.Parts;
            var meshes = e is Room r ? RoomSolid(r, p) : parts is { Count: > 0 } ? new Dictionary<string, Mesh>() : g.Meshes;
            int pl = E($"IFCLOCALPLACEMENT($,{Ref(worldAxis)})");
            placements[e.Id] = pl;
            string shape = Shape(meshes);
            string gid = GlobalId(e.Id), name = Str(string.IsNullOrEmpty(e.Name) ? e.Category.ToString() : e.Name), tag = Str(e.Mark);
            // ObjectType carries the type, so a program reading this file knows what kind of wall or slab it is
            string objType = Str(e switch { Wall w => w.Assembly, Floor f => f.Assembly, Roof rf => rf.Assembly, Ceiling c => c.Assembly, FamilyInstance fi => string.IsNullOrEmpty(fi.TypeName) ? fi.Family : $"{fi.Family}:{fi.TypeName}", ImportedElement ie => ie.TypeName, _ => null });
            string head = $"'{gid}',$,{name},$,{objType},{Ref(pl)},{shape}";
            int ent = e switch
            {
                Wall => E($"IFCWALL({head},{tag},.STANDARD.)"),
                Floor => E($"IFCSLAB({head},{tag},.FLOOR.)"),
                Ceiling => E($"IFCCOVERING({head},{tag},.CEILING.)"),
                Roof => E($"IFCROOF({head},{tag},.NOTDEFINED.)"),
                Beam => E($"IFCBEAM({head},{tag},.BEAM.)"),
                Stair => E($"IFCSTAIR({head},{tag},.STRAIGHT_RUN_STAIR.)"),
                Cabinet => E($"IFCFURNITURE({head},{tag},$)"),
                Room rm => E($"IFCSPACE('{gid}',$,{Str(rm.Mark)},{Str(rm.Name)},$,{Ref(pl)},{shape},{Str(rm.Name)},.ELEMENT.,.INTERNAL.,$)"),
                FamilyInstance fi => fi.Category switch
                {
                    Category.Doors => E($"IFCDOOR({head},{tag},{Size(info?.Height)},{Size(info?.Width)},.DOOR.,.{info?.Operation ?? "NOTDEFINED"}.,{Str(info?.UserOperation)})"),
                    Category.Windows => E($"IFCWINDOW({head},{tag},{Size(info?.Height)},{Size(info?.Width)},.WINDOW.,.{info?.Partitioning ?? "NOTDEFINED"}.,$)"),
                    Category.Columns => E($"IFCCOLUMN({head},{tag},.COLUMN.)"),
                    Category.Furniture or Category.Casework => E($"IFCFURNITURE({head},{tag},$)"),
                    Category.LightingFixtures => E($"IFCLIGHTFIXTURE({head},{tag},$)"),
                    Category.PlumbingFixtures => E($"IFCSANITARYTERMINAL({head},{tag},$)"),
                    _ => E($"IFCBUILDINGELEMENTPROXY({head},{tag},$)"),
                },
                _ => E($"IFCBUILDINGELEMENTPROXY({head},{tag},$)"),
            };
            ifcIds[e.Id] = ent;
            if (fiOpen != null && famOpen != null && info != null && TypeFor(fiOpen, famOpen, info) is { } typeEnt) typed[typeEnt].Add(ent);
            if (parts is { Count: > 0 })
            {
                var partEnts = new List<int>();
                foreach (var (component, pg) in parts)
                {
                    int ppl = E($"IFCLOCALPLACEMENT({Ref(pl)},{Ref(worldAxis)})");
                    string ph = $"'{GlobalId(Derive(e.Id, "part/" + component))}',$,{Str(component)},$,{Str(component)},{Ref(ppl)},{Shape(pg.Meshes)}";
                    partEnts.Add(component switch
                    {
                        "Glazing" => E($"IFCPLATE({ph},$,.NOTDEFINED.)"),
                        "Hardware" => E($"IFCDISCRETEACCESSORY({ph},$,.NOTDEFINED.)"),
                        _ => E($"IFCBUILDINGELEMENTPART({ph},$,.USERDEFINED.)"),
                    });
                }
                E($"IFCRELAGGREGATES('{GlobalId(Derive(e.Id, "parts"))}',$,$,$,{Ref(ent)},{List(partEnts)})");
            }
            if (e is Room) { if (!spaces.TryGetValue(storey, out var sl)) spaces[storey] = sl = new(); sl.Add(ent); }
            else { if (!contained.TryGetValue(storey, out var cl)) contained[storey] = cl = new(); cl.Add(ent); }

            // property sets
            var props = new List<int>();
            props.Add(E($"IFCPROPERTYSINGLEVALUE('A4D Id',$,IFCIDENTIFIER({Str(e.Id.ToString())}),$)"));
            props.Add(E($"IFCPROPERTYSINGLEVALUE('Phase',$,IFCLABEL({Str(e.Phase)}),$)"));
            if (e is FamilyInstance f2)
            {
                props.Add(E($"IFCPROPERTYSINGLEVALUE('Family',$,IFCLABEL({Str(f2.Family)}),$)"));
                props.Add(E($"IFCPROPERTYSINGLEVALUE('Type',$,IFCLABEL({Str(f2.TypeName)}),$)"));
            }
            if (e is Wall w2) props.Add(E($"IFCPROPERTYSINGLEVALUE('Assembly',$,IFCLABEL({Str(w2.Assembly)}),$)"));
            foreach (var (k, v) in e.Params)
                if (v != null) props.Add(E($"IFCPROPERTYSINGLEVALUE({Str(k)},$,IFCLABEL({Str(v.ToString())}),$)"));
            int pset = E($"IFCPROPERTYSET('{GlobalId(Derive(e.Id, "pset"))}',$,'A4D_Parameters',$,{List(props)})");
            E($"IFCRELDEFINESBYPROPERTIES('{GlobalId(Derive(e.Id, "rdp"))}',$,$,$,({Ref(ent)}),{Ref(pset)})");
            if (g.Quantities.Count > 0)
            {
                var q = g.Quantities.Select(kv => E($"IFCPROPERTYSINGLEVALUE({Str(kv.Key)},$,IFCREAL({R(kv.Value)}),$)")).ToList();
                int qset = E($"IFCPROPERTYSET('{GlobalId(Derive(e.Id, "qty"))}',$,'A4D_Quantities_ImperialUnits',{Str("ft, sq ft, cu ft, count")},{List(q)})");
                E($"IFCRELDEFINESBYPROPERTIES('{GlobalId(Derive(e.Id, "rdq"))}',$,$,$,({Ref(ent)}),{Ref(qset)})");
            }
        }

        // openings: wall voided by an opening that the door/window fills
        foreach (var fi in p.Elements.OfType<FamilyInstance>().Where(f => f.HostId != null))
        {
            if (!ifcIds.TryGetValue(fi.HostId!.Value, out int wallEnt) || !ifcIds.TryGetValue(fi.Id, out int fillEnt)) continue;
            string opShape = "$";
            var host = p.Find<Wall>(fi.HostId!.Value);
            var ofam = p.Library.Find(fi.Family);
            if (host != null && ofam?.Opening != null && host.Length > 1e-9)
            {
                try
                {
                    var rp = ofam.Resolve(fi.TypeName, fi.Params, fi.HostContext(host, p));
                    double w = FamilyGeometry.Num(ofam.Opening.Width, rp), h = FamilyGeometry.Num(ofam.Opening.Height, rp), sill = FamilyGeometry.Num(ofam.Opening.Sill, rp);
                    if (w > 1e-6 && h > 1e-6)
                    {
                        // a box through the wall: X along the wall, Y up, extruded from just outside the exterior face inward
                        const double margin = 1.0 / 12;
                        var d = host.Direction; var n = host.ExteriorNormal;
                        var at = host.Start + d * fi.OffsetAlongHost + n * (host.ExteriorFaceOffset(p) + margin);
                        double z = host.BaseElevation(p) + sill;
                        int o = E($"IFCCARTESIANPOINT(({R(at.X * M)},{R(at.Y * M)},{R(z * M)}))");
                        int ax = E($"IFCDIRECTION(({R(-n.X)},{R(-n.Y)},0.))");
                        int rx = E($"IFCDIRECTION(({R(d.X)},{R(d.Y)},0.))");
                        int pos = E($"IFCAXIS2PLACEMENT3D({Ref(o)},{Ref(ax)},{Ref(rx)})");
                        int c2 = E($"IFCCARTESIANPOINT((0.,{R(h / 2 * M)}))");
                        int pos2 = E($"IFCAXIS2PLACEMENT2D({Ref(c2)},$)");
                        int prof = E($"IFCRECTANGLEPROFILEDEF(.AREA.,'Rough opening',{Ref(pos2)},{R(w * M)},{R(h * M)})");
                        int solid = E($"IFCEXTRUDEDAREASOLID({Ref(prof)},$,{Ref(zDir)},{R((host.Thickness(p) + 2 * margin) * M)})");
                        int srep = E($"IFCSHAPEREPRESENTATION({Ref(body)},'Body','SweptSolid',({Ref(solid)}))");
                        opShape = Ref(E($"IFCPRODUCTDEFINITIONSHAPE($,$,({Ref(srep)}))"));
                        // the solid's own placement goes in the opening's placement
                        int opl = E($"IFCLOCALPLACEMENT($,{Ref(pos)})");
                        int op2 = E($"IFCOPENINGELEMENT('{GlobalId(Derive(fi.Id, "opening"))}',$,'Opening',$,$,{Ref(opl)},{opShape},$,.OPENING.)");
                        E($"IFCRELVOIDSELEMENT('{GlobalId(Derive(fi.Id, "void"))}',$,$,$,{Ref(wallEnt)},{Ref(op2)})");
                        E($"IFCRELFILLSELEMENT('{GlobalId(Derive(fi.Id, "fill"))}',$,$,$,{Ref(op2)},{Ref(fillEnt)})");
                        continue;
                    }
                }
                catch (Exception ex) when (ex is Parameters.FormulaException or ArgumentException or InvalidOperationException) { }
            }
            int op = E($"IFCOPENINGELEMENT('{GlobalId(Derive(fi.Id, "opening"))}',$,'Opening',$,$,{Ref(placements[fi.Id])},$,$,.OPENING.)");
            E($"IFCRELVOIDSELEMENT('{GlobalId(Derive(fi.Id, "void"))}',$,$,$,{Ref(wallEnt)},{Ref(op)})");
            E($"IFCRELFILLSELEMENT('{GlobalId(Derive(fi.Id, "fill"))}',$,$,$,{Ref(op)},{Ref(fillEnt)})");
        }
        foreach (var (t, list) in typed.Where(x => x.Value.Count > 0))
            E($"IFCRELDEFINESBYTYPE('{GlobalId(Derive(p.Id, "bytype/" + t))}',$,$,$,{List(list)},{Ref(t)})");
        foreach (var (storey, list) in contained)
            E($"IFCRELCONTAINEDINSPATIALSTRUCTURE('{GlobalId(Guid.NewGuid())}',$,$,$,{List(list)},{Ref(storey)})");
        foreach (var (storey, list) in spaces)
            E($"IFCRELAGGREGATES('{GlobalId(Guid.NewGuid())}',$,$,$,{Ref(storey)},{List(list)})");

        var header = new StringBuilder();
        header.Append("ISO-10303-21;\nHEADER;\n");
        header.Append("FILE_DESCRIPTION(('ViewDefinition [ReferenceView]'),'2;1');\n");
        header.Append($"FILE_NAME({Str(p.Name + ".ifc")},'{now}',({Str(author)}),('Architecture 4D'),'Architecture 4D','Architecture 4D','');\n");
        header.Append("FILE_SCHEMA(('IFC4'));\nENDSEC;\nDATA;\n");
        return header + _sb.ToString() + "ENDSEC;\nEND-ISO-10303-21;\n";
    }

    /// <summary>A stable secondary GUID derived from an element id, so re-exports keep the same GlobalIds.</summary>
    public static Guid Derive(Guid id, string salt)
    {
        var h = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(id + "/" + salt));
        return new Guid(h.AsSpan(0, 16));
    }

    private string Size(double? feet) => feet is { } f && f > 0 ? R(f * M) : "$";

    /// <summary>What IFC needs to know about a door or window beyond its geometry.</summary>
    private sealed record OpeningInfo(double? Width, double? Height, string Operation, string TypeOperation, string? UserOperation,
                                      string Partitioning, List<(string op, string pos)> Panels,
                                      List<(string Component, ElementGeometry Geometry)>? Parts);

    private static OpeningInfo? Info(FamilyInstance fi, FamilyDefinition fam, Project p)
    {
        if (fi.Category is not (Category.Doors or Category.Windows)) return null;
        var host = fi.HostId is { } h ? p.Find<Wall>(h) : null;
        Parameters.ResolvedParameters? rp = null;
        double? w = null, ht = null;
        try
        {
            rp = fam.Resolve(fi.TypeName, fi.Params, host != null ? fi.HostContext(host, p) : fi.FreeContext(p));
            if (fam.Opening != null) { w = FamilyGeometry.Num(fam.Opening.Width, rp); ht = FamilyGeometry.Num(fam.Opening.Height, rp); }
        }
        catch (Exception e) when (e is Parameters.FormulaException or ArgumentException or InvalidOperationException) { }

        var a = fam.Assembly;
        string hand = fi.HandFlipped ? "RIGHT" : "LEFT";
        string op = "NOTDEFINED", typeOp = "NOTDEFINED", part = "NOTDEFINED";
        string? user = null;
        var panels = new List<(string, string)>();
        if (a?.Kind == OpeningKind.Door)
        {
            (op, typeOp, user) = a.DoorOperation switch
            {
                DoorOperation.SingleHinged => ($"SINGLE_SWING_{hand}", "SINGLE_SWING_LEFT", (string?)null),
                DoorOperation.DoubleHinged => ("DOUBLE_DOOR_SINGLE_SWING", "DOUBLE_DOOR_SINGLE_SWING", null),
                DoorOperation.Sliding => ($"SLIDING_TO_{hand}", "SLIDING_TO_LEFT", null),
                DoorOperation.Bifold => ($"FOLDING_TO_{hand}", "FOLDING_TO_LEFT", null),
                DoorOperation.Pocket => ("USERDEFINED", "USERDEFINED", "POCKET"),
                _ => ("USERDEFINED", "USERDEFINED", "FIXED"),
            };
        }
        else if (a?.Kind == OpeningKind.Window)
        {
            string side = fi.HandFlipped ? "RIGHTHAND" : "LEFTHAND";
            (part, panels) = a.WindowOperation switch
            {
                WindowOperation.Casement => ("SINGLE_PANEL", new List<(string, string)> { ($"SIDEHUNG{side}", "MIDDLE") }),
                WindowOperation.Awning => ("SINGLE_PANEL", new() { ("TOPHUNG", "MIDDLE") }),
                WindowOperation.Hopper => ("SINGLE_PANEL", new() { ("BOTTOMHUNG", "MIDDLE") }),
                WindowOperation.SingleHung => ("DOUBLE_PANEL_HORIZONTAL", new() { ("FIXEDCASEMENT", "TOP"), ("SLIDINGVERTICAL", "BOTTOM") }),
                WindowOperation.DoubleHung => ("DOUBLE_PANEL_HORIZONTAL", new() { ("SLIDINGVERTICAL", "TOP"), ("SLIDINGVERTICAL", "BOTTOM") }),
                WindowOperation.Slider => ("DOUBLE_PANEL_VERTICAL", new() { ("SLIDINGHORIZONTAL", "LEFT"), ("FIXEDCASEMENT", "RIGHT") }),
                _ => ("SINGLE_PANEL", new() { ("FIXEDCASEMENT", "MIDDLE") }),
            };
        }
        List<(string, ElementGeometry)>? parts = null;
        if (a != null && rp != null) parts = OpeningGenerator.BuildParts(fam, rp, fi.Placement(p, out _));
        return new OpeningInfo(w, ht, op, typeOp, user, part, panels, parts);
    }

    private static Dictionary<string, Mesh> RoomSolid(Room r, Project p)
    {
        var m = new Mesh();
        if (r.Boundary.Count >= 3)
        {
            double z = p.LevelElevation(r.LevelId);
            new MeshBuilder(m).AddExtrusion(r.Boundary, z, z + r.Height);
        }
        return new Dictionary<string, Mesh> { ["Default"] = m };
    }
}
