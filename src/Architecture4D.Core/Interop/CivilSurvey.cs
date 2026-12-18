using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Interop;

/// <summary>
/// A read-only link to a Civil Survey 4D drawing (INT-01, INT-03). The survey and civil design
/// stay the civil team's: this program reads the drawing's .cs4d (the single-file drawing, or an older
/// drawing's JSON companion), never writes it, and
/// records the file's checksum so a change on the civil side is noticed rather than assumed.
/// </summary>
public sealed class CivilLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Path to the civil drawing: its .cs4d, or an older drawing's .dxf with the .cs4d companion beside it.</summary>
    public string Path { get; set; } = "";
    /// <summary>SHA-256 of the .cs4d when it was last read.</summary>
    public string? Checksum { get; set; }
    public DateTime? LastRead { get; set; }
    /// <summary>Survey→model transform is the project's <see cref="ProjectLocation"/>; this is only for a link placed elsewhere.</summary>
    public Vec3 AdditionalOffset { get; set; }
    public bool Visible { get; set; } = true;
    /// <summary>Which surface the building sits on, by name ("Proposed", "Existing Ground").</summary>
    public string? SiteSurface { get; set; }

    /// <summary>
    /// The drawing's path relative to the project file, kept like an XRef's relative path so a
    /// project folder that is moved or shared keeps its links.
    /// </summary>
    public string? RelativePath { get; set; }

    public string CompanionPath => CompanionOf(Path);

    public static string CompanionOf(string path) =>
        System.IO.Path.GetExtension(path).Equals(".cs4d", StringComparison.OrdinalIgnoreCase) ? path : System.IO.Path.ChangeExtension(path, ".cs4d");

    /// <summary>
    /// Finds the drawing: at its saved path, or else beside the project at its relative path (the
    /// project folder was moved). When found elsewhere, <see cref="Path"/> is updated to where it is.
    /// Returns false if it is in neither place.
    /// </summary>
    public bool Locate(string? projectFile)
    {
        if (File.Exists(CompanionPath)) return true;
        if (projectFile == null || string.IsNullOrEmpty(RelativePath)) return false;
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(projectFile)) ?? "";
        var there = System.IO.Path.GetFullPath(System.IO.Path.Combine(dir, RelativePath));
        if (!File.Exists(CompanionOf(there))) return false;
        Path = there;
        return true;
    }

    /// <summary>Records the path relative to the project file, as it is saved.</summary>
    public void Relativize(string projectFile)
    {
        var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(projectFile)) ?? "";
        try { RelativePath = System.IO.Path.GetRelativePath(dir, System.IO.Path.GetFullPath(Path)); }
        catch (ArgumentException) { RelativePath = null; }
    }

    /// <summary>The units the drawing's linework is read in; Auto believes the drawing.</summary>
    public LinkUnits Units { get; set; } = LinkUnits.Auto;
    /// <summary>Show the drawing's labels as an architect reads them (decimal feet in feet and inches).</summary>
    public bool ArchitecturalLabels { get; set; } = true;
    /// <summary>Show the drawing's linework and labels in plan (its surfaces, solids and points show regardless).</summary>
    public bool ShowLinework { get; set; } = true;

    /// <summary>True if the drawing on disk is not the one last read (cheap enough to ask on every file event).</summary>
    public bool HasChanged() => File.Exists(CompanionPath) && CivilSurveyReader.Checksum(CompanionPath) != Checksum;
}

/// <summary>A shared point-cloud asset (SCAN-01, SCAN-03): referenced, never copied into the project.</summary>
public sealed class ScanLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string? Checksum { get; set; }
    public long PointCount { get; set; }
    public DateTime? Acquired { get; set; }
    public string? Scanner { get; set; }
    /// <summary>Registration of the scan into model coordinates; identity when the scan is already in survey coordinates.</summary>
    public Vec3 Translation { get; set; }
    public double RotationDeg { get; set; }
    public bool Visible { get; set; } = true;
}

/// <summary>What was read out of a Civil Survey 4D companion file.</summary>
public sealed class CivilData
{
    public string Units { get; init; } = "Feet";
    public List<(int number, Vec3 position, string description)> Points { get; } = new();
    public List<CivilSurface> Surfaces { get; } = new();
    public List<(string name, string path)> PointClouds { get; } = new();
    public List<(string name, Mesh mesh, string color)> Solids { get; } = new();
    public string Checksum { get; init; } = "";
    public List<string> Notes { get; } = new();
    /// <summary>The drawing's lines and labels from its DXF, in survey feet.</summary>
    public List<CivilLine> Linework { get; } = new();
    public List<CivilLabel> Labels { get; } = new();
    /// <summary>Feet per drawing unit the linework was read with (1 for a foot drawing).</summary>
    public double FeetPerUnit { get; set; } = 1;
}

public sealed class CivilSurface
{
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "Existing";
    public string Color { get; init; } = "#8FBF63";
    public List<Vec3> Vertices { get; } = new();
    public Tin? Tin { get; set; }
}

/// <summary>
/// Reads the parts of a Civil Survey 4D .cs4d companion that architecture needs: survey points,
/// surfaces (as their source points), 3D solids and the scans it references. The file's shape is
/// Civil Survey 4D's IO/DrawingData.cs (Doc, PointDto, SurfaceDto, SolidDto, CloudDto); unknown
/// members are ignored so newer civil files still open.
///
/// Axes: survey points are stored as North/East, but Civil Survey 4D's drawing space (surface data
/// points, breaklines, solids) is (Easting, −Northing) — WPF's Y runs down the screen
/// (Survey/PointRenderer.cs there). Architecture 4D's model is X = east, Y = north, so drawing-space
/// Y is negated on the way in, and solid faces are re-wound to keep their normals outward.
/// Units: "Metric" means one drawing unit is a metre (docs/UNITS.md there).
/// </summary>
public static class CivilSurveyReader
{
    public static string Checksum(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    /// <summary>What Civil Survey 4D writes in the manifest of a single-file drawing.</summary>
    public const string DrawingFormat = "CivilSurvey4D.Drawing";
    /// <summary>The newest single-file drawing version this reads.</summary>
    public const int DrawingVersion = 1;

    /// <summary>
    /// The drawing's data as JSON. Civil Survey 4D saves a drawing as one .cs4d: a zip holding manifest.json,
    /// drawing.dxf and data.json. An older drawing's .cs4d is the JSON itself, beside its .dxf. Both are read.
    /// </summary>
    public static string ReadDataJson(string path)
    {
        if (!IsZip(path)) return File.ReadAllText(path);

        using var zip = System.IO.Compression.ZipFile.OpenRead(path);
        var manifest = zip.GetEntry("manifest.json") ?? throw new InvalidDataException("not a Civil Survey 4D drawing: it has no manifest");
        using (var m = manifest.Open())
        {
            using var doc = JsonDocument.Parse(m);
            string format = doc.RootElement.TryGetProperty("Format", out var f) ? f.GetString() ?? "" : "";
            int version = doc.RootElement.TryGetProperty("Version", out var v) && v.TryGetInt32(out int n) ? n : 0;
            if (format != DrawingFormat) throw new InvalidDataException($"not a Civil Survey 4D drawing (it is \"{format}\")");
            if (version < 1 || version > DrawingVersion)
                throw new InvalidDataException($"the civil drawing is version {version}; this Architecture 4D reads up to {DrawingVersion}. Update Architecture 4D.");
        }

        // A drawing with nothing but linework has no data.json: it has no points, surfaces or solids to give.
        var data = zip.GetEntry("data.json");
        if (data == null) return "{}";
        using var r = new StreamReader(data.Open());
        return r.ReadToEnd();
    }

    private static bool IsZip(string path)
    {
        using var f = File.OpenRead(path);
        Span<byte> head = stackalloc byte[4];
        return f.Read(head) == 4 && head[0] == (byte)'P' && head[1] == (byte)'K' && head[2] == 3 && head[3] == 4;
    }

    public static CivilData Read(string companionPath, LinkUnits units = LinkUnits.Auto, Units.UnitSystem labels = Units.UnitSystem.Imperial)
    {
        var json = ReadDataJson(companionPath);
        var doc = JsonSerializer.Deserialize<DocDto>(json, Options) ?? throw new InvalidDataException("not a Civil Survey 4D companion file");
        var data = new CivilData { Units = doc.Units ?? "Feet", Checksum = Checksum(companionPath) };
        double scale = (doc.Units ?? "").StartsWith("Met", StringComparison.OrdinalIgnoreCase) ? Units.Length.FeetPerMetre : 1;
        Vec3 FromDrawing(double x, double y, double z) => new(x * scale, -y * scale, z * scale);
        if (scale != 1) data.Notes.Add("civil drawing is in metres; converted to feet");

        var byNumber = new Dictionary<int, Vec3>();
        foreach (var p in doc.Points)
        {
            // Civil Survey stores North/East; model X is easting, Y northing
            var v = new Vec3(p.East * scale, p.North * scale, p.Elevation * scale);
            byNumber[p.Number] = v;
            data.Points.Add((p.Number, v, string.IsNullOrEmpty(p.Full) ? p.Raw : p.Full));
        }
        foreach (var s in doc.Surfaces)
        {
            var cs = new CivilSurface { Name = s.Name, Kind = s.Kind, Color = s.ColorHex };
            foreach (var n in s.Points) if (byNumber.TryGetValue(n, out var v)) cs.Vertices.Add(v);
            for (int i = 0; i + 2 < s.DataPoints.Count; i += 3)
                cs.Vertices.Add(FromDrawing(s.DataPoints[i], s.DataPoints[i + 1], s.DataPoints[i + 2]));
            foreach (var bl in s.Breaklines)
                for (int i = 0; i < Math.Min(bl.X.Count, Math.Min(bl.Y.Count, bl.Z.Count)); i++)
                    cs.Vertices.Add(FromDrawing(bl.X[i], bl.Y[i], bl.Z[i]));
            if (!string.IsNullOrEmpty(s.GridFile))
                data.Notes.Add($"surface '{s.Name}' is a height grid ({s.GridFile}); only its source points are read");
            if (s.Boundaries.Count > 0 || s.Edits.Count > 0)
                data.Notes.Add($"surface '{s.Name}': boundaries and edits are not applied here; Civil Survey 4D remains the authority");
            if (cs.Vertices.Count >= 3) cs.Tin = Tin.Build(cs.Vertices);
            data.Surfaces.Add(cs);
        }
        foreach (var c in doc.PointClouds) data.PointClouds.Add((c.Name, c.SourcePath));
        foreach (var so in doc.Solids)
        {
            if (so.MeshPositions is not { Count: >= 9 } || so.MeshIndices is not { Count: >= 3 }) continue;
            var m = new Mesh();
            var b = new MeshBuilder(m);
            for (int i = 0; i + 2 < so.MeshIndices.Count; i += 3)
            {
                Vec3 P(int k) => FromDrawing(so.MeshPositions[k * 3], so.MeshPositions[k * 3 + 1], so.MeshPositions[k * 3 + 2]);
                // negating Y mirrors the solid, so the triangle is re-wound
                b.AddFace(new[] { P(so.MeshIndices[i]), P(so.MeshIndices[i + 2]), P(so.MeshIndices[i + 1]) });
            }
            data.Solids.Add((so.Name, m, so.ColorHex));
        }

        // its notes and dimensions, as what they are, measured again and lettered for architecture
        int dims = 0;
        foreach (var a in doc.Annotations)
        {
            if (a.X.Count == 0 || a.X.Count != a.Y.Count) continue;
            var pts = a.X.Zip(a.Y, (x, y) => FromDrawing(x, y, 0)).ToList();
            // Civil keeps a screen rotation (clockwise, Y down); the survey frame turns the other way
            var note = new CivilNote(a.Kind, pts, a.Text ?? "", -a.Rotation, a.Layer ?? "0", a.ColorHex ?? "#E8ECF0");
            var (nl, nlab) = CivilNotes.Draw(note, labels);
            data.Linework.AddRange(nl);
            data.Labels.AddRange(nlab);
            if (CivilNotes.Length(note) != null) dims++;
        }
        if (doc.Annotations.Count > 0) data.Notes.Add($"{doc.Annotations.Count} notes and dimensions, {dims} of them measured again in {(labels == Units.UnitSystem.Metric ? "millimetres" : "feet and inches")}");

        // the drawing's linework and labels, from its DXF
        try
        {
            if (CivilDxf.ReadText(companionPath) is { } dxf)
            {
                var d = CivilDxf.Parse(dxf);
                var (lines, labelList, f, note) = CivilDxf.ToSurvey(d, units, doc.Units ?? "Feet", labels);
                data.Linework.AddRange(lines);
                data.Labels.AddRange(labelList);
                data.FeetPerUnit = f;
                data.Notes.Add($"{note}: {lines.Count} lines, {labelList.Count} labels" + (d.Skipped > 0 ? $", {d.Skipped} blocks, hatches and dimensions not shown" : ""));
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException)
        {
            data.Notes.Add("the drawing's linework was not read: " + e.Message);
        }
        return data;
    }

    /// <summary>
    /// Reads every linked drawing of an opened project into <see cref="Document.Linked"/>, finding
    /// moved ones by their relative path. Returns what could not be read.
    /// </summary>
    public static List<string> LoadLinks(Document doc)
    {
        var problems = new List<string>();
        var loaded = new List<(CivilLink, CivilData)>();
        foreach (var link in doc.Project.CivilLinks)
        {
            if (!link.Locate(doc.FilePath)) { problems.Add($"{System.IO.Path.GetFileName(link.Path)}: not found"); continue; }
            try { loaded.Add((link, Read(link.CompanionPath, link.Units, doc.Project.Units))); }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException) { problems.Add($"{System.IO.Path.GetFileName(link.Path)}: {e.Message}"); }
        }
        doc.Linked = loaded;
        return problems;
    }

    /// <summary>Re-reads a link if the civil file changed. Returns null (and leaves the link alone) when nothing changed.</summary>
    public static CivilData? Refresh(CivilLink link, Units.UnitSystem labels = Units.UnitSystem.Imperial)
    {
        var path = link.CompanionPath;
        if (!File.Exists(path)) throw new FileNotFoundException("the linked Civil Survey 4D companion file is missing", path);
        var sum = Checksum(path);
        if (sum == link.Checksum) return null;
        var data = Read(path, link.Units, labels);
        link.Checksum = sum;
        link.LastRead = DateTime.UtcNow;
        return data;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    // mirrors of the civil file's shapes, only the members read here
    private sealed class DocDto
    {
        public int Version { get; set; }
        public string? Units { get; set; }
        public List<PointDto> Points { get; set; } = new();
        public List<SurfaceDto> Surfaces { get; set; } = new();
        public List<SolidDto> Solids { get; set; } = new();
        public List<CloudDto> PointClouds { get; set; } = new();
        public List<AnnotationDto> Annotations { get; set; } = new();
    }
    private sealed class AnnotationDto
    {
        public string Kind { get; set; } = "Text";
        public List<double> X { get; set; } = new();
        public List<double> Y { get; set; } = new();
        public string Text { get; set; } = "";
        public double Rotation { get; set; }
        public string ColorHex { get; set; } = "#E8ECF0";
        public string Layer { get; set; } = "0";
    }
    private sealed class PointDto
    {
        public int Number { get; set; }
        public double North { get; set; }
        public double East { get; set; }
        public double Elevation { get; set; }
        public string Raw { get; set; } = "";
        public string Full { get; set; } = "";
    }
    private sealed class SurfaceDto
    {
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "Existing";
        public string ColorHex { get; set; } = "#8FBF63";
        public string? GridFile { get; set; }
        public List<int> Points { get; set; } = new();
        public List<double> DataPoints { get; set; } = new();
        public List<BreaklineDto> Breaklines { get; set; } = new();
        public List<JsonElement> Boundaries { get; set; } = new();
        public List<JsonElement> Edits { get; set; } = new();
    }
    private sealed class BreaklineDto
    {
        public List<double> X { get; set; } = new();
        public List<double> Y { get; set; } = new();
        public List<double> Z { get; set; } = new();
    }
    private sealed class SolidDto
    {
        public string Name { get; set; } = "";
        public string ColorHex { get; set; } = "#6FA8FF";
        public List<double>? MeshPositions { get; set; }
        public List<int>? MeshIndices { get; set; }
    }
    private sealed class CloudDto
    {
        public string Name { get; set; } = "";
        public string SourcePath { get; set; } = "";
    }
}

/// <summary>
/// What architecture publishes for civil (PRD-03, MEP-04): building footprints, finished-floor
/// elevations, foundations and utility connection points, in survey coordinates, with the source
/// revision. Written beside the project as &lt;name&gt;.a4d-civil.json; Civil Survey 4D reads it as
/// a proposal and never has its own objects overwritten.
/// </summary>
public sealed class CoordinationPackage
{
    public int SchemaVersion { get; set; } = 1;
    public string Kind { get; set; } = "Architecture4D.CoordinationPackage";
    public Guid ProjectId { get; set; }
    public string ProjectName { get; set; } = "";
    public long SourceRevision { get; set; }
    public DateTime PublishedUtc { get; set; } = DateTime.UtcNow;
    public string Units { get; set; } = "Feet";
    public string CoordinateSystem { get; set; } = "";
    public List<FootprintDto> Footprints { get; set; } = new();
    public List<FloorElevationDto> FinishedFloors { get; set; } = new();
    public List<UtilityPortDto> UtilityPorts { get; set; } = new();

    public sealed record FootprintDto(Guid ElementId, string Level, double Elevation, List<double[]> Polygon);
    public sealed record FloorElevationDto(string Level, double Elevation);
    public sealed record UtilityPortDto(Guid Id, Guid ElementId, string Service, double[] Position, double? Invert,
                                        double[]? Direction, double? Diameter, double? Slope, string Status);

    /// <summary>The ground floor plan as lines, in survey coordinates, layered the way an architect's CAD file is (A-WALL, A-DOOR...).</summary>
    public List<PlanLineDto> PlanLines { get; set; } = new();
    /// <summary>
    /// The plan's dimensions and notes. Each carries its points in survey coordinates, the text as
    /// the architect reads it (feet and inches), the same text as Civil letters it (decimal feet),
    /// and, for a dimension, the measured length in feet, so Civil can letter it in its own style.
    /// </summary>
    public List<NoteDto> Notes { get; set; } = new();

    public sealed record PlanLineDto(string Layer, string Level, List<double[]> Points, bool Closed);
    /// <param name="Kind">AlignedDim (points: the two witness points and a point on the dimension line), Text, or RoomTag.</param>
    /// <param name="Rotation">Degrees counter-clockwise from east, in the survey frame.</param>
    public sealed record NoteDto(string Kind, string Level, List<double[]> Points, string Text, string CivilText, double? Value, double Rotation);

    /// <summary>The CAD layer a category's plan lines go on.</summary>
    public static string LayerFor(Category c) => c switch
    {
        Category.Walls => "A-WALL",
        Category.Doors => "A-DOOR",
        Category.Windows => "A-GLAZ",
        Category.Floors => "A-FLOR",
        Category.Stairs or Category.Railings => "A-FLOR-STRS",
        Category.Rooms => "A-AREA",
        Category.Columns or Category.StructuralFraming => "S-COLS",
        Category.Furniture or Category.Casework => "A-FURN",
        Category.PlumbingFixtures => "P-FIXT",
        Category.Roofs => "A-ROOF",
        _ => "A-DETL",
    };

    /// <summary>
    /// The package with the ground floor plan, its dimensions and notes: what Civil Survey 4D shows of
    /// the building when it links this project, in survey coordinates, in Civil's units on its side.
    /// </summary>
    public static CoordinationPackage Build(Document doc)
    {
        var p = doc.Project;
        var pkg = Build(p);
        var site = p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).FirstOrDefault();
        if (site == null) return pkg;
        var loc = p.Location;
        double z = site.Elevation;
        double[] S(Vec2 v) { var s = loc.ToSurvey(v.At(z)); return new[] { s.X, s.Y, s.Z }; }
        foreach (var (e, g) in doc.All())
        {
            if (e.LevelId != site.Id || e is Roof) continue;
            foreach (var c in g.Plan)
                if (c.Points.Count >= 2) pkg.PlanLines.Add(new PlanLineDto(LayerFor(e.Category), site.Name, c.Points.Select(S).ToList(), c.Closed));
            if (e is Room room && room.Boundary.Count >= 3)
            {
                double area = g.Quantities.GetValueOrDefault("Area");
                string text = $"{room.Name}\n{room.Mark}  {area:0} SF";
                pkg.Notes.Add(new NoteDto("RoomTag", site.Name, new List<double[]> { S(Polygon.Centroid(room.Boundary)) }, text, text, null, 0));
            }
        }
        var units = p.Units;
        foreach (var d in p.Annotations.Dimensions.Where(d => d.LevelId == site.Id))
        {
            var st = Annotation.Annotator.Stations(p, d);
            var u = Annotation.Annotator.Direction(d);
            var off = d.LinePoint;
            for (int k = 0; k + 1 < st.Count; k++)
            {
                double v = st[k + 1].s - st[k].s;
                if (v < 1e-9) continue;
                // a point on the dimension line, level with the middle of this gap
                var mid = (st[k].point + st[k + 1].point) * 0.5;
                var onLine = mid + u.Perp * (off - mid).Dot(u.Perp);
                string arch = Architecture4D.Core.Units.Length.Format(v, units);
                pkg.Notes.Add(new NoteDto("AlignedDim", site.Name, new List<double[]> { S(st[k].point), S(st[k + 1].point), S(onLine) },
                                          arch, CivilLabels.ToCivil(arch), v, d.Angle + loc.AngleToNorth));
            }
        }
        foreach (var n in p.Annotations.Notes.Where(n => n.LevelId == site.Id))
        {
            var pts = new List<double[]> { S(n.At) };
            if (n.Leader is { } tip) pts.Insert(0, S(tip));
            pkg.Notes.Add(new NoteDto(n.Leader != null ? "Leader" : "Text", site.Name, pts, n.Text, CivilLabels.ToCivil(n.Text), null, n.Angle + loc.AngleToNorth));
        }
        return pkg;
    }

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>
    /// Footprints are the outline of each storey's floors at the lowest storey (the building's
    /// ground contact). Utility ports are taken from elements tagged with a "Utility Service" parameter.
    /// </summary>
    public static CoordinationPackage Build(Project p)
    {
        var pkg = new CoordinationPackage
        {
            ProjectId = p.Id, ProjectName = p.Name, SourceRevision = p.Revision,
            CoordinateSystem = p.Location.CoordinateSystem,
        };
        var loc = p.Location;
        double[] S(Vec3 v) { var s = loc.ToSurvey(v); return new[] { s.X, s.Y, s.Z }; }
        foreach (var l in p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation))
            pkg.FinishedFloors.Add(new FloorElevationDto(l.Name, loc.ToSurvey(new Vec3(0, 0, l.Elevation)).Z));
        var lowest = p.Levels.Where(l => l.IsStorey).OrderBy(l => l.Elevation).FirstOrDefault();
        if (lowest != null)
            foreach (var f in p.Elements.OfType<Floor>().Where(f => f.LevelId == lowest.Id))
            {
                double z = lowest.Elevation + f.Offset;
                pkg.Footprints.Add(new FootprintDto(f.Id, lowest.Name, loc.ToSurvey(new Vec3(0, 0, z)).Z,
                    f.Boundary.Select(b => S(b.At(z))).ToList()));
            }
        foreach (var fi in p.Elements.OfType<FamilyInstance>())
        {
            // the service may be set on the instance or come from the family type ("Sanitary", "Water")
            var fam = p.Library.Find(fi.Family);
            if (fam == null || !fam.Parameters.Any(d => d.Name == "Utility Service")) continue;
            var rp = fam.Resolve(fi.TypeName, fi.Params, new Dictionary<string, object> { ["LevelHeight"] = 10.0, ["HostThickness"] = 0.5, ["HostHeight"] = 9.0 });
            var svc = rp.Text("Utility Service");
            if (string.IsNullOrWhiteSpace(svc)) continue;
            var pos = (new Vec3(fi.Location.X, fi.Location.Y, p.LevelElevation(fi.LevelId) + fi.Location.Z));
            double? inv = rp.Values.ContainsKey("Invert") ? loc.ToSurvey(new Vec3(0, 0, rp.Num("Invert"))).Z : null;
            // the port id is derived from the element, so re-publishing updates the same port in Civil Survey 4D
            pkg.UtilityPorts.Add(new UtilityPortDto(Export.IfcExporter.Derive(fi.Id, "utility:" + svc), fi.Id, svc, S(pos),
                inv, null, null, null, "Proposed"));
        }
        return pkg;
    }

    public const string Extension = ".a4d-civil.json";

    /// <summary>Where a project publishes for Civil Survey 4D: beside it, as &lt;name&gt;.a4d-civil.json.</summary>
    public static string PathBeside(string projectFile) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(projectFile)) ?? "",
                               System.IO.Path.GetFileNameWithoutExtension(projectFile) + Extension);

    /// <summary>
    /// Writes the package whole or not at all (a temporary file swapped in), so Civil Survey 4D,
    /// which watches the file, never reads half of one.
    /// </summary>
    public void Write(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        if (File.Exists(path)) File.Replace(tmp, path, null);
        else File.Move(tmp, path);
    }
}
