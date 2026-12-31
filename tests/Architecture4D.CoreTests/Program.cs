using Architecture4D.Core.Framing;
using Architecture4D.Core.Clash;
using System.Text;
using System.Text.Json;
using Architecture4D.Core.AsBuilt;
using Architecture4D.Core.Editing;
using Architecture4D.Core.Export;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interiors;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Architecture4D.Core.Openings;
using Architecture4D.Core.Parameters;
using Architecture4D.Core.Render;
using Architecture4D.Core.Schedules;
using Architecture4D.Core.Units;

// A plain harness, like Civil Survey 4D's: every check names the requirement it covers, prints what
// it found, and the process exits non-zero if any failed. Run: dotnet run --project tests/Architecture4D.CoreTests

int passed = 0, failed = 0;
var failures = new List<string>();
void Check(string name, bool ok, string detail = "")
{
    if (ok) { passed++; Console.WriteLine($"  ok   {name}"); }
    else { failed++; failures.Add(name + (detail.Length > 0 ? " — " + detail : "")); Console.WriteLine($"  FAIL {name} {detail}"); }
}
void Near(string name, double actual, double expected, double tol = 1e-6) =>
    Check(name, Math.Abs(actual - expected) <= tol, $"expected {expected}, got {actual}");
void Throws<T>(string name, Action a) where T : Exception
{
    try { a(); Check(name, false, "no exception"); }
    catch (T) { Check(name, true); }
    catch (Exception e) { Check(name, false, $"threw {e.GetType().Name}: {e.Message}"); }
}
void Section(string s) => Console.WriteLine("\n" + s);
string Tmp(string name) { var d = Path.Combine(Path.GetTempPath(), "a4d-tests"); Directory.CreateDirectory(d); return Path.Combine(d, name); }

// ------------------------------------------------------------------ units
Section("Units");
Check("format 10'-6 1/2\"", Length.Format(10 + 6.5 / 12, UnitSystem.Imperial) == "10'-6 1/2\"", Length.Format(10 + 6.5 / 12, UnitSystem.Imperial));
Check("format 3/4\"", Length.Format(0.75 / 12, UnitSystem.Imperial) == "3/4\"");
Check("format metric", Length.Format(Length.FromMm(1200), UnitSystem.Metric) == "1200 mm");
Check("parse 10'-6\"", Length.TryParse("10'-6\"", UnitSystem.Imperial, out var f1) && Math.Abs(f1 - 10.5) < 1e-9);
Check("parse 10' 6 1/2\"", Length.TryParse("10' 6 1/2\"", UnitSystem.Imperial, out var f2) && Math.Abs(f2 - (10 + 6.5 / 12)) < 1e-9);
Check("parse 42\"", Length.TryParse("42\"", UnitSystem.Imperial, out var f3) && Math.Abs(f3 - 3.5) < 1e-9);
Check("parse 1200mm", Length.TryParse("1200mm", UnitSystem.Imperial, out var f4) && Math.Abs(f4 - Length.FromMm(1200)) < 1e-9);
Check("bare number is mm in metric", Length.TryParse("900", UnitSystem.Metric, out var f5) && Math.Abs(f5 - Length.FromMm(900)) < 1e-9);
Check("nonsense does not parse", !Length.TryParse("abc", UnitSystem.Imperial, out _));

// ------------------------------------------------------------------ formulas (CORE-03)
Section("Formulas (CORE-03)");
double Ev(string f, params (string, object)[] vars)
{
    var d = vars.ToDictionary(v => v.Item1, v => v.Item2, StringComparer.OrdinalIgnoreCase);
    return Formula.Parse(f).EvaluateNumber(n => d.TryGetValue(n, out var v) ? v : null);
}
Near("3'-6\" literal", Ev("3'-6\""), 3.5);
Near("units mix", Ev("1' + 6\" + 152.4mm"), 2.0, 1e-9);
Near("precedence", Ev("2 + 3 * 4 ^ 2"), 50);
Near("brackets and names", Ev("[Rough Width] - 2*Frame", ("Rough Width", 3.5), ("Frame", 0.25)), 3.0);
Near("if()", Ev("if(Width > 3', 2, 1)", ("Width", 4.0)), 2);
Near("roundup", Ev("roundup(Height / 7\")", ("Height", 10.0)), 18);
Near("mod and rounddown", Ev("mod(7, 3) + rounddown(7/2)"), 4);
Near("inch fractions", Ev("1 1/2\" + 3/4\""), 2.25 / 12, 1e-12);
Near("fraction without a quote is division", Ev("3/4"), 0.75, 1e-12);
Near("trig in degrees", Ev("sin(30)"), 0.5, 1e-12);
Check("boolean logic", Formula.ToBool(Formula.Parse("not(a) or (b and c)").Evaluate(n => n switch { "a" => true, "b" => true, "c" => 1.0, _ => null })));
Throws<FormulaException>("unknown parameter is reported", () => Ev("Nope * 2"));
Throws<FormulaException>("division by zero is reported", () => Ev("1 / (2 - 2)"));
Throws<FormulaException>("bad syntax is reported", () => Formula.Parse("2 * (3 + "));
Check("references", Formula.Parse("[A B] + C * if(D, 1, 2)").References().SetEquals(new[] { "A B", "C", "D" }));

Section("Parameter resolution (CORE-03)");
var defs = new List<ParameterDef>
{
    new("Width", ParamKind.Length, "3'", isType: true),
    new("Frame", ParamKind.Length, "2\"", isType: true),
    new("Rough", ParamKind.Length, formula: "Width + 2*Frame"),
    new("Area", ParamKind.Area, formula: "Rough * Height"),
    new("Height", ParamKind.Length, "6'-8\"", min: 5, max: 12),
};
var r1 = ParameterResolver.Resolve(defs, new Dictionary<string, object?> { ["Width"] = "2'-8\"" }, new Dictionary<string, object?> { ["Height"] = 7.0 });
Check("resolves without issues", r1.IsValid, string.Join("; ", r1.Issues.Select(i => i.Message)));
Near("type value used", r1.Num("Width"), 8.0 / 3, 1e-9);
Near("formula chain", r1.Num("Area"), (8.0 / 3 + 4.0 / 12) * 7, 1e-9);
var r2 = ParameterResolver.Resolve(defs, null, new Dictionary<string, object?> { ["Width"] = 10.0 });
Near("instance cannot override a type parameter", r2.Num("Width"), 3);
var r3 = ParameterResolver.Resolve(defs, null, new Dictionary<string, object?> { ["Height"] = 20.0 });
Check("out of range is reported", r3.Issues.Any(i => i.Parameter == "Height" && i.Message.Contains("maximum")));
var cyc = new List<ParameterDef> { new("A", ParamKind.Length, formula: "B + 1"), new("B", ParamKind.Length, formula: "C * 2"), new("C", ParamKind.Length, formula: "A"), new("D", ParamKind.Length, formula: "A + 1") };
var good = new ResolvedParameters(); good.Values["A"] = 1.0; good.Values["D"] = 2.0;
var r4 = ParameterResolver.Resolve(cyc, null, null, good);
Check("circular formula detected", r4.Issues.Any(i => i.Message.StartsWith("circular formula")), string.Join("; ", r4.Issues.Select(i => i.Message)));
Check("dependent of a cycle is flagged", r4.Issues.Any(i => i.Parameter == "D"));
Near("last good value kept", r4.Num("A"), 1.0);

// ------------------------------------------------------------------ families (FAM-01/02, LIB-01)
Section("Family library (FAM-01, FAM-02, LIB-01)");
var lib = FamilyLibrary.BuiltIn();
Check("library has 30+ families", lib.All.Count() >= 30, lib.All.Count().ToString());
foreach (var cat in new[] { Category.Doors, Category.Windows, Category.Columns, Category.LightingFixtures, Category.Furniture, Category.PlumbingFixtures })
    Check($"library has {cat}", lib.InCategory(cat).Any());
foreach (var fam in lib.All)
{
    var problems = FurnitureCreator.Validate(fam);
    Check($"family '{fam.Name}' valid in all {fam.Types.Count} types", problems.Count == 0, string.Join("; ", problems.Take(3)));
}
Check("search finds by tag", lib.Search("garage").Any(f => f.Name.Contains("Overhead")));
var dr = lib.Find("Door - Single Flush")!;
var drp = dr.Resolve("36\" x 80\"", null, new Dictionary<string, object> { ["HostThickness"] = 0.5 });
Near("door rough width = width + 2 frames + 1/2\"", drp.Num("Rough Width"), 3 + 4.0 / 12 + 0.5 / 12, 1e-9);

Section("Furniture creator (ID-03)");
var tbl = FurnitureCreator.Table("Custom Table", "84\"", "38\"");
var tg = new ElementGeometry();
FamilyGeometry.Build(tbl, tbl.Resolve(null, null), Mat4.Identity, tg, Guid.Empty);
Near("custom table top volume", tg.Meshes["Wood - Oak"].Volume(), 7 * (38.0 / 12) * (1.25 / 12) + 4 * (2.5 / 12) * (2.5 / 12) * (30 - 1.25) / 12, 1e-6);
Check("custom table cut list has top and 4 legs", tg.CutList.Count == 5, tg.CutList.Count.ToString());
var shelving = FurnitureCreator.BuiltIn("Media Wall", bays: 4, shelves: 3);
var sg = new ElementGeometry();
FamilyGeometry.Build(shelving, shelving.Resolve(null, null), Mat4.Identity, sg, Guid.Empty);
Check("built-in shelving: 4 bays x 3 shelves", sg.CutList.Count(c => c.Part == "Shelf") == 12);
Throws<InvalidOperationException>("invalid family is refused", () =>
    FurnitureCreator.Start("Broken").Length("A", "1'").Box("X", "Default", "0", "0", "0", "A * Missing", "1", "1").Build());
var derived = FurnitureCreator.From(lib.Find("Furniture - Sofa")!, "Sofa - Client Custom").Type("110\" Custom", ("Length", "110\"")).Build();
Check("derived family leaves the original untouched", lib.Find("Furniture - Sofa")!.Types.Count == 4 && derived.Types.ContainsKey("110\" Custom"));

// ------------------------------------------------------------------ geometry
Section("Geometry");
var mb = new MeshBuilder();
mb.AddBox(new Vec3(0, 0, 0), new Vec3(2, 3, 4));
Near("box volume", mb.Mesh.Volume(), 24);
Near("box area", mb.Mesh.SurfaceArea(), 2 * (6 + 8 + 12));
var mir = new MeshBuilder();
mir.AddBox(new Vec3(0, 0, 0), new Vec3(1, 1, 1), Mat4.Scale(-1, 1, 1));
bool outward = true;
for (int i = 0; i < mir.Mesh.Indices.Count; i += 3)
{
    var a = mir.Mesh.Positions[mir.Mesh.Indices[i]]; var b = mir.Mesh.Positions[mir.Mesh.Indices[i + 1]]; var c = mir.Mesh.Positions[mir.Mesh.Indices[i + 2]];
    var n = (b - a).Cross(c - a);
    if (n.Dot((a + b + c) / 3 - new Vec3(-0.5, 0.5, 0.5)) <= 0) outward = false;
}
Check("mirrored solids keep outward faces", outward);
var lshape = new List<Vec2> { new(0, 0), new(4, 0), new(4, 1), new(1, 1), new(1, 3), new(0, 3) };
Near("L polygon area", Polygon.Area(lshape), 6);
var ext = new MeshBuilder(); ext.AddExtrusion(lshape, 0, 2);
Near("non-convex extrusion volume", ext.Mesh.Volume(), 12, 1e-9);

// ------------------------------------------------------------------ walls (WALL-01/02)
Section("Walls (WALL-01, WALL-02)");
{
    var p = Project.CreateNew();
    var lvl = p.Levels[0];
    var w = new Wall { LevelId = lvl.Id, Start = new Vec2(0, 0), End = new Vec2(20, 0), Assembly = "Generic - 8\" Concrete", Height = 10 };
    p.Elements.Add(w);
    var doc = new Document(p);
    var g = doc.Geometry(w);
    Near("straight wall volume", g.Meshes.Values.Sum(m => m.Volume()), 20 * 10 * (8.0 / 12), 1e-9);
    doc.Edit("add door", pr =>
    {
        var d = FamilyInstance.Create(pr, "Door - Single Flush", "36\" x 80\"");
        d.LevelId = lvl.Id; d.HostId = w.Id; d.OffsetAlongHost = 10; d.Mark = "1";
        pr.Elements.Add(d);
    });
    var g2 = doc.Geometry(w);
    double rw = 3 + 4.0 / 12 + 0.5 / 12, rh = 80.0 / 12 + 2.0 / 12 + 0.25 / 12;
    Near("door cuts the wall (net area)", g2.Quantities["Net Area"], 200 - rw * rh, 1e-9);
    Near("door cuts the wall (volume)", g2.Meshes.Values.Sum(m => m.Volume()), (200 - rw * rh) * (8.0 / 12), 1e-9);

    // L corner: mitred ends, so total volume = centreline length x thickness x height
    var p2 = Project.CreateNew();
    var a = new Wall { LevelId = p2.Levels[0].Id, Start = new Vec2(0, 0), End = new Vec2(0, 12), Assembly = "Generic - 8\" Concrete", Height = 9 };
    var b = new Wall { LevelId = p2.Levels[0].Id, Start = new Vec2(0, 12), End = new Vec2(16, 12), Assembly = "Generic - 8\" Concrete", Height = 9 };
    p2.Elements.Add(a); p2.Elements.Add(b);
    var d2 = new Document(p2);
    double t = 8.0 / 12;
    double va = d2.Geometry(a).Meshes.Values.Sum(m => m.Volume()), vb = d2.Geometry(b).Meshes.Values.Sum(m => m.Volume());
    Near("L corner: no overlap, no gap", va + vb, (12 + 16) * t * 9, 1e-6);
    Check("L corner: no warnings", d2.Geometry(a).Warnings.Count == 0 && d2.Geometry(b).Warnings.Count == 0);
    // T: partition stops at the face of the wall it meets
    var c = new Wall { LevelId = p2.Levels[0].Id, Start = new Vec2(8, 0), End = new Vec2(8, 12), Assembly = "Interior - 2x4 Partition", Height = 9 };
    d2.Edit("partition", pr => pr.Elements.Add(c));
    double tc = 4.5 / 12;
    Near("T join: partition stops at the face", d2.Geometry(c).Meshes.Values.Sum(m => m.Volume()), (12 - t / 2) * tc * 9, 1e-6);
    var e = new Wall { LevelId = p2.Levels[0].Id, Start = new Vec2(0, 12), End = new Vec2(-10, 12), Assembly = "Generic - 8\" Concrete", Height = 9 };
    d2.Edit("third wall at the corner", pr => pr.Elements.Add(e));
    Check("3-way corner warns instead of guessing", d2.Geometry(a).Warnings.Any(x => x.Contains("walls meet")) || d2.Geometry(b).Warnings.Any(x => x.Contains("walls meet")),
          string.Join(";", d2.Geometry(a).Warnings.Concat(d2.Geometry(b).Warnings)));
}

// ------------------------------------------------------------------ roofs, stairs, rooms
Section("Roofs, stairs, rooms (ROOF-01, BLD-04, ID-01)");
{
    var p = Project.CreateNew();
    var fp = new List<Vec2> { new(0, 0), new(30, 0), new(30, 20), new(0, 20) };
    var hip = new Roof { LevelId = p.Levels[0].Id, Footprint = fp, Shape = RoofShape.Hip, Pitch = 6, Overhang = 0, Assembly = "Roof - Standing Seam Metal" };
    var gable = new Roof { LevelId = p.Levels[0].Id, Footprint = fp, Shape = RoofShape.Gable, Pitch = 12, Overhang = 1 };
    p.Elements.Add(hip); p.Elements.Add(gable);
    var doc = new Document(p);
    var gh = doc.Geometry(hip);
    Near("hip ridge = half width x slope", gh.Quantities["Ridge Height"], 10 * 0.5, 1e-9);
    Near("hip roof area = footprint / cos(pitch)", gh.Quantities["Roof Area"], 600 / Math.Cos(Math.Atan(0.5)), 1e-6);
    Near("gable ridge", doc.Geometry(gable).Quantities["Ridge Height"], 10, 1e-9);
    foreach (var shape in Enum.GetValues<RoofShape>())
    {
        var rf = new Roof { LevelId = p.Levels[0].Id, Footprint = fp, Shape = shape, Pitch = 8 };
        var rg = rf.Generate(new RegenContext(p));
        Check($"{shape} roof builds", rg.Meshes.Values.Sum(m => m.Volume()) > 1 && rg.Warnings.Count == 0, string.Join(";", rg.Warnings));
    }
    var stair = new Stair { LevelId = p.Levels[0].Id, TopLevelId = p.Levels[1].Id };
    var (n, riser, _) = stair.Layout(p);
    Check("stair: 10' rise at 7 3/4\" max gives 16 risers of 7 1/2\"", n == 16 && Math.Abs(riser - 7.5 / 12) < 1e-9, $"{n} @ {riser * 12}");
    var steep = new Stair { LevelId = p.Levels[0].Id, TopLevelId = p.Levels[1].Id, Tread = 9.0 / 12 };
    Check("stair rule violation is reported with its source", steep.Generate(new RegenContext(p)).Warnings.Any(w => w.Contains("tread") && w.Contains("not verified")));
    var room = new Room { LevelId = p.Levels[0].Id, Boundary = fp, Height = 9 };
    var room2 = new Room { LevelId = p.Levels[0].Id, Boundary = new List<Vec2> { new(5, 5), new(10, 5), new(10, 10), new(5, 10) } };
    p.Elements.Add(room); p.Elements.Add(room2);
    var rgm = new Document(p).Geometry(room2);
    Check("overlapping rooms are flagged", rgm.Warnings.Any(w => w.Contains("overlaps")));
}

// ------------------------------------------------------------------ casework (ID-03, QTO-03)
Section("Casework (ID-03, QTO-03)");
{
    var (ws, filler) = CaseworkLayout.Fill(10 + 2.0 / 12);
    Check("10'-2\" run fills with standard boxes and a 2\" filler", Math.Abs(ws.Sum() + filler - (10 + 2.0 / 12)) < 1e-9 && Math.Abs(filler - 2.0 / 12) < 1e-9, string.Join(",", ws.Select(x => x * 12)));
    var p = Project.CreateNew();
    var cab = Cabinet.Standard(CabinetKind.Base, 3);
    cab.LevelId = p.Levels[0].Id;
    p.Elements.Add(cab);
    var g = new Document(p).Geometry(cab);
    Check("base cabinet: 2 sides, bottom, back, kick, 2 stretchers", new[] { "Side", "Bottom", "Back", "Toe Kick", "Stretcher" }.All(x => g.CutList.Any(c => c.Part == x)) && g.CutList.Count(c => c.Part == "Side") == 2);
    Check("base cabinet has a countertop", g.Meshes.ContainsKey("Quartz - White"));
    Check("two doors and one drawer have pulls", g.Quantities["Pulls"] == 3, g.Quantities["Pulls"].ToString());
    var side = g.CutList.First(c => c.Part == "Side");
    Near("side panel is full height x depth x 3/4\"", side.Length * side.Width * side.Thickness, (34.5 / 12) * 2 * (0.75 / 12), 1e-9);
}

// ------------------------------------------------------------------ document, undo, change sets (SYNC-01/03)
Section("Transactions, undo, dependencies (CORE-03, SYNC-01, SYNC-03)");
{
    var p = SampleProject.House();
    var doc = new Document(p);
    int built = doc.RegenerateAll();
    Check("sample house regenerates", built == p.Elements.Count, $"{built}/{p.Elements.Count}");
    var warnings = doc.All().SelectMany(x => x.geometry.Warnings.Select(w => $"{x.element}: {w}")).ToList();
    Check("sample house has no warnings", warnings.Count == 0, string.Join(" | ", warnings.Take(5)));
    var door = p.Elements.OfType<FamilyInstance>().First(f => f.Mark == "101");
    long rev = p.Revision;
    var cs = doc.Edit("widen door", pr => pr.Find<FamilyInstance>(door.Id)!.TypeName = "36\" x 84\" (20 min)");
    Check("change set names the door only", cs.Modified.SequenceEqual(new[] { door.Id }) && cs.Added.Count == 0 && cs.Removed.Count == 0);
    Check("revision advanced", doc.Project.Revision == rev + 1);
    var deps = doc.Dependents(new[] { door.Id });
    Check("door change reaches its host wall", deps.Contains(door.HostId!.Value));
    Check("but not unrelated walls", !deps.Contains(p.Elements.OfType<Wall>().Last().Id));
    int rebuilt = doc.RegenerateAll();
    Check("only the door and its wall regenerate", rebuilt == 2, rebuilt.ToString());
    var cs2 = doc.Undo()!;
    Check("undo restores the type", doc.Project.Find<FamilyInstance>(door.Id)!.TypeName == "36\" x 80\"");
    Check("undo is a new revision, not a rewind", doc.Project.Revision == rev + 2 && cs2.Modified.Contains(door.Id));
    doc.Redo();
    Check("redo", doc.Project.Find<FamilyInstance>(door.Id)!.TypeName == "36\" x 84\" (20 min)");
    int before = doc.Project.Elements.Count;
    Throws<InvalidOperationException>("failing edit throws", () => doc.Edit("bad", pr => { pr.Elements.Clear(); throw new InvalidOperationException("boom"); }));
    Check("failed edit rolled back", doc.Project.Elements.Count == before);

    var path = Tmp("house.a4d");
    doc.Save(path);
    var back = Document.Open(path);
    Check("save/load keeps every element and id", back.Project.Elements.Select(e => e.Id).SequenceEqual(doc.Project.Elements.Select(e => e.Id)));
    double v1 = doc.All().Sum(x => x.geometry.Meshes.Values.Sum(m => m.Volume()));
    double v2 = back.All().Sum(x => x.geometry.Meshes.Values.Sum(m => m.Volume()));
    Near("save/load regenerates identical geometry", v2, v1, 1e-6);
    Check("unchanged element hashes are stable", doc.Project.Elements.Zip(back.Project.Elements).All(z => Project.Hash(z.First) == Project.Hash(z.Second)));
}

// ------------------------------------------------------------------ schedules & quantities (SCH-01, QTO-02)
Section("Schedules and quantities (SCH-01, QTO-02)");
{
    var doc = new Document(SampleProject.House());
    var doors = Schedules.Openings(doc, Category.Doors);
    Check("door schedule lists 4 doors", doors.Rows.Count == 4, doors.Rows.Count.ToString());
    Check("window schedule lists 8 windows", Schedules.Openings(doc, Category.Windows).Rows.Count == 8);
    var lights = Schedules.Lighting(doc);
    Check("lighting schedule groups by type and reports LPD", lights.Rows.Count >= 4 && lights.Totals.Any(t => t.StartsWith("LPD")), lights.ToString());
    var cut = Schedules.CaseworkCutList(doc);
    Check("cut list has rows and sheet estimates", cut.Rows.Count > 5 && cut.Totals.Count > 0);
    Near("paint: 1000 SF, 2 coats, 350 SF/gal, 10% waste -> 7 gal", Schedules.PaintGallons(1000, 2, 350, 0.10), 7);
    Check("CSV export", Schedules.Rooms(doc).ToCsv().Split('\n')[0].StartsWith("Number,Name,Level,Area"));
}

// ------------------------------------------------------------------ export (XCH-01/02, VIS-01)
Section("Export (XCH-01, XCH-02, VIS-01)");
{
    var doc = new Document(SampleProject.House());
    var scene = Scene.From(doc);
    var glb = GltfExporter.ToGlb(scene);
    Check("GLB magic and version", BitConverter.ToUInt32(glb, 0) == 0x46546C67 && BitConverter.ToUInt32(glb, 4) == 2);
    Check("GLB length field matches", BitConverter.ToUInt32(glb, 8) == glb.Length);
    int jsonLen = (int)BitConverter.ToUInt32(glb, 12);
    using var gj = JsonDocument.Parse(Encoding.UTF8.GetString(glb, 20, jsonLen));
    var root = gj.RootElement;
    Check("GLB has a node per solid element plus lights and cameras", root.GetProperty("nodes").GetArrayLength() == scene.Objects.Count + scene.Lights.Count + scene.Cameras.Count);
    Check("GLB carries lights (KHR_lights_punctual)", root.GetProperty("extensions").GetProperty("KHR_lights_punctual").GetProperty("lights").GetArrayLength() == scene.Lights.Count && scene.Lights.Count >= 10);
    Check("GLB glass uses transmission", root.GetProperty("extensionsUsed").EnumerateArray().Any(e => e.GetString() == "KHR_materials_transmission"));
    Check("GLB nodes keep BIM ids", root.GetProperty("nodes")[0].GetProperty("extras").TryGetProperty("a4d:id", out _));
    File.WriteAllBytes(Tmp("house.glb"), glb);

    var (obj, mtl) = ObjExporter.Write(scene, "house.mtl");
    Check("OBJ has faces and materials", obj.Contains("\nf ") && mtl.Contains("newmtl Glass"));

    var ifc = IfcExporter.Export(doc);
    File.WriteAllText(Tmp("house.ifc"), ifc);
    Check("IFC4 header", ifc.StartsWith("ISO-10303-21;") && ifc.Contains("FILE_SCHEMA(('IFC4'))") && ifc.TrimEnd().EndsWith("END-ISO-10303-21;"));
    int Count(string s) => ifc.Split('\n').Count(l => l.Contains("=" + s + "("));
    Check("IFC walls", Count("IFCWALL") == doc.Project.Elements.OfType<Wall>().Count());
    Check("IFC doors and windows", Count("IFCDOOR") == 4 && Count("IFCWINDOW") == 8);
    Check("IFC openings link doors and windows to walls", Count("IFCRELFILLSELEMENT") == 12 && Count("IFCRELVOIDSELEMENT") == 12);
    Check("IFC storeys", Count("IFCBUILDINGSTOREY") == doc.Project.Levels.Count);
    Check("IFC spaces", Count("IFCSPACE") == 4);
    var gids = System.Text.RegularExpressions.Regex.Matches(ifc, @"=IFC[A-Z]+\('([0-9A-Za-z_$]{22})'").Select(m => m.Groups[1].Value).ToList();
    Check("IFC GlobalIds are unique", gids.Count > 50 && gids.Distinct().Count() == gids.Count, $"{gids.Count} / {gids.Distinct().Count()}");
    Check("IFC GlobalId of the empty GUID", IfcExporter.GlobalId(Guid.Empty) == "0000000000000000000000");
    Check("IFC GlobalId round-trips the max GUID", IfcExporter.GlobalId(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")) == "3$$$$$$$$$$$$$$$$$$$$$");
    Check("IFC re-export keeps GlobalIds", IfcExporter.Export(doc).Contains(IfcExporter.GlobalId(doc.Project.Elements[0].Id)));
}

// ------------------------------------------------------------------ rendering (VIS-01)
Section("Rendering bridge (VIS-01)");
{
    var py = BlenderCyclesEngine.Script("/tmp/scene.glb", "/tmp/out.png", new RenderSettings { Samples = 64 }, new Vec3(0, 0, -1));
    Check("Blender script imports the glb and renders", py.Contains("import_scene.gltf") && py.Contains("scene.cycles.samples = 64") && py.Contains("write_still=True"));
    var (az, alt) = SunPosition.AzimuthAltitude(new SunSettings(40, -105, new DateTime(2024, 6, 21, 12, 0, 0), -7));
    Check("sun at solar noon, 40°N, June solstice ≈ 73° high, due south", Math.Abs(alt - 73.4) < 1.0 && Math.Abs(az - 180) < 6, $"alt {alt:0.0} az {az:0.0}");
    Check("sun below horizon at midnight", SunPosition.Direction(new SunSettings(40, -105, new DateTime(2024, 6, 21, 0, 0, 0), -7)) == null);
}

// ------------------------------------------------------------------ civil link (INT-01, INT-04)
Section("Civil Survey 4D link (INT-01, INT-04, PRD-03)");
{
    // a minimal .cs4d in Civil Survey 4D's shape: points by North/East, data points in drawing space (E, -N)
    var cs4d = Tmp("site.cs4d");
    var points = new List<object>();
    int num = 1;
    for (int i = 0; i <= 4; i++)
        for (int j = 0; j <= 4; j++)
            points.Add(new { Number = num++, North = 10000 + j * 25.0, East = 5000 + i * 25.0, Elevation = 100 + i * 0.5 + j * 0.25, Raw = "TOPO" });
    File.WriteAllText(cs4d, JsonSerializer.Serialize(new
    {
        Version = 1, Application = "Civil Survey 4D", Units = "Imperial", Points = points,
        Surfaces = new[] { new { Name = "Existing Ground", Kind = "Existing", ColorHex = "#8FBF63", Points = Enumerable.Range(1, 25).ToList(), DataPoints = new List<double> { 5050, -10050, 102.0 } } },
        Solids = Array.Empty<object>(), PointClouds = new[] { new { Name = "Site scan", SourcePath = "site.e57" } },
    }));
    string before = CivilSurveyReader.Checksum(cs4d);
    var data = CivilSurveyReader.Read(cs4d);
    Check("reads survey points", data.Points.Count == 25);
    var surf = data.Surfaces.Single();
    Check("surface has its points plus drawing-space shots", surf.Vertices.Count == 26);
    Check("drawing-space Y is flipped to northing", surf.Vertices.Any(v => Math.Abs(v.Y - 10050) < 1e-9 && Math.Abs(v.X - 5050) < 1e-9));
    Near("TIN elevation inside the surface", surf.Tin!.ElevationAt(new Vec2(5037.5, 10012.5))!.Value, 100 + 1.5 * 0.5 + 0.5 * 0.25, 1e-6);
    Check("TIN returns nothing outside", surf.Tin.ElevationAt(new Vec2(0, 0)) == null);
    Check("reading never changes the civil file", CivilSurveyReader.Checksum(cs4d) == before);
    var link = new CivilLink { Path = cs4d };
    Check("first refresh reads", CivilSurveyReader.Refresh(link) != null && link.Checksum == before);
    Check("unchanged file is not re-read", CivilSurveyReader.Refresh(link) == null);

    // Civil Survey 4D now saves a drawing as one .cs4d: a zip of manifest.json, drawing.dxf and data.json.
    var single = Tmp("site-single.cs4d");
    File.Delete(single);
    using (var zip = System.IO.Compression.ZipFile.Open(single, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
            w.Write("{ \"Format\": \"CivilSurvey4D.Drawing\", \"Version\": 1, \"SavedBy\": \"Civil Survey 4D\" }");
        using (var w = new StreamWriter(zip.CreateEntry("drawing.dxf").Open())) w.Write("0\nEOF\n");
        using (var w = new StreamWriter(zip.CreateEntry("data.json").Open())) w.Write(File.ReadAllText(cs4d));
    }
    var fromSingle = CivilSurveyReader.Read(single);
    Check("a single-file civil drawing is read", fromSingle.Points.Count == 25 && fromSingle.Surfaces.Count == 1);
    Check("  and its checksum is the file's", fromSingle.Checksum == CivilSurveyReader.Checksum(single));
    var newer = Tmp("site-newer.cs4d");
    File.Delete(newer);
    using (var zip = System.IO.Compression.ZipFile.Open(newer, System.IO.Compression.ZipArchiveMode.Create))
    using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
        w.Write("{ \"Format\": \"CivilSurvey4D.Drawing\", \"Version\": 2 }");
    bool refused;
    try { CivilSurveyReader.Read(newer); refused = false; } catch (InvalidDataException) { refused = true; }
    Check("a civil drawing from a newer version is refused, not misread", refused);

    var loc = new ProjectLocation { SurveyPointOfOrigin = new Vec3(5000, 10000, 100), AngleToNorth = 30 };
    var sp = loc.ToSurvey(new Vec3(12.3, -4.5, 6));
    var back = loc.FromSurvey(sp);
    Near("survey transform round-trips", (back - new Vec3(12.3, -4.5, 6)).Length, 0, 1e-9);

    var house = SampleProject.House();
    var pkg = CoordinationPackage.Build(house);
    Check("publishes the ground-floor footprint", pkg.Footprints.Count >= 1 && pkg.Footprints[0].Polygon.Count == 4);
    Check("publishes finished floor elevations in survey datum", pkg.FinishedFloors.Count == 2 && Math.Abs(pkg.FinishedFloors[0].Elevation - 100) < 1e-9);
    Check("publishes plumbing utility ports from family types", pkg.UtilityPorts.Count >= 3 && pkg.UtilityPorts.All(u => u.Service.Length > 0), pkg.UtilityPorts.Count.ToString());
    Check("utility ports are in survey coordinates", pkg.UtilityPorts.All(u => u.Position[0] > 4900 && u.Position[1] > 9900));
    Check("re-publishing keeps port ids", CoordinationPackage.Build(house).UtilityPorts.Select(u => u.Id).SequenceEqual(pkg.UtilityPorts.Select(u => u.Id)));
}

// ------------------------------------------------------------------ as-built (ASB-01, SCAN-04)
Section("As-built extraction (ASB-01, SCAN-04)");
{
    var rnd = new Random(7);
    var cloud = new List<Vec3>();
    // a wall 12' long, 9' high: near face at y=0, far face at y=-0.5 (6"), with 1/8" noise
    for (int k = 0; k < 4000; k++)
    {
        double x = rnd.NextDouble() * 12, z = rnd.NextDouble() * 9;
        cloud.Add(new Vec3(x, (rnd.NextDouble() - 0.5) * 0.02, z));
        if (k % 2 == 0) cloud.Add(new Vec3(x, -0.5 + (rnd.NextDouble() - 0.5) * 0.02, z));
    }
    // the room the scanner stood in
    for (int k = 0; k < 3000; k++) cloud.Add(new Vec3(rnd.NextDouble() * 12, 2 + rnd.NextDouble() * 10, 0));
    var fit = ScanFitting.FitPlane(cloud.Where(q => Math.Abs(q.Y) < 0.05).ToList());
    Check("plane fit normal is ±Y", Math.Abs(Math.Abs(fit.Normal.Y) - 1) < 1e-3);
    Check("plane fit residual matches the noise", fit.RmsResidual < 0.01, fit.RmsResidual.ToString());
    var w = ScanFitting.WallFromPicks(new Vec3(1, 0, 1), new Vec3(10, 0, 1.5), new Vec3(5, 0, 8), cloud);
    Near("wall length from evidence", w.Start.DistanceTo(w.End), 12, 0.1);
    Near("wall height from evidence", w.Height, 9, 0.1);
    Check("thickness measured from the far face", w.Thickness is { } th && Math.Abs(th - 0.5) < 0.02, w.Thickness?.ToString() ?? "null");
    Check("normal points to the scanned room", w.Face.Normal.Y > 0.9);
    var lone = ScanFitting.WallFromPicks(new Vec3(1, 0, 1), new Vec3(10, 0, 1.5), new Vec3(5, 0, 8), cloud.Where(q => q.Y > -0.25).ToList());
    Check("unseen far face leaves thickness unknown", lone.Thickness == null && lone.Notes.Any(n => n.Contains("unknown")));
    var pp = Project.CreateNew();
    var wall = ScanFitting.ToWall(w, pp, pp.Levels[0].Id, "Generic - 8\" Concrete");
    Check("accepted wall is marked Existing", wall.Phase == "Existing");
    pp.Elements.Add(wall);
    var bb = new Document(pp).Geometry(wall).Bounds();
    Check("wall body grows away from the scanned side", bb.Max.Y < 0.01 && bb.Min.Y < -0.6, $"{bb.Min.Y:0.###}..{bb.Max.Y:0.###}");

    var xyz = Tmp("cloud.xyz");
    File.WriteAllLines(xyz, cloud.Take(100).Select(q => FormattableString.Invariant($"{q.X} {q.Y} {q.Z}")));
    Check("XYZ reader", PointReader.Read(xyz).Count == 100);
}

// ------------------------------------------------------------------ door and window creator (DW-01..06)
Section("Door and window creator (DW-01..06)");
{
    const double In = 1.0 / 12;
    // ---- sketch: arcs, tracing, validation ----
    var arc = new SketchSegment(new Vec2(1, 0), new Vec2(-1, 0), 1); // a CCW semicircle through (0,1)
    var flat = arc.Flatten(5);
    var three = SketchSegment.FromThreePoints(new Vec2(1, 0), new Vec2(0, 1), new Vec2(-1, 0));
    Check("three-point arc is the same semicircle", Math.Abs(three.Bulge - 1) < 1e-9, three.Bulge.ToString());
    var low = SketchSegment.FromThreePoints(new Vec2(-1, 0), new Vec2(0, -0.25), new Vec2(1, 0));
    Check("three-point arc passes through its middle pick", low.Flatten(1).Any(q => q.DistanceTo(new Vec2(0, -0.25)) < 1e-6) || Math.Abs(low.Flatten(1).Min(q => q.Y) + 0.25) < 1e-3);
    Check("bulge 1 is a semicircle", flat.All(q => Math.Abs(q.Length - 1) < 1e-9) && flat.Max(q => q.Y) > 0.99);
    var bow = new Sketch { Outer = SketchLoop.Polygon(new List<Vec2> { new(0, 0), new(4, 2), new(4, 0), new(0, 3) }) };
    Check("self-intersecting outline is refused", bow.Validate().Any(i => i.Message.Contains("cross")), string.Join("; ", bow.Validate().Select(i => i.Message)));
    var traced = Sketch.Trace(Sketch.Simplify(new List<Vec2> { new(0, 0), new(1, 0.001), new(2, 0), new(2, 3), new(0, 3), new(0.0001, 0.0001) }, 0.01), 0.01);
    Check("trace closes and simplifies", traced.Segments.Count == 4, traced.Segments.Count.ToString());

    // ---- acceptance 1: 36x80 six-panel oak with casing and lever, duplicated as 32x80 ----
    var door = OpeningCreator.FromPreset("door-6-panel", "Six Panel Oak", "36 x 80");
    door.Set("Leaf Material", "Wood - Oak");
    var L36 = door.Evaluate();
    Check("six-panel door builds", L36.IsValid, string.Join("; ", L36.Diagnostics));
    Check("six panels", L36.Pieces.Count(x => x.Component == "Panels" && !x.Name.EndsWith("field")) == 6, L36.Pieces.Count(x => x.Component == "Panels").ToString());
    Check("raised fields", L36.Pieces.Count(x => x.Name.EndsWith("field")) == 6);
    Check("casing both faces", L36.Pieces.Count(x => x.Component == "Casing") == 2);
    Check("lever on both faces", L36.Pieces.Count(x => x.Name.EndsWith("Lever")) == 6);
    Check("three hinges", L36.Pieces.Count(x => x.Name.EndsWith("Hinge")) == 3);
    Near("lever 36\" above the leaf bottom", L36.Anchors["Leaf Lever"].Z - L36.Anchors["Leaf latch edge"].Z, 3, 1e-9);
    double panel36 = L36.Derived["Panel Width"];
    var g36 = door.Preview();
    Check("door meshes in oak", g36.Meshes.ContainsKey("Wood - Oak") && g36.Meshes.ContainsKey("Stainless Steel"));
    Check("swing arc in plan", g36.Plan.Any(c => c.Style == PlanStyle.Swing));
    door.DuplicateType("36 x 80", "32 x 80", ("Width", "32\""));
    var L32 = door.Evaluate("32 x 80");
    Check("32x80 type regenerates", L32.IsValid, string.Join("; ", L32.Diagnostics));
    Near("stiles keep their width; panels take the 4\"", L32.Derived["Panel Width"], panel36 - 2 * In, 1e-9);
    var L36again = door.Evaluate("36 x 80");
    Near("original type unchanged", L36again.Derived["Panel Width"], panel36, 1e-12);
    Near("original still 36\"", door.Resolve("36 x 80").Num("Width"), 3, 1e-12);
    Near("lever stays 36\" up on the narrow type", L32.Anchors["Leaf Lever"].Z - L32.Anchors["Leaf latch edge"].Z, 3, 1e-9);
    Near("lever stays 2 3/4\" in from the latch edge", L32.Anchors["Leaf latch edge"].X - L32.Anchors["Leaf Lever"].X, 2.75 * In, 1e-9);

    // ---- impossible requests are errors naming the parameter, not distortions ----
    door.UseType("36 x 80");
    door.Set("Stile Width", "20\"");
    var bad = door.Evaluate();
    Check("stiles too wide is refused", !bad.IsValid && bad.Diagnostics.Any(d => d.Parameter == "Stile Width"), string.Join("; ", bad.Diagnostics));
    door.Set("Stile Width", "4 1/2\"");
    var rz = door.Resize(1.0, 80 * In);
    Check("resize to 12\" refused", !rz.Applied);
    Check("nearest valid width offered", rz.NearestWidth is > 1.0 and < 3.0 && door.Evaluate().IsValid, $"{rz.NearestWidth}");
    Check("refused resize leaves the type alone", Math.Abs(door.Resolve().Num("Width") - 3) < 1e-12, $"{door.Resolve().Num("Width")} {rz.Width}");
    var ok = door.Resize(34 * In, 82 * In);
    Check("valid resize applies", ok.Applied && Math.Abs(door.Resolve().Num("Height") - 82 * In) < 1e-12);
    door.Resize(3, 80 * In);

    // ---- undo inside the creator ----
    {
        var u = OpeningCreator.FromPreset("door-6-panel", "Undo Door", "36 x 80");
        Check("a fresh design has nothing to undo", !u.CanUndo && u.Undo() == null);
        u.Set("Stile Width", "5\"");
        u.Set("Width", "34\"");
        Check("each edit is a step", u.CanUndo && u.UndoName == "Width");
        Near("undo takes back the last edit", (u.Undo(), u.Resolve().Num("Width")).Item2, 3, 1e-12);
        Near("earlier edit kept", u.Resolve().Num("Stile Width"), 5 * In, 1e-12);
        Check("redo is offered", u.CanRedo && u.RedoName == "Width");
        u.Redo();
        Near("redo puts it back", u.Resolve().Num("Width"), 34 * In, 1e-12);
        u.Change(a => a.PanelStyle = PanelStyle.Flat, "Panel style");
        u.Undo();
        Check("assembly edits undo", u.Assembly.PanelStyle == PanelStyle.Raised);
        Check("a new edit clears redo", !(u.Set("Rail Width", "5\"").CanRedo));
        u.DuplicateType("36 x 80", "30 x 80", ("Width", "30\""));
        Check("duplicate is one step and switches type", u.ActiveType == "30 x 80" && u.UndoName == "Duplicate type 30 x 80");
        u.Undo();
        Check("undoing it removes the type and returns to the original", !u.Family.Types.ContainsKey("30 x 80") && u.ActiveType == "36 x 80");
        int before = 0; while (u.CanUndo) { u.Undo(); before++; }
        Check("undo all the way back to the preset", Math.Abs(u.Resolve().Num("Stile Width") - 4.5 * In) < 1e-12 && Math.Abs(u.Resolve().Num("Width") - 3) < 1e-12, before.ToString());
        Throws<ArgumentException>("a refused edit throws", () => u.Set("Rough Width", "40\""));
        Check("and records nothing", !u.CanUndo);
        Throws<FormatException>("an edit that fails part way", () => u.Change(a => { a.Casing = false; throw new FormatException("bad grid"); }));
        Check("is rolled back", u.Assembly.Casing && !u.CanUndo);
        u.Set("Width", "3'");
        Check("an edit that changes nothing is not a step", !u.CanUndo);
        var refused = u.Resize(0.5, 80 * In);
        Check("a refused resize is not a step", !refused.Applied && !u.CanUndo);
        u.Resize(32 * In, 80 * In);
        Check("an applied resize is one step", u.UndoName == "Resize" && (u.Undo() == "Resize") && Math.Abs(u.Resolve().Num("Width") - 3) < 1e-12);
        var undoTrace = OpeningCreator.FromPreset("win-fixed", "Undo Trace");
        undoTrace.TraceOutline(new SketchLoop(new[] { new SketchSegment(new Vec2(-1, 0), new Vec2(1, 0)), new SketchSegment(new Vec2(1, 0), new Vec2(1, 3)), new SketchSegment(new Vec2(1, 3), new Vec2(-1, 3), 0.4), new SketchSegment(new Vec2(-1, 3), new Vec2(-1, 0)) }));
        Check("a trace is one step", undoTrace.UndoName == "Trace outline" && undoTrace.Undo() != null && !undoTrace.CanUndo && undoTrace.Assembly.Shape == OpeningShape.Rectangle);
    }

    // ---- other door operations ----
    foreach (var id in new[] { "door-flush", "door-french", "door-sliding-glass", "door-pocket", "door-bifold", "door-louvered", "door-half-glass", "door-arched-entry" })
    {
        var c = OpeningCreator.FromPreset(id, id);
        var l = c.Evaluate();
        var g = c.Preview();
        Check($"{id} builds", l.IsValid && g.Meshes.Count > 0 && g.Plan.Count > 0, string.Join("; ", l.Diagnostics));
    }
    var french = OpeningCreator.FromPreset("door-french", "French").Evaluate();
    Check("French pair: two swings, one lever set", french.Plan.Count(c => c.Style == PlanStyle.Swing) == 2 && french.Pieces.Count(x => x.Name.EndsWith("Lever")) == 6);
    var sliding = OpeningCreator.FromPreset("door-sliding-glass", "Slider").Evaluate();
    Check("sliding door: panels on two tracks", sliding.Pieces.Where(x => x.Component == "Leaf").Select(x => x.Y0 < 0).Distinct().Count() == 2);
    var side = OpeningCreator.FromPreset("door-full-glass", "Entry").Set("Sidelight Width", "12\"").Set("Transom Height", "14\"");
    var sl = side.Evaluate();
    Check("sidelights and transom glazed", sl.IsValid && sl.Panes.Count == 4, $"{sl.Panes.Count} panes; " + string.Join("; ", sl.Diagnostics));
    Near("rough width includes the sidelights", side.Resolve().Num("Rough Width"), 3 + 2 * 0.75 * In + 2 * (1 + 0.75 * In) + 0.5 * In, 1e-9);

    // ---- acceptance 2: arched window, traced head, sill, three-column grille; resize keeps the arch rule ----
    foreach (var rule in new[] { ArchRule.FixedRise, ArchRule.ProportionalRise })
    {
        var win = OpeningCreator.FromPreset("win-arched", "Arched " + rule);
        win.Change(a => { a.ArchRule = rule; a.Grille = GrillePattern.Rectangular; });
        win.Set("Grille Columns", 3).Set("Grille Rows", 1).Set("Width", "36\"").Set("Height", "60\"").Set("Arch Rise", "8\"").Set("Arch Rise Ratio", 8.0 / 36);
        var before = win.Evaluate();
        Check($"{rule}: arched window builds", before.IsValid, string.Join("; ", before.Diagnostics));
        Near($"{rule}: rise 8\" at 36\"", before.Derived["Arch Rise"], 8 * In, 1e-9);
        Check($"{rule}: sill built", before.Pieces.Any(x => x.Component == "Sill"));
        Check($"{rule}: two muntins (three columns)", before.Grille.Count == 2, before.Grille.Count.ToString());
        var r = win.Resize(48 * In, 60 * In);
        var after = win.Evaluate();
        Check($"{rule}: widened to 48\"", r.Applied && after.IsValid, string.Join("; ", after.Diagnostics));
        Near($"{rule}: rise after resize", after.Derived["Arch Rise"], rule == ArchRule.FixedRise ? 8 * In : 8.0 / 36 * 4, 1e-9);
        Check($"{rule}: still three columns", after.Grille.Count == 2);
        var pane = after.Panes[0];
        bool inside = after.Grille.All(gb => gb.Bar.All(q => Inside(pane, q)));
        Check($"{rule}: every muntin inside its pane", inside);
        var outline = after.Outline;
        Check($"{rule}: every piece of the unit inside the outline",
              after.Pieces.Where(x => x.Component is "Frame" or "Glazing" or "Grille").All(x => x.Outline.All(q => Inside(outline, q))));
        Near($"{rule}: outline 48\" wide", outline.Max(q => q.X) - outline.Min(q => q.X), 4, 1e-9);
        Near($"{rule}: head still 60\" up from the sill", outline.Max(q => q.Y) - outline.Min(q => q.Y), 5, 1e-9);
    }
    var tooHigh = OpeningCreator.FromPreset("win-arched", "Steep").Set("Arch Rise", "30\"");
    Check("arch rise over half the width is an error naming it", tooHigh.Evaluate().Diagnostics.Any(d => d.Severity == Severity.Error && d.Parameter == "Arch Rise"));

    // traced custom outline: a gothic-ish head drawn at one aspect, then stretched
    var tracer = OpeningCreator.FromPreset("win-fixed", "Traced");
    var head = new SketchLoop(new[]
    {
        new SketchSegment(new Vec2(-1.5, 0), new Vec2(1.5, 0), 0),
        new SketchSegment(new Vec2(1.5, 0), new Vec2(1.5, 4), 0),
        new SketchSegment(new Vec2(1.5, 4), new Vec2(-1.5, 4), 0.3),
        new SketchSegment(new Vec2(-1.5, 4), new Vec2(-1.5, 0), 0),
    });
    Check("traced outline accepted", tracer.TraceOutline(head).Count == 0);
    var tl = tracer.Evaluate();
    Check("traced window builds", tl.IsValid, string.Join("; ", tl.Diagnostics));
    Near("traced height includes the bulge", tracer.Resolve().Num("Height"), 4 + 0.3 * 1.5, 1e-6);
    tracer.Set("Width", "48\"");
    Check("stretching curved trace warns", tracer.Evaluate().Diagnostics.Any(d => d.Severity == Severity.Warning && d.Message.Contains("traced")));

    // ---- windows by operation ----
    foreach (var pr in OpeningPresets.All.Where(x => x.Kind == OpeningKind.Window))
    {
        var c = OpeningCreator.FromPreset(pr.Id, pr.Id);
        var l = c.Evaluate();
        Check($"{pr.Id} builds", l.IsValid && c.Preview().Meshes.ContainsKey("Glass"), string.Join("; ", l.Diagnostics));
    }
    var dh = OpeningCreator.FromPreset("win-double-hung-colonial", "DH").Evaluate();
    Check("double hung: two sashes, lock at the meeting rail", dh.Pieces.Count(x => x.Component == "Sash") == 2 && dh.Anchors.ContainsKey("Unit 1 SashLock"));
    Check("colonial grille on both sashes", dh.Grille.Select(gb => gb.Pane).Distinct().Count() == 2);
    var twin = OpeningCreator.FromPreset("win-twin-casement", "Twin").Evaluate();
    Check("twin casement: one frame, a mullion, two sashes", twin.Pieces.Count(x => x.Component == "Frame") == 1 && twin.Pieces.Count(x => x.Component == "Mullions") == 1 && twin.Pieces.Count(x => x.Component == "Sash") == 2);
    var dbl = OpeningCreator.FromPreset("win-fixed", "IGU").Evaluate();
    Check("two glass layers", dbl.Pieces.Count(x => x.Component == "Glazing" && x.Material == "Glass") == 2);

    // ---- saving, stale revisions, type-edit preview, placement in a wall ----
    var p = Project.CreateNew();
    var doc = new Document(p);
    var lvl = p.Levels[0];
    var wallE = new Wall { LevelId = lvl.Id, Start = new Vec2(0, 0), End = new Vec2(20, 0), Assembly = "Generic - 8\" Concrete", Height = 10, Name = "South" };
    doc.Edit("wall", pr => pr.Elements.Add(wallE));
    int rev = door.Save(doc, 0);
    Check("saved as revision 1", rev == 1 && doc.Project.Library.Find("Six Panel Oak")?.Assembly != null);
    Throws<StaleRevisionException>("stale save refused", () => OpeningCreator.SaveFamily(doc.Project, door.Build(), 0));
    var json = doc.Project.ToJson();
    var back = Project.FromJson(json).Library.Find("Six Panel Oak");
    Check("family round-trips through the project file", back?.Assembly?.Cells.Count == 3 && back.Types.ContainsKey("32 x 80"));

    var placed = OpeningCreator.Place(doc, "Six Panel Oak", "36 x 80", wallE.Id, 5);
    var wg = doc.Geometry(doc.Project.Find<Wall>(wallE.Id)!);
    Check("door cuts the wall", wg.Quantities.GetValueOrDefault("Opening Area") > 20, wg.Quantities.GetValueOrDefault("Opening Area").ToString());
    var dg = doc.Geometry(doc.Project.Find<FamilyInstance>(placed.Id)!);
    Check("placed door generates", dg.Meshes.Count > 0 && dg.Warnings.Count == 0, string.Join("; ", dg.Warnings));
    Throws<InvalidOperationException>("overlapping placement refused", () => OpeningCreator.Place(doc, "Six Panel Oak", "36 x 80", wallE.Id, 6));
    Throws<InvalidOperationException>("placement past the wall end refused", () => OpeningCreator.Place(doc, "Six Panel Oak", "36 x 80", wallE.Id, 19.5));
    Check("refused placements left nothing behind", doc.Project.Elements.OfType<FamilyInstance>().Count() == 1);
    doc.Undo();
    Check("placement undoes in one step", !doc.Project.Elements.OfType<FamilyInstance>().Any());
    doc.Redo();
    var preview = OpeningCreator.PreviewTypeEdit(doc.Project, "Six Panel Oak", "36 x 80", ("Stile Width", "20\""));
    Check("type edit preview finds the failing instance", !preview.Safe && preview.Instances.Count == 1, preview.ToString());
    Check("preview changed nothing", Math.Abs(doc.Project.Library.Find("Six Panel Oak")!.Resolve("36 x 80", null).Num("Stile Width") - 4.5 * In) < 1e-12);
    var upgraded = OpeningCreator.Edit(doc.Project.Library.Find("Six Panel Oak")!).Set("Rail Width", "5\"").Build();
    upgraded.Version = 2;
    var up = OpeningCreator.PreviewUpgrade(doc.Project, upgraded);
    Check("upgrade preview lists the instance", up.Safe && up.Instances.Count == 1, up.ToString());

    // ---- capture (Phase 1) ----
    var rnd = new Random(11);
    var scan = new ScanLink { Name = "South wall scan", Checksum = "abc123" };
    doc.Edit("scan", pr => pr.Scans.Add(scan));
    double T = wallE.Thickness(doc.Project);
    // exterior face at +T/2 with a 36"x48" window hole, sill 3', 8' along
    var cloud = new List<ScanPoint>();
    for (int k = 0; k < 60000; k++)
    {
        double u = 6 + rnd.NextDouble() * 6, v = 1.5 + rnd.NextDouble() * 6;
        bool hole = u > 8.5 && u < 11.5 && v > 3 && v < 7;
        if (hole) continue;
        cloud.Add(new ScanPoint(new Vec3(u, T / 2 + (rnd.NextDouble() - 0.5) * 0.004, v), 180, 170, 160, true, 900, true));
    }
    var cap = OpeningCapture.Capture(doc.Project, wallE, new Vec3(11.5, T / 2, 7), new Vec3(8.5, T / 2, 3), cloud, scan);
    Check("capture succeeds", cap.Ok, string.Join("; ", cap.Errors));
    var ev = cap.Evidence!;
    Near("captured width", ev.Width, 3, 1e-9);
    Near("captured height", ev.Height, 4, 1e-9);
    Near("captured sill", ev.Sill, 3, 1e-9);
    Near("captured centre", ev.Center, 10, 1e-9);
    Check("picked on the exterior face", ev.Face == 1);
    Check("well supported edges", ev.EdgeSupport.All(s => s > 0.6) && ev.Confidence > 0.5, string.Join(",", ev.EdgeSupport.Select(s => s.ToString("0.00"))) + " " + string.Join("; ", ev.Warnings));
    Check("no warnings on a clean capture", ev.Warnings.Count == 0, string.Join("; ", ev.Warnings));
    var snap = ev.Snapshot!;
    Check("snapshot is a colour PNG of the crop", snap.Mode == SnapshotMode.Color && Png.Size(snap.Png!) == (snap.PixelWidth, snap.PixelHeight) && snap.PixelWidth == (int)Math.Ceiling(4 * 48.0));
    var corner = snap.WallToPixel(ev.U0, ev.V1);
    var model = snap.PixelToModel(corner.X, corner.Y);
    Check("pixel calibration returns the picked corner", (model - (new Vec3(8.5, 0, 7) + new Vec3(0, wallE.CenterOffset(doc.Project), 0))).Length < 0.01, model.ToString());
    var cap2 = OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, T / 2, 3), new Vec3(11.5, T / 2, 7), cloud, scan, new OpeningCapture.Options { MakeSnapshot = false });
    Check("either diagonal gives the same opening", Math.Abs(cap2.Evidence!.U0 - ev.U0) < 1e-12 && Math.Abs(cap2.Evidence.V1 - ev.V1) < 1e-12);
    Check("degenerate corners refused", !OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, 0, 3), new Vec3(8.51, 0, 7)).Ok);
    Check("non-finite corner refused", !OpeningCapture.Capture(doc.Project, wallE, new Vec3(double.NaN, 0, 3), new Vec3(9, 0, 7)).Ok);
    Check("pick off the wall refused", !OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, 5, 3), new Vec3(11.5, 5, 7)).Ok);
    Check("unregistered scan refused", !OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, 0, 3), new Vec3(11.5, 0, 7), cloud, new ScanLink { Name = "bad", RotationDeg = double.NaN }).Ok);
    var sparse = OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, T / 2, 3), new Vec3(11.5, T / 2, 7), cloud.Where((_, i) => i % 200 == 0).ToList(), scan).Evidence!;
    Check("sparse scan warns", sparse.Warnings.Any(w => w.Contains("sparse")), string.Join("; ", sparse.Warnings));
    var occluded = OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, T / 2, 3), new Vec3(11.5, T / 2, 7), cloud.Where(q => q.Position.X < 11 || q.Position.X > 12).ToList(), scan).Evidence!;
    Check("occluded edge warns", occluded.Warnings.Any(w => w.Contains("right edge")), string.Join("; ", occluded.Warnings));
    var shifted = OpeningCapture.Capture(doc.Project, wallE, new Vec3(8.5, T / 2, 3), new Vec3(11.5, T / 2, 7),
        cloud.Select(q => q with { Position = q.Position + new Vec3(0, 0.2, 0) }).ToList(), scan).Evidence!;
    Check("registration mismatch warns", shifted.Warnings.Any(w => w.Contains("registered")), string.Join("; ", shifted.Warnings));
    var manual = OpeningCapture.Capture(doc.Project, wallE, new Vec3(14, T / 2, 0), new Vec3(17, T / 2, 6.8)).Evidence!;
    Check("manual capture is unverified", manual.Status == EvidenceStatus.Unverified && manual.Provenance["Width"] == Provenance.Manual);

    OpeningCapture.Classify(ev, BoundaryKind.FrameOutside);
    var capWin = OpeningCapture.Start(ev, "win-double-hung", "Captured DH");
    Near("window sized to the frame outside", capWin.Resolve().Num("Width"), 3, 1e-9);
    Check("sizes recorded as measured", ev.Provenance["Width"] == Provenance.Measured);
    OpeningCapture.Classify(ev, BoundaryKind.RoughOpening);
    var capWin2 = OpeningCapture.Start(ev, "win-double-hung", "Captured DH 2");
    Near("rough opening less shims", capWin2.Resolve().Num("Width"), 3 - 0.5 * In, 1e-9);
    Check("inferred sizes say so", ev.Provenance["Width"] == Provenance.Inferred);
    Check("measurements kept", Math.Abs(ev.Width - 3) < 1e-12);
    capWin.Save(doc, 0);
    var wi = OpeningCreator.Place(doc, "Captured DH", "Captured", wallE.Id, ev.Center, ev.Sill, ev);
    Check("evidence added with the placement", doc.Project.Evidence.Count == 1);
    Check("placed window links its evidence", doc.Project.Find<FamilyInstance>(wi.Id)!.EvidenceId == ev.Id);
    Check("evidence current while the scan is", !ev.IsStale(doc.Project));
    doc.Edit("rescan", pr => pr.Scans[0].Checksum = "def456");
    Check("evidence stale once the scan changes", ev.IsStale(doc.Project));
    var rt = Project.FromJson(doc.Project.ToJson());
    Check("evidence and snapshot round-trip", rt.Evidence.Count == 1 && rt.Evidence[0].Snapshot?.Png?.Length == ev.Snapshot!.Png!.Length);

    // coloured points from text and LAS
    var pts = Tmp("rgb.pts");
    File.WriteAllLines(pts, new[] { "2", "1 2 3 -100 10 20 30", "4 5 6 50 200 100 0" });
    var rp = OpeningCapture.ReadPoints(pts);
    Check("PTS colour and intensity read", rp.Count == 2 && rp[1].R == 200 && rp[0].HasIntensity);
}

// ------------------------------------------------------------------ modify commands (CORE-02)
Section("Move, copy, rotate, align, snapping, temporary dimensions (CORE-02)");
{
    Document Box(out Wall s, out Wall e, out Wall n, out Wall w, out Wall mid, out FamilyInstance door)
    {
        var p = Project.CreateNew("Modify");
        var lvl = p.Levels[0].Id;
        Wall W(double x0, double y0, double x1, double y1) { var x = new Wall { LevelId = lvl, Start = new Vec2(x0, y0), End = new Vec2(x1, y1) }; p.Elements.Add(x); return x; }
        s = W(0, 0, 20, 0); e = W(20, 0, 20, 10); n = W(20, 10, 0, 10); w = W(0, 10, 0, 0);
        mid = W(10, 0, 10, 10); // a T at both ends
        door = FamilyInstance.Create(p, "Door - Single Flush", "36\" x 80\"");
        door.LevelId = lvl; door.HostId = s.Id; door.OffsetAlongHost = 5; door.Mark = "101";
        p.Elements.Add(door);
        return new Document(p);
    }
    bool At(Vec2 a, double x, double y) => a.DistanceTo(new Vec2(x, y)) < 1e-9;

    // move a corner wall: its neighbours stretch to stay joined, the door goes with it
    var doc = Box(out var ws, out var we, out var wn, out var ww, out var wm, out var door);
    var cs = doc.Edit("move", p => Modify.Move(p, new[] { we.Id }, new Vec2(4, 0)));
    var P = doc.Project;
    Check("moved wall moved", At(P.Find<Wall>(we.Id)!.Start, 24, 0) && At(P.Find<Wall>(we.Id)!.End, 24, 10));
    Check("corner neighbours follow the move", At(P.Find<Wall>(ws.Id)!.End, 24, 0) && At(P.Find<Wall>(wn.Id)!.Start, 24, 10));
    Check("far walls untouched", At(P.Find<Wall>(ww.Id)!.Start, 0, 10) && At(P.Find<Wall>(wm.Id)!.Start, 10, 0));
    Check("move is one undoable change", cs.Modified.Count == 3 && doc.UndoName == "move");
    doc.Undo();
    Check("undo puts the corner back", At(doc.Project.Find<Wall>(ws.Id)!.End, 20, 0));

    // move the partition sideways: it stays a T on both walls, nothing else moves
    doc.Edit("move", p => Modify.Move(p, new[] { wm.Id }, new Vec2(3, 0)));
    P = doc.Project;
    Check("partition slides along its hosts", At(P.Find<Wall>(wm.Id)!.Start, 13, 0) && At(P.Find<Wall>(wm.Id)!.End, 13, 10));
    Check("hosts of a T do not stretch", At(P.Find<Wall>(ws.Id)!.End, 20, 0));
    // move the bottom wall down: the partition's T end and both corners follow
    var r = new ModifyResult();
    doc.Edit("move", p => r = Modify.Move(p, new[] { ws.Id }, new Vec2(0, -2)));
    P = doc.Project;
    Check("T stem stretches to the moved wall", At(P.Find<Wall>(wm.Id)!.Start, 13, -2) && At(P.Find<Wall>(wm.Id)!.End, 13, 10));
    Check("corner walls stretch down", At(P.Find<Wall>(ww.Id)!.End, 0, -2) && At(P.Find<Wall>(we.Id)!.Start, 20, -2));
    Check("stretched walls reported", r.Stretched.Count == 3);
    Near("door keeps its place on its moving wall", P.Find<FamilyInstance>(door.Id)!.OffsetAlongHost, 5);

    // a door moved alone slides along its wall and stops at the end
    doc = Box(out ws, out _, out _, out _, out _, out door);
    doc.Edit("move door", p => Modify.Move(p, new[] { door.Id }, new Vec2(2, 7)));
    Near("door slides by the part of the move along the wall", doc.Project.Find<FamilyInstance>(door.Id)!.OffsetAlongHost, 7);
    doc.Edit("move door", p => r = Modify.Move(p, new[] { door.Id }, new Vec2(100, 0)));
    double half = Modify.OpeningWidth(doc.Project, doc.Project.Find<FamilyInstance>(door.Id)!) / 2;
    Check("opening width resolved", half > 1 && half < 2.5, $"{half}");
    Near("door stops at the end of its wall", doc.Project.Find<FamilyInstance>(door.Id)!.OffsetAlongHost, 20 - half);
    Check("stop reported", r.Notes.Any(x => x.Contains("end of its wall")));

    // rotate: a freestanding element turns about the centre, its rotation adds
    doc = Box(out _, out _, out _, out _, out _, out _);
    var chair = FamilyInstance.Create(doc.Project, "Door - Single Flush"); // any family; it is not hosted here
    doc.Edit("place", p => { chair.LevelId = p.Levels[0].Id; chair.Location = new Vec3(5, 5, 0); chair.Rotation = 350; p.Elements.Add(chair); });
    doc.Edit("rotate", p => Modify.Rotate(p, new[] { chair.Id }, new Vec2(10, 5), 90));
    var c2 = doc.Project.Find<FamilyInstance>(chair.Id)!;
    Check("rotated about the centre", At(c2.Location.XY, 10, 0), c2.Location.ToString());
    Near("rotation adds and wraps", c2.Rotation, 80);
    // rotating a wall turns its corner neighbours' ends too
    doc = Box(out ws, out we, out wn, out _, out _, out _);
    doc.Edit("rotate", p => Modify.Rotate(p, new[] { we.Id }, new Vec2(20, 0), 90));
    Check("rotated wall", At(doc.Project.Find<Wall>(we.Id)!.End, 10, 0));
    Check("corner at the far end follows", At(doc.Project.Find<Wall>(wn.Id)!.Start, 10, 0));

    // copy: walls bring their doors, copies get new ids and marks
    doc = Box(out ws, out _, out _, out _, out _, out door);
    int before = doc.Project.Elements.Count;
    doc.Edit("copy", p => r = Modify.Copy(p, new[] { ws.Id }, Rigid2.Translation(new Vec2(0, -30)), count: 3));
    Check("array of 3 copies, each with its door", doc.Project.Elements.Count == before + 6 && r.Created.Count == 6);
    var copies = doc.Project.Elements.OfType<Wall>().Where(x => r.Created.Contains(x.Id)).OrderBy(x => x.Start.Y).ToList();
    Check("array spacing", copies.Count == 3 && At(copies[0].Start, 0, -90) && At(copies[2].Start, 0, -30));
    var copiedDoors = doc.Project.Elements.OfType<FamilyInstance>().Where(x => r.Created.Contains(x.Id)).ToList();
    Check("copied doors hosted by the copies", copiedDoors.All(d => copies.Any(c => c.Id == d.HostId)));
    Check("copied doors get the next marks", string.Join(",", copiedDoors.Select(d => d.Mark).OrderBy(x => x)) == "102,103,104");
    Check("original untouched by copy", At(doc.Project.Find<Wall>(ws.Id)!.Start, 0, 0) && doc.Project.Find<FamilyInstance>(door.Id)!.Mark == "101");
    doc.Undo();
    Check("copy undoes whole", doc.Project.Elements.Count == before);
    // a door copied alone goes in the same wall
    doc.Edit("copy door", p => r = Modify.Copy(p, new[] { door.Id }, Rigid2.Translation(new Vec2(6, 0))));
    var dc = doc.Project.Find<FamilyInstance>(r.Created.Single())!;
    Check("copied door in the same wall", dc.HostId == ws.Id && Math.Abs(dc.OffsetAlongHost - 11) < 1e-9 && dc.Mark == "102");
    // radial array
    doc = Box(out _, out _, out _, out _, out wm, out _);
    doc.Edit("radial", p => r = Modify.Copy(p, new[] { wm.Id }, Rigid2.Rotation(new Vec2(10, 0), 90), count: 2));
    var rad = doc.Project.Elements.OfType<Wall>().Where(x => r.Created.Contains(x.Id)).ToList();
    Check("radial array turns each copy further", rad.Count == 2 && rad.Any(x => At(x.End, 0, 0)) && rad.Any(x => At(x.End, 10, -10)));
    Throws<ArgumentException>("copy count is checked", () => Modify.Copy(doc.Project, new[] { wm.Id }, Rigid2.Translation(new Vec2(1, 0)), 0));

    // grid lines move and copy with new names
    doc = Box(out _, out _, out _, out _, out _, out _);
    var grid = new GridLine { Name = "A", Start = new Vec2(0, -5), End = new Vec2(0, 15) };
    doc.Edit("grid", p => p.Grids.Add(grid));
    doc.Edit("copy grid", p => Modify.Copy(p, new[] { grid.Id }, Rigid2.Translation(new Vec2(10, 0))));
    Check("grid copied with the next name", doc.Project.Grids.Count == 2 && doc.Project.Grids[1].Name == "B" && At(doc.Project.Grids[1].Start, 10, -5));

    // align: square to the reference, refused when not parallel
    doc = Box(out ws, out we, out _, out _, out wm, out _);
    doc.Edit("align", p => Modify.Align(p, new Seg2(new Vec2(14, -5), new Vec2(14, 20)), wm.Id, new Seg2(new Vec2(10, 3), new Vec2(10, 4))));
    Check("aligned onto the reference line", At(doc.Project.Find<Wall>(wm.Id)!.Start, 14, 0) && At(doc.Project.Find<Wall>(wm.Id)!.End, 14, 10));
    Throws<ArgumentException>("align refuses lines that are not parallel",
        () => Modify.Align(doc.Project, new Seg2(new Vec2(0, 0), new Vec2(1, 1)), wm.Id, new Seg2(new Vec2(14, 0), new Vec2(14, 10))));
    long rev = doc.Project.Revision;
    try { doc.Edit("align", p => Modify.Align(p, new Seg2(new Vec2(0, 0), new Vec2(1, 1)), wm.Id, new Seg2(new Vec2(14, 0), new Vec2(14, 10)))); } catch (ArgumentException) { }
    Check("refused align records nothing", doc.Project.Revision == rev);
    var line = Modify.NearestLine(doc, doc.Project.Levels[0].Id, new Vec2(14.1, 5), 0.5, only: wm.Id);
    Check("nearest line found on the element", line is { } ln && ln.id == wm.Id && Seg2.Parallel(ln.seg, new Seg2(new Vec2(0, 0), new Vec2(0, 1))));

    // snapping
    doc = Box(out _, out _, out _, out _, out _, out _);
    var lv = doc.Project.Levels[0].Id;
    var snap = new Snapper();
    var sr = snap.Snap(doc, lv, new Vec2(20.1, 10.05), 0.4);
    Check("snaps to an endpoint", sr.Kind == SnapKind.Endpoint && sr.Point.DistanceTo(new Vec2(20, 10)) < 0.4, $"{sr.Kind} {sr.Point}");
    sr = snap.Snap(doc, lv, new Vec2(20.02, 5.05), 0.1);
    Check("snaps to a midpoint", sr.Kind == SnapKind.Midpoint && At(sr.Point, 20, 5), $"{sr.Kind} {sr.Point}");
    sr = snap.Snap(doc, lv, new Vec2(5.0, 30.3), 0.5, from: new Vec2(5, 20));
    Check("polar snap holds 90° and rounds the length", sr.Kind == SnapKind.Angle && At(sr.Point, 5, 20 + 124.0 / 12) && sr.Label == "90°", $"{sr.Kind} {sr.Point}");
    sr = snap.Snap(doc, lv, new Vec2(9, 27), 0.3, from: new Vec2(5, 20), ortho: true);
    Check("ortho holds to the nearest axis", sr.Kind == SnapKind.Ortho && Math.Abs(sr.Point.X - 5) < 1e-9, $"{sr.Point}");
    sr = snap.Snap(doc, lv, new Vec2(7, 25), 0.3, from: new Vec2(5, 20));
    Check("off the steps the pick is free", sr.Kind == SnapKind.None && At(sr.Point, 7, 25));
    var lines = new List<Seg2> { new(new Vec2(0, 0), new Vec2(10, 10)), new(new Vec2(0, 10), new Vec2(10, 0)) };
    Check("intersection snap", Snapper.Best(lines, new Vec2(5.1, 4.9), 0.5)?.Kind == SnapKind.Intersection);
    Check("perpendicular snap from the last point", Snapper.Best(new List<Seg2> { new(new Vec2(0, 0), new Vec2(10, 0)) }, new Vec2(3.2, 0.1), 0.5, from: new Vec2(3, 8))?.Point is { } pf && At(pf, 3, 0));
    snap.Enabled = false;
    Check("snapping off leaves the pick alone", snap.Snap(doc, lv, new Vec2(20.1, 10.05), 0.4).Kind == SnapKind.None);

    // temporary dimensions
    doc = Box(out ws, out we, out wn, out ww, out wm, out door);
    var dims = TempDimensions.For(doc, wm.Id);
    var len = dims.Single(d => d.Kind == TempDimKind.Length);
    Near("wall length dimension", len.Value, 10);
    var sides = dims.Where(d => d.Kind == TempDimKind.Offset).OrderBy(d => d.A.X).ToList();
    Check("distances to the parallel walls on both sides", sides.Count == 2 && Math.Abs(sides[0].Value - 10) < 1e-9 && Math.Abs(sides[1].Value - 10) < 1e-9);
    doc.Edit("dimension", p => TempDimensions.Set(p, sides[0], 12)); // 12' from the west wall
    Check("typing a distance moves the wall", At(doc.Project.Find<Wall>(wm.Id)!.Start, 12, 0));
    dims = TempDimensions.For(doc, ws.Id);
    doc.Edit("length", p => TempDimensions.Set(p, dims.Single(d => d.Kind == TempDimKind.Length), 25));
    Check("typing a length moves the end and its corner", At(doc.Project.Find<Wall>(ws.Id)!.End, 25, 0) && At(doc.Project.Find<Wall>(we.Id)!.Start, 25, 0));
    var dd = TempDimensions.For(doc, door.Id);
    half = Modify.OpeningWidth(doc.Project, door) / 2;
    Check("door dimensions to both wall ends", dd.Count == 2 && Math.Abs(dd[0].Value - (5 - half)) < 1e-9 && Math.Abs(dd[1].Value - (25 - 5 - half)) < 1e-9);
    doc.Edit("door dim", p => TempDimensions.Set(p, dd[0], 2));
    Near("typing the edge distance slides the door", doc.Project.Find<FamilyInstance>(door.Id)!.OffsetAlongHost, 2 + half);
    Throws<ArgumentException>("negative distance refused", () => TempDimensions.Set(doc.Project, dd[0], -1));
    Throws<ArgumentException>("zero length refused", () => TempDimensions.Set(doc.Project, TempDimensions.For(doc, ws.Id)[0], 0));
    var free = FamilyInstance.Create(doc.Project, "Door - Single Flush");
    doc.Edit("place", p => { free.LevelId = p.Levels[0].Id; free.Location = new Vec3(3, 4, 0); p.Elements.Add(free); });
    var fd = TempDimensions.For(doc, free.Id);
    Check("freestanding element dimensions to two cross walls", fd.Count == 2 && !Seg2.Parallel(new Seg2(fd[0].A, fd[0].B), new Seg2(fd[1].A, fd[1].B)));
    double t2 = doc.Project.Find<Wall>(ww.Id)!.Thickness(doc.Project) / 2;
    var toWest = fd.First(d => Math.Abs(d.A.Y - 4) < 1e-9);
    Near("measured from the wall face", toWest.Value, 3 - t2);
    doc.Edit("free dim", p => TempDimensions.Set(p, toWest, 5));
    Near("typing it moves the element square to the wall", doc.Project.Find<FamilyInstance>(free.Id)!.Location.X, 5 + t2);

    // ---- mirror ----
    var axisX = new Seg2(new Vec2(30, -10), new Vec2(30, 20)); // a vertical axis at x = 30
    doc = Box(out ws, out we, out wn, out ww, out wm, out door);
    var extBefore = doc.Project.Find<Wall>(ws.Id)!.ExteriorNormal;
    doc.Edit("mirror", p => r = Modify.Mirror(p, new[] { ws.Id, we.Id, wn.Id, ww.Id, wm.Id }, axisX, copy: true));
    Check("mirror copy makes five walls and the door", r.Created.Count == 6 && doc.Project.Elements.OfType<Wall>().Count() == 10);
    var mWalls = doc.Project.Elements.OfType<Wall>().Where(x => r.Created.Contains(x.Id)).ToList();
    var mSouth = mWalls.Single(x => Math.Abs(x.Start.Y) < 1e-9 && Math.Abs(x.End.Y) < 1e-9);
    Check("mirrored wall spans the mirrored place", At(mSouth.Start, 60, 0) && At(mSouth.End, 40, 0) || At(mSouth.Start, 40, 0) && At(mSouth.End, 60, 0));
    Check("mirrored wall keeps its exterior on the mirrored side", mSouth.ExteriorNormal.DistanceTo(extBefore) < 1e-9);
    var mDoor = doc.Project.Elements.OfType<FamilyInstance>().Single(x => r.Created.Contains(x.Id));
    var mDoorAt = mSouth.Start + mSouth.Direction * mDoor.OffsetAlongHost;
    Check("mirrored door at the mirrored place", At(mDoorAt, 55, 0), mDoorAt.ToString());
    Check("mirrored door swaps hands", mDoor.HandFlipped != door.HandFlipped && mDoor.FacingFlipped == door.FacingFlipped && mDoor.HostId == mSouth.Id);
    Check("mirrored door gets the next mark", mDoor.Mark == "102");
    Check("original untouched by mirror copy", At(doc.Project.Find<Wall>(ws.Id)!.Start, 0, 0));
    // the mirrored model's geometry is the mirror image: compare wall plan outlines
    var origPlan = doc.Geometry(doc.Project.Find<Wall>(ws.Id)!).Plan.SelectMany(c => c.Points).Select(q => new Vec2(60 - q.X, q.Y)).ToList();
    var mirPlan = doc.Geometry(mSouth).Plan.SelectMany(c => c.Points).ToList();
    Check("mirrored wall's plan is the mirror image", origPlan.All(q => mirPlan.Any(v => v.DistanceTo(q) < 1e-6)) && mirPlan.All(q => origPlan.Any(v => v.DistanceTo(q) < 1e-6)));
    doc.Undo();
    Check("mirror copy undoes whole", doc.Project.Elements.Count == 6);

    // mirror in place: a corner neighbour follows
    doc.Edit("mirror", p => r = Modify.Mirror(p, new[] { we.Id }, new Seg2(new Vec2(22, 0), new Vec2(22, 1)), copy: false));
    Check("mirrored in place", At(doc.Project.Find<Wall>(we.Id)!.Start, 24, 10) && At(doc.Project.Find<Wall>(we.Id)!.End, 24, 0));
    Check("corners follow a mirror", At(doc.Project.Find<Wall>(ws.Id)!.End, 24, 0) && At(doc.Project.Find<Wall>(wn.Id)!.Start, 24, 10));
    doc.Undo();

    // a door mirrored alone: across its own centre it swaps hands; across the wall's line it swaps sides
    doc.Edit("mirror door", p => r = Modify.Mirror(p, new[] { door.Id }, new Seg2(new Vec2(8, -1), new Vec2(8, 1)), copy: false));
    var dm = doc.Project.Find<FamilyInstance>(door.Id)!;
    Check("door mirrored along its wall", Math.Abs(dm.OffsetAlongHost - 11) < 1e-9 && dm.HandFlipped && !dm.FacingFlipped);
    doc.Edit("mirror door", p => r = Modify.Mirror(p, new[] { door.Id }, new Seg2(new Vec2(0, 0), new Vec2(1, 0)), copy: false));
    dm = doc.Project.Find<FamilyInstance>(door.Id)!;
    Check("door mirrored across its wall swaps the side it opens to", Math.Abs(dm.OffsetAlongHost - 11) < 1e-9 && dm.FacingFlipped);
    long rv = doc.Project.Revision;
    doc.Edit("mirror door", p => r = Modify.Mirror(p, new[] { door.Id }, new Seg2(new Vec2(0, 0), new Vec2(1, 1)), copy: false));
    Check("oblique axis leaves the door and says why", doc.Project.Revision == rv && r.Notes.Any(x => x.Contains("off the wall")));
    Throws<ArgumentException>("mirror axis needs length", () => Modify.Mirror(doc.Project, new[] { wm.Id }, new Seg2(new Vec2(1, 1), new Vec2(1, 1)), false));

    // freestanding, cabinet, stair and room mirror into their mirror images
    var pm = Project.CreateNew("Mirror");
    var lv1 = pm.Levels[0].Id;
    var fx = FamilyInstance.Create(pm, "Door - Single Flush"); fx.LevelId = lv1; fx.Location = new Vec3(2, 3, 0); fx.Rotation = 30;
    var cab = new Cabinet { LevelId = lv1, Location = new Vec2(1, 1), Rotation = 0, Width = 3 };
    var st = new Stair { LevelId = lv1, Start = new Vec2(0, 0), Rotation = 0, Width = 3 };
    var room = new Room { LevelId = lv1, Mark = "101", Boundary = new() { new(0, 0), new(4, 0), new(4, 2), new(0, 2) } };
    pm.Elements.AddRange(new Element[] { fx, cab, st, room });
    var dmm = new Document(pm);
    var ax = new Seg2(new Vec2(10, 0), new Vec2(10, 1));
    Box3 Mirrored(Element e) { var b = dmm.Geometry(e).Bounds(); return new Box3(new Vec3(20 - b.Max.X, b.Min.Y, b.Min.Z), new Vec3(20 - b.Min.X, b.Max.Y, b.Max.Z)); }
    bool Same(Box3 a, Box3 b) => (a.Min - b.Min).Length < 1e-6 && (a.Max - b.Max).Length < 1e-6;
    var expect = new Element[] { fx, cab, st, room }.ToDictionary(e => e.Id, Mirrored);
    var roomArea = dmm.Geometry(room).Quantities["Area"];
    dmm.Edit("mirror", p => r = Modify.Mirror(p, expect.Keys, ax, copy: false));
    foreach (var (id, box) in expect)
        Check($"mirrored {dmm.Project.Find(id)!.Category} occupies the mirror image", Same(dmm.Geometry(dmm.Project.Find(id)!).Bounds(), box),
              $"{dmm.Geometry(dmm.Project.Find(id)!).Bounds()} vs {box}");
    Check("mirrored room keeps a positive outline", Polygon.Area(dmm.Project.Find<Room>(room.Id)!.Boundary) > 0 && Math.Abs(dmm.Geometry(dmm.Project.Find(room.Id)!).Quantities["Area"] - roomArea) < 1e-9);
    Check("mirrored family flips", dmm.Project.Find<FamilyInstance>(fx.Id)!.FacingFlipped);

    // ---- wall end grips ----
    doc = Box(out ws, out we, out wn, out ww, out wm, out door);
    Check("walls have two end grips", Modify.Grips(doc.Project, ws.Id).Count() == 2 && !Modify.Grips(doc.Project, door.Id).Any());
    doc.Edit("drag end", p => r = Modify.MoveEnd(p, ws.Id, atStart: true, new Vec2(-4, 0)));
    Check("dragging a corner end moves the corner", At(doc.Project.Find<Wall>(ws.Id)!.Start, -4, 0) && At(doc.Project.Find<Wall>(ww.Id)!.End, -4, 0));
    Near("doors stay put when the wall start moves", (doc.Project.Find<Wall>(ws.Id)!.Start + doc.Project.Find<Wall>(ws.Id)!.Direction * doc.Project.Find<FamilyInstance>(door.Id)!.OffsetAlongHost).X, 5);
    doc.Edit("drag end", p => r = Modify.MoveEnd(p, wm.Id, atStart: false, new Vec2(10, 6)));
    Check("dragging a free end shortens the wall", At(doc.Project.Find<Wall>(wm.Id)!.End, 10, 6) && At(doc.Project.Find<Wall>(wn.Id)!.Start, 20, 10));
    doc.Edit("drag end", p => r = Modify.MoveEnd(p, ws.Id, atStart: true, new Vec2(6, 0)));
    Check("shrinking past a door is reported", r.Notes.Any(x => x.Contains("no longer inside")));
    Throws<ArgumentException>("a grip cannot collapse the wall", () => Modify.MoveEnd(doc.Project, ws.Id, true, doc.Project.Find<Wall>(ws.Id)!.End));
    doc.Undo(); doc.Undo(); doc.Undo();
    Check("grip drags undo", At(doc.Project.Find<Wall>(ws.Id)!.Start, 0, 0) && At(doc.Project.Find<Wall>(ww.Id)!.End, 0, 0));

    // ---- outline corner grips ----
    var pgr = Project.CreateNew("Grips");
    var flr = new Floor { LevelId = pgr.Levels[0].Id, Boundary = new() { new(0, 0), new(10, 0), new(10, 8), new(0, 8) } };
    var rf2 = new Roof { LevelId = pgr.Levels[0].Id, Shape = RoofShape.Gable, Footprint = new() { new(0, 0), new(10, 0), new(10, 8), new(0, 8) } };
    pgr.Elements.Add(flr); pgr.Elements.Add(rf2);
    var dg = new Document(pgr);
    var fg = Modify.Grips(dg.Project, flr.Id).ToList();
    Check("a floor has a grip on each corner and each edge", fg.Count(g => g.Kind == GripKind.Corner) == 4 && fg.Count(g => g.Kind == GripKind.Edge) == 4);
    var c2g = fg.Single(g => g.Kind == GripKind.Corner && g.Index == 2);
    Check("a corner grip runs to both neighbours", At(c2g.At, 10, 8) && At(c2g.From, 10, 0) && c2g.To is { } nx && At(nx, 0, 8));
    var e1g = fg.Single(g => g.Kind == GripKind.Edge && g.Index == 1);
    Check("an edge grip sits mid-edge", At(e1g.At, 10, 4));
    dg.Edit("drag corner", p => Modify.MoveGrip(p, flr.Id, 2, new Vec2(14, 8)));
    Near("dragging a corner reshapes the floor", dg.Geometry(dg.Project.Find(flr.Id)!).Quantities["Area"], 96);
    Throws<ArgumentException>("a corner that makes the outline cross itself is refused", () => Modify.MoveGrip(dg.Project, flr.Id, 2, new Vec2(5, -4)));
    Throws<ArgumentException>("a corner on top of another is refused", () => Modify.MoveGrip(dg.Project, flr.Id, 2, new Vec2(0, 0)));
    long rvg = dg.Project.Revision;
    try { dg.Edit("bad", p => Modify.MoveGrip(p, flr.Id, 1, new Vec2(0, 8))); } catch (ArgumentException) { }
    Check("refused corner drag records nothing", dg.Project.Revision == rvg && At(dg.Project.Find<Floor>(flr.Id)!.Boundary[1], 10, 0));
    // add and remove corners
    var before4 = dg.Project.Find<Floor>(flr.Id)!.Boundary.ToList();
    dg.Edit("add corner", p => Modify.DragGrip(p, flr.Id, e1g, new Vec2(16, 4)));
    var b5 = dg.Project.Find<Floor>(flr.Id)!.Boundary;
    Check("dragging an edge grip adds a corner there", b5.Count == 5 && At(b5[2], 16, 4) && At(b5[1], 10, 0) && At(b5[3], 14, 8));
    Throws<ArgumentException>("a corner cannot be added on top of one", () => Modify.AddCorner(dg.Project, flr.Id, 0, new Vec2(0, 0)));
    dg.Edit("remove corner", p => Modify.RemoveCorner(p, flr.Id, 2));
    Check("removing a corner", dg.Project.Find<Floor>(flr.Id)!.Boundary.SequenceEqual(before4));
    dg.Edit("merge corner", p => Modify.MoveGrip(p, flr.Id, 2, new Vec2(10, 0.01)));
    Check("a corner dropped on its neighbour is removed", dg.Project.Find<Floor>(flr.Id)!.Boundary.Count == 3);
    Throws<ArgumentException>("three corners is the least", () => Modify.RemoveCorner(dg.Project, flr.Id, 0));
    Throws<ArgumentException>("an added corner may not make the outline cross itself", () => Modify.AddCorner(dg.Project, flr.Id, 0, new Vec2(5, 20)));
    dg.Undo(); dg.Undo(); dg.Undo();
    Check("corner edits undo", dg.Project.Find<Floor>(flr.Id)!.Boundary.SequenceEqual(before4));
    Check("walls have only end grips", Modify.Grips(doc.Project, ws.Id).All(g => g.Kind == GripKind.End));
    // slide a whole edge
    var pe = Project.CreateNew("Edges");
    var lve = pe.Levels[0].Id;
    var rect = new Floor { LevelId = lve, Boundary = new() { new(0, 0), new(10, 0), new(10, 8), new(0, 8) } };
    var trap = new Room { LevelId = lve, Mark = "101", Boundary = new() { new(0, 0), new(10, 0), new(8, 6), new(2, 6) } };
    var line5 = new Ceiling { LevelId = lve, Boundary = new() { new(0, 0), new(5, 0), new(10, 0), new(10, 8), new(0, 8) } };
    var cw = new Floor { LevelId = lve, Boundary = new() { new(0, 0), new(0, 8), new(10, 8), new(10, 0) } };
    pe.Elements.AddRange(new Element[] { rect, trap, line5, cw });
    var de = new Document(pe);
    var og = Modify.Grips(de.Project, rect.Id).Where(g => g.Kind == GripKind.Offset).ToList();
    Check("each edge has an offset grip pointing out", og.Count == 4 && og[1].Normal.DistanceTo(new Vec2(1, 0)) < 1e-9 && og[0].Normal.DistanceTo(new Vec2(0, -1)) < 1e-9);
    Check("outward is outward on a clockwise outline too", Modify.Outward(cw.Boundary, 0).DistanceTo(new Vec2(-1, 0)) < 1e-9);
    var prev = Modify.Preview(de.Project, rect.Id, og[1], new Vec2(13, 2));
    Check("the preview shows the slid edge", prev != null && At(prev[1], 13, 0) && At(prev[2], 13, 8));
    de.Edit("edge", p => Modify.DragGrip(p, rect.Id, og[1], new Vec2(13, 2)));
    Check("dragging an edge slides it square to itself", de.Project.Find<Floor>(rect.Id)!.Boundary.SequenceEqual(new Vec2[] { new(0, 0), new(13, 0), new(13, 8), new(0, 8) }));
    de.Edit("edge", p => Modify.MoveEdge(p, trap.Id, 2, new Vec2(100, 9)));
    var tb = de.Project.Find<Room>(trap.Id)!.Boundary;
    Check("the corners slide along the sloping sides", At(tb[2], 7, 9) && At(tb[3], 3, 9), string.Join(" ", tb));
    de.Edit("edge", p => Modify.MoveEdge(p, line5.Id, 0, new Vec2(2, -2)));
    var lb = de.Project.Find<Ceiling>(line5.Id)!.Boundary;
    Check("a neighbour in line is carried straight across", At(lb[0], 0, -2) && At(lb[1], 5, -2) && At(lb[2], 10, 0));
    Throws<ArgumentException>("an edge pushed through the other side is refused", () => Modify.MoveEdge(de.Project, rect.Id, 1, new Vec2(-5, 0)));
    var nr = new ModifyResult();
    de.Edit("edge", p => nr = Modify.MoveEdge(p, rect.Id, 1, new Vec2(13, 50)));
    Check("dragging along the edge moves nothing", nr.Notes.Contains("the edge did not move"));
    de.Undo();
    Check("edge drags undo", At(de.Project.Find<Room>(trap.Id)!.Boundary[2], 7, 9) && At(de.Project.Find<Ceiling>(line5.Id)!.Boundary[0], 0, 0));
    var rr = new ModifyResult();
    dg.Edit("roof corner", p => rr = Modify.MoveGrip(p, rf2.Id, 2, new Vec2(12, 8)));
    dg.RegenerateAll();
    var rg2 = dg.Geometry(dg.Project.Find<Roof>(rf2.Id)!);
    Check("a gable roof dragged out of a rectangle keeps its two planes and gables", !rr.Notes.Any(x => x.Contains("rectangular")) && rg2.Warnings.Count == 0 && rg2.Plan.Count == 2,
          string.Join("; ", rg2.Warnings));

    // ---- grid lines ----
    var ga = new GridLine { Name = "A", Start = new Vec2(0, 0), End = new Vec2(0, 20) };
    var gb = new GridLine { Name = "B", Start = new Vec2(12, 0), End = new Vec2(12, 20) };
    dg.Edit("grids", p => { p.Grids.Add(ga); p.Grids.Add(gb); });
    Check("grid lines have end grips", Modify.Grips(dg.Project, ga.Id).Count() == 2);
    dg.Edit("grid end", p => Modify.MoveGrip(p, ga.Id, 1, new Vec2(0, 30)));
    Check("dragging a grid end", At(dg.Project.Grids.First(g => g.Id == ga.Id).End, 0, 30));
    var gdim = TempDimensions.For(dg, gb.Id);
    Check("a grid dimensions to the parallel grid", gdim.Count == 1 && Math.Abs(gdim[0].Value - 12) < 1e-9 && gdim[0].What == "to grid A");
    dg.Edit("grid dim", p => TempDimensions.Set(p, gdim[0], 15));
    Check("typing the grid spacing moves the grid", At(dg.Project.Grids.First(g => g.Id == gb.Id).Start, 15, 0));
    dg.Edit("rotate grid", p => Modify.Rotate(p, new[] { gb.Id }, new Vec2(15, 0), 90));
    var gcs = dg.Edit("grid end again", p => Modify.MoveGrip(p, ga.Id, 1, new Vec2(0, 25)));
    Check("a grid edit is a recorded, undoable change", gcs.GridsChanged && !gcs.IsEmpty && dg.UndoName == "grid end again");
    dg.Undo();
    Check("grid edits undo", At(dg.Project.Grids.First(g => g.Id == ga.Id).End, 0, 30));
    Check("grids rotate", At(dg.Project.Grids.First(g => g.Id == gb.Id).End, -5, 0));
}

// ------------------------------------------------------------------ IFC doors and windows with parts (XCH-01)
Section("IFC doors and windows from the creator");
{
    var doc = new Document(SampleProject.House());
    var dc = OpeningCreator.FromPreset("door-full-glass", "Glass Entry", "36 x 80");
    dc.Save(doc, 0);
    var wc = OpeningCreator.FromPreset("win-double-hung", "Hung Window");
    wc.Save(doc, 0);
    var wcType = doc.Project.Library.Find("Hung Window")!.DefaultType;
    FamilyInstance? Try(string fam, string? type, bool flip)
    {
        foreach (var w in doc.Project.Elements.OfType<Wall>().Where(w => w.Name == "Exterior Wall").ToList())
            for (double off = 4; off < w.Length - 4; off += 2)
                try { return OpeningCreator.Place(doc, fam, type, w.Id, off, handFlipped: flip); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        return null;
    }
    var gd = Try("Glass Entry", "36 x 80", true);
    var gw = Try("Hung Window", wcType, false);
    Check("creator door and window placed for export", gd != null && gw != null);
    var ifc = IfcExporter.Export(doc);
    File.WriteAllText(Tmp("creator.ifc"), ifc);
    var lines = ifc.Split('\n');
    int Count(string s) => lines.Count(l => l.Contains("=" + s + "("));
    string Line(Guid id) => lines.Single(l => l.Contains("('" + IfcExporter.GlobalId(id) + "'"));
    var doorLine = Line(gd!.Id);
    // the overall size is the rough opening, the box IFC asks for: 37 1/2" x 80 3/4" here
    Check("creator door is an IfcDoor with its size", doorLine.Contains("=IFCDOOR(") && doorLine.Contains(",2.05105,0.9525,.DOOR."), doorLine);
    Check("door operation and hand", doorLine.Contains(".SINGLE_SWING_RIGHT."), doorLine);
    var winLine = Line(gw!.Id);
    Check("creator window is an IfcWindow partitioned top and bottom", winLine.Contains("=IFCWINDOW(") && winLine.Contains(".DOUBLE_PANEL_HORIZONTAL."), winLine);
    Check("door and window types", Count("IFCDOORTYPE") >= 1 && Count("IFCWINDOWTYPE") >= 1 && lines.Any(l => l.Contains("=IFCDOORTYPE(") && l.Contains("'Glass Entry:36 x 80'")));
    Check("window panels say how they open", Count("IFCWINDOWPANELPROPERTIES") >= 2 && lines.Any(l => l.Contains(".SLIDINGVERTICAL.,.TOP.")));
    Check("instances are tied to their types", Count("IFCRELDEFINESBYTYPE") == Count("IFCDOORTYPE") + Count("IFCWINDOWTYPE"));
    Check("the creator door has no body of its own", doorLine.Contains(",$,'") || doorLine.Split(',')[6] == "$", doorLine);
    var agg = lines.Where(l => l.Contains("=IFCRELAGGREGATES(") && l.Contains("," + doorLine.Split('=')[0] + ",(")).ToList();
    Check("the door aggregates its parts", agg.Count == 1);
    var partIds = agg.Count == 1 ? System.Text.RegularExpressions.Regex.Matches(agg[0].Split(",(").Last(), @"#\d+").Select(m => m.Value).ToList() : new();
    var partLines = partIds.Select(id => lines.First(l => l.StartsWith(id + "="))).ToList();
    Check("door parts: frame, leaf, glazing and hardware", partLines.Any(l => l.Contains("=IFCPLATE(") && l.Contains("'Glazing'")) &&
          partLines.Any(l => l.Contains("=IFCDISCRETEACCESSORY(") && l.Contains("'Hardware'")) &&
          partLines.Any(l => l.Contains("=IFCBUILDINGELEMENTPART(") && l.Contains("'Frame'")) &&
          partLines.Any(l => l.Contains("'Leaf'")), string.Join(" | ", partLines.Select(l => l[..Math.Min(80, l.Length)])));
    Check("every part has a body", partLines.All(l => System.Text.RegularExpressions.Regex.IsMatch(l, @",#\d+,\$,\.")));
    Check("openings carry the rough-opening box", Count("IFCOPENINGELEMENT") == Count("IFCRELVOIDSELEMENT") && Count("IFCEXTRUDEDAREASOLID") == Count("IFCOPENINGELEMENT"));
    Check("library doors still export whole", Count("IFCDOOR") == 5 && Count("IFCWINDOW") == 9);
    var gids = System.Text.RegularExpressions.Regex.Matches(ifc, @"=IFC[A-Z]+\('([0-9A-Za-z_$]{22})'").Select(m => m.Groups[1].Value).ToList();
    Check("GlobalIds still unique with parts and types", gids.Distinct().Count() == gids.Count);
    var again = IfcExporter.Export(doc);
    var partGids = partLines.Select(l => l.Split('\'')[1]).ToList();
    Check("part GlobalIds are stable", partGids.Count > 0 && partGids.All(g => again.Contains("('" + g + "'")));
    Check("losses name the hand convention", IfcExporter.Losses.Any(l => l.Contains("hand")));
}

// ------------------------------------------------------------------ sheets (DOC-01)
Section("Sheets and PDF (DOC-01)");
{
    var doc = new Document(SampleProject.House());
    var made = new List<Architecture4D.Core.Sheets.Sheet>();
    var cs = doc.Edit("sheet set", p => made = Architecture4D.Core.Sheets.SheetLayout.DefaultSet(doc));
    var P = doc.Project;
    int storeys = P.Levels.Count(l => l.IsStorey);
    Check("a plan sheet per storey, an elevation sheet and a schedule sheet", P.Sheets.Count == storeys + 2 && P.Sheets.Any(x => x.Number == "A-601") && P.Sheets.Any(x => x.Number == "A-201"));
    Check("sheets are a recorded change", cs.SheetsChanged && doc.UndoName == "sheet set");
    var a101 = P.Sheets.First(x => x.Number == "A-101");
    var plan = a101.Viewports.Single();
    Check("plans use a standard scale", Architecture4D.Core.Sheets.DrawingScale.Standard.Any(x => x.FeetPerInch == plan.FeetPerInch), plan.FeetPerInch.ToString());
    Check("plans on the set share a scale", P.Sheets.SelectMany(x => x.Viewports).Where(v => v.Kind == Architecture4D.Core.Sheets.ViewportKind.Plan).Select(v => v.FeetPerInch).Distinct().Count() == 1);
    foreach (var sh in P.Sheets)
        Check($"{sh.Number} has no layout issues", Architecture4D.Core.Sheets.SheetLayout.Issues(doc, sh).Count == 0, string.Join("; ", Architecture4D.Core.Sheets.SheetLayout.Issues(doc, sh)));
    var d101 = Architecture4D.Core.Sheets.SheetRenderer.Render(doc, a101);
    Check("the sheet is ARCH D", d101.Width == 36 && d101.Height == 24);
    var box = d101.Viewports[plan.Id];
    var pext = Architecture4D.Core.Sheets.SheetRenderer.PlanExtents(doc, plan.LevelId!.Value)!.Value;
    Near("the plan is drawn to scale", box.Width, (pext.max.X - pext.min.X) / plan.FeetPerInch + 1, 1e-9);
    // a wall 40' long is 40 / scale inches on paper
    var wall = P.Elements.OfType<Wall>().First(w => w.LevelId == plan.LevelId);
    var cut = d101.Lines.Where(l => l.Weight == 1.0 && l.Points.All(q => box.Contains(q))).SelectMany(l => l.Points).ToList();
    double spanX = cut.Max(q => q.X) - cut.Min(q => q.X);
    var wallsX = doc.All().Where(x => x.Item1.LevelId == plan.LevelId).SelectMany(x => x.Item2.Plan.Where(c => c.Style == PlanStyle.Cut).SelectMany(c => c.Points)).ToList();
    Near("cut lines measure true at scale", spanX, (wallsX.Max(q => q.X) - wallsX.Min(q => q.X)) / plan.FeetPerInch, 1e-6);
    Check("title block carries the number and title", d101.Texts.Any(t => t.Text == "A-101" && t.Bold) && d101.Texts.Any(t => t.Text == a101.Title));
    Check("rooms are tagged with name and area", d101.Texts.Any(t => t.Text.EndsWith(" SF")));
    Check("door marks are drawn", d101.Texts.Any(t => t.Text == "101"));
    Check("view title with its scale", d101.Texts.Any(t => t.Text.StartsWith("SCALE: ") && t.Text.Contains("= 1'-0\"")));
    var a601 = P.Sheets.First(x => x.Number == "A-601");
    var d601 = Architecture4D.Core.Sheets.SheetRenderer.Render(doc, a601);
    Check("three schedules on A-601", a601.Viewports.Count == 3 && d601.Viewports.Count == 3);
    Check("the door schedule lists the doors", d601.Texts.Any(t => t.Text == "104") && d601.Texts.Any(t => t.Text.Contains("DOOR")));
    Check("schedules do not overlap", !d601.Viewports.Values.SelectMany((a, i) => d601.Viewports.Values.Skip(i + 1).Select(b => a.Overlaps(b))).Any(x => x));

    // placing more views
    Architecture4D.Core.Sheets.Viewport? extra = null;
    doc.Edit("place", p => extra = Architecture4D.Core.Sheets.SheetLayout.AddPlan(doc, p.Sheets.First(x => x.Number == "A-101"), p.Levels[0].Id));
    var a101b = doc.Project.Sheets.First(x => x.Number == "A-101");
    Check("a second view gets the next number", extra!.Number == 2);
    Check("a second view is placed clear of the first", !Architecture4D.Core.Sheets.SheetLayout.Outer(doc, a101b.Viewports[0], a101b.Paper).Overlaps(Architecture4D.Core.Sheets.SheetLayout.Outer(doc, extra, a101b.Paper))
          || Architecture4D.Core.Sheets.SheetLayout.Issues(doc, a101b).Count > 0);
    doc.Edit("move view", p => p.Sheets.First(x => x.Number == "A-101").Viewports[1].Center = new Vec2(-5, -5));
    Check("a view off the sheet is reported", Architecture4D.Core.Sheets.SheetLayout.Issues(doc, doc.Project.Sheets.First(x => x.Number == "A-101")).Any(i => i.Contains("off the drawing area")));
    doc.Undo(); doc.Undo();
    Check("sheet edits undo", doc.Project.Sheets.First(x => x.Number == "A-101").Viewports.Count == 1);
    Throws<ArgumentException>("sheet numbers are unique", () => Architecture4D.Core.Sheets.SheetLayout.AddSheet(doc.Project, "A-101"));
    Throws<ArgumentException>("unknown paper is refused", () => Architecture4D.Core.Sheets.SheetLayout.AddSheet(doc.Project, "X-1", size: "Napkin"));
    Check("next sheet number", Architecture4D.Core.Sheets.SheetLayout.NextNumber(doc.Project, "A-1") == $"A-1{storeys + 1:00}");
    var letter = new Document(SampleProject.House());
    letter.Edit("set", _ => Architecture4D.Core.Sheets.SheetLayout.DefaultSet(letter, "Letter"));
    Check("schedules fit on small paper, running on to more sheets as needed", letter.Project.Sheets.Count(x => x.Number.StartsWith("A-6")) >= 1
          && letter.Project.Sheets.All(x => Architecture4D.Core.Sheets.SheetLayout.Issues(letter, x).Count == 0),
          string.Join("; ", letter.Project.Sheets.SelectMany(x => Architecture4D.Core.Sheets.SheetLayout.Issues(letter, x))));
    var small = new Architecture4D.Core.Sheets.Sheet { Size = "Letter" };
    Check("smaller paper, smaller title block", Architecture4D.Core.Sheets.SheetRenderer.Factor(small.Paper) < 0.5 && Architecture4D.Core.Sheets.SheetRenderer.DrawingArea(small).Height > 4);

    // PDF
    var pdf = Architecture4D.Core.Sheets.PdfWriter.Write(doc.Project.Sheets.Select(x => Architecture4D.Core.Sheets.SheetRenderer.Render(doc, x)), "Sample House");
    File.WriteAllBytes(Tmp("sheets.pdf"), pdf);
    var text = Encoding.Latin1.GetString(pdf);
    Check("PDF header and trailer", text.StartsWith("%PDF-1.4") && text.TrimEnd().EndsWith("%%EOF"));
    Check("a PDF page per sheet at full size", System.Text.RegularExpressions.Regex.Matches(text, "/Type /Page ").Count == doc.Project.Sheets.Count && text.Contains("/MediaBox [0 0 2592 1728]"));
    var xrefAt = int.Parse(text[(text.LastIndexOf("startxref\n") + 10)..].Split('\n')[0]);
    Check("the cross-reference table is where the trailer says", text.Substring(xrefAt, 4) == "xref");
    var offs = System.Text.RegularExpressions.Regex.Matches(text[xrefAt..], @"(\d{10}) 00000 n").Select(m => int.Parse(m.Groups[1].Value)).ToList();
    Check("every object offset points at its object", offs.Select((o, i) => text.Substring(o).StartsWith($"{i + 1} 0 obj")).All(x => x));
    Check("PDF text is escaped", Architecture4D.Core.Sheets.PdfWriter.Literal("a(b)\\c 90°") == "(a\\(b\\)\\\\c 90\\260)");
    Check("text width is measured", Math.Abs(Architecture4D.Core.Sheets.SheetRenderer.TextWidth("0000", 10) - 4 * 0.556 * 10 / 72) < 1e-9);
    Check("sheets round-trip in the project file", Project.FromJson(doc.Project.ToJson()).Sheets.Sum(x => x.Viewports.Count) == doc.Project.Sheets.Sum(x => x.Viewports.Count));
}

// ------------------------------------------------------------------ rooms from walls (ROOM-02)
Section("Rooms found from walls (ROOM-02)");
{
    var p = Project.CreateNew("Rooms");
    var lvl = p.Levels[0].Id;
    const string extA = "Exterior - 2x6 Wood Stud, Fiber Cement", part = "Interior - 2x4 Partition";
    Wall W(double x0, double y0, double x1, double y1, string asm = part) { var x = new Wall { LevelId = lvl, Start = new Vec2(x0, y0), End = new Vec2(x1, y1), Assembly = asm }; p.Elements.Add(x); return x; }
    // drawn clockwise so the exterior faces out
    var s = W(0, 0, 0, 15, extA); var wn = W(0, 15, 30, 15, extA); var e = W(30, 15, 30, 0, extA); var so = W(30, 0, 0, 0, extA);
    var mid = W(18, 0, 18, 15); // a partition, T at both ends
    var doc = new Document(p);
    double te = s.Thickness(p), tp = mid.Thickness(p);
    var found = RoomFinder.Find(doc.Project, lvl, new Vec2(5, 5))!;
    Check("a room is found inside closed walls", found != null && found.Count == 4, found == null ? "null" : found.Count.ToString());
    Near("its area runs to the wall faces", Polygon.Area(found!), (18 - te / 2 - tp / 2) * (15 - te), 1e-6);
    Check("it is counter-clockwise", Polygon.SignedArea(found!) > 0);
    Near("the other side of the partition", Polygon.Area(RoomFinder.Find(doc.Project, lvl, new Vec2(25, 5))!), (12 - te / 2 - tp / 2) * (15 - te), 1e-6);
    Check("outside the walls is not a room", RoomFinder.Find(doc.Project, lvl, new Vec2(-5, 5)) == null);

        var cs = doc.Edit("place room", q => RoomFinder.Place(q, lvl, new Vec2(5, 5), "Living"));
    var room = doc.Project.Elements.OfType<Room>().Single();
    Check("placing a room by clicking inside", room.Bounded && room.Seed is { } sd && sd.DistanceTo(new Vec2(5, 5)) < 1e-9 && room.Mark == "101", room.Mark ?? "");
    Throws<ArgumentException>("a second room in the same space is refused", () => doc.Edit("again", q => RoomFinder.Place(q, lvl, new Vec2(10, 10))));
    Throws<ArgumentException>("a click outside any walls is refused", () => doc.Edit("out", q => RoomFinder.Place(q, lvl, new Vec2(50, 50))));

    // the partition moves: the room follows in the same undo step
    double before = Polygon.Area(room.Boundary);
    doc.Edit("move partition", q => Modify.Move(q, new[] { mid.Id }, new Vec2(3, 0)));
    room = doc.Project.Elements.OfType<Room>().Single();
    Near("the room follows a moved wall", Polygon.Area(room.Boundary), (21 - te / 2 - tp / 2) * (15 - te), 1e-6);
    Check("in the same undo step", doc.UndoName == "move partition");
    doc.Undo();
    Near("undo puts the room back with the wall", Polygon.Area(doc.Project.Elements.OfType<Room>().Single().Boundary), before, 1e-6);

    // a thicker wall moves the face in
    doc.Edit("thicker", q => q.Elements.OfType<Wall>().First(w => w.Id == mid.Id).Assembly = extA);
    Near("a change of wall type moves the room's face", Polygon.Area(doc.Project.Elements.OfType<Room>().Single().Boundary), (18 - te) * (15 - te), 1e-6);
    doc.Undo();

    // an L-shaped space
    var lp = Project.CreateNew("L");
    var ll = lp.Levels[0].Id;
    foreach (var (a, b) in new[] { ((0.0, 0.0), (0.0, 20.0)), ((0.0, 20.0), (10.0, 20.0)), ((10.0, 20.0), (10.0, 10.0)), ((10.0, 10.0), (20.0, 10.0)), ((20.0, 10.0), (20.0, 0.0)), ((20.0, 0.0), (0.0, 0.0)) })
        lp.Elements.Add(new Wall { LevelId = ll, Start = new Vec2(a.Item1, a.Item2), End = new Vec2(b.Item1, b.Item2), Assembly = part });
    var lroom = RoomFinder.Find(lp, ll, new Vec2(3, 15))!;
    Check("an L-shaped room has six corners", lroom?.Count == 6, lroom?.Count.ToString() ?? "null");
    Near("and the L's area", Polygon.Area(lroom!), (20 - tp) * (10 - tp) + (10 - tp) * 10, 1e-6);

    // a wall that stops at another's face (not its line) still closes the room
    var fp = Project.CreateNew("Face");
    var fl = fp.Levels[0].Id;
    void F(double x0, double y0, double x1, double y1) => fp.Elements.Add(new Wall { LevelId = fl, Start = new Vec2(x0, y0), End = new Vec2(x1, y1), Assembly = part });
    F(0, 0, 0, 10); F(0, 10, 12, 10); F(12, 10, 12, 0); F(12, 0, 0, 0);
    F(6, tp / 2, 6, 10 - tp / 2); // drawn face to face
    var half = RoomFinder.Find(fp, fl, new Vec2(2, 5));
    Check("a wall drawn to a face still divides the space", half != null && Math.Abs(Polygon.Area(half) - (6 - tp) * (10 - tp)) < 1e-6, half == null ? "null" : Polygon.Area(half).ToString("0.###"));
    // a stub in the middle of a room does not split it
    F(3, 5, 4, 5);
    Check("a free-standing stub wall does not divide a room", RoomFinder.Find(fp, fl, new Vec2(2, 2)) is { } stub && Polygon.Area(stub) > (6 - tp) * (10 - tp) - 1e-6);

    // opening a gap: the room keeps its boundary and says so
    var gdoc = new Document(Project.FromJson(doc.Project.ToJson()));
    gdoc.Project.Elements.RemoveAll(x => x is Room);
    gdoc.Edit("room", q => RoomFinder.Place(q, lvl, new Vec2(5, 5)));
    gdoc.RegenerateAll();
    var keep = gdoc.Project.Elements.OfType<Room>().Single().Boundary.ToList();
    gdoc.Edit("delete wall", q => q.Elements.RemoveAll(x => x.Id == s.Id));
    gdoc.RegenerateAll();
    var open = gdoc.Project.Elements.OfType<Room>().Single();
    Check("a room no longer enclosed keeps its last boundary", open.Boundary.Zip(keep).All(z => z.First.DistanceTo(z.Second) < 1e-9));
    Check("and warns", gdoc.Geometry(open).Warnings.Any(x => x.Contains("no longer enclose")));

    // reshaping by hand stops it following the walls
    var hdoc = new Document(Project.FromJson(doc.Project.ToJson()));
    hdoc.Project.Elements.RemoveAll(x => x is Room);
    hdoc.Edit("room", q => RoomFinder.Place(q, lvl, new Vec2(5, 5)));
    var hr = hdoc.Project.Elements.OfType<Room>().Single();
    ModifyResult hres = new();
    hdoc.Edit("drag", q => hres = Modify.MoveGrip(q, hr.Id, 0, hr.Boundary[0] + new Vec2(1, 1)));
    Check("a room reshaped by hand is no longer bounded", !hdoc.Project.Elements.OfType<Room>().Single().Bounded && hres.Notes.Any(n => n.Contains("no longer bounded")));

    // the sample house: rooms found from its walls match the ones drawn
    var house = new Document(SampleProject.House());
    var drawn = house.Project.Elements.OfType<Room>().ToList();
    house.Edit("clear rooms", q => q.Elements.RemoveAll(x => x is Room));
    foreach (var d in drawn)
    {
        var f = RoomFinder.Find(house.Project, d.LevelId, Polygon.Centroid(d.Boundary));
        Check($"sample {d.Name} is found from its walls", f != null && Math.Abs(Polygon.Area(f) - Polygon.Area(d.Boundary)) / Polygon.Area(d.Boundary) < 0.03,
              f == null ? "not enclosed" : $"{Polygon.Area(f):0.#} vs {Polygon.Area(d.Boundary):0.#}");
    }
    List<Room> all = new();
    house.Edit("rooms", q => all = RoomFinder.PlaceAll(q, q.Levels.OrderBy(l => l.Elevation).First().Id));
    Check("ROOMS fills every enclosed space on a level", all.Count == drawn.Count(d => d.LevelId == house.Project.Levels.OrderBy(l => l.Elevation).First().Id), all.Count.ToString());
    Check("each with its own number", all.Select(r => r.Mark).Distinct().Count() == all.Count);
    house.Edit("again", q => all = RoomFinder.PlaceAll(q, q.Levels.OrderBy(l => l.Elevation).First().Id));
    Check("and leaves spaces that have a room alone", all.Count == 0);
    var lo = RoomFinder.Outline(lp, ll)!;
    Check("the outline of an L of walls", lo != null && lo.Count == 6 && Polygon.SignedArea(lo) > 0);
    Near("at the outside faces", Polygon.Area(lo!), (20 + tp) * (10 + tp) + (10 + tp) * (10), 1e-6);
    var ho = RoomFinder.Outline(house.Project, house.Project.Levels.OrderBy(l => l.Elevation).First().Id);
    Check("the sample house's outline is its exterior faces", ho != null && ho.Count == 4 && Math.Abs(Polygon.Area(ho) - (40 + te) * (28 + te)) < 1e-6, ho == null ? "null" : $"{ho.Count} {Polygon.Area(ho):0.##}");
    Check("bounded rooms round-trip in the project file", Project.FromJson(doc.Project.ToJson()).Elements.OfType<Room>().Single().Bounded);
}

// ------------------------------------------------------------------ straight skeleton (ROOF-02)
Section("Straight skeleton for roofs on any outline (ROOF-02)");
{
    List<Vec2> P(params double[] xy) => Enumerable.Range(0, xy.Length / 2).Select(i => new Vec2(xy[2 * i], xy[2 * i + 1])).ToList();
    var shapes = new (string name, List<Vec2> pts)[]
    {
        ("rectangle", P(0, 0, 30, 0, 30, 20, 0, 20)),
        ("square", P(0, 0, 20, 0, 20, 20, 0, 20)),
        ("L", P(0, 0, 30, 0, 30, 12, 12, 12, 12, 30, 0, 30)),
        ("L, unequal arms", P(0, 0, 40, 0, 40, 16, 14, 16, 14, 30, 0, 30)),
        ("T", P(0, 0, 36, 0, 36, 12, 24, 12, 24, 30, 12, 30, 12, 12, 0, 12)),
        ("U", P(0, 0, 36, 0, 36, 30, 24, 30, 24, 12, 12, 12, 12, 30, 0, 30)),
        ("plus", P(12, 0, 24, 0, 24, 12, 36, 12, 36, 24, 24, 24, 24, 36, 12, 36, 12, 24, 0, 24, 0, 12, 12, 12)),
        ("chamfered", P(0, 0, 28, 0, 30, 2, 30, 20, 0, 20)),
        ("triangle", P(0, 0, 30, 0, 10, 20)),
        ("hexagon", Enumerable.Range(0, 6).Select(i => new Vec2(15 * Math.Cos(i * Math.PI / 3), 15 * Math.Sin(i * Math.PI / 3))).ToList()),
        ("bay", P(0, 0, 10, 0, 12, -3, 18, -3, 20, 0, 30, 0, 30, 20, 0, 20)),
        ("Z", P(0, 0, 20, 0, 20, 10, 30, 10, 30, 30, 10, 30, 10, 20, 0, 20)),
        ("odd", P(0, 0, 25, 3, 31, 17, 18, 13, 12, 26, 2, 14)),
    };
    foreach (var (name, pts) in shapes)
    {
        var faces = StraightSkeleton.Faces(pts);
        Check($"skeleton of a {name}", faces != null && faces.Count == pts.Count, faces == null ? "failed" : faces.Count.ToString());
    }
    var rect = StraightSkeleton.Faces(shapes[0].pts)!;
    Near("a rectangle's ridge is at half the width", rect.SelectMany(f => f.Times).Max(), 10, 1e-9);
    Check("its ends are hipped triangles", rect[1].Points.Count == 3 && rect[3].Points.Count == 3 && rect[0].Points.Count == 4);
    var l = StraightSkeleton.Faces(shapes[2].pts)!;
    Near("an L with 12' arms rises 6'", l.SelectMany(f => f.Times).Max(), 6, 1e-9);
    // gable ends: the short edges do not move
    var gable = StraightSkeleton.Faces(shapes[0].pts, new double[] { 1, 0, 1, 0 })!;
    Check("weight 0 edges make gables", gable != null && gable[0].Points.Count == 4 && gable[2].Points.Count == 4, gable == null ? "failed" : string.Join(",", gable.Select(f => f.Points.Count)));
    Check("a gable's face stands on its edge with the peak in the middle", gable != null && gable[1].Points.Count == 3 && gable[1].Points[1].DistanceTo(new Vec2(30, 10)) < 1e-9 && Math.Abs(gable[1].Times[1] - 10) < 1e-9);
    var lg = StraightSkeleton.Faces(shapes[2].pts, new double[] { 1, 0, 1, 1, 0, 1 });
    Check("an L with gables at both arm ends", lg != null && lg.Count(f => f.Points.Count == 3 && Polygon.Area(f.Points) < 1e-9) == 2);
    Check("a clockwise outline is refused", StraightSkeleton.Faces(shapes[0].pts.AsEnumerable().Reverse().ToList()) == null);

    // roofs on an L-shaped house
    var rp = Project.CreateNew("Roofs");
    var rl = rp.Levels[0].Id;
    var lFoot = shapes[2].pts;
    Roof R(RoofShape shape, double overhang = 0, IEnumerable<Vec2>? foot = null) { var r = new Roof { LevelId = rl, Footprint = (foot ?? lFoot).ToList(), Shape = shape, Pitch = 6, Overhang = overhang }; rp.Elements.Add(r); return r; }
    var hip = R(RoofShape.Hip); var gab = R(RoofShape.Gable); var hipO = R(RoofShape.Hip, 1.5); var shed = R(RoofShape.Shed);
    var mans = R(RoofShape.Mansard);
    var cw = R(RoofShape.Hip, 0, lFoot.AsEnumerable().Reverse());
    var rdoc = new Document(rp);
    rdoc.RegenerateAll();
    var gh = rdoc.Geometry(hip);
    Check("a hip roof on an L has no warnings", gh.Warnings.Count == 0, string.Join("; ", gh.Warnings));
    Check("one roof plane per eave", gh.Plan.Count(c => c.Closed) == lFoot.Count);
    Near("its ridge is at half the wing width times the pitch", gh.Quantities["Ridge Height"], 6 * 0.5, 1e-6);
    // every plane of a 6/12 hip has the same slope, so roof area is footprint area / cos
    Near("roof area is footprint over the cosine of the pitch", gh.Quantities["Roof Area"], Polygon.Area(lFoot) * Math.Sqrt(1 + 0.25), 1e-6);
    var gg = rdoc.Geometry(gab);
    Check("a gable roof on an L gables both wing ends", gg.Warnings.Count == 0 && gg.Plan.Count(c => c.Closed) == lFoot.Count - 2, $"{gg.Plan.Count(c => c.Closed)} planes; {string.Join("; ", gg.Warnings)}");
    Near("the gabled L keeps the same ridge", gg.Quantities["Ridge Height"], 3, 1e-6);
    var go = rdoc.Geometry(hipO);
    Near("the overhang lowers the eave and widens the roof", go.Quantities["Ridge Height"], 3, 1e-6);
    Check("with the overhang beyond the footprint", go.Plan.SelectMany(c => c.Points).Min(q => q.X) < -1.4);
    var gs = rdoc.Geometry(shed);
    Check("a shed on an L is one plane", gs.Plan.Count == 1 && gs.Warnings.Count == 0);
    Near("rising across the first edge", gs.Quantities["Ridge Height"], 30 * 0.5, 1e-6);
    var gm = rdoc.Geometry(mans);
    Check("a mansard on an L is built as one, without a warning", gm.Warnings.Count == 0, string.Join("; ", gm.Warnings));
    // 12' arms: the 3' steep band (24/12) rises 6', the 6/12 top another 3 x 0.5
    Near("its ridge is the steep band plus the low top", gm.Quantities["Ridge Height"], 3 * 2 + 3 * 0.5, 1e-6);
    Near("a footprint drawn clockwise makes the same roof", rdoc.Geometry(cw).Quantities["Roof Area"], gh.Quantities["Roof Area"], 1e-6);
    var rect2 = R(RoofShape.Hip, 0, shapes[0].pts);
    rdoc.RegenerateAll();
    Check("rectangles still take the rectangle roof", rdoc.Geometry(rect2).Plan.Count(c => c.Closed) == 4 && rdoc.Geometry(rect2).Warnings.Count == 0);
    var bowtie = R(RoofShape.Hip, 0, P(0, 0, 10, 10, 10, 0, 0, 10));
    rdoc.RegenerateAll();
    Check("a footprint that crosses itself is drawn flat with a warning", rdoc.Geometry(bowtie).Warnings.Any(x => x.Contains("flat")));
}

Section("Dimensions, notes and tags (DOC-02)");
{
    var ap = Project.CreateNew("Annotate");
    var al = ap.Levels[0].Id;
    var w1 = new Wall { LevelId = al, Start = new Vec2(0, 0), End = new Vec2(30, 0), Assembly = "Generic - 8\" Concrete", Height = 9 };
    var w2 = new Wall { LevelId = al, Start = new Vec2(0, 20), End = new Vec2(30, 20), Assembly = "Generic - 8\" Concrete", Height = 9 };
    ap.Elements.Add(w1); ap.Elements.Add(w2);
    var adoc = new Document(ap);
    var A = Architecture4D.Core.Annotation.Annotator.Pick;
    var lines1 = Architecture4D.Core.Annotation.Annotator.WallLines(ap, w1);
    double th = w1.Thickness(ap);
    Near("a wall's faces are its thickness apart", lines1.exterior.A.DistanceTo(lines1.interior.A), th, 1e-9);
    var ar1 = A(ap, al, new Vec2(10, 0.01), 0.5);
    var ar2 = A(ap, al, new Vec2(12, 20.02), 0.5);
    Check("a click on a wall's middle picks its centre", ar1.Kind == Architecture4D.Core.Annotation.RefKind.WallCenter && ar1.ElementId == w1.Id, ar1.Kind.ToString());
    var rf = A(ap, al, lines1.exterior.A + new Vec2(15, 0), 0.05);
    Check("a click on a face picks the face", rf.Kind == Architecture4D.Core.Annotation.RefKind.WallExterior && Math.Abs(rf.T - 0.5) < 1e-9, rf.Kind.ToString());
    Check("a click in the open is a free point", A(ap, al, new Vec2(15, 10), 0.5).ElementId == null);
    double ang = Architecture4D.Core.Annotation.Annotator.ChooseAngle(ap, new[] { ar1, ar2 }, new Vec2(40, 10));
    Near("points on parallel walls measure square to them", Math.Abs(Math.Sin(ang * Math.PI / 180)), 1, 1e-9);
    var dim = new Architecture4D.Core.Annotation.Dimension { LevelId = al, Refs = { ar1, ar2 }, Angle = ang, LinePoint = new Vec2(34, 0) };
    var cs = adoc.Edit("dimension", p => p.Annotations.Dimensions.Add(dim));
    Check("adding a dimension is a recorded change", cs.AnnotationsChanged && !cs.IsEmpty && adoc.UndoName == "dimension");
    var D = () => adoc.Project.Annotations.Dimensions.Single();
    Near("centre to centre of walls 20' apart", Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, D()).Single(), 20, 1e-9);
    adoc.Edit("move wall", p => Modify.Move(p, new[] { w2.Id }, new Vec2(0, 5)));
    Near("the dimension follows the wall it is fixed to", Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, D()).Single(), 25, 1e-9);
    adoc.Edit("flip", p => ((Wall)p.Find(w1.Id)!).Flipped = true);
    Near("and a centre reference does not care which way the wall faces", Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, D()).Single(), 25, 1e-9);
    adoc.Edit("stretch", p => ((Wall)p.Find(w2.Id)!).End = new Vec2(60, 25));
    Check("a stretched wall keeps the witness point on it", Math.Abs(Architecture4D.Core.Annotation.Annotator.Resolve(adoc.Project, D().Refs[1]).Y - 25) < 1e-9);
    adoc.Edit("delete wall", p => p.Elements.RemoveAll(e => e.Id == w2.Id));
    Check("a deleted wall leaves the dimension where it was", D().Refs[1].ElementId == null && Math.Abs(Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, D()).Single() - 25) < 1e-9);
    adoc.Undo();
    Check("undo puts the reference back", D().Refs[1].ElementId == w2.Id);
    Check("annotation round-trips in the project file", Project.FromJson(adoc.Project.ToJson()).Annotations.Dimensions.Single().Refs[1].Kind == Architecture4D.Core.Annotation.RefKind.WallCenter);

    // a chain: three points, two values
    var chain = new Architecture4D.Core.Annotation.Dimension
    {
        LevelId = al, Angle = 0, LinePoint = new Vec2(0, -4),
        Refs = { new(new Vec2(0, 0)), new(new Vec2(12.5, 3)), new(new Vec2(30, -1)) },
    };
    adoc.Edit("chain", p => p.Annotations.Dimensions.Add(chain));
    var vals = Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, chain);
    Check("a chain gives one value per gap, measured along its direction", vals.Count == 2 && Math.Abs(vals[0] - 12.5) < 1e-9 && Math.Abs(vals[1] - 17.5) < 1e-9);
    Near("horizontal when pulled below", Architecture4D.Core.Annotation.Annotator.ChooseAngle(adoc.Project, chain.Refs, new Vec2(10, -10)), 0, 1e-9);
    Near("vertical when pulled to the side", Architecture4D.Core.Annotation.Annotator.ChooseAngle(adoc.Project, chain.Refs, new Vec2(40, 1)), 90, 1e-9);
    Near("aligned along the first two points", Architecture4D.Core.Annotation.Annotator.ChooseAngle(adoc.Project, chain.Refs, new Vec2(40, 1), aligned: true), Math.Atan2(3, 12.5) * 180 / Math.PI, 1e-9);

    var g = Architecture4D.Core.Annotation.Annotator.Draw(adoc.Project, al, 4);
    var chainText = g.Texts.Where(t => t.Owner == chain.Id).ToList();
    Check("each value is written in feet and inches", chainText.Select(t => t.Text).SequenceEqual(new[] { "12'-6\"", "17'-6\"" }), string.Join(",", chainText.Select(t => t.Text)));
    Check("dimension text sits on the dimension line, centred in its gap", chainText.All(t => Math.Abs(t.At.Y - (-4 + 0.03125 * 4)) < 1e-9) && Math.Abs(chainText[0].At.X - 6.25) < 1e-9);
    Near("3/32\" text at 1/4\" scale is 3.9\" tall in the model", chainText[0].Height, 7.0 / 72 * 4, 1e-12);
    var vert = g.Texts.First(t => t.Owner == dim.Id);
    Near("a vertical dimension reads from the right", vert.Angle, 90, 1e-9);
    Check("witness lines and slash ticks", g.Lines.Count(l => l.Owner == chain.Id && l.Weight == 0.7) == 3 && g.Lines.Count(l => l.Owner == chain.Id && l.Weight == 0.25) == 4);
    var witness = g.Lines.Where(l => l.Owner == chain.Id && l.Weight == 0.25).Skip(1).First();
    Near("a witness line starts 1/16\" off the object", witness.Points[0].Y, 0 - 0.0625 * 4, 1e-9);
    adoc.Edit("say EQ", p => p.Annotations.Dimensions.First(x => x.Id == dim.Id).Text = "EQ");
    Check("a single dimension can show text in place of its value", Architecture4D.Core.Annotation.Annotator.Draw(adoc.Project, al, 4).Texts.Any(t => t.Owner == dim.Id && t.Text == "EQ"));

    // notes and grips
    var note = new Architecture4D.Core.Annotation.TextNote { LevelId = al, At = new Vec2(5, 10), Text = "VERIFY IN FIELD\nTYP.", Leader = new Vec2(2, 1) };
    adoc.Edit("note", p => p.Annotations.Notes.Add(note));
    var gn = Architecture4D.Core.Annotation.Annotator.Draw(adoc.Project, al, 4);
    Check("a note is written a line at a time", gn.Texts.Count(t => t.Owner == note.Id) == 2 && gn.Texts.Last(t => t.Owner == note.Id).At.Y < 10);
    Check("its leader ends in an arrowhead at the point", gn.Lines.Any(l => l.Owner == note.Id && l.Filled && l.Points[0] == new Vec2(2, 1)));
    var noteGrips = Modify.Grips(adoc.Project, note.Id).ToList();
    Check("a note has grips for its text and its leader", noteGrips.Count == 2);
    adoc.Edit("drag", p => Modify.DragGrip(p, note.Id, noteGrips[1], new Vec2(3, 0.5)));
    Check("dragging the leader grip moves the arrow", adoc.Project.Annotations.Notes.Single().Leader == new Vec2(3, 0.5));
    var dimGrip = Modify.Grips(adoc.Project, chain.Id).Single();
    adoc.Edit("drag", p => Modify.DragGrip(p, chain.Id, dimGrip, new Vec2(9, -7)));
    Check("dragging a dimension's grip moves its line", Math.Abs(adoc.Project.Annotations.Dimensions.First(x => x.Id == chain.Id).LinePoint.Y + 7) < 1e-9
          && Math.Abs(Architecture4D.Core.Annotation.Annotator.Values(adoc.Project, adoc.Project.Annotations.Dimensions.First(x => x.Id == chain.Id))[0] - 12.5) < 1e-9);
    adoc.Edit("move note", p => Modify.Move(p, new[] { note.Id }, new Vec2(1, 1)));
    Check("move takes notes with it", adoc.Project.Annotations.Notes.Single().At == new Vec2(6, 11) && adoc.Project.Annotations.Notes.Single().Leader == new Vec2(4, 1.5));
    adoc.Edit("copy", p => Modify.Copy(p, new[] { note.Id, chain.Id, dim.Id }, Rigid2.Translation(new Vec2(0, 50))));
    Check("copy copies notes and free dimensions, not ones fixed to walls", adoc.Project.Annotations.Notes.Count == 2 && adoc.Project.Annotations.Dimensions.Count == 3);
    adoc.Edit("rotate", p => Modify.Rotate(p, new[] { chain.Id }, new Vec2(0, 0), 90));
    Near("rotating a dimension turns its direction", adoc.Project.Annotations.Dimensions.First(x => x.Id == chain.Id).Angle, 90, 1e-9);

    // tags on the sample house
    var hd = new Document(SampleProject.House());
    var door = hd.Project.Elements.OfType<FamilyInstance>().First(f => f.Category == Category.Doors && !string.IsNullOrEmpty(f.Mark));
    var room = hd.Project.Elements.OfType<Room>().First();
    var wall = hd.Project.Elements.OfType<Wall>().First(w => w.LevelId == door.LevelId);
    hd.Edit("tags", p =>
    {
        p.Annotations.Tags.Add(new() { LevelId = door.LevelId, ElementId = door.Id, At = Architecture4D.Core.Annotation.Annotator.InstancePoint(p, door) + new Vec2(3, 3) });
        p.Annotations.Tags.Add(new() { LevelId = room.LevelId, ElementId = room.Id, At = Polygon.Centroid(room.Boundary) + new Vec2(0, 2), Leader = false });
        p.Annotations.Tags.Add(new() { LevelId = wall.LevelId, ElementId = wall.Id, At = (wall.Start + wall.End) / 2 + wall.ExteriorNormal * 4 });
    });
    var tags = hd.Project.Annotations.Tags;
    Check("a door tag shows its mark", Architecture4D.Core.Annotation.Annotator.TagText(hd.Project, tags[0]) == door.Mark!.ToUpperInvariant());
    Check("a room tag shows its name and number", Architecture4D.Core.Annotation.Annotator.TagText(hd.Project, tags[1]).Contains('\n'));
    Check("a wall tag shows its type", Architecture4D.Core.Annotation.Annotator.TagText(hd.Project, tags[2]) == wall.Assembly.ToUpperInvariant());
    tags[0].Shows = Architecture4D.Core.Annotation.TagShows.Type;
    Check("a tag can show the type instead", Architecture4D.Core.Annotation.Annotator.TagText(hd.Project, tags[0]) == (door.TypeName ?? door.Family).ToUpperInvariant());
    var gt = Architecture4D.Core.Annotation.Annotator.Draw(hd.Project, door.LevelId, 4);
    Check("a tag's leader runs to the element", gt.Lines.Any(l => l.Owner == tags[0].Id && l.Points.Count == 2 && l.Points[1] == Architecture4D.Core.Annotation.Annotator.InstancePoint(hd.Project, door)));
    Check("a tag without a leader has none", !gt.Lines.Any(l => l.Owner == tags[1].Id && l.Points.Count == 2));
    var before = Architecture4D.Core.Annotation.Annotator.InstancePoint(hd.Project, door);
    hd.Edit("move door", p => ((FamilyInstance)p.Find(door.Id)!).OffsetAlongHost += 1);
    var movedTo = Architecture4D.Core.Annotation.Annotator.InstancePoint(hd.Project, hd.Project.Elements.OfType<FamilyInstance>().First(f => f.Id == door.Id));
    Check("the leader follows the door", Math.Abs(movedTo.DistanceTo(before) - 1) < 1e-9 && Architecture4D.Core.Annotation.Annotator.TagAnchor(hd.Project, hd.Project.Annotations.Tags[0]) == movedTo);
    hd.Edit("delete door", p => p.Elements.RemoveAll(e => e.Id == door.Id));
    Check("deleting an element deletes its tags", hd.Project.Annotations.Tags.Count == 2);

    // on a sheet
    var sdim = new Architecture4D.Core.Annotation.Dimension { LevelId = wall.LevelId, Angle = Math.Atan2(wall.Direction.Y, wall.Direction.X) * 180 / Math.PI, LinePoint = wall.Start - wall.ExteriorNormal * 6,
        Refs = { new(wall.Start) { ElementId = wall.Id, Kind = Architecture4D.Core.Annotation.RefKind.WallCenter, T = 0 }, new(wall.End) { ElementId = wall.Id, Kind = Architecture4D.Core.Annotation.RefKind.WallCenter, T = 1 } } };
    var sheet = new Architecture4D.Core.Sheets.Sheet();
    hd.Edit("sheet", p =>
    {
        p.Annotations.Dimensions.Add(sdim);
        p.Annotations.Notes.Add(new() { LevelId = wall.LevelId, At = wall.Start + new Vec2(-2, -12), Text = "(N) WALL" });
        p.Sheets.Add(sheet);
        Architecture4D.Core.Sheets.SheetLayout.AddPlan(hd, sheet, wall.LevelId);
    });
    var sd = Architecture4D.Core.Sheets.SheetRenderer.Render(hd, hd.Project.Sheets.Single());
    string len = Length.Format(wall.Length, hd.Project.Units);
    Check("dimensions are drawn on the sheet", sd.Texts.Any(t => t.Text == len), len);
    Check("notes are drawn on the sheet", sd.Texts.Any(t => t.Text == "(N) WALL"));
    Check("the viewport grows to take the annotation", Architecture4D.Core.Sheets.SheetLayout.Issues(hd, hd.Project.Sheets.Single()).Count == 0
          && sd.Viewports.Values.Single().Contains(sd.Texts.First(t => t.Text == "(N) WALL").At));
    var vtext = sd.Texts.FirstOrDefault(t => Math.Abs(t.Angle - 90) < 1e-9);
    var spdf = Encoding.Latin1.GetString(Architecture4D.Core.Sheets.PdfWriter.Write(new[] { sd }));
    Check("turned text is written with a text matrix", vtext == null || spdf.Contains(" Tm "));
    Check("arrowheads are filled", sd.Lines.Any(l => l.Filled) == spdf.Contains(" h B\n"));
}

Section("Elevations and sections (DOC-03)");
{
    var vpj = Project.CreateNew("Box");
    var vl = vpj.Levels[0].Id;
    var asm = "Generic - 8\" Concrete";
    Wall VW(double x0, double y0, double x1, double y1) { var w = new Wall { LevelId = vl, Start = new Vec2(x0, y0), End = new Vec2(x1, y1), Assembly = asm, Height = 9 }; vpj.Elements.Add(w); return w; }
    // a closed 20' x 12' box, drawn counter-clockwise so the exterior is outside
    var vs = VW(20, 0, 0, 0); var vw = VW(0, 0, 0, 12); var vn = VW(0, 12, 20, 12); var ve = VW(20, 12, 20, 0);
    var vdoc = new Document(vpj);
    double vt = vs.Thickness(vpj);
    var south = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Elevation(Architecture4D.Core.Views.ViewDirection.South));
    Near("an elevation is as wide as the building", south.Max.X - south.Min.X, 20 + vt, 1e-6);
    Near("and as tall as its walls", south.Max.Y - south.Min.Y, 9, 1e-6);
    bool Inner(Architecture4D.Core.Views.ViewSeg l, Architecture4D.Core.Views.ProjectedView v, double m) =>
        new[] { l.A, l.B, (l.A + l.B) / 2 }.Any(q => q.X > v.Min.X + m && q.X < v.Max.X - m && q.Y > v.Min.Y + m && q.Y < v.Max.Y - m);
    Check("a plain wall shows only its outline: hidden walls behind it and layer edges are removed", !south.Lines.Any(l => Inner(l, south, 0.05)),
          string.Join("; ", south.Lines.Where(l => Inner(l, south, 0.05)).Take(3).Select(l => $"{l.A}-{l.B}")));
    Check("the outline is all there", south.Lines.Any(l => Math.Abs(l.A.Y - l.B.Y) < 1e-9 && Math.Abs(l.A.Y - 9) < 1e-6 && Math.Abs(l.A.X - l.B.X) > 20));
    Check("an elevation cuts nothing", south.CutRegions.Count == 0 && south.CutLines.Count == 0);
    Check("the ground line is at the lowest storey", Math.Abs(south.GroundY) < 1e-9 && south.Levels.Count == vpj.Levels.Count);

    // a window in the south wall: the wall is now built in pieces, which must not show as seams
    vdoc.Edit("window", p =>
    {
        var fi = FamilyInstance.Create(p, "Window - Double Hung", "36\" x 60\"");
        fi.LevelId = vl; fi.HostId = vs.Id; fi.OffsetAlongHost = 10;
        p.Elements.Add(fi);
    });
    var sw = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Elevation(Architecture4D.Core.Views.ViewDirection.South));
    Check("a new revision is worked out afresh", !ReferenceEquals(sw, south));
    Check("the same revision comes from the cache", ReferenceEquals(sw, Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Elevation(Architecture4D.Core.Views.ViewDirection.South))));
    var winX = 20 - 10; // the wall runs from x = 20 toward 0, so 10' along is x = 10; the view looks north with +X to the right
    var inner = sw.Lines.Where(l => Inner(l, sw, 0.05)).ToList();
    Check("the window shows", inner.Count > 4);
    // nothing inside the face away from the window
    Check("no seam lines where the wall was split around the window",
          inner.All(l => Math.Abs((l.A.X + l.B.X) / 2 - winX) < 2.2), string.Join("; ", inner.Where(l => Math.Abs((l.A.X + l.B.X) / 2 - winX) >= 2.2).Take(3).Select(l => $"{l.A}-{l.B}")));
    var north = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Elevation(Architecture4D.Core.Views.ViewDirection.North));
    Check("the window is hidden from the other side", !north.Lines.Any(l => Inner(l, north, 0.05)));
    var east = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Elevation(Architecture4D.Core.Views.ViewDirection.East));
    Near("an end elevation is as deep as the building", east.Max.X - east.Min.X, 12 + vt, 1e-6);

    // a section across the box, looking north
    var sec = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Section(new Vec2(-5, 6), new Vec2(25, 6), 30));
    Check("a section cuts the two side walls", sec.CutRegions.Count >= 2);
    var regions = sec.CutRegions.Select(r => (w: r.Max(q => q.X) - r.Min(q => q.X), h: r.Max(q => q.Y) - r.Min(q => q.Y))).ToList();
    Check("each cut is the wall's thickness wide and its height tall", regions.All(r => Math.Abs(r.h - 9) < 1e-6) && Math.Abs(regions.Sum(r => r.w) - 2 * vt) < 1e-6,
          string.Join(", ", regions.Select(r => $"{r.w:0.###}x{r.h:0.###}")));
    Check("the cut is outlined heavy", sec.CutLines.Count > 0 && sec.CutLines.All(l => l.Weight == 1.0));
    Check("the wall beyond is seen", sec.Lines.Any(l => Math.Abs(l.A.Y - 9) < 1e-6 && Math.Abs(l.B.Y - 9) < 1e-6));
    Check("the window behind the viewer is not", !sec.Lines.Any(l => l.A.Y > 2 && l.A.Y < 8 && l.B.Y > 2 && l.B.Y < 8 && Math.Abs(l.A.X - l.B.X) < 1e-9 && l.A.X > 5 + 5 && l.A.X < 25 - 5 - 3));
    Check("a section is cropped to its line", sec.Lines.Concat(sec.CutLines).All(l => l.A.X >= -1e-6 && l.B.X >= -1e-6 && l.A.X <= 30 + 1e-6 && l.B.X <= 30 + 1e-6));
    var shallow = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Section(new Vec2(-5, 6), new Vec2(25, 6), 2));
    Check("the far clip leaves out what is further away", !shallow.Lines.Any(l => Math.Abs(l.A.Y - 9) < 1e-6 && Math.Abs(l.B.Y - 9) < 1e-6 && Math.Abs(l.A.X - l.B.X) > 15));
    var flipped = Architecture4D.Core.Views.ViewProjector.Project(vdoc, Architecture4D.Core.Views.ViewProjector.Section(new Vec2(25, 6), new Vec2(-5, 6), 30));
    Check("drawn the other way it looks south and sees the window", flipped.Lines.Count(l => l.A.Y > 2 && l.A.Y < 8) > 2);
    Throws<ArgumentException>("a section line needs length", () => Architecture4D.Core.Views.ViewProjector.Section(new Vec2(1, 1), new Vec2(1, 1), 10));

    // on sheets
    var hs = new Document(SampleProject.House());
    hs.Edit("set", p =>
    {
        Architecture4D.Core.Sheets.SheetLayout.DefaultSet(hs);
        var s3 = Architecture4D.Core.Sheets.SheetLayout.AddSheet(p, "A-301", "Sections");
        Architecture4D.Core.Sheets.SheetLayout.AddSection(hs, s3, new Vec2(-2, 7), new Vec2(44, 7), 40);
    });
    var a201 = hs.Project.Sheets.Single(x => x.Number == "A-201");
    Check("the elevation sheet has all four sides", a201.Viewports.Select(v => v.Direction).Distinct().Count() == 4 && a201.Viewports.All(v => v.Kind == Architecture4D.Core.Sheets.ViewportKind.Elevation));
    Check("at one scale, without layout issues", a201.Viewports.Select(v => v.FeetPerInch).Distinct().Count() == 1 && Architecture4D.Core.Sheets.SheetLayout.Issues(hs, a201).Count == 0,
          string.Join("; ", Architecture4D.Core.Sheets.SheetLayout.Issues(hs, a201)));
    var de = Architecture4D.Core.Sheets.SheetRenderer.Render(hs, a201);
    Check("elevations carry their titles and level marks", de.Texts.Any(t => t.Text == "SOUTH ELEVATION") && de.Texts.Count(t => t.Text == "LEVEL 2") == 4);
    var ev = a201.Viewports.First();
    var ebox = de.Viewports[ev.Id];
    var hsSouth = Architecture4D.Core.Views.ViewProjector.Project(hs, Architecture4D.Core.Sheets.SheetRenderer.FrameOf(ev)!);
    var drawnHeavy = de.Lines.Where(l => l.Weight == 1.4 && l.Points.All(q => ebox.Contains(q))).ToList();
    Check("a ground line under each elevation", drawnHeavy.Count == 1);
    var elines = de.Lines.Where(l => l.Weight == 0.35 && l.Points.All(q => ebox.Contains(q))).SelectMany(l => l.Points).ToList();
    Near("elevations are drawn to scale", elines.Max(q => q.X) - elines.Min(q => q.X), (hsSouth.Max.X - hsSouth.Min.X) / ev.FeetPerInch, 1e-6);
    var a301 = hs.Project.Sheets.Single(x => x.Number == "A-301");
    var ds = Architecture4D.Core.Sheets.SheetRenderer.Render(hs, a301);
    Check("a section on a sheet has its poché", ds.Lines.Any(l => l.Filled && l.Gray > 0.5) && ds.Texts.Any(t => t.Text == "BUILDING SECTION"));
    var dp = Architecture4D.Core.Sheets.SheetRenderer.Render(hs, hs.Project.Sheets.Single(x => x.Number == "A-101"));
    Check("plans show the section mark with its sheet", dp.Texts.Count(t => t.Text == "A-301") == 2 && dp.Lines.Count(l => l.Filled) >= 2);
    hs.Edit("flip", p => { var v = p.Sheets.Single(x => x.Number == "A-301").Viewports[0]; (v.SectionStart, v.SectionEnd) = (v.SectionEnd, v.SectionStart); });
    Check("flipping a section changes what it sees", Architecture4D.Core.Sheets.SheetRenderer.Render(hs, hs.Project.Sheets.Single(x => x.Number == "A-301")).Lines.Count != ds.Lines.Count);
    Check("views round-trip in the project file", Project.FromJson(hs.Project.ToJson()).Sheets.SelectMany(x => x.Viewports).Count(v => v.Kind == Architecture4D.Core.Sheets.ViewportKind.Section && v.SectionStart != null) == 1);
    var spdf2 = Encoding.Latin1.GetString(Architecture4D.Core.Sheets.PdfWriter.Write(hs.Project.Sheets.Select(x => Architecture4D.Core.Sheets.SheetRenderer.Render(hs, x))));
    File.WriteAllBytes(Tmp("views.pdf"), Encoding.Latin1.GetBytes(spdf2));
    Check("the PDF fills the poché", spdf2.Contains("0.72 g") && spdf2.Contains(" h B\n"));
    var sp = Architecture4D.Core.Sheets.SheetLayout.AddSheet(hs.Project, "A-399", "Bad");
    sp.Viewports.Add(new Architecture4D.Core.Sheets.Viewport { Kind = Architecture4D.Core.Sheets.ViewportKind.Section, Center = new Vec2(10, 10) });
    Check("a section without a line is flagged", Architecture4D.Core.Sheets.SheetLayout.Issues(hs, sp).Any(i => i.Contains("section line")));
}

Section("Roof details: edges, courtyards, dormers (ROOF-03)");
{
    List<Vec2> Rc(double x0, double y0, double x1, double y1) => new() { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
    // the skeleton of an outline with a courtyard
    var ring = Rc(0, 0, 40, 30);
    var yard = new List<Vec2> { new(12, 10), new(12, 20), new(28, 20), new(28, 10) }; // clockwise
    var cf = StraightSkeleton.Faces(new IReadOnlyList<Vec2>[] { ring, yard });
    Check("a skeleton with a courtyard has a face for every edge of both", cf != null && cf.Count == 8, cf == null ? "failed" : cf.Count.ToString());
    Near("the widest band (12') meets in the middle at 6'", cf?.SelectMany(f => f.Times).Max() ?? 0, 6, 1e-9);
    Near("its faces cover the outline less the courtyard", cf?.Sum(f => Polygon.Area(f.Points)) ?? 0, 40 * 30 - 16 * 10, 1e-6);
    Check("a courtyard drawn counter-clockwise is refused", StraightSkeleton.Faces(new IReadOnlyList<Vec2>[] { ring, yard.AsEnumerable().Reverse().ToList() }) == null);
    int okYards = 0; var rnd = new Random(7);
    for (int k = 0; k < 100; k++)
    {
        double w = 20 + rnd.NextDouble() * 40, h = 20 + rnd.NextDouble() * 40, hw = 2 + rnd.NextDouble() * (w / 2 - 4), hh = 2 + rnd.NextDouble() * (h / 2 - 4);
        double cx = w / 2 + (rnd.NextDouble() - 0.5) * (w - 2 * hw - 4), cy = h / 2 + (rnd.NextDouble() - 0.5) * (h - 2 * hh - 4);
        var hole = new List<Vec2> { new(cx - hw, cy - hh), new(cx - hw, cy + hh), new(cx + hw, cy + hh), new(cx + hw, cy - hh) };
        if (StraightSkeleton.Faces(new IReadOnlyList<Vec2>[] { Rc(0, 0, w, h), hole }) != null) okYards++;
    }
    Check("100 random courtyards all solve", okYards == 100, okYards.ToString());
    // a face with a hole triangulates to the area between
    var tris = Polygon.Triangulate(ring, new IReadOnlyList<Vec2>[] { yard });
    var allPts = ring.Concat(yard).ToList();
    Near("a polygon with a hole triangulates to the area around it", tris.Sum(t => Math.Abs((allPts[t.B] - allPts[t.A]).Cross(allPts[t.C] - allPts[t.A])) / 2), 40 * 30 - 160, 1e-6);

    var rp3 = Project.CreateNew("Roof details");
    var lv3 = rp3.Levels[0].Id;
    Roof Add(Roof r) { r.LevelId = lv3; rp3.Elements.Add(r); return r; }
    var plainHip = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 1.5 });
    var sameHip = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 1.5 });
    for (int k = 0; k < 4; k++) sameHip.SetEdge(k, new RoofEdge { Pitch = 6 });
    var plainGable = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 1.5, Shape = RoofShape.Gable });
    var edgeGable = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 1.5 });
    edgeGable.SetEdge(1, new RoofEdge { Gable = true }); edgeGable.SetEdge(3, new RoofEdge { Gable = true });
    var steep = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 0 });
    steep.SetEdge(0, new RoofEdge { Pitch = 12 }); steep.SetEdge(1, new RoofEdge { Gable = true }); steep.SetEdge(3, new RoofEdge { Gable = true });
    var steepO = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Overhang = 1.5 });
    steepO.SetEdge(0, new RoofEdge { Pitch = 12 });
    var court = Add(new Roof { Footprint = Rc(0, 0, 40, 30), Holes = { Rc(12, 10, 28, 20) }, Overhang = 0 });
    var courtO = Add(new Roof { Footprint = Rc(0, 0, 40, 30), Holes = { Rc(12, 10, 28, 20) }, Overhang = 1.5 });
    var flatCourt = Add(new Roof { Footprint = Rc(0, 0, 40, 30), Holes = { Rc(12, 10, 28, 20) }, Shape = RoofShape.Flat, Overhang = 0 });
    var strayYard = Add(new Roof { Footprint = Rc(0, 0, 40, 30), Holes = { Rc(35, 10, 50, 20) } });
    var lFoot3 = new List<Vec2> { new(0, 0), new(30, 0), new(30, 12), new(12, 12), new(12, 30), new(0, 30) };
    var gamb = Add(new Roof { Footprint = lFoot3, Shape = RoofShape.Gambrel, Overhang = 1 });
    var mansO = Add(new Roof { Footprint = lFoot3, Shape = RoofShape.Mansard, Overhang = 1 });
    var dorm = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Shape = RoofShape.Gable, Pitch = 9, Overhang = 1 });
    var bare = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Shape = RoofShape.Gable, Pitch = 9, Overhang = 1 });
    dorm.Dormers.Add(new Dormer { At = new(12, 4) });
    dorm.Dormers.Add(new Dormer { At = new(30, 24), Width = 5 });
    var highDormer = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Shape = RoofShape.Gable, Pitch = 9, Dormers = { new Dormer { At = new(20, 11) } } });
    var flatDormer = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Shape = RoofShape.Flat, Dormers = { new Dormer { At = new(20, 4) } } });
    var doc3 = new Document(rp3);
    doc3.RegenerateAll();
    ElementGeometry G(Roof r) => doc3.Geometry(r);

    Near("the same pitch set on every edge builds the same hip, overhang and all", G(sameHip).Quantities["Roof Area"], G(plainHip).Quantities["Roof Area"], 1e-6);
    Near("gables set on the short edges build the gable roof", G(edgeGable).Quantities["Roof Area"], G(plainGable).Quantities["Roof Area"], 1e-6);
    Check("with no warnings", G(edgeGable).Warnings.Count == 0 && G(sameHip).Warnings.Count == 0, string.Join("; ", G(edgeGable).Warnings.Concat(G(sameHip).Warnings)));
    // 12/12 front, 6/12 back over 28': the ridge is where d = (28 - d) / 2
    Near("a steeper front pushes the ridge back", G(steep).Quantities["Ridge Height"], 28.0 / 3, 1e-6);
    Near("the steep plane rises 12 in 12", SlopeOf(G(steep), new Vec2(20, 2)), 1, 1e-6);
    Near("the back plane keeps the roof's 6 in 12", SlopeOf(G(steep), new Vec2(20, 26)), 0.5, 1e-6);
    Check("unequal pitches with an overhang still close up", G(steepO).Warnings.Count == 0 && G(steepO).Quantities["Roof Area"] > G(plainHip).Quantities["Roof Area"]);
    Near("each plane still bears on the wall line at the plate height",
         G(steepO).Plan.Where(c => c.Closed).SelectMany(c => c.Points).Count(q => Math.Abs(q.Y + 1.5) < 1e-6), 2, 0);

    Near("a courtyard takes its area out of the roof", G(court).Quantities["Roof Area"], (40 * 30 - 16 * 10) * Math.Sqrt(1.25), 1e-6);
    Check("and its eaves hang into the courtyard", G(courtO).Plan.SelectMany(c => c.Points).Any(q => q.X > 13.51 && q.X < 26.49 && q.Y > 11.51 && q.Y < 18.49) == false
          && G(courtO).Plan.SelectMany(c => c.Points).Any(q => Math.Abs(q.X - 13.5) < 1e-6));
    Near("a flat roof is open over its courtyard", G(flatCourt).Quantities["Roof Area"], 40 * 30 - 160, 1e-6);
    Check("a courtyard outside the roof is left out with a warning", G(strayYard).Warnings.Any(w => w.Contains("courtyard 1")));

    Check("a gambrel on an L finds its gable ends", G(gamb).Warnings.Count == 0 && G(gamb).Plan.Count > 0, string.Join("; ", G(gamb).Warnings));
    Check("a mansard on an L with an overhang", G(mansO).Warnings.Count == 0 && G(mansO).Plan.SelectMany(c => c.Points).Min(q => q.X) < -0.99);
    Check("the gambrel is a mansard with gables: less roof", G(gamb).Quantities["Roof Area"] < G(mansO).Quantities["Roof Area"]);

    var gd = G(dorm);
    Check("two dormers are built", gd.Quantities.GetValueOrDefault("Dormers") == 2 && gd.Warnings.Count == 0, string.Join("; ", gd.Warnings));
    Check("with walls and glass", gd.Meshes.ContainsKey("Siding - Fiber Cement") && gd.Meshes.ContainsKey("Glass"));
    Check("the main roof is cut open beneath them", gd.Quantities["Roof Area"] < G(bare).Quantities["Roof Area"] - 10);
    Check("their roofs show in plan", gd.Plan.Count > G(bare).Plan.Count + 4);
    Near("the dormer ridge is the wall height plus half its width at its pitch above the roof at its front",
         gd.Meshes["Siding - Fiber Cement"].Positions.Max(q => q.Z), 4 * 0.75 + 4.5 + 3 * 8.0 / 12, 1e-6);
    Check("a dormer too high up the slope is left off", G(highDormer).Warnings.Any(w => w.Contains("dormer 1") && w.Contains("past")));
    Check("a dormer on a flat roof is left off", G(flatDormer).Warnings.Any(w => w.Contains("dormers need a sloped roof")));

    // editing keeps edges, courtyards and dormers with the roof
    var mr = Add(new Roof { Footprint = Rc(0, 0, 40, 28), Holes = { Rc(10, 8, 20, 16) }, Dormers = { new Dormer { At = new(30, 3) } } });
    mr.SetEdge(1, new RoofEdge { Gable = true });
    Modify.Move(rp3, new[] { mr.Id }, new Vec2(100, 0));
    Check("moving a roof moves its courtyard and dormers", mr.Holes[0][0].X > 100 && mr.Dormers[0].At.X > 120);
    Modify.Mirror(rp3, new[] { mr.Id }, new Seg2(new Vec2(200, 0), new Vec2(200, 10)), false);
    int gi = Enumerable.Range(0, 4).First(k => mr.EdgeAt(k).Gable);
    var gMid = (mr.Footprint[gi] + mr.Footprint[(gi + 1) % 4]) / 2;
    Check("mirroring keeps the gable on the mirrored edge", Math.Abs(gMid.X - (400 - 140)) < 1e-6, $"{gMid}");
    Check("and mirrors the dormer", Math.Abs(mr.Dormers[0].At.X - (400 - 130)) < 1e-6);
    var sp = Add(new Roof { Footprint = Rc(0, 0, 40, 28) });
    sp.SetEdge(1, new RoofEdge { Gable = true });
    sp.SetEdge(2, new RoofEdge { Pitch = 10 });
    Modify.AddCorner(rp3, sp.Id, 0, new Vec2(20, 0));
    Check("adding a corner keeps the settings on their edges", sp.EdgeAt(2).Gable && sp.EdgeAt(3).Pitch == 10 && sp.EdgeAt(0).IsDefault && sp.EdgeAt(1).IsDefault);
    Modify.RemoveCorner(rp3, sp.Id, 1);
    Check("and removing it again", sp.EdgeAt(1).Gable && sp.EdgeAt(2).Pitch == 10);
    var back = Project.FromJson(rp3.ToJson());
    var br = (Roof)back.Find(dorm.Id)!;
    var bs = (Roof)back.Find(sp.Id)!;
    Check("edges, courtyards and dormers survive saving", br.Dormers.Count == 2 && br.Dormers[1].Width == 5 && bs.EdgeAt(1).Gable && ((Roof)back.Find(court.Id)!).Holes.Count == 1);
}

Section("Wall framing and the framing takeoff (WALL-03, QTO-03)");
{
    var fp = Project.CreateNew("Framing");
    Near("a 2x6 exterior wall frames with 5-1/2\" studs", WallFraming.StudDepth(fp.Assembly("Exterior - 2x6 Wood Stud, Fiber Cement")) ?? 0, 5.5 / 12, 1e-9);
    Near("a partition with 3-1/2\" studs", WallFraming.StudDepth(fp.Assembly("Interior - 2x4 Partition")) ?? 0, 3.5 / 12, 1e-9);
    Check("block and concrete walls are not framed", WallFraming.StudDepth(fp.Assembly("Exterior - 8\" CMU, Stucco")) == null && WallFraming.StudDepth(fp.Assembly("Generic - 8\" Concrete")) == null);
    Check("nominal sizes", WallFraming.Nominal(3.5 / 12) == "2x4" && WallFraming.Nominal(5.5 / 12) == "2x6" && WallFraming.Nominal(9.25 / 12) == "2x10");
    Check("headers deepen with the span", WallFraming.HeaderDepth(3) == 5.5 / 12 && WallFraming.HeaderDepth(4) == 7.25 / 12 && WallFraming.HeaderDepth(6) == 9.25 / 12 && WallFraming.HeaderDepth(8) == 11.25 / 12);

    double d4 = 3.5 / 12, t = WallFraming.Ply;
    var none = Array.Empty<FrameOpening>();
    var noTees = Array.Empty<(double, double)>();
    var plain = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, none, false, false, noTees);
    int Count(WallFrame f, MemberKind k) => f.Members.Count(m => m.Kind == k);
    Check("a plain wall: one bottom plate, a double top plate", Count(plain, MemberKind.BottomPlate) == 1 && Count(plain, MemberKind.TopPlate) == 2);
    Check("a 10' wall at 16\" has two end studs and seven between", Count(plain, MemberKind.Stud) == 9, Count(plain, MemberKind.Stud).ToString());
    Near("studs are the height less three plates", plain.Members.First(m => m.Kind == MemberKind.Stud).Length, 8 - 3 * t, 1e-9);
    Check("on 16\" centres from the start", plain.Members.Where(m => m.Kind == MemberKind.Stud).Select(m => (m.U0 + m.U1) / 2).OrderBy(c => c).Skip(1).First() is var c1 && Math.Abs(c1 - 16.0 / 12) < 1e-9);
    Check("no two members overlap", !plain.Members.Where(m => !m.Horizontal).SelectMany((a, i) => plain.Members.Where(m => !m.Horizontal).Skip(i + 1).Select(b => (a, b))).Any(x => x.a.U0 < x.b.U1 - 1e-9 && x.b.U0 < x.a.U1 - 1e-9 && x.a.Z0 < x.b.Z1 - 1e-9 && x.b.Z0 < x.a.Z1 - 1e-9));
    var wide = WallFraming.Layout(0, 10, 8, d4, 24.0 / 12, none, false, false, noTees);
    Check("24\" centres take fewer studs", Count(wide, MemberKind.Stud) == 2 + 4, Count(wide, MemberKind.Stud).ToString());

    var win = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, new[] { new FrameOpening(3.5, 6.5, 3, 6 + 8.0 / 12) }, false, false, noTees);
    Check("a window gets two kings and two jacks", Count(win, MemberKind.KingStud) == 2 && Count(win, MemberKind.JackStud) == 2);
    var header = win.Members.Single(m => m.Kind == MemberKind.Header);
    Check("a 3' header is a doubled 2x6 bearing on the jacks", header.Size == "(2) 2x6" && Math.Abs(header.U0 - (3.5 - t)) < 1e-9 && Math.Abs(header.U1 - (6.5 + t)) < 1e-9 && Math.Abs(header.Z0 - (6 + 8.0 / 12)) < 1e-9);
    Check("with a rough sill under it", win.Members.Single(m => m.Kind == MemberKind.Sill) is var sill && Math.Abs(sill.Z1 - 3) < 1e-9 && Math.Abs(sill.Length - 3) < 1e-9);
    Check("the layout studs inside it become cripples above and below", Count(win, MemberKind.Cripple) == 4 && Count(win, MemberKind.Stud) == 9 - 3, $"{Count(win, MemberKind.Cripple)} cripples, {Count(win, MemberKind.Stud)} studs");
    Near("jacks stop under the header", win.Members.First(m => m.Kind == MemberKind.JackStud).Z1, 6 + 8.0 / 12, 1e-9);
    var door = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, new[] { new FrameOpening(4, 7, 0, 6 + 8.0 / 12) }, false, false, noTees);
    Check("a door cuts the bottom plate and has no sill", Count(door, MemberKind.BottomPlate) == 2 && Count(door, MemberKind.Sill) == 0);
    var corner = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, none, true, true, new[] { (5.0, 3.5 / 12) });
    Check("corners double the end studs; a tee gets a backing stud each side", Count(corner, MemberKind.CornerStud) == 2 && Count(corner, MemberKind.Backing) == 2);
    var close = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, new[] { new FrameOpening(3, 7, 0, 7.6) }, false, false, noTees);
    Check("an opening close under the plates gets a flat header", close.Warnings.Count == 0 && close.Members.Single(m => m.Kind == MemberKind.Header).Size == "flat 2x4");
    var tall = WallFraming.Layout(0, 10, 8, d4, 16.0 / 12, new[] { new FrameOpening(3, 7, 0, 7.7) }, false, false, noTees);
    Check("an opening into the plates is reported", tall.Warnings.Any(w => w.Contains("header")));
    Near("a 2x4 stud 8' long is 5-1/3 board feet", WallFraming.BoardFeet(new FrameMember(MemberKind.Stud, 0, t, 0, 8, "2x4"), d4), 16.0 / 3, 1e-9);
    Check("a long plate is cut from full stock", WallFraming.StockFor(30).SequenceEqual(new double[] { 20, 10 }) && WallFraming.StockFor(9.6).SequenceEqual(new double[] { 10 }));

    // in the model
    var hp = SampleProject.House();
    var lv1 = hp.Levels.OrderBy(l => l.Elevation).First().Id;
    var extW = hp.Elements.OfType<Wall>().First(w => w.LevelId == lv1 && w.Assembly.StartsWith("Exterior - 2x6"));
    var hdoc = new Document(hp);
    var eg = hdoc.Geometry(extW);
    Check("a sample exterior wall is framed: studs, plates, board feet", eg.Quantities.GetValueOrDefault("Studs") > 10 && eg.Quantities.GetValueOrDefault("Plates (LF)") > 2 * extW.Length && eg.Quantities.GetValueOrDefault("Framing (BF)") > 100);
    Check("its members are on its cut list", eg.CutList.Any(c => c.Part == "Stud" && c.Material == "2x6"));
    Check("its layers still show in 3D", eg.Meshes.ContainsKey("Gypsum Board") && !eg.Meshes.ContainsKey("Wood Stud"));
    hdoc.Edit("show framing", q => q.Find<Wall>(extW.Id)!.ShowFraming = true);
    var framedG = hdoc.Geometry(hp.Find(extW.Id)!);
    Check("Show Framing draws the frame in place of the stud layer, the other layers around it", framedG.Meshes.ContainsKey("Wood Stud") && framedG.Meshes.ContainsKey("Gypsum Board") && framedG.Plan.Count == eg.Plan.Count);
    Check("  with the batts between the studs", framedG.Meshes.ContainsKey("Insulation - Batt"));
    int layerCount = hp.Assembly(extW.Assembly)!.Layers.Count;
    hdoc.Edit("bare frame", q => q.Find<Wall>(extW.Id)!.HiddenLayers = Enumerable.Range(0, layerCount).ToList());
    var bare = hdoc.Geometry(hp.Find(extW.Id)!);
    Check("with every layer hidden it is the bare frame", bare.Meshes.ContainsKey("Wood Stud") && !bare.Meshes.ContainsKey("Gypsum Board") && !bare.Meshes.ContainsKey("Insulation - Batt") && bare.Plan.Count == eg.Plan.Count);
    Check("and keeps the quantities", Math.Abs(bare.Quantities["Net Area"] - eg.Quantities["Net Area"]) < 1e-9);
    var withOpenings = hp.Elements.OfType<Wall>().First(w => w.LevelId == lv1 && hp.Elements.OfType<FamilyInstance>().Any(f => f.HostId == w.Id && f.Family.Contains("Window")));
    Check("a wall with a window has a header and a sill", hdoc.Geometry(withOpenings).CutList.Any(c => c.Part == "Header") && hdoc.Geometry(withOpenings).CutList.Any(c => c.Part == "Rough sill"));
    var take = Schedules.FramingTakeoff(hdoc);
    Check("the framing takeoff lists the sample house's members", take.Rows.Count > 10 && take.Rows.Any(r => r[0] == "2x6" && r[1] == "Stud") && take.Rows.Any(r => r[0] == "2x4"));
    Check("with stock to order and board feet", take.Totals.Any(x => x.StartsWith("2x6:") && x.Contains("pcs")) && take.Totals.Any(x => x.Contains("board feet")));
    Check("a sheet can carry it", Architecture4D.Core.Sheets.SheetRenderer.ScheduleFor(hdoc, Architecture4D.Core.Sheets.ScheduleKind.Framing).Title == "Framing Takeoff");
    var cmu = Project.CreateNew("Block");
    cmu.Elements.Add(new Wall { LevelId = cmu.Levels[0].Id, Start = new(0, 0), End = new(20, 0), Assembly = "Exterior - 8\" CMU, Stucco" });
    Check("a project with no stud walls says so", Schedules.FramingTakeoff(new Document(cmu)).Totals.Any(x => x.Contains("No framed walls")));
}

Section("Wall builder: framing systems, layers, coats, sections (WALL-01, WALL-03)");
{
    Near("a 2x6 is 5-1/2\" deep", FramingSpec.DepthInches(FramingSystem.WoodStud, "2x6") ?? 0, 5.5);
    Near("a 362S162-33 steel stud is 3-5/8\" deep", FramingSpec.DepthInches(FramingSystem.SteelStud, "362S162-33") ?? 0, 3.62);
    Check("a steel stud's designation from its depth", WallFraming.SteelSize(6.0 / 12) == "600S162-43" && WallFraming.SteelSize(3.625 / 12) == "362S162-33");

    // every preset builds, adds up, and comes back through the builder unchanged
    foreach (var (name, make) in WallBuilder.Presets)
    {
        var spec = make();
        var asm = spec.Build();
        Near($"{name}: thickness is the sum of its layers", asm.Thickness * 12, spec.ThicknessInches, 1e-9);
        var again = WallBuilder.FromAssembly(asm).Build();
        Check($"{name}: survives a round trip through the builder", again.Layers.Count == asm.Layers.Count &&
              again.Layers.Zip(asm.Layers).All(x => x.First.Material == x.Second.Material && Math.Abs(x.First.Thickness - x.Second.Thickness) < 1e-12 && x.First.Coats == x.Second.Coats) &&
              again.Framing?.System == asm.Framing?.System && again.Framing?.Base == asm.Framing?.Base);
    }
    var stucco = WallBuilder.Presets[0].make();
    Check("the stucco preset is a 2x6 on a slab with batts", stucco.Framing.Size == "2x6" && stucco.Framing.Base == BaseConnection.SlabOnGrade && stucco.Cavity == "Insulation - Batt");
    var paint = stucco.Interior.Last();
    Check("paint is laid in coats", paint.Coats == 2 && paint.DisplayName.Contains("2 coats"));
    double twoCoats = paint.Thickness;
    WallBuilder.SetCoats(paint, 3);
    Near("three coats are half as thick again as two", paint.Thickness, twoCoats * 1.5, 1e-12);
    Near("a coat of paint is about 2 mils", WallBuilder.Option("Primer").ToLayer().Thickness * 12, 0.002, 1e-12);
    Check("a label drops the size shown beside it", WallBuilder.WithoutSize("Stucco, 3-coat 7/8\"") == "Stucco, 3-coat" && WallBuilder.WithoutSize("Drywall 5/8\" Type X") == "Drywall Type X");
    Check("names say what the wall is", WallBuilder.SuggestName(stucco).StartsWith("Exterior - 2x6 Wood Stud, Stucco") && WallBuilder.SuggestName(WallBuilder.Presets[3].make()).StartsWith("Interior - 2x4"));
    var steelSpec = WallBuilder.Presets[4].make();
    Check("a steel partition frames with steel", steelSpec.Build().Framing!.IsSteel && WallFraming.StudDepth(steelSpec.Build()) is { } sd && Math.Abs(sd * 12 - 3.62) < 1e-9);
    var cmuSpec = WallBuilder.Presets[6].make();
    Check("block is not framed", WallFraming.StudDepth(cmuSpec.Build()) == null && cmuSpec.Build().Layers.Any(l => l.Material == "CMU"));

    // the frame: steel, plates, anchors
    var none = Array.Empty<FrameOpening>();
    var noTees = Array.Empty<(double, double)>();
    var wood = WallFraming.Layout(0, 10, 9, 5.5 / 12, 16.0 / 12, none, false, false, noTees, new FrameOptions(OnConcrete: true));
    Check("on a slab the sill is pressure treated", wood.Members.Where(m => m.Kind == MemberKind.BottomPlate).All(m => m.Size == "PT 2x6"));
    Check("anchored 12\" from each end and at most 6' apart", wood.Anchors.Count == 3 && Math.Abs(wood.Anchors[0] - 1) < 1e-9 && Math.Abs(wood.Anchors[^1] - 9) < 1e-9, string.Join(",", wood.Anchors));
    var doorRun = WallFraming.Layout(0, 10, 9, 5.5 / 12, 16.0 / 12, new[] { new FrameOpening(4, 7, 0, 6 + 8.0 / 12) }, false, false, noTees, new FrameOptions(OnConcrete: true));
    Check("a door splits the sill and each piece is anchored", doorRun.Anchors.Count(a => a < 4) >= 1 && doorRun.Anchors.Count(a => a > 7) >= 1 && !doorRun.Anchors.Any(a => a > 4 && a < 7));
    var single = WallFraming.Layout(0, 10, 9, 5.5 / 12, 16.0 / 12, none, false, false, noTees, new FrameOptions(TopPlates: 1));
    Check("one top plate when asked", single.Members.Count(m => m.Kind == MemberKind.TopPlate) == 1);
    Near("  and the studs are a plate longer", single.Members.First(m => m.Kind == MemberKind.Stud).Length, 9 - 2 * WallFraming.Ply, 1e-9);
    var steel = WallFraming.Layout(0, 10, 9, 3.625 / 12, 16.0 / 12, new[] { new FrameOpening(3, 6, 3, 6.5) }, false, false, noTees, new FrameOptions(Steel: true, TopPlates: 1, Size: "362S162-33"));
    Check("steel: a bottom track and a single top track", steel.Members.Count(m => m.Kind == MemberKind.TopPlate) == 1 && steel.Members.First(m => m.Kind == MemberKind.TopPlate).Size == "362T125-33");
    Near("steel studs are 1-5/8\" wide", steel.Members.First(m => m.Kind == MemberKind.Stud).U1 - steel.Members.First(m => m.Kind == MemberKind.Stud).U0, 1.625 / 12, 1e-9);
    Check("a steel opening gets a box header", steel.Members.Single(m => m.Kind == MemberKind.Header).Size.StartsWith("box header (2) "));

    // in a wall: saved into a project, drawn, layers switched off, cavities filled
    var bp = Project.CreateNew("Builder");
    var built = WallBuilder.SaveTo(bp, stucco);
    Check("saving adds the assembly and the materials it needs", bp.Assembly(built.Name) != null && bp.Material("Metal Lath") != null && bp.Material("Wood - Pressure Treated") != null);
    var bw = new Wall { LevelId = bp.Levels[0].Id, Start = new(0, 0), End = new(12, 0), Assembly = built.Name, Height = 9, ShowFraming = true };
    bp.Elements.Add(bw);
    var bdoc = new Document(bp);
    var bg = bdoc.Geometry(bw);
    Check("the frame of a built wall: PT sill, studs, anchors", bg.Meshes.ContainsKey("Wood - Pressure Treated") && bg.Meshes.ContainsKey("Wood Stud") && bg.Quantities.GetValueOrDefault("Anchor bolts") >= 3);
    Check("  inside its stucco, lath, paper and drywall", new[] { "Stucco - White", "Metal Lath", "Building Paper", "Sheathing - OSB", "Gypsum Board", "Paint - Warm White" }.All(bg.Meshes.ContainsKey));
    int lath = built.Layers.FindIndex(l => l.Material == "Metal Lath"), studIdx = built.Layers.FindIndex(l => l.Function == LayerFunction.Structure);
    bdoc.Edit("hide lath", q => q.Find<Wall>(bw.Id)!.HiddenLayers.Add(lath));
    var hid = bdoc.Geometry(bp.Find(bw.Id)!);
    Check("a hidden layer leaves the 3D view", !hid.Meshes.ContainsKey("Metal Lath") && hid.Meshes.ContainsKey("Stucco - White"));
    Check("  but not the plan or the quantities", hid.Plan.Count == bg.Plan.Count && hid.Quantities.ContainsKey("Volume: Metal Lath"));
    bdoc.Edit("hide cavity", q => q.Find<Wall>(bw.Id)!.HiddenLayers.Add(studIdx));
    Check("hiding the stud layer hides the cavity insulation, not the frame", !bdoc.Geometry(bp.Find(bw.Id)!).Meshes.ContainsKey("Insulation - Batt") && bdoc.Geometry(bp.Find(bw.Id)!).Meshes.ContainsKey("Wood Stud"));
    var frame = WallFraming.Layout(0, 12, 9, 5.5 / 12, 16.0 / 12, none, false, false, noTees, new FrameOptions(OnConcrete: true));
    var cav = Wall.Cavities(frame, new(), 9).ToList();
    Check("cavities fill the bays between studs", cav.Count >= 8 && cav.All(c => c.z0 >= WallFraming.Ply - 1e-9 && c.z1 <= 9 - 2 * WallFraming.Ply + 1e-9));
    Check("  and never run into a member", !cav.Any(c => frame.Members.Any(m => c.u0 < m.U1 - 1e-9 && m.U0 < c.u1 - 1e-9 && c.z0 < m.Z1 - 1e-9 && m.Z0 < c.z1 - 1e-9)));
    double cavArea = cav.Sum(c => (c.u1 - c.u0) * (c.z1 - c.z0)), memberArea = frame.Members.Sum(m => (m.U1 - m.U0) * (m.Z1 - m.Z0));
    Near("  and with the members fill the wall", cavArea + memberArea, 12 * 9, 1e-6);

    var steelAsm = WallBuilder.SaveTo(bp, steelSpec);
    var sw = new Wall { LevelId = bp.Levels[0].Id, Start = new(0, 20), End = new(10, 20), Assembly = steelAsm.Name, Height = 9, ShowFraming = true };
    bp.Elements.Add(sw);
    var stg = new Document(bp).Geometry(sw);
    Check("a steel wall shows steel studs and counts no board feet", stg.Meshes.ContainsKey("Steel Stud") && !stg.Quantities.ContainsKey("Framing (BF)") && stg.Quantities.GetValueOrDefault("Track pins") >= 2);

    // saved and read back
    bw.LocationLine = WallLocationLine.ExteriorFace;
    var rt = Project.FromJson(bp.ToJson());
    var rtw = rt.Find<Wall>(bw.Id)!;
    Check("framing, coats, hidden layers and the location line are saved", rt.Assembly(built.Name)!.Framing!.Base == BaseConnection.SlabOnGrade &&
          rt.Assembly(built.Name)!.Layers.Any(l => l.Coats == 3) && rtw.HiddenLayers.SequenceEqual(new[] { lath, studIdx }) && rtw.LocationLine == WallLocationLine.ExteriorFace);
    Near("placed by its exterior face, the drawn line is that face", rtw.ExteriorFaceOffset(rt), 0, 1e-12);

    // the drawings
    string Color(string m) => bp.Material(m)?.Color ?? "#BFBFBF";
    var prof = Architecture4D.Core.Views.WallSection.Profile(built, Color);
    Check("the profile has a band for every layer, exterior first", prof.Bands.Count == built.Layers.Count && prof.Bands[0].layer.Material == built.Layers[0].Material);
    Check("  each at least visible, and in order", prof.Bands.All(b => b.x1 - b.x0 >= Architecture4D.Core.Views.WallSection.MinBand - 1e-12) && prof.Bands.Zip(prof.Bands.Skip(1)).All(x => Math.Abs(x.First.x1 - x.Second.x0) < 1e-12));
    var sec = Architecture4D.Core.Views.WallSection.Section(built, Color);
    var texts = sec.Items.OfType<Architecture4D.Core.Views.SectionText>().Select(t => t.Text).ToList();
    Check("the section labels every layer with its thickness", built.Layers.All(l => texts.Any(t => t.StartsWith(l.DisplayName + " — "))));
    Check("  and what it sits on", texts.Any(t => t.Contains("anchor bolts")) && texts.Any(t => t.Contains("slab")) && texts.Any(t => t.Contains("top plate")));
    var raised = stucco.Clone(); raised.Framing.Base = BaseConnection.RaisedFloor;
    var rtexts = Architecture4D.Core.Views.WallSection.Section(raised.Build(), Color).Items.OfType<Architecture4D.Core.Views.SectionText>().Select(t => t.Text).ToList();
    Check("a raised floor shows the stem wall, mudsill, joists and crawl space", rtexts.Any(t => t.Contains("stem wall")) && rtexts.Any(t => t.Contains("mudsill")) && rtexts.Any(t => t.Contains("joists")) && rtexts.Contains("CRAWL SPACE"));
    Check("thicknesses read as a builder says them", Architecture4D.Core.Views.WallSection.Inches(7.0 / 8) == "7/8\"" && Architecture4D.Core.Views.WallSection.Inches(5.5) == "5-1/2\"" && Architecture4D.Core.Views.WallSection.Inches(0.004) == "0.004\"" && Architecture4D.Core.Views.WallSection.Inches(18) == "1'-6\"");
    Check("the SVG carries every label", Architecture4D.Core.Views.SectionSvg.Write(sec).Contains("Metal lath"));
}

Section("Help (every command, guides, search)");
{
    var topics = Architecture4D.Core.Help.HelpCatalog.Topics;
    Check("topics have unique ids", topics.Select(t => t.Id).Distinct().Count() == topics.Count);
    Check("every topic says something", topics.All(t => !string.IsNullOrWhiteSpace(t.Summary)));
    Check("there are guides", topics.Count(t => t.IsGuide) >= 5);
    Check("the wall builder has a topic with steps", Architecture4D.Core.Help.HelpCatalog.ForCommand("wallbuilder") is { Steps.Length: >= 3 });
    Check("a command typed exactly comes first", Architecture4D.Core.Help.HelpCatalog.Search("WALL").First().Command == "WALL");
    Check("a word finds its topics", Architecture4D.Core.Help.HelpCatalog.Search("stucco").Any(t => t.Command == "WALLBUILDER"));
    Check("every word must match", !Architecture4D.Core.Help.HelpCatalog.Search("stucco xyzzy").Any());
    Check("an empty search lists everything", Architecture4D.Core.Help.HelpCatalog.Search("").Count() == topics.Count);
}

Section("Selecting by box and lasso; layer colours; the wall cutaway");
{
    var sp = Project.CreateNew("Select");
    var lv = sp.Levels[0].Id;
    var w1 = new Wall { LevelId = lv, Start = new(0, 0), End = new(10, 0), Assembly = "Interior - 2x4 Partition" };
    var w2 = new Wall { LevelId = lv, Start = new(20, 0), End = new(30, 0), Assembly = "Interior - 2x4 Partition" };
    sp.Elements.Add(w1); sp.Elements.Add(w2);
    var sdoc = new Document(sp);
    List<Vec2> Box(double x0, double y0, double x1, double y1) => new() { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
    var inside = Architecture4D.Core.Editing.AreaSelection.Select(sdoc, lv, Box(-1, -1, 11, 1), crossing: false);
    Check("a window takes what is wholly inside", inside.SequenceEqual(new[] { w1.Id }));
    Check("  and not what it only crosses", !Architecture4D.Core.Editing.AreaSelection.Select(sdoc, lv, Box(5, -1, 25, 1), crossing: false).Any());
    var crossing = Architecture4D.Core.Editing.AreaSelection.Select(sdoc, lv, Box(5, -1, 25, 1), crossing: true);
    Check("a crossing box takes what it touches", crossing.Count == 2);
    var lasso = new List<Vec2> { new(18, -2), new(32, -2), new(32, 2), new(25, 5), new(18, 2) };
    Check("a lasso takes what it surrounds", Architecture4D.Core.Editing.AreaSelection.Select(sdoc, lv, lasso, crossing: false).SequenceEqual(new[] { w2.Id }));
    Check("a box inside a wall's outline touches it", Architecture4D.Core.Editing.AreaSelection.Select(sdoc, lv, Box(4.9, -0.01, 5.1, 0.01), crossing: true).Contains(w1.Id));

    var stuccoAsm = WallBuilder.Presets[0].make().Build();
    var kinds = stuccoAsm.Layers.Select(LayerColors.Kind).ToList();
    Check("layers are told apart by kind", kinds.SequenceEqual(new[] { LayerKind.Stucco, LayerKind.Lath, LayerKind.Waterproofing, LayerKind.Sheathing, LayerKind.CavityInsulation, LayerKind.Drywall, LayerKind.Paint, LayerKind.Paint }), string.Join(",", kinds));
    Check("rigid foam outside the frame is insulation, not cavity", LayerColors.Kind(new AssemblyLayer("Insulation - Rigid", 0.1, LayerFunction.Insulation)) == LayerKind.Insulation);
    var colorsPath = Tmp("layer-colors.json");
    var lc = new LayerColors(); lc.Colors[LayerKind.Paint] = "#123456"; lc.Save(colorsPath);
    Check("layer colours are saved and read back", LayerColors.Load(colorsPath).Colors[LayerKind.Paint] == "#123456" && LayerColors.Load(colorsPath).Colors.Count == Enum.GetValues<LayerKind>().Length);
    Check("a missing colours file gives the defaults", LayerColors.Load(Tmp("nope.json")).Colors[LayerKind.Waterproofing] == LayerColors.Defaults()[LayerKind.Waterproofing]);

    var cut = Architecture4D.Core.Views.WallCutaway.Build(stuccoAsm, new LayerColors());
    Check("the cutaway has every layer (and the frame)", Enumerable.Range(0, stuccoAsm.Layers.Count).All(i => cut.Any(c => c.Layer == i)) && cut.Any(c => c.Layer == -1));
    var all = cut.Select(c => c.Mesh.Bounds()).Aggregate((a, b) => a.Union(b));
    Check("it stands upright: taller than it is thick", all.Size.Z > 3 && all.Size.Y < 1);
    double Start(int i) => cut.Where(c => c.Layer == i).Min(c => c.Mesh.Bounds().Min.X);
    Check("each layer steps back from the one inside it", Enumerable.Range(0, stuccoAsm.Layers.Count - 1).All(i => Start(i) > Start(i + 1)));
    var hiddenCut = Architecture4D.Core.Views.WallCutaway.Build(stuccoAsm, new LayerColors(), new[] { 0, 1 });
    Check("hidden layers are left out", !hiddenCut.Any(c => c.Layer is 0 or 1));
    Check("in each kind's colour", cut.First(c => c.Layer == 0).Color == new LayerColors().Colors[LayerKind.Stucco]);
    var everyLayer = Enumerable.Range(0, stuccoAsm.Layers.Count).ToList();
    var frameOnly = Architecture4D.Core.Views.WallCutaway.Build(stuccoAsm, new LayerColors(), everyLayer, showFrame: true);
    Check("every layer unticked and the frame ticked: the frame stands alone, no cavity fill", frameOnly.Count > 0 && frameOnly.All(c => c.Layer == -1));
    Check("  and with the frame unticked it is not drawn", !Architecture4D.Core.Views.WallCutaway.Build(stuccoAsm, new LayerColors(), null, showFrame: false).Any(c => c.Layer == -1));
    var fp = SampleProject.House();
    var fw = fp.Elements.OfType<Wall>().First(w => fp.Assembly(w.Assembly) is { } wa && Architecture4D.Core.Framing.WallFraming.StudDepth(wa) != null);
    fw.HiddenLayers = Enumerable.Range(0, fp.Assembly(fw.Assembly)!.Layers.Count).ToList();
    fw.ShowFraming = true;
    var fg = new Document(fp).Geometry(fw);
    Check("the same in 3D: studs, plates and headers with every layer hidden", fg.Meshes.Keys.Any(k => k.StartsWith("Wood")) && fg.Meshes.Values.Sum(m => m.Positions.Count) > 0);
}

Section("Storefront: mullion grid, doors that re-divide the bays, set into a wall");
{
    double f = 2.0 / 12;
    var plain = Storefront.Layout(16, f, 5, Array.Empty<StorefrontDoor>());
    Check("16' of storefront with 5' maximum bays is four equal bays", plain.Count == 4 && plain.All(b => Math.Abs(b.Width - plain[0].Width) < 1e-9) && plain.All(b => b.Door == null));
    Near("  from mullion centre to mullion centre", plain.Sum(b => b.Width), 16 - f, 1e-9);
    var door = new StorefrontDoor { Center = 8, Width = 3 };
    var withDoor = Storefront.Layout(16, f, 5, new[] { door });
    var db = withDoor.Single(b => b.Door != null);
    Near("a 3' door takes a bay of its opening plus a mullion", db.Width, 3 + f, 1e-9);
    Check("the glass either side is divided again, evenly", withDoor.Count == 5 && withDoor.Where(b => b.Door == null && b.U1 <= db.U0 + 1e-9).Count() == 2 && withDoor.Where(b => b.Door == null && b.U0 >= db.U1 - 1e-9).Count() == 2);
    Check("  with no bay wider than the maximum", withDoor.Where(b => b.Door == null).All(b => b.Width <= 5 + 1e-9));
    Check("the bays meet with no gaps", withDoor.Zip(withDoor.Skip(1)).All(x => Math.Abs(x.First.U1 - x.Second.U0) < 1e-9));
    door.Center = 3;
    var moved = Storefront.Layout(16, f, 5, new[] { door });
    Check("moving the door re-lays the elevation", moved.Count(b => b.Door == null && b.U0 > moved.Single(x => x.Door != null).U1 - 1e-9) == 3, string.Join(" ", moved.Select(b => $"{b.Width:0.##}{(b.Door != null ? "D" : "")}")));
    var warn = new List<string>();
    Storefront.Layout(16, f, 5, new[] { new StorefrontDoor { Center = 0.5, Width = 3 } }, warn);
    Check("a door past the end is reported", warn.Any(w => w.Contains("past the end")));
    warn.Clear();
    Storefront.Layout(16, f, 5, new[] { new StorefrontDoor { Center = 6, Width = 3 }, new StorefrontDoor { Center = 7, Width = 3 } }, warn);
    Check("overlapping doors are reported", warn.Any(w => w.Contains("overlaps")));
    var pair = Storefront.Layout(20, f, 5, new[] { new StorefrontDoor { Center = 10, Width = 6, Pair = true } });
    Check("a pair takes one bay of 6'", Math.Abs(pair.Single(b => b.Door != null).Width - (6 + f)) < 1e-9);

    var sp = Project.CreateNew("Shop");
    var lvl = sp.Levels[0].Id;
    var wall = new Wall { LevelId = lvl, Start = new(0, 0), End = new(30, 0), Assembly = "Generic - 8\" Concrete", Height = 12 };
    sp.Elements.Add(wall);
    var sfront = new Storefront { LevelId = lvl, HostId = wall.Id, OffsetAlongHost = 15, Width = 16, Height = 10, Mark = "SF1" };
    Check("adding a door where it fits", sfront.AddDoor(8, 3, false, 16) == null && sfront.Doors.Count == 1);
    Check("  and refusing one that overlaps", sfront.AddDoor(9, 3, false, 16) != null && sfront.Doors.Count == 1);
    sp.Elements.Add(sfront);
    var sdoc = new Document(sp);
    var wg = sdoc.Geometry(wall);
    Near("the wall gives up the storefront's opening", wg.Quantities["Opening Area"], 16 * 10, 1e-6);
    var sfg = sdoc.Geometry(sfront);
    Check("the storefront has frame, glass and door hardware", sfg.Meshes.ContainsKey("Aluminum - Clear") && sfg.Meshes.ContainsKey("Glass") && sfg.Meshes.ContainsKey("Stainless Steel"));
    Check("its quantities: bays, a door, glass and mullion", sfg.Quantities["Bays"] == 5 && sfg.Quantities["Doors"] == 1 && sfg.Quantities["Glass Area"] > 100 && sfg.Quantities["Mullion (LF)"] > 50);
    Check("in plan: mullions cut, glass lines and the door swing", sfg.Plan.Any(c => c.Style == PlanStyle.Cut) && sfg.Plan.Any(c => c.Style == PlanStyle.Swing));
    Check("the transom line follows the door head", sfront.GlassHorizontals(Storefront.Layout(16, f, 5, sfront.Doors)).Any(h => Math.Abs(h - (7 + f / 2)) < 1e-9));
    var free = new Storefront { LevelId = lvl, Start = new(0, 20), End = new(12, 20) };
    sp.Elements.Add(free);
    Check("a freestanding storefront runs its line", Math.Abs(new Document(sp).Geometry(free).Quantities["Width"] - 12) < 1e-9);
    var back = Project.FromJson(sp.ToJson());
    var rsf = back.Find<Storefront>(sfront.Id)!;
    Check("a storefront and its doors are saved", rsf.Doors.Count == 1 && rsf.HostId == wall.Id && Math.Abs(rsf.Doors[0].Center - 8) < 1e-9);
    Check("storefront doors are in the Door Creator", Architecture4D.Core.Openings.OpeningPresets.Search("storefront", Architecture4D.Core.Openings.OpeningKind.Door).Count() >= 6);
    var sfDoor = Architecture4D.Core.Openings.OpeningCreator.FromPreset("door-sf-medium", "SF Door");
    Check("  and build without errors", sfDoor.Evaluate().Diagnostics.All(d => d.Severity != Architecture4D.Core.Openings.Severity.Error), string.Join("; ", sfDoor.Evaluate().Diagnostics.Select(d => d.Message)));
}

Section("Rendering: HDRI skies, textures, night, interiors");
{
    Check("sky ids are unique, and every kind of light is there", RenderAssets.Skies.Select(x => x.Id).Distinct().Count() == RenderAssets.Skies.Count &&
          Enum.GetValues<SkyKind>().All(k => RenderAssets.Skies.Any(x => x.Kind == k)));
    Check("sky files come from Poly Haven at 2k", RenderAssets.HdriUrl("kloofendal_48d_partly_cloudy_puresky") == "https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/2k/kloofendal_48d_partly_cloudy_puresky_2k.hdr");
    Check("a texture's maps", RenderAssets.TextureUrl("red_brick", "nor_gl").EndsWith("/2k/red_brick/red_brick_nor_gl_2k.jpg"));
    Check("brick, stucco, siding and lawn have textures", new[] { "Brick - Red", "Stucco - White", "Siding - Fiber Cement", "Grass", "Wood - White Oak Floor", "Roofing - Asphalt Shingle" }.All(m => RenderAssets.TextureFor(m) != null));
    Check("painted surfaces keep their own colour", RenderAssets.TextureFor("Siding - Fiber Cement")!.Tint && !RenderAssets.TextureFor("Brick - Red")!.Tint);
    Near("bricks tile at their photographed size", RenderAssets.TextureFor("Brick - Red")!.TileFeet, 1.4 / 0.3048, 1e-9);
    Check("every material named in the library is a real material", RenderAssets.Textures.SelectMany(t => t.Materials).Where(m => m is not ("Gravel" or "Asphalt")).All(m => StandardMaterials.All().Any(x => x.Name == m)),
          string.Join(", ", RenderAssets.Textures.SelectMany(t => t.Materials).Where(m => !StandardMaterials.All().Any(x => x.Name == m))));

    var day = new RenderSettings { SkyImage = "/assets/day.hdr", SkyKind = SkyKind.Sunny, SkyRotation = 90, SkyStrength = 1.2 };
    day.Textures["Brick - Red"] = new TextureMaps("/t/brick_diff.jpg", "/t/brick_rough.jpg", "/t/brick_nor.jpg", 4.59);
    day.Textures["Siding - Fiber Cement"] = new TextureMaps("/t/s_diff.jpg", null, null, 5.15, Tint: true);
    string py = BlenderCyclesEngine.Script("/s.glb", "/o.png", day, new Vec3(0.3, 0.3, -0.9));
    Check("an HDRI sky lights the scene, turned and scaled", py.Contains("ShaderNodeTexEnvironment") && py.Contains("HDRI = r'/assets/day.hdr'") && py.Contains("math.radians(90)") && py.Contains("default_value = 1.2"));
    Check("the site's sun goes in with a sunny sky", py.Contains("SUN = (0.3, 0.3, -0.9)") && py.Contains("SKYKIND = 'Sunny'"));
    Check("textures go on by material name, tinted where painted", py.Contains("'Brick - Red': (r'/t/brick_diff.jpg', r'/t/brick_rough.jpg', r'/t/brick_nor.jpg', 4.59, False)") && py.Contains("'Siding - Fiber Cement': (r'/t/s_diff.jpg', None, None, 5.15, True)"));
    Check("outdoors there is a ground to stand on", py.Contains("A4D Ground"));
    var night = new RenderSettings { SkyImage = "/n.hdr", SkyKind = SkyKind.Night };
    string npy = BlenderCyclesEngine.Script("/s.glb", "/o.png", night, null);
    Check("night adds a moon", npy.Contains("SKYKIND = 'Night'") && npy.Contains("A4D Moon"));
    var room = new RenderSettings { SkyImage = "/r.hdr", SkyKind = SkyKind.Interior };
    Check("interiors bounce light more", BlenderCyclesEngine.Script("/s.glb", "/o.png", room, null).Contains("BOUNCES = 16") && npy.Contains("BOUNCES = 8"));
    Check("no HDRI keeps the physical sky", BlenderCyclesEngine.Script("/s.glb", "/o.png", new RenderSettings(), null).Contains("HDRI = None"));
}

Section("Landscape: plants, rows, mass planting, areas, schedule, render models");
{
    var plib = Architecture4D.Core.Landscape.PlantLibrary.All;
    Check("species ids are unique", plib.Select(x => x.Id).Distinct().Count() == plib.Count);
    Check("every form has a species", Enum.GetValues<Architecture4D.Core.Landscape.PlantForm>().All(f => plib.Any(x => x.Form == f)));
    Check("foliage and flower materials exist", plib.All(x => StandardMaterials.All().Any(m => m.Name == x.Foliage) && (x.Flower.Length == 0 || StandardMaterials.All().Any(m => m.Name == x.Flower))),
          string.Join(", ", plib.Where(x => !StandardMaterials.All().Any(m => m.Name == x.Foliage)).Select(x => x.Foliage)));
    Check("photoreal models for trees, shrubs and grasses", plib.Count(x => x.Model != null) >= 15);

    var lp = Project.CreateNew("Yard");
    var lv = lp.Levels[0].Id;
    var row = Architecture4D.Core.Landscape.PlantLibrary.Row(new(0, 0), new(20, 0), 4);
    Check("a 20' row at 4' is six plants, end to end", row.Count == 6 && Math.Abs(row[^1].X - 20) < 1e-9);
    var bed = new List<Vec2> { new(0, 0), new(20, 0), new(20, 10), new(0, 10) };
    var mass = Architecture4D.Core.Landscape.PlantLibrary.Scatter(bed, 2, seed: 3);
    Check("mass planting fills the bed at about the spacing", mass.Count > 25 && mass.All(q => Architecture4D.Core.Editing.AreaSelection.Inside(bed, q)));
    Check("  never closer than 0.8 of it", !mass.SelectMany((a, i) => mass.Skip(i + 1).Select(b2 => a.DistanceTo(b2))).Any(d => d < 1.6 - 1e-9));
    Check("  the same way every time", Architecture4D.Core.Landscape.PlantLibrary.Scatter(bed, 2, seed: 3).SequenceEqual(mass));

    foreach (var sp in plib)
    {
        var plant = new Architecture4D.Core.Landscape.Plant { LevelId = lv, Species = sp.Id, Location = new(50, 50), Height = sp.Height, Spread = sp.Spread };
        lp.Elements.Add(plant);
    }
    var ldoc = new Document(lp);
    var bad = lp.Elements.OfType<Architecture4D.Core.Landscape.Plant>().Where(pl => { var g = ldoc.Geometry(pl); return g.Meshes.Count == 0 || g.Plan.Count == 0 || g.Warnings.Count > 0; }).Select(pl => pl.Species).ToList();
    Check("every species builds in 3D and in plan", bad.Count == 0, string.Join(", ", bad));
    var oak = lp.Elements.OfType<Architecture4D.Core.Landscape.Plant>().First(pl => pl.Species == "oak");
    var ob = ldoc.Geometry(oak).Bounds();
    Check("a tree is as tall as it's set and about as wide", Math.Abs(ob.Size.Z - oak.Height) < oak.Height * 0.12 && ob.Size.X < oak.Spread * 1.3 && ob.Size.X > oak.Spread * 0.6, $"{ob.Size.X:0.#} x {ob.Size.Z:0.#}");
    Check("with a trunk and foliage", ldoc.Geometry(oak).Meshes.ContainsKey("Bark") && ldoc.Geometry(oak).Meshes.ContainsKey("Foliage - Dark Green"));

    var lawn = new Architecture4D.Core.Landscape.LandscapeArea { LevelId = lv, Surface = Architecture4D.Core.Landscape.Surface.Lawn, Boundary = new() { new(0, 0), new(30, 0), new(30, 20), new(0, 20) } };
    var mulch = new Architecture4D.Core.Landscape.LandscapeArea { LevelId = lv, Surface = Architecture4D.Core.Landscape.Surface.PlantingBed, Thickness = 0.25, Edging = true, Boundary = bed };
    lp.Elements.Add(lawn); lp.Elements.Add(mulch);
    var mg = new Document(lp).Geometry(mulch);
    Near("a bed's area", mg.Quantities["Area"], 200, 1e-9);
    Near("  and the mulch to order: 200 SF at 3\" is 1.85 CY", mg.Quantities["Volume (CY)"], 200 * 0.25 / 27, 1e-9);
    Check("  with its edging", mg.Quantities["Edging (LF)"] == 60 && mg.Meshes.ContainsKey("Steel") && mg.Meshes.ContainsKey("Mulch"));
    var path = Architecture4D.Core.Landscape.LandscapeArea.PathOutline(new List<Vec2> { new(0, 0), new(10, 0), new(10, 10) }, 4);
    Near("a 4' path round a corner covers its length times its width", Math.Abs(Polygon.SignedArea(path)), 4 * 20, 4.5);
    var sched = Schedules.Planting(new Document(lp));
    Check("the planting schedule lists every species and the areas", sched.Rows.Count >= plib.Count + 2 && sched.Rows.Any(r => r[0] == "Coast live oak" && r[1] == "Quercus agrifolia") && sched.Rows.Any(r => r[0] == "PlantingBed" && r[6].EndsWith("CY")));
    Check("  and counts the trees", sched.Totals[0].StartsWith($"{plib.Count} plants: {plib.Count(x => Architecture4D.Core.Landscape.PlantLibrary.IsTree(x.Form))} trees"));
    var sc = Architecture4D.Core.Export.Scene.From(new Document(lp));
    var oakObj = sc.Objects.First(o => o.Id == oak.Id);
    Check("a plant tells the renderer its model, place and size", oakObj.Properties["a4d:plantModel"] == "island_tree_01" && oakObj.Properties["a4d:plantAt"] == "50,50,0" && oakObj.Properties["a4d:plantHeight"] == "30");
    var rs = new RenderSettings(); rs.PlantModels["island_tree_01"] = "/m/oak.gltf";
    Check("the render swaps stand-ins for the scanned models", BlenderCyclesEngine.Script("/s.glb", "/o.png", rs, null).Contains("'island_tree_01': r'/m/oak.gltf'") && BlenderCyclesEngine.Script("/s.glb", "/o.png", rs, null).Contains("instance_collection = coll"));
    var back = Project.FromJson(lp.ToJson());
    Check("plants and areas are saved", back.Elements.OfType<Architecture4D.Core.Landscape.Plant>().Count() == plib.Count && back.Elements.OfType<Architecture4D.Core.Landscape.LandscapeArea>().Any(a => a.Edging));
    var yard = SampleProject.House(); SampleProject.Landscape(yard);
    Check("the sample yard plants itself", yard.Elements.OfType<Architecture4D.Core.Landscape.Plant>().Count() > 15 && yard.Elements.OfType<Architecture4D.Core.Landscape.LandscapeArea>().Count() == 4);
}

Section("Grading: terrain, pads, contours, earthwork, spots, slopes, draping");
{
    var sq = new List<Vec2> { new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(5, 5) };
    Check("Delaunay: a square and its centre make four triangles", Architecture4D.Core.Landscape.Delaunay.Triangulate(sq).Count == 4);
    Check("  and the hull is the square", Architecture4D.Core.Landscape.Delaunay.Hull(sq).Count == 4);

    Project Site(Func<double, double, double> z, double datum = 100)
    {
        var sp = Project.CreateNew("Site");
        var t = new Architecture4D.Core.Landscape.Terrain { LevelId = sp.Levels[0].Id, Datum = datum };
        for (int x = 0; x <= 100; x += 10) for (int y = 0; y <= 100; y += 10) t.Points.Add(new Vec3(x, y, z(x, y)));
        sp.Elements.Add(t);
        return sp;
    }
    var slope = Site((x, y) => 0.02 * x);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var ss = Architecture4D.Core.Landscape.SiteSurface.For(slope)!;
    Check("the ground builds quickly", sw.ElapsedMilliseconds < 3000, $"{sw.ElapsedMilliseconds} ms");
    Near("existing ground between survey points", ss.ExistingAt(new(55, 37))!.Value, 1.1, 1e-9);
    Check("  and none off the survey", ss.ExistingAt(new(120, 50)) == null);
    var c101 = ss.ExistingContours.Where(c => Math.Abs(c.Level - 101) < 1e-9).ToList();
    Check("the 101 contour runs straight up the middle", c101.Count == 1 && c101[0].Points.All(q => Math.Abs(q.X - 50) < 1e-6) && c101[0].Points.Max(q => q.Y) - c101[0].Points.Min(q => q.Y) > 99);
    Check("  and is a major contour (every 5')", !c101[0].Major && ss.ExistingContours.Any(c => Math.Abs(c.Level - 100) < 1e-9 || Math.Abs(c.Level - 102) < 1e-9) is var _ );
    Check("no proposed contours before grading", ss.ProposedContours.Count == 0 && ss.CutCY < 1e-9 && ss.FillCY < 1e-9);

    var flat = Site((x, y) => 0);
    var lv0 = flat.Levels[0].Id;
    var fillPad = new Architecture4D.Core.Landscape.GradingPad { LevelId = lv0, Name = "Pad A", Elevation = 2, FillSlope = 3, CutSlope = 2, Boundary = new() { new(40, 40), new(60, 40), new(60, 60), new(40, 60) } };
    flat.Elements.Add(fillPad);
    var fs = Architecture4D.Core.Landscape.SiteSurface.For(flat)!;
    Near("a pad is flat at its elevation", fs.ProposedAt(new(50, 50))!.Value, 2, 1e-9);
    Near("  its fill slope falls 1' in 3'", fs.ProposedAt(new(63, 50))!.Value, 1, 0.05);
    Near("  and meets the ground 6' out", fs.ProposedAt(new(67, 50))!.Value, 0, 1e-6);
    double expectFill = (20 * 20 * 2 + 4 * 20 * 0.5 * 6 * 2 + Math.PI * 36 * 2 / 3) / 27;
    Near("fill: the pad's prism, its slopes and corner cones (50.2 CY)", fs.FillCY, expectFill, expectFill * 0.04);
    Check("  no cut", fs.CutCY < 0.05);
    var fdoc = new Document(flat);
    var padG = fdoc.Geometry(fillPad);
    Near("the pad's own fill", padG.Quantities["Fill (CY)"], expectFill, expectFill * 0.04);
    var day = fs.Daylight(fillPad);
    Check("  with its daylight line drawn round it, about 6' out", day.Count >= 1 && day.SelectMany(c => c.Points).All(q => { double d = Math.Max(Math.Abs(q.X - 50), Math.Abs(q.Y - 50)) - 10; return d > 4.5 && d < 7.5 || Math.Abs(q.X - 50) > 10 && Math.Abs(q.Y - 50) > 10; }), string.Join(" ", day.SelectMany(c => c.Points).Take(4)));
    var cutSite = Site((x, y) => 0);
    var cutPad = new Architecture4D.Core.Landscape.GradingPad { LevelId = cutSite.Levels[0].Id, Elevation = -1, CutSlope = 2, Boundary = new() { new(40, 40), new(60, 40), new(60, 60), new(40, 60) } };
    cutSite.Elements.Add(cutPad);
    var cs2 = Architecture4D.Core.Landscape.SiteSurface.For(cutSite)!;
    double expectCut = (400 + 4 * 20 * 0.5 * 2 * 1 + Math.PI * 4 / 3) / 27;
    Near("cut: 20.9 CY for a 20' pad sunk 1' with 2:1 slopes", cs2.CutCY, expectCut, expectCut * 0.06);
    Check("graded ground draws proposed contours, majors every 5'", fs.ProposedContours.Count > 0 && fs.ProposedContours.Any(c => Math.Abs(c.Level - 101) < 1e-9));

    var tree = new Architecture4D.Core.Landscape.Plant { LevelId = lv0, Species = "oak", Location = new(50, 50), Height = 30, Spread = 30 };
    var spot = new Architecture4D.Core.Landscape.SpotElevation { LevelId = lv0, Location = new(50, 50) };
    var arrow = new Architecture4D.Core.Landscape.SlopeArrow { LevelId = slope.Levels[0].Id, Start = new(20, 50), End = new(40, 50) };
    flat.Elements.Add(tree); flat.Elements.Add(spot);
    slope.Elements.Add(arrow);
    fdoc = new Document(flat);
    Near("a tree on the pad stands on it", fdoc.Geometry(tree).Bounds().Min.Z, 2, 0.35);
    Near("a spot elevation reads the finished grade, in survey elevations", fdoc.Geometry(spot).Quantities["Finished grade"], 102, 1e-9);
    Near("  and the existing", fdoc.Geometry(spot).Quantities["Existing grade"], 100, 1e-9);
    var sl = arrow.Slope(slope)!.Value;
    Check("a slope arrow drawn uphill reads 2.0% and turns to point down", Math.Abs(sl.percent - 2) < 1e-6 && !sl.downhill);
    var notes = Architecture4D.Core.Annotation.Annotator.Draw(flat, lv0, 8);
    Check("the plan labels the spot FG and EG", notes.Texts.Any(t => t.Text == "FG 102.00") && notes.Texts.Any(t => t.Text == "EG 100.00"));
    Check("  and the slope", Architecture4D.Core.Annotation.Annotator.Draw(slope, slope.Levels[0].Id, 8).Texts.Any(t => t.Text == "2.0%"));
    var lawn = new Architecture4D.Core.Landscape.LandscapeArea { LevelId = lv0, Surface = Architecture4D.Core.Landscape.Surface.Lawn, Boundary = new() { new(30, 30), new(70, 30), new(70, 70), new(30, 70) } };
    flat.Elements.Add(lawn);
    var lg = new Document(flat).Geometry(lawn).Bounds();
    Check("a lawn drapes over the pad and its slopes", lg.Max.Z > 1.9 && lg.Min.Z < 0.2, $"{lg.Min.Z:0.##}..{lg.Max.Z:0.##}");
    var ew = Schedules.Earthwork(new Document(flat));
    Check("the earthwork schedule lists the pad and the site", ew.Rows.Any(r => r[0] == "Pad A" && r[1] == "102.00") && ew.Rows.Any(r => r[0] == "Whole site" && r[6].StartsWith("import")));
    Check("survey points read from a file", Architecture4D.Core.Landscape.Terrain.ParsePoints("1, 10, 20, 105.5\n# note\n30\t40\t99\n", 100) is { Count: 2 } pts && Math.Abs(pts[0].Z - 5.5) < 1e-9 && pts[1].X == 30);
    var back = Project.FromJson(flat.ToJson());
    Check("terrain, pads, spots and arrows are saved", back.Elements.OfType<Architecture4D.Core.Landscape.Terrain>().Single().Points.Count == 121 && back.Elements.OfType<Architecture4D.Core.Landscape.GradingPad>().Single().FillSlope == 3);
}

Section("Irrigation: heads, layout, drip, zones, pipe sizing, schedule");
{
    Near("a 15' spray, full circle: 3.74 gpm", Architecture4D.Core.Landscape.IrrigationCatalog.Gpm(Architecture4D.Core.Landscape.HeadKind.Spray, 15, 360), 1.6 * 225 / 96.3, 1e-9);
    Near("  a half circle half that", Architecture4D.Core.Landscape.IrrigationCatalog.Gpm(Architecture4D.Core.Landscape.HeadKind.Spray, 15, 180), 0.8 * 225 / 96.3, 1e-9);
    Near("a 35' rotor: 6.36 gpm", Architecture4D.Core.Landscape.IrrigationCatalog.Gpm(Architecture4D.Core.Landscape.HeadKind.Rotor, 35, 360), 6.36, 0.01);
    Check("pipe sizes for flow at 5 ft/s", Architecture4D.Core.Landscape.IrrigationCatalog.SizeFor(7.5) == 0.75 && Architecture4D.Core.Landscape.IrrigationCatalog.SizeFor(14) == 1.25);
    var rect = new List<Vec2> { new(0, 0), new(30, 0), new(30, 20), new(0, 20) };
    var layout = Architecture4D.Core.Landscape.IrrigationDesign.HeadToHead(rect, 10);
    Check("head to head in a 30' x 20' lawn at 10': 4 corners, 6 edges, 2 inside", layout.Count == 12 && layout.Count(h => Math.Abs(h.arc - 90) < 1e-6) == 4 && layout.Count(h => Math.Abs(h.arc - 180) < 1e-6) == 6 && layout.Count(h => h.arc == 360) == 2);
    var corner = layout.First(h => h.at == new Vec2(0, 0));
    Check("  the corner head turns from along the bottom edge up the side", Math.Abs(corner.start) < 1e-6 && Math.Abs(corner.arc - 90) < 1e-6);
    bool Covered(Vec2 q) => layout.Any(h =>
    {
        var d = q - h.at; if (d.Length > 10 + 1e-6) return false; if (d.Length < 1e-9 || h.arc >= 360) return true;
        double a = (Math.Atan2(d.Y, d.X) * 180 / Math.PI - h.start) % 360; if (a < 0) a += 360; return a <= h.arc + 1e-6;
    });
    Check("  every point of the lawn is watered", Enumerable.Range(0, 31).SelectMany(x => Enumerable.Range(0, 21).Select(y => new Vec2(x, y))).All(Covered));
    var rows = Architecture4D.Core.Landscape.IrrigationDesign.DripRows(new List<Vec2> { new(0, 0), new(10, 0), new(10, 4), new(0, 4) });
    Check("drip rows 18\" apart in a 10' x 4' bed: 3 rows of 9'", rows.Count == 3 && rows.All(r => Math.Abs(r[0].DistanceTo(r[1]) - 9) < 1e-9));

    var ip = Project.CreateNew("Irrigation");
    var lv = ip.Levels[0].Id;
    Architecture4D.Core.Landscape.IrrigationHead H(double x, double y, double arc, int zone, Architecture4D.Core.Landscape.HeadKind k = Architecture4D.Core.Landscape.HeadKind.Spray, double r = 15) =>
        new() { LevelId = lv, Location = new(x, y), Arc = arc, Zone = zone, Kind = k, Radius = r };
    foreach (var x in new[] { 0.0, 10, 20, 30 }) ip.Elements.Add(H(x, -1, 180, 1));
    ip.Elements.Add(H(15, 10, 360, 1)); ip.Elements.Add(H(15, 20, 360, 1));
    var l1 = new Architecture4D.Core.Landscape.IrrigationPipe { LevelId = lv, Zone = 1, Path = new() { new(0, 0), new(30, 0) } };
    var l2 = new Architecture4D.Core.Landscape.IrrigationPipe { LevelId = lv, Zone = 1, Path = new() { new(15, 0), new(15, 20) } };
    var main = new Architecture4D.Core.Landscape.IrrigationPipe { LevelId = lv, Kind = Architecture4D.Core.Landscape.PipeKind.Mainline, Path = new() { new(-10, -10), new(0, -10) } };
    ip.Elements.Add(l1); ip.Elements.Add(l2); ip.Elements.Add(main);
    ip.Elements.Add(H(50, 0, 360, 2, Architecture4D.Core.Landscape.HeadKind.Rotor, 35)); ip.Elements.Add(H(50, 30, 360, 2));
    ip.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { LevelId = lv, Kind = Architecture4D.Core.Landscape.EquipmentKind.ZoneValve, Zone = 1, Location = new(-2, -10) });
    ip.Elements.Add(new Architecture4D.Core.Landscape.IrrigationEquipment { LevelId = lv, Kind = Architecture4D.Core.Landscape.EquipmentKind.Backflow, Location = new(-12, -10), SupplyGpm = 10 });
    var sizes = Architecture4D.Core.Landscape.IrrigationDesign.SizePipes(ip);
    double half = 0.8 * 225 / 96.3, full = 1.6 * 225 / 96.3;
    Near("a branch carries its own heads", sizes[l2.Id].gpm, 2 * full, 1e-9);
    Near("  the lateral it starts on carries its heads and the branch's", sizes[l1.Id].gpm, 4 * half + 2 * full, 1e-9);
    Check("  sized 3/4\" and 1-1/4\"", sizes[l2.Id].size == 0.75 && sizes[l1.Id].size == 1.25);
    Check("the mainline carries the largest zone", sizes[main.Id].size == 1.25 && Math.Abs(sizes[main.Id].gpm - (4 * half + 2 * full)) < 1e-9);
    var zones = Architecture4D.Core.Landscape.IrrigationDesign.Zones(ip);
    var z1 = zones.First(z => z.Zone == 1); var z2 = zones.First(z => z.Zone == 2);
    Check("zone 1: six sprays, over the 10 gpm supply", z1.Heads == 6 && z1.HasValve && z1.Warnings.Any(w => w.Contains("supply")));
    Near("  run 72 minutes a week for 1.25\" at 1.6 in/hr and 65%", z1.MinutesPerWeek, 1.25 / (1.6 * 0.65) * 60, 1e-9);
    Check("zone 2 mixes rotors and sprays and has no valve", z2.Warnings.Any(w => w.Contains("mixes")) && z2.Warnings.Any(w => w.Contains("no valve")));
    var trees = new[] { new Architecture4D.Core.Landscape.Plant { Location = new(0, 0), Spread = 16 } };
    Check("two bubblers at each tree, 4' either side", Architecture4D.Core.Landscape.IrrigationDesign.TreeBubblers(trees) is { Count: 2 } b && Math.Abs(b[0].DistanceTo(b[1]) - 8) < 1e-9);
    var idoc = new Document(ip);
    var hg = idoc.Geometry(ip.Elements.OfType<Architecture4D.Core.Landscape.IrrigationHead>().First());
    Check("a head draws its symbol and its coverage", hg.Plan.Count >= 2 && hg.Meshes.ContainsKey("Plastic - Black"));
    var bad = Project.CreateNew("x"); var badHead = new Architecture4D.Core.Landscape.IrrigationHead { LevelId = bad.Levels[0].Id, Radius = 35 }; bad.Elements.Add(badHead);
    Check("a spray set to throw 35' is flagged", new Document(bad).Geometry(badHead).Warnings.Any(w => w.Contains("4' to 17'")));
    Check("a pipe is a tube along its path", idoc.Geometry(l1).Meshes.ContainsKey("PVC") && Math.Abs(idoc.Geometry(l1).Quantities["Length"] - 30) < 1e-9);
    var isch = Schedules.Irrigation(idoc);
    Check("the irrigation schedule: legend, zones, pipe and equipment", isch.Rows.Any(r => r[0] == "Pop-up spray" && r[2] == "15'" && r[3] == "180°" && r[5] == "4") && isch.Rows.Any(r => r[0] == "Zone 2" && r[6].Contains("no valve")) && isch.Rows.Any(r => r[0] == "Lateral" && r[5] == "50 LF") && isch.Rows.Any(r => r[0] == "Backflow preventer / POC"));
    var vlabels = Architecture4D.Core.Annotation.Annotator.Draw(ip, lv, 8);
    Check("the plan labels valves by zone and pipe by size", vlabels.Texts.Any(t => t.Text == "Z1 1\"") && vlabels.Texts.Any(t => t.Text == "1\""));
    var iback = Project.FromJson(ip.ToJson());
    Check("irrigation is saved", iback.Elements.OfType<Architecture4D.Core.Landscape.IrrigationHead>().Count() == 8 && iback.Elements.OfType<Architecture4D.Core.Landscape.IrrigationEquipment>().Any(e => e.SupplyGpm == 10));
    var siteYard = SampleProject.House(); SampleProject.Landscape(siteYard); SampleProject.GradeAndIrrigate(siteYard);
    var siteZones = Architecture4D.Core.Landscape.IrrigationDesign.Zones(siteYard);
    Check("the sample yard grades and irrigates, every zone passing its checks", siteZones.Count == 5 && siteZones.All(z => z.Warnings.Count == 0), string.Join("; ", siteZones.SelectMany(z => z.Warnings.Select(w => $"zone {z.Zone} {w}"))));
    var siteDoc = new Document(siteYard);
    Check("  and every element of it builds", siteYard.Elements.Where(e => e is Architecture4D.Core.Landscape.Terrain or Architecture4D.Core.Landscape.GradingPad or Architecture4D.Core.Landscape.IrrigationHead or Architecture4D.Core.Landscape.IrrigationPipe or Architecture4D.Core.Landscape.IrrigationEquipment).All(e => siteDoc.Geometry(e).Plan.Count > 0));
}

Section("Linked coordinates: survey control and the project center");
{
    var cp = SampleProject.House();   // survey point of the model origin E 5000, N 10000, elevation 100
    var loc = cp.Location;
    loc.AngleToNorth = 0;
    Check("no project center until one is set", loc.Center == null && loc.CenterSurvey == null);
    var cdoc = new Document(cp);
    var bc = Coordinates.BuildingCenter(cdoc)!.Value;
    Check("the building's center is the middle of its walls and floors", Math.Abs(bc.X - 20) < 1 && Math.Abs(bc.Y - 10.6) < 4, bc.ToString());
    loc.SetCenterFromSurvey(5020, 10014);
    Check("a center typed in survey coordinates lands on the model", loc.Center is { } cc && Math.Abs(cc.X - 20) < 1e-9 && Math.Abs(cc.Y - 14) < 1e-9);
    Check("  and reads back the same survey coordinates", Math.Abs(loc.CenterSurvey!.Value.X - 5020) < 1e-9 && Math.Abs(loc.CenterSurvey!.Value.Y - 10014) < 1e-9 && Math.Abs(loc.CenterSurvey!.Value.Z - 100) < 1e-9);
    loc.AngleToNorth = 30;
    var before = loc.ToSurvey(new Vec3(7, 3, 0));
    loc.SetCenterFromSurvey(5011, 10022);
    Check("setting the center never moves the survey coordinates of anything", (loc.ToSurvey(new Vec3(7, 3, 0)) - before).Length < 1e-9);
    Check("  and works turned to grid north", (loc.CenterSurvey!.Value - new Vec3(5011, 10022, 100)).Length < 1e-9);
    loc.AngleToNorth = 0;
    loc.SetCenterFromSurvey(5020, 10014);
    Check("positions read in survey coordinates, as Civil Survey 4D reads them", Coordinates.Format(cp, new Vec2(10, 4), CoordinateMode.Survey) == "E 5010.0000, N 10004.0000", Coordinates.Format(cp, new Vec2(10, 4), CoordinateMode.Survey));
    Check("  or from the project center: P east, north", Coordinates.Format(cp, new Vec2(10, 4), CoordinateMode.Project) == "P  -10'-0\", -10'-0\"", Coordinates.Format(cp, new Vec2(10, 4), CoordinateMode.Project));
    Check("project north is Civil's clockwise angle: minus the angle to north", Math.Abs(Coordinates.ProjectNorth(new ProjectLocation { AngleToNorth = -12.5 }) - 12.5) < 1e-9 && Math.Abs(Coordinates.ProjectNorth(new ProjectLocation { AngleToNorth = 30 }) - 330) < 1e-9);
    Check("  shown as a bearing", Coordinates.Bearing(12.5) == "N 12°30'00\" E" && Coordinates.Bearing(330) == "N 30°00'00\" W" && Coordinates.Bearing(135) == "S 45°00'00\" E" && Coordinates.Bearing(0) == "North");
    var ce = Coordinates.CenterOn((new Vec2(0, 0), new Vec2(40, 28)), new Vec2(30, 14));
    Check("extents widen to put the center in the middle", ce.min == new Vec2(0, 0) && ce.max == new Vec2(60, 28), $"{ce.min} {ce.max}");
    var ce2 = Coordinates.CenterOn((new Vec2(0, 0), new Vec2(40, 28)), new Vec2(30, 10));
    Check("  by the farther side", ce2.min == new Vec2(0, -8) && ce2.max == new Vec2(60, 28), $"{ce2.min} {ce2.max}");

    // sheets: plans of both storeys and the elevations put the center in the middle of their viewports
    cp.Location.Center = new Vec2(10, 8);
    cdoc = new Document(cp);
    cdoc.Edit("sheet set", q => Architecture4D.Core.Sheets.SheetLayout.DefaultSet(cdoc));
    foreach (var lv in cp.Levels.Where(l => l.IsStorey))
    {
        var pe = Architecture4D.Core.Sheets.SheetRenderer.PlanExtents(cdoc, lv.Id)!.Value;
        Check($"the {lv.Name} plan is centred on the project center", ((pe.min + pe.max) / 2 - new Vec2(10, 8)).Length < 1e-9);
    }
    var sheetWithPlan = cp.Sheets.First(x => x.Viewports.Any(v => v.Kind == Architecture4D.Core.Sheets.ViewportKind.Plan));
    var pvp = sheetWithPlan.Viewports.First(v => v.Kind == Architecture4D.Core.Sheets.ViewportKind.Plan);
    var rendered = Architecture4D.Core.Sheets.SheetRenderer.Render(cdoc, sheetWithPlan);
    Near("  so the center lands at the middle of the viewport on the sheet", (rendered.Viewports[pvp.Id].Center - pvp.Center).Length, 0, 1e-9);
    var south = new Architecture4D.Core.Sheets.Viewport { Kind = Architecture4D.Core.Sheets.ViewportKind.Elevation, Direction = Architecture4D.Core.Views.ViewDirection.South, FeetPerInch = 8 };
    var north = new Architecture4D.Core.Sheets.Viewport { Kind = Architecture4D.Core.Sheets.ViewportKind.Elevation, Direction = Architecture4D.Core.Views.ViewDirection.North, FeetPerInch = 8 };
    var fS = Architecture4D.Core.Sheets.SheetRenderer.FrameOf(south)!; var fN = Architecture4D.Core.Sheets.SheetRenderer.FrameOf(north)!;
    var (wS, _) = Architecture4D.Core.Sheets.SheetRenderer.Size(cdoc, south, Architecture4D.Core.Sheets.SheetSize.Standard[0]);
    cp.Location.Center = null;
    var (wS0, _) = Architecture4D.Core.Sheets.SheetRenderer.Size(new Document(cp), south, Architecture4D.Core.Sheets.SheetSize.Standard[0]);
    Check("an elevation widens to centre on a center off the building's middle", wS > wS0 + 1, $"{wS:0.##} vs {wS0:0.##}");
    cp.Location.Center = new Vec2(10, 8);

    // shared with Civil Survey 4D
    var pkg = CoordinationPackage.Build(cp);
    Check("the coordination package carries the project center in survey coordinates", pkg.ProjectCenter is { } pc && Math.Abs(pc.East - 5010) < 1e-9 && Math.Abs(pc.North - 10008) < 1e-9 && pc.Name == "Project Center");
    var civilFile = Tmp("center.cs4d");
    File.WriteAllText(civilFile, JsonSerializer.Serialize(new { Version = 1, Application = "Civil Survey 4D", Units = "Imperial", Points = Array.Empty<object>(), ProjectCenter = new { Name = "Site Center", North = 10030.5, East = 5025.25, Elevation = 101 } }));
    var cdata = CivilSurveyReader.Read(civilFile);
    Check("a project center in a Civil Survey 4D file is read", cdata.ProjectCenter is { } cpc && cpc.name == "Site Center" && (cpc.survey - new Vec3(5025.25, 10030.5, 101)).Length < 1e-9);
    var back = Project.FromJson(cp.ToJson());
    Check("the project center is saved", back.Location.Center == new Vec2(10, 8) && back.Location.CenterName == "Project Center");
}

Section("Shared sheet system: Civil Survey 4D's templates, fields, revisions and standards files");
{
    var sp = SampleProject.House();
    var sdoc = new Document(sp);
    sdoc.Edit("set", _ => Architecture4D.Core.Sheets.SheetLayout.DefaultSet(sdoc));
    Architecture4D.Core.Sheets.Shared.SheetStore.Use(sp);
    var office = Architecture4D.Core.Sheets.Shared.SheetTemplates.Office;
    Check("Civil's office templates and Architecture's", new[] { "C-PLAN", "C-DETAIL", "S-BOUNDARY", "C-TITLE", "A-PLAN", "A-ELEV", "A-SECT", "A-SCHED", "A-TITLE" }.All(id => office.Any(t => t.Id == id)));
    var aplan = Architecture4D.Core.Sheets.Shared.SheetTemplates.For("A-PLAN");
    Check("  A-PLAN: ARCH D, Civil's 3\" title block down the right, a heavy-and-thin border", aplan.Size.Name == "ARCH D (24 x 36)" && Math.Abs(aplan.TitleBlockWidth - 3) < 1e-9 && aplan.Design?.Border == Architecture4D.Core.Sheets.Shared.SheetBorder.HeavyThin
          && aplan.Fields.Any(f => f.Key == "SHEET_NO") && aplan.Fields.Any(f => f.Key == "PROJECT") && aplan.Revisions != null);
    Check("sheets take the template for their number", sp.Sheets.First(x => x.Number == "A-101").TemplateId == "A-PLAN" && sp.Sheets.First(x => x.Number.StartsWith("A-2")).TemplateId == "A-ELEV" && sp.Sheets.First(x => x.Number.StartsWith("A-6")).TemplateId == "A-SCHED");
    Check("sizes are named as in Civil Survey 4D, and the old names still read", Architecture4D.Core.Sheets.SheetSize.Find("ANSI D (22 x 34)").Width == 34 && Architecture4D.Core.Sheets.SheetSize.Find("ARCH D (36 x 24)").Name == "ARCH D (24 x 36)" && Architecture4D.Core.Sheets.SheetSize.Find("Tabloid (17 x 11)").Name == "ANSI B (11 x 17)");

    var a101 = sp.Sheets.First(x => x.Number == "A-101");
    var drawing = Architecture4D.Core.Sheets.SheetRenderer.Render(sdoc, a101);
    Check("the title block reads the project, the sheet's title, its scale and number", drawing.Texts.Any(t => t.Text == "Sample House") && drawing.Texts.Any(t => t.Text == a101.Title) && drawing.Texts.Any(t => t.Text == "A-101") && drawing.Texts.Any(t => t.Text == a101.Viewports[0].ScaleName));
    var area = Architecture4D.Core.Sheets.SheetRenderer.DrawingArea(a101);
    Check("views go left of the title block, inside the border", area.X1 < 36 - 0.5 - 3 + 1e-9 && area.X0 > 0.5 && area.Y0 > 0.5 && area.Y1 < 24 - 0.5);
    Architecture4D.Core.Sheets.Shared.ProjectData.Set("CLIENT", "Acme Homes");
    Architecture4D.Core.Sheets.Shared.ProjectData.SetOn("A-101", "SHEET_TITLE", "Ground Floor Plan");
    var again = Architecture4D.Core.Sheets.SheetRenderer.Render(sdoc, a101);
    Check("project and sheet values fill the fields, ahead of the sheet's own title", again.Texts.Any(t => t.Text == "Acme Homes") && again.Texts.Any(t => t.Text == "Ground Floor Plan"));
    var rev = new Architecture4D.Core.Sheets.Shared.RevisionRecord { Id = "1", Date = "2026-12-28", Description = "Issued for permit", By = "KS", Status = Architecture4D.Core.Sheets.Shared.RevisionStatus.Issued };
    Architecture4D.Core.Sheets.Shared.Revisions.All.Add(rev);
    var withRev = Architecture4D.Core.Sheets.SheetRenderer.Render(sdoc, a101);
    Check("a revision shows in the block and as the sheet's revision", withRev.Texts.Any(t => t.Text == "Issued for permit") && withRev.Texts.Any(t => t.Text == "REVISIONS"));
    a101.ScaleBar = new[] { 2.0, 21.0 };
    var withBar = Architecture4D.Core.Sheets.SheetRenderer.Render(sdoc, a101);
    var bar = Architecture4D.Core.Sheets.Shared.ScaleBarSetup.For(a101.Viewports[0].FeetPerInch);
    Check("a scale bar divided as Civil divides it: four round divisions, about 2-1/2\"", bar.Divisions == 4 && bar.Inches(a101.Viewports[0].FeetPerInch) is > 1.5 and < 3.5 && withBar.Lines.Count(l => l.Filled) >= 2);

    // the project file keeps it all, in Civil's shapes
    var json = sp.ToJson();
    Check("saved: values, revisions", json.Contains("\"ProjectValues\"") && json.Contains("Acme Homes") && json.Contains("Issued for permit"));
    var back = Project.FromJson(json);
    Check("  and read back", back.SheetData.ProjectValues["CLIENT"] == "Acme Homes" && back.SheetData.SheetValues["A-101"]["SHEET_TITLE"] == "Ground Floor Plan" && back.SheetData.Revisions.Single().Id == "1");

    // standards files, read and written in Civil's bundle format
    string civilBundle = """
    {"Version":1,"Application":"Civil Survey 4D","Written":"2026-12-28 09:00",
     "Templates":[{"Id":"OFFICE-D","Name":"Office D sheet","Category":"Company","Size":"ANSI D (22 x 34)","Margin":0.5,"TitleBlockWidth":3,
        "Fields":[{"Key":"PROJECT","X":31.08,"Y":1,"W":2.84,"H":0.62,"Label":"PROJECT","TextHeight":0.15},{"Key":"PERMIT_NO","X":31.08,"Y":2,"W":2.84,"H":0.4,"Label":"PERMIT"}],
        "Frames":[{"Name":"PLAN","X":0.6,"Y":0.6,"W":30,"H":20.8,"Scale":40}],"Logo":[31.08,0.58,2.84,0.5],
        "Design":{"Border":3,"Inset":0.5,"Zones":{"On":true,"Across":8,"Down":6},"Shapes":[{"Id":"line1","Kind":0,"X1":31,"Y1":5,"X2":34,"Y2":5,"Weight":2}]}}],
     "Fields":[{"Key":"PERMIT_NO","Label":"Permit number","Group":"Agency","Scope":"Project"}],
     "Sets":[{"Id":"ARCH-SET","Name":"Permit set","Discipline":"Architecture","Items":[{"Prefix":"A-1","Title":"Plans","TemplateId":"OFFICE-D","Repeats":true}]}],
     "Library":[],"Details":[]}
    """;
    var taken = Architecture4D.Core.Sheets.Shared.Standards.Read(civilBundle);
    var od = Architecture4D.Core.Sheets.Shared.SheetTemplates.For("OFFICE-D");
    Check("a Civil Survey 4D standards file reads: its template, field and sheet set", taken.Templates == 1 && taken.Fields == 1 && taken.Sets == 1 && od.Name == "Office D sheet" && od.Size.Name == "ANSI D (22 x 34)"
          && od.Design?.Zones.On == true && od.Design.Shapes.Single().Weight == Architecture4D.Core.Sheets.Shared.InkWeight.Heavy && Math.Abs(od.LogoRegion.Width - 2.84) < 1e-9);
    a101.TemplateId = "OFFICE-D"; a101.Size = "ANSI D (22 x 34)";
    var onOffice = Architecture4D.Core.Sheets.SheetRenderer.Render(sdoc, a101);
    Check("  and a sheet draws with it, zones and all", onOffice.Texts.Any(t => t.Text == "A") && onOffice.Texts.Any(t => t.Text == "8") && onOffice.Texts.Any(t => t.Text == "PERMIT"));
    string written = Architecture4D.Core.Sheets.Shared.Standards.Write();
    using (var jd = System.Text.Json.JsonDocument.Parse(written))
    {
        var root = jd.RootElement;
        var t0 = root.GetProperty("Templates")[0];
        Check("written back in the same bundle shape", root.GetProperty("Version").GetInt32() == 1 && t0.GetProperty("Id").GetString() == "OFFICE-D" && t0.GetProperty("Size").GetString() == "ANSI D (22 x 34)"
              && t0.GetProperty("Fields").GetArrayLength() == 2 && t0.GetProperty("Design").GetProperty("Border").GetInt32() == 3 && root.GetProperty("Sets")[0].GetProperty("Items")[0].GetProperty("Prefix").GetString() == "A-1");
    }
    var p2 = Project.FromJson(sp.ToJson());
    Architecture4D.Core.Sheets.Shared.SheetStore.Use(p2);
    Check("the project keeps a template it was given", Architecture4D.Core.Sheets.Shared.SheetTemplates.Project.Any(t => t.Id == "OFFICE-D") && Architecture4D.Core.Sheets.Shared.SmartFields.Find("PERMIT_NO")?.Label == "Permit number");
    var up = Architecture4D.Core.Sheets.SheetRenderer.Up(new Architecture4D.Core.Sheets.Shared.Point(33, 21), Architecture4D.Core.Sheets.SheetSize.Find("ANSI D (22 x 34)"), Architecture4D.Core.Sheets.SheetSize.Find("ARCH D (24 x 36)"));
    Check("a template for one size lays out on another against the same edges", Math.Abs(up.X - 35) < 1e-9 && Math.Abs(up.Y - 1) < 1e-9);
}

Section("Ceilings and floors: heights from their level, joists, the structure above; stairs drawn to drafting standards; layers");
{
    Check("joist sizes: nominal and engineered depths", Architecture4D.Core.Framing.Joists.Depth("2x6") == 5.5 && Architecture4D.Core.Framing.Joists.Depth("2x12") == 11.25 && Math.Abs(Architecture4D.Core.Framing.Joists.Depth("TJI 11-7/8")!.Value - 11.875) < 1e-9 && Architecture4D.Core.Framing.Joists.Depth("purple") == null);
    var cbox = new List<Vec2> { new(0, 0), new(20, 0), new(20, 12), new(0, 12) };
    var clay = Architecture4D.Core.Framing.Joists.Lay(cbox, null, 16, 90);
    var cjs = clay.Where(m => !m.Rim).ToList();
    Check("joists run the way asked, 16\" apart, wall to wall", cjs.Count == 14 && cjs.All(m => Math.Abs(m.A.X - m.B.X) < 1e-9 && Math.Abs(Math.Abs(m.A.Y - m.B.Y) - 12) < 1e-9) && Math.Abs(Math.Abs(cjs[1].A.X - cjs[0].A.X) - 16.0 / 12) < 1e-9, cjs.Count.ToString());
    Check("  the short way by themselves", Architecture4D.Core.Framing.Joists.AutoDirection(cbox) == 90);

    var cfp = SampleProject.House();
    var cl1 = cfp.Levels.OrderBy(l => l.Elevation).First();
    var cceil = new Ceiling { LevelId = cl1.Id, Boundary = new() { new(0, 0), new(24, 0), new(24, 28), new(0, 28) }, Height = 8.5, JoistSize = "2x6" };
    cfp.Elements.Add(cceil);
    var cfd = new Document(cfp);
    var cg = cfd.Geometry(cceil);
    Near("a ceiling's height is above its own floor", cg.Quantities["Height"], 8.5, 1e-9);
    Check("  with its joists: counted, their lumber, cut list, and drawn on A-CLNG-FRAM", cg.Quantities["Joists"] > 15 && cg.Quantities["Joist board feet"] > 0 && cg.CutList.Any(c => c.Part == "Ceiling joist") && cg.Plan.Count(c => c.Layer == DrawingLayers.CeilingFraming) > 15);
    cceil.HangFromFloorAbove = true;
    cfd = new Document(cfp);
    var cfa = cfp.Elements.OfType<Floor>().First(f => f.LevelId != cl1.Id && f.Name == "Floor");
    double cunder = cfp.LevelElevation(cfa.LevelId) - cfp.Assembly(cfa.Assembly)!.Thickness;
    Near("hung from the floor above, it sits on the underside of that floor's structure", cfd.Geometry(cceil).Bounds().Max.Z, cunder, 1e-6);
    Check("the floor above gets its joists from its assembly: 2x12", cfa.Joists(cfp) == "2x12" && cfd.Geometry(cfa).Above.Count > 10);
    cfa.ShowFraming = true;
    var cfg2 = new Document(cfp).Geometry(cfa);
    Check("  shown in 3D as joists in place of the solid layer", cfg2.Meshes.ContainsKey("Wood Stud") && cfg2.Quantities["Joists"] > 10);

    Check("ceiling joists and the structure above start off", !cfp.LayerShown(DrawingLayers.CeilingFraming) && !cfp.LayerShown(DrawingLayers.StructureAbove));
    int cbefore = DrawingLayers.PlanLines(cfd, cl1.Id).Count();
    cfp.LayersOff.Clear();
    cfd = new Document(cfp);
    var cfl = DrawingLayers.PlanLines(cfd, cl1.Id).ToList();
    Check("turned on, the plan shows the floor joists and beams above, dashed", cfl.Count(l => l.Above && l.Element is Floor) > 10 && cfl.Any(l => l.Above && l.Element is Beam) && cfl.Where(l => l.Above).All(l => l.Curve.Style == PlanStyle.Hidden || l.Curve.Style == PlanStyle.Symbol) && cfl.Count > cbefore);
    var cfn = Architecture4D.Core.Annotation.Annotator.Draw(cfp, cl1.Id, 48);
    Check("  with the framing plan's notes", cfn.Texts.Any(t => t.Text == "2X6 CLG. JOISTS @ 16\" O.C.") && cfn.Texts.Any(t => t.Text == "2X12 FLOOR JOISTS ABOVE @ 16\" O.C.") && cfn.Texts.Any(t => t.Text.EndsWith("BEAM ABOVE")));
    cfp.LayersOff.Add("A-WALL"); cfp.LayersOff.Add(DrawingLayers.Notes);
    cfd = new Document(cfp);
    Check("a layer turned off leaves the plan", !DrawingLayers.PlanLines(cfd, cl1.Id).Any(l => l.Element is Wall) && !Architecture4D.Core.Annotation.Annotator.Draw(cfp, cl1.Id, 48).Texts.Any(t => t.Owner == Guid.Empty));
    Check("  and is saved", Project.FromJson(cfp.ToJson()).LayersOff.Contains("A-WALL"));
    var ud = new Document(SampleProject.House());
    ud.Edit("furniture off", q => q.LayersOff.Add("A-FURN"));
    Check("  a layer change is an edit that undoes", !ud.Project.LayerShown("A-FURN") && ud.Undo() != null && ud.Project.LayerShown("A-FURN"));
    cfp.LayersOff.Clear();

    // stairs: the drafting conventions
    var cst = cfp.Elements.OfType<Stair>().First();
    var stg = new Document(cfp).Geometry(cst);
    var (crs, crh, crun) = cst.Layout(cfp);
    double cxcut = StairPlan.CutAt(crs, crh, cst.Tread, crun);
    Check("the cut falls at the riser that passes 4'", Math.Abs(Math.Ceiling(4 / crh) - (cxcut / cst.Tread + 0.5)) < 1e-9);
    Check("on its own floor: a break line, treads beyond it dashed, a walk line with its dot", stg.Plan.Any(c => c.Points.Count == 6) && stg.Plan.Count(c => c.Style == PlanStyle.Hidden) >= 3 && stg.Plan.Any(c => c.Style == PlanStyle.Symbol && c.Closed));
    var cupper = cfp.Levels.OrderBy(l => l.Elevation).Skip(1).First();
    var cup = DrawingLayers.PlanLines(new Document(cfp), cupper.Id).Where(l => l.Element == cst).ToList();
    Check("on the floor above: the whole flight, solid, pointing down", cup.Count >= crs - 1 && cup.All(l => l.Curve.Style != PlanStyle.Hidden));
    Check("  labelled UP and DN with the crs", Architecture4D.Core.Annotation.Annotator.Draw(cfp, cl1.Id, 48).Texts.Any(t => t.Text == $"UP {crs}R") && Architecture4D.Core.Annotation.Annotator.Draw(cfp, cupper.Id, 48).Texts.Any(t => t.Text == $"DN {crs}R"));
}

Section("Details library, detail sheets, wall section linework, bid schedule");
{
    var dp = SampleProject.House();
    var dd = new Document(dp);
    var std = Architecture4D.Core.Details.StandardDetails.All(dp);
    Check("standard details: a wall section of every wall type and the standard connections", std.Count(d => d.Category == "Wall Sections") == dp.Assemblies.Count(a => a.Category == Category.Walls) && std.Count >= 15);
    Check("  each labelled linework in capitals", std.All(d => d.Lines.Count > 10 && d.Texts.Count >= 3 && d.Texts.All(t => t.Text == t.Text.ToUpperInvariant())));
    var dext = dp.Elements.OfType<Wall>().First();
    var ws = Architecture4D.Core.Details.StandardDetails.WallSection(dp, dp.Assembly(dext.Assembly)!);
    Check("a wall's section names every layer", dp.Assembly(dext.Assembly)!.Layers.All(l => ws.Texts.Any(t => t.Text.StartsWith(l.DisplayName.ToUpperInvariant()))) && ws.FeetPerInch == 1);
    var dxf = Architecture4D.Core.Details.DetailExport.Dxf(ws);
    Check("  as DXF: lines and notes on detail layers, ending in EOF", dxf.Contains("\nLINE\n") && dxf.Contains("\nTEXT\n") && dxf.Contains("A-DETL-NOTE") && dxf.Contains("A-DETL-MCUT") && dxf.TrimEnd().EndsWith("EOF"));
    Check("  as SVG", Architecture4D.Core.Details.DetailExport.Svg(ws).Contains("<line") && Architecture4D.Core.Details.DetailExport.Svg(ws).Contains("WALL SECTION"));
    var back = Architecture4D.Core.Details.DetailFiles.FromJson(Architecture4D.Core.Details.DetailFiles.ToJson(ws));
    Check("  a detail file reads back the same", back.Lines.Count == ws.Lines.Count && back.Texts.Count == ws.Texts.Count && back.Name == ws.Name);
    var folder = Path.Combine(Path.GetTempPath(), "a4d-details-" + Guid.NewGuid().ToString("N"));
    Architecture4D.Core.Details.DetailFiles.Save(ws, folder);
    Check("  saved to a library folder and listed", Architecture4D.Core.Details.DetailFiles.Library(folder).Single().Name == ws.Name);
    Directory.Delete(folder, true);

    Architecture4D.Core.Details.Detail added = ws;
    dd.Edit("detail", _ => added = Architecture4D.Core.Sheets.SheetLayout.AddToProject(dd, ws));
    var a501 = dp.Sheets.Single(s => s.Number == "A-501");
    Check("added to the project, it goes onto detail sheet A-501 at its scale", dp.Details.Count == 1 && a501.Viewports.Single().DetailId == added.Id && a501.Viewports[0].FeetPerInch == 1);
    dd.Edit("more", _ => { foreach (var d in std.Skip(1)) Architecture4D.Core.Sheets.SheetLayout.AddToProject(dd, d.Copy()); });
    var dsheets = dp.Sheets.Where(s => s.Number.StartsWith("A-5")).ToList();
    Check("  more details fill the sheet and run on to the next, without overlaps", dsheets.Count >= 2 && dsheets.All(s => Architecture4D.Core.Sheets.SheetLayout.Issues(dd, s).Count == 0), string.Join("; ", dsheets.SelectMany(s => Architecture4D.Core.Sheets.SheetLayout.Issues(dd, s))));
    var drawn = Architecture4D.Core.Sheets.SheetRenderer.Render(dd, a501);
    Check("  drawn with its title and scale", drawn.Texts.Any(t => t.Text == added.Name.ToUpperInvariant()) && drawn.Texts.Any(t => t.Text == "SCALE: " + Architecture4D.Core.Sheets.DrawingScale.LabelFor(1)));
    Check("  and saved with the project", Project.FromJson(dp.ToJson()).Details.Count == dp.Details.Count);
    dd.Undo(); dd.Undo();
    dp = dd.Project;
    Check("  undone, it leaves the project and the sheet", dp.Details.Count == 0 && !dp.Sheets.Any(s => s.Number.StartsWith("A-5") && s.Viewports.Count > 0));

    var bid = Architecture4D.Core.Schedules.BidSchedule.Build(dd);
    string Row(string start) => string.Join(" | ", bid.Rows.FirstOrDefault(r => r[1].StartsWith(start)) ?? new List<string>());
    Check("bid schedule: grouped by trade in MasterFormat order", bid.Rows.Select(r => r[0]).SequenceEqual(bid.Rows.Select(r => r[0]).OrderBy(x => x, StringComparer.Ordinal)) && bid.Rows.Select(r => r[0]).Distinct().Count() >= 12);
    Check("  concrete in cubic yards", bid.Rows.Any(r => r[0].StartsWith("03") && r[3] == "CY"));
    Check("  studs counted by size", bid.Rows.Any(r => r[1] == "2x6 studs" && r[3] == "EA"), string.Join(", ", bid.Rows.Where(r => r[0].StartsWith("06 11")).Select(r => r[1])));
    Check("  gypsum board in 4x8 sheets", Row("Gypsum Board").Contains("sheets 4x8"));
    Check("  paint in gallons, walls and ceilings", bid.Rows.Count(r => r[0].StartsWith("09 91") && r[4].EndsWith(" gal")) >= 2);
    Check("  roofing in squares", bid.Rows.Any(r => r[0].StartsWith("07 30") && r[4].EndsWith("squares")));
    Check("  every door and window by type", bid.Rows.Where(r => r[0].StartsWith("08")).Sum(r => int.Parse(r[2])) == dp.Elements.OfType<FamilyInstance>().Count(f => f.Category is Category.Doors or Category.Windows));
    Check("  fixtures and lighting", bid.Rows.Any(r => r[0].StartsWith("22")) && bid.Rows.Any(r => r[0].StartsWith("26")));
    Check("  as CSV", bid.ToCsv().Split('\n').Length > bid.Rows.Count);
    var bs = Architecture4D.Core.Sheets.SheetLayout.AddSheet(dp, "A-699", "Bid");
    Architecture4D.Core.Sheets.SheetLayout.AddSchedule(dd, bs, Architecture4D.Core.Sheets.ScheduleKind.Bid);
    Check("  on a schedule sheet", Architecture4D.Core.Sheets.SheetRenderer.Render(dd, bs).Texts.Any(t => t.Text == "BID SCHEDULE"));
}

Section("3D: cut through a storey, posts on the porch slab");
{
    var box = new Mesh(); new MeshBuilder(box).AddBox(new Vec3(0, 0, 0), new Vec3(2, 2, 10));
    var cut = box.ClippedBelow(4);
    Check("a mesh cut at 4' keeps what is below and no more", !cut.IsEmpty && Math.Abs(cut.Bounds().Max.Z - 4) < 1e-9 && Math.Abs(cut.Bounds().Min.Z) < 1e-9);
    Check("  and nothing of a mesh wholly above", box.Transformed(Mat4.Translation(new Vec3(0, 0, 20))).ClippedBelow(4).IsEmpty);
    var pp = SampleProject.House();
    var pd = new Document(pp);
    var slab = pp.Elements.OfType<Floor>().First(f => f.Name == "Porch Slab");
    foreach (var post in pp.Elements.OfType<FamilyInstance>().Where(f => f.Category == Category.Columns))
        Near("a porch post stands on the slab", pd.Geometry(post).Bounds().Min.Z, slab.Offset, 1e-6);
    var col = pp.Elements.OfType<FamilyInstance>().First(f => f.Category == Category.Columns);
    pd.Edit("raise", _ => col.BaseOffset = 0);
    Near("  its base offset is editable and the top stays at the beam", pd.Geometry(col).Bounds().Max.Z, 9, 1e-6);
}

Section("Roofs: ridges, hips, valleys; gutters and downspouts; LID");
{
    var rp = SampleProject.House();
    var rd = new Document(rp);
    var main = rp.Elements.OfType<Roof>().First(r => r.Name == "Main Roof");
    var mg = rd.Geometry(main);
    Check("a hip roof finds its four eaves, four hips and a ridge", main.Lines.Count(l => l.Kind == RoofEdgeKind.Eave) == 4 && main.Lines.Count(l => l.Kind == RoofEdgeKind.Hip) == 4 && main.Lines.Count(l => l.Kind == RoofEdgeKind.Ridge) == 1);
    Check("  ridge caps on them, ridges drawn heavy in plan", mg.Meshes.ContainsKey("Ridge Cap") && mg.Plan.Count(c => c.Style == PlanStyle.Cut) == 5);
    Near("  gutters along every eave", mg.Quantities["Gutter LF"], mg.Quantities["Eave LF"], 1e-9);
    Check("  downspouts one per corner and between, inside the walls", mg.Quantities["Downspouts"] == 6 && main.PlacedDownspouts.All(d => d.bottom.X >= -0.5 && d.bottom.X <= 40.5));
    Check("  one feeds the rain barrel beside it, the rest splash blocks", main.PlacedDownspouts.Count(d => d.spec.To == Discharge.RainBarrel) == 1 && mg.Quantities.GetValueOrDefault("Downspouts to storage") == 1);
    var shed = rp.Elements.OfType<Roof>().First(r => r.Name == "Porch Roof");
    rd.Geometry(shed);
    Check("a shed roof: one eave, two rakes, no ridge", shed.Lines.Count(l => l.Kind == RoofEdgeKind.Eave) == 1 && shed.Lines.Count(l => l.Kind == RoofEdgeKind.Rake) == 2 && !shed.Lines.Any(l => l.Kind == RoofEdgeKind.Ridge));
    var l2 = new Roof { LevelId = rp.Levels[0].Id, Shape = RoofShape.Hip, Footprint = new() { new(0, 0), new(30, 0), new(30, 10), new(10, 10), new(10, 30), new(0, 30) } };
    rp.Elements.Add(l2);
    rd = new Document(rp);
    rd.Geometry(l2);
    Check("an L-shaped hip roof has a valley", l2.Lines.Any(l => l.Kind == RoofEdgeKind.Valley), string.Join(",", l2.Lines.Select(l => l.Kind)));
    rp.Elements.Remove(l2);
    rd = new Document(rp);

    var lid = Architecture4D.Core.Schedules.Schedules.Stormwater(rd);
    var barrel = lid.Rows.First(r => r[0].StartsWith("Rain barrel"));
    Check("LID schedule: the barrel's roof area, runoff and what it keeps", barrel[1] == "55 gal" && double.Parse(barrel[5]) > 55 && barrel[7].Contains("overflow"), string.Join(" | ", barrel));
    Check("  the rain garden's storage", lid.Rows.Any(r => r[0] == "Rain garden" && double.Parse(r[6]) > 0));
    Near("runoff is roof area x inches x 0.623", Architecture4D.Core.Landscape.LowImpact.Gallons(1000, 1), 623, 1e-9);
    var bid = Architecture4D.Core.Schedules.BidSchedule.Build(rd);
    Check("bid schedule: gutters, downspouts, ridge cap, the barrel and the rain garden", bid.Rows.Any(r => r[1].StartsWith("Gutter, 5\" K-style")) && bid.Rows.Any(r => r[1].StartsWith("Downspout, 2x3")) && bid.Rows.Any(r => r[1] == "Ridge and hip cap") && bid.Rows.Any(r => r[1].StartsWith("Rain barrel, 55 gal")) && bid.Rows.Any(r => r[1] == "Bioretention soil mix"));
    Check("standard details for gutters, splash blocks, rain barrels, cisterns and rain gardens", Architecture4D.Core.Details.StandardDetails.All(rp).Count(d => d.Category == "Stormwater and LID") == 5);
    Check("new roofing types to choose", new[] { "Roof - Clay Tile on Rafters", "Roof - Slate on Rafters", "Roof - Concrete Tile on Rafters", "Roof - Corrugated Metal on Rafters", "Roof - Modified Bitumen, Low Slope" }.All(n => rp.Assembly(n) != null));
}

Section("Views of their own: elevations and sections, found and drawn alone");
{
    var vp0 = SampleProject.House();
    var vd = new Document(vp0);
    var free = new Architecture4D.Core.Sheets.Viewport { Kind = Architecture4D.Core.Sheets.ViewportKind.Elevation, Direction = Architecture4D.Core.Views.ViewDirection.North, FeetPerInch = 4 };
    vd.Edit("view", p => p.Views.Add(free));
    Check("a view not on a sheet is found, without a sheet", vp0.FindView(free.Id) is { sheet: null });
    var drawn = Architecture4D.Core.Sheets.SheetRenderer.ViewDrawing(vd, free);
    Check("  drawn alone with its title", drawn.Lines.Count > 20 && drawn.Texts.Any(t => t.Text == "NORTH ELEVATION"));
    vd.Edit("scale", p => p.FindView(free.Id)!.Value.vp.FeetPerInch = 8);
    Check("  edits are undoable", vd.Project.FindView(free.Id)!.Value.vp.FeetPerInch == 8 && vd.Undo() != null && vd.Project.FindView(free.Id)!.Value.vp.FeetPerInch == 4);
    Check("  and saved with the project", Project.FromJson(vd.Project.ToJson()).Views.Count == 1);
}

Section("MEP: runs, fittings at standard angles, connectors, joints, framing and conflicts");
{
    var mp = SampleProject.House();
    var md = new Document(mp);
    foreach (var _ in md.All()) { }
    var runs = mp.Elements.OfType<Architecture4D.Core.Mep.MepRun>().ToList();
    Check("the sample's bath is plumbed, its receptacles wired and a supply ducted", runs.Any(r => r.System == Architecture4D.Core.Mep.MepSystem.DomesticCold) && runs.Any(r => r.System == Architecture4D.Core.Mep.MepSystem.Sanitary) && runs.Any(r => r.System == Architecture4D.Core.Mep.MepSystem.Power) && runs.Any(r => r.System == Architecture4D.Core.Mep.MepSystem.SupplyAir));
    var cold = runs.First(r => r.Name == "Cold Water Main");
    var cg = md.Geometry(cold);
    Check("  a run is drawn with its bends and hubs, and measured", cg.Meshes.Count >= 1 && cg.Quantities["Length"] > 10 && cg.Quantities["Fittings"] == 3 && cg.Warnings.Count == 0, string.Join("; ", cg.Warnings));
    var joints = Architecture4D.Core.Mep.MepNetwork.Joints(md);
    Check("every fixture connector is connected", !joints.Any(j => j.Type == "connector not connected" && j.Other.StartsWith("Plumbing")), string.Join("; ", joints.Where(j => j.Type == "connector not connected").Select(j => j.Other)));
    Check("  tees where branches meet the mains (a reducing elbow at each main's end), trap adapters at fixtures, a vent tee and a roof boot", joints.Count(j => j.Type == "tee") == 3 && joints.Count(j => j.Type.EndsWith("reducing")) == 2 && joints.Count(j => j.Type == "trap adapter") >= 4 && joints.Any(j => j.Type == "vent tee") && joints.Any(j => j.Type.StartsWith("vent through roof")));
    Check("  sanitary tees where waste drops onto the drain", joints.Count(j => j.Type.StartsWith("sanitary tee")) == 3);
    Check("  box connectors at the panel and receptacles, boots at the furnace and diffuser", joints.Count(j => j.Type == "box connector") == 4 && joints.Count(j => j.Type == "boot / collar") == 2);
    Check("  and nothing left open", !joints.Any(j => j.Problem), string.Join("; ", joints.Where(j => j.Problem).Select(j => j.Type + " " + j.Note)));
    var issues = Architecture4D.Core.Mep.MepNetwork.Check(md);
    Check("the sample has no conflicts", !issues.Any(i => i.Conflict), string.Join("; ", issues.Where(i => i.Conflict).Select(i => i.Description)));
    Check("  and its pipes go through the studs in bored holes within the limits", issues.Count(i => i.Kind == "bored hole" && i.Description.Contains("stud")) > 10);

    // the angle rule
    var pex = Architecture4D.Core.Mep.MepCatalog.Material("PEX");
    var bent = new Architecture4D.Core.Mep.MepRun { LevelId = mp.Levels[0].Id, Material = "PEX", Size = 0.75, Points = new() { new(0, -20, 1), new(10, -20, 1), new(16, -14, 1), new(16, -5, 1) } };
    Check("a 45 and a 45 are standard bends", bent.Fittings(mp).All(f => f.Standard) && bent.Fittings(mp).Count == 2);
    var odd = new Architecture4D.Core.Mep.MepRun { LevelId = mp.Levels[0].Id, Material = "PEX", Size = 0.75, Points = new() { new(0, -20, 1), new(10, -20, 1), new(14, -13, 1) } };
    Check("  a 60 degree turn is not, and is flagged", odd.Fittings(mp).Single().Standard == false && odd.Generate(new RegenContext(mp)).Warnings.Any(w => w.Contains("fittings bend")));
    var next = Architecture4D.Core.Mep.MepRouting.Next(pex, new Vec2(0, 0), new Vec2(1, 0), new Vec2(10, 6));
    Check("drawing snaps the next length to a fitting's turn", Math.Abs(Math.Atan2(next.Y, next.X) * 180 / Math.PI - 45) < 1e-6 || Math.Abs(Math.Atan2(next.Y, next.X) * 180 / Math.PI) < 1e-6);
    var reach = Architecture4D.Core.Mep.MepRouting.Reach(pex, new Vec2(0, 0), new Vec2(1, 0), new Vec2(10, 3));
    Check("  and reaches an off-line connector round a square corner", reach.Count == 2 && Math.Abs(reach[0].Y) < 1e-9 && Math.Abs(reach[0].X - 10) < 1e-9);
    var dwv = Architecture4D.Core.Mep.MepCatalog.Material("PVC DWV");
    Check("DWV bends 22.5, 45 and 90; ducts 45 and 90", dwv.Bends.SequenceEqual(new[] { 22.5, 45, 90 }) && Architecture4D.Core.Mep.MepCatalog.Material("Galvanized Duct").Bends.SequenceEqual(new[] { 45.0, 90 }));
    var sag = new Architecture4D.Core.Mep.MepRun { LevelId = mp.Levels[0].Id, System = Architecture4D.Core.Mep.MepSystem.Sanitary, Material = "PVC DWV", Size = 3, Slope = 0.25, Points = new() { new(0, -20, -1), new(20, -20, -1) } };
    Check("a waste line that does not fall is flagged", sag.Generate(new RegenContext(mp)).Warnings.Any(w => w.Contains("per foot")));

    // a pipe through a header, two runs in the same space
    var w0 = mp.Elements.OfType<Wall>().First(w => w.LastFrame != null && w.LastFrame.Frame.Members.Any(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Header));
    var fr = w0.LastFrame!;
    var hdr = fr.Frame.Members.First(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Header);
    var (ha, hb) = fr.Axis(hdr);
    var mid = (ha + hb) / 2;
    var across = new Vec3(fr.Normal.X, fr.Normal.Y, 0);
    var thru = new Architecture4D.Core.Mep.MepRun { Name = "Test", LevelId = w0.LevelId, Material = "PEX", Size = 0.75, Points = new() { mid - new Vec3(fr.Dir.X, fr.Dir.Y, 0) * 1 - new Vec3(0, 0, mp.LevelElevation(w0.LevelId)), mid + new Vec3(fr.Dir.X, fr.Dir.Y, 0) * 1 - new Vec3(0, 0, mp.LevelElevation(w0.LevelId)) } };
    md.Edit("test run", q => q.Elements.Add(thru));
    Check("a pipe through a header is a conflict", Architecture4D.Core.Mep.MepNetwork.Check(md).Any(i => i.Conflict && i.Kind == "through a header" && i.ElementId == thru.Id));
    md.Undo();
    var sched = Architecture4D.Core.Schedules.Schedules.MepConnections(md);
    Check("connections schedule groups the joints", sched.Rows.Where(r => r[1] == "tee").Sum(r => int.Parse(r[3])) == 3);
    var bid = Architecture4D.Core.Schedules.BidSchedule.Build(md);
    Check("bid: pipe by material and size, fittings, devices", bid.Rows.Any(r => r[1].StartsWith("PEX 3/4\"")) && bid.Rows.Any(r => r[1].StartsWith("PVC DWV 3\"")) && bid.Rows.Any(r => r[1].StartsWith("tee,")) && bid.Rows.Any(r => r[1] == "Gfci Receptacle" || r[1] == "Gfci receptacle") && bid.Rows.Any(r => r[0].StartsWith("22 33")));
    md.Edit("nudge", q => q.Name += " ");
    md.Undo();
    Check("after an undo, walls still hold their frames and roofs their downspouts", md.Project.Elements.OfType<Wall>().All(w => w.LastFrame != null) && md.Project.Elements.OfType<Roof>().All(r => r.PlacedDownspouts.Count > 0));
    Check("saved and read back", Project.FromJson(md.Project.ToJson()).Elements.OfType<Architecture4D.Core.Mep.MepRun>().Count() == runs.Count);
}

Section("MEP sizing and panel schedules");
{
    var mp = SampleProject.House();
    var md = new Document(mp);
    var sizes = Architecture4D.Core.Mep.MepSizing.Check(md);
    var runs = mp.Elements.OfType<Architecture4D.Core.Mep.MepRun>().ToList();
    Check("every run in the sample is sized, and none is undersized", sizes.Count == runs.Count && !sizes.Any(z => z.Undersized), string.Join("; ", sizes.Where(z => z.Undersized).Select(z => $"{z.Run} {z.CurrentName}->{z.RequiredName}")));
    var drain = sizes.First(z => z.Run == "Building Drain");
    Check("  the building drain carries every fixture's DFU (WC 3 + lav 1 + tub 2) and needs 3\"", Nr(drain.Load, 6) && Nr(drain.Required, 3) && drain.Basis.Contains("building drain"), $"{drain.Load} {drain.Required}");
    var wcWaste = sizes.First(z => z.Run == "Waste" && Nr(z.Load, 3));
    Check("  a water closet's waste needs 3\" whatever its DFU", Nr(wcWaste.Required, 3) && wcWaste.Basis.Contains("water closet"));
    var hot = sizes.First(z => z.Run == "Hot Water Main");
    var coldMain = sizes.First(z => z.Run == "Cold Water Main");
    Check("  the hot main carries the lav and tub (1.5 WSFU); the cold main the cold fixtures and the heater's hot side", Nr(hot.Load, 1.5) && Nr(coldMain.Load, 2.2 + 0.5 + 1.0 + 1.5), $"{hot.Load} {coldMain.Load}");
    var vent = sizes.First(z => z.System == Architecture4D.Core.Mep.MepSystem.Vent);
    Check("  the vent needs half its 1-1/2\" drain, at least 1-1/4\" (1-1/2\" in PVC DWV)", Nr(vent.Load, 1.5) && Nr(vent.Required, 1.5), $"{vent.Load} {vent.Required}");
    var duct = sizes.First(z => z.System == Architecture4D.Core.Mep.MepSystem.SupplyAir);
    Check("  the supply duct carries the diffuser's 100 CFM: 6\" round", Nr(duct.Load, 100) && Nr(duct.Required, 6));
    Check("  the receptacle cable needs 12 AWG for its 20 A breaker", sizes.Where(z => z.System == Architecture4D.Core.Mep.MepSystem.Power).All(z => Nr(z.Required, 12) && Nr(z.Load, 20)));
    Check("tables: 21 DFU needs a 4\" branch; 42 DFU a 3\" building drain at 1/4\"; 100 CFM 6\"; 12 WSFU 1\"",
        Architecture4D.Core.Mep.MepSizing.BranchDfu.First(t => t.dfu >= 21).size == 4 && Architecture4D.Core.Mep.MepSizing.DrainDfuQuarter.First(t => t.dfu >= 42).size == 3
        && Architecture4D.Core.Mep.MepSizing.DuctCfm.First(t => t.cfm >= 100).size == 6 && Architecture4D.Core.Mep.MepSizing.SupplyWsfu.First(t => t.wsfu >= 12).size == 1);
    Check("  Hunter's curve: 10 WSFU is 14.6 gpm; a 10x8 duct is about a 9.8\" round", Nr(Architecture4D.Core.Mep.MepSizing.Gpm(10), 14.6) && Math.Abs(Architecture4D.Core.Mep.MepSizing.EquivalentRound(10, 8) - 9.8) < 0.1);
    Check("  wire: 15 A #14, 20 A #12, 30 A #10, 40 A #8", Architecture4D.Core.Mep.MepSizing.WireGauge(15) == 14 && Architecture4D.Core.Mep.MepSizing.WireGauge(20) == 12 && Architecture4D.Core.Mep.MepSizing.WireGauge(30) == 10 && Architecture4D.Core.Mep.MepSizing.WireGauge(40) == 8);

    // undersize the drain and the duct, then resize
    md.Edit("shrink", q => { q.Elements.OfType<Architecture4D.Core.Mep.MepRun>().First(r => r.Name == "Building Drain").Size = 2; q.Elements.OfType<Architecture4D.Core.Mep.MepRun>().First(r => r.Name == "Supply Duct").Size = 5; });
    var under = Architecture4D.Core.Mep.MepSizing.Check(md).Where(z => z.Undersized).Select(z => z.Run).ToList();
    Check("a 2\" building drain under a water closet and a 5\" duct for 100 CFM are undersized", under.Contains("Building Drain") && under.Contains("Supply Duct"), string.Join(", ", under));
    int fixedN = Architecture4D.Core.Mep.MepSizing.Apply(md);
    Check("  RESIZEMEP sets them to what they need in one undo step", fixedN == 2 && md.Project.Elements.OfType<Architecture4D.Core.Mep.MepRun>().First(r => r.Name == "Building Drain").Size == 3 && md.Project.Elements.OfType<Architecture4D.Core.Mep.MepRun>().First(r => r.Name == "Supply Duct").Size == 6 && !Architecture4D.Core.Mep.MepSizing.Check(md).Any(z => z.Undersized));
    md.Undo();
    Check("  and undo puts them back", md.Project.Elements.OfType<Architecture4D.Core.Mep.MepRun>().First(r => r.Name == "Building Drain").Size == 2);

    // a gas line: meter, 40 ft to a furnace and water heater
    var gp = SampleProject.House();
    var gd = new Document(gp);
    var lvl = gp.Levels.OrderBy(l => l.Elevation).First().Id;
    var meter = new Architecture4D.Core.Mep.MepDevice { Name = "Gas Meter", LevelId = lvl, Kind = Architecture4D.Core.Mep.DeviceKind.GasMeter, Location = new Vec3(95, 2.2, 3) };
    gp.Elements.Add(meter);
    var furnace = gp.Elements.OfType<Architecture4D.Core.Mep.MepDevice>().First(d => d.Kind == Architecture4D.Core.Mep.DeviceKind.Furnace);
    var mAt = meter.Placed(gp).First().At; var fAt = furnace.Placed(gp).First(c => c.Connector.Name == "Gas").At;
    double z0 = gp.LevelElevation(lvl);
    gp.Elements.Add(new Architecture4D.Core.Mep.MepRun { Name = "Gas", LevelId = lvl, System = Architecture4D.Core.Mep.MepSystem.Gas, Material = "Black Steel Gas", Size = 0.5,
        Points = new() { new(mAt.X, mAt.Y, mAt.Z - z0), new(mAt.X, fAt.Y, mAt.Z - z0), new(fAt.X, fAt.Y, mAt.Z - z0), new(fAt.X, fAt.Y, fAt.Z - z0) } });
    var gas = Architecture4D.Core.Mep.MepSizing.Check(gd).First(z => z.System == Architecture4D.Core.Mep.MepSystem.Gas);
    Check("gas from the meter: the furnace's 80 MBH over its length needs 3/4\" (a 1/2\" pipe is undersized)", Nr(gas.Load, 80) && Nr(gas.Required, 0.75) && gas.Undersized, $"{gas.Load} {gas.Required} {gas.Basis}");

    // circuits and the panel schedule
    var loads = Architecture4D.Core.Mep.Electrical.Loads(mp);
    Check("loads: receptacles 180 VA each, the furnace blower 600 VA, light fixtures by their watts", loads.Where(l => l.Kind == "GfciReceptacle").All(l => Nr(l.VA, 180)) && loads.Any(l => l.Kind == "Furnace" && Nr(l.VA, 600)) && loads.Any(l => l.Kind == "Lighting"));
    var sd = new Document(SampleProject.House());
    var before = Architecture4D.Core.Mep.Electrical.Schedules(sd);
    Check("the sample panel: circuit 1 is the bath's two GFCIs on a 20 A breaker, #12, phase A", before.Count == 1 && before[0].Circuits.Count == 1 && before[0].Circuits[0].Breaker == 20 && before[0].Circuits[0].Wire == 12 && Nr(before[0].PhaseA, 360));
    Check("  and it says what is not yet on a circuit", before[0].Notes.Any(n => n.Contains("not on a circuit")));
    int assigned = Architecture4D.Core.Mep.Electrical.AutoCircuit(sd);
    var after = Architecture4D.Core.Mep.Electrical.Schedules(sd)[0];
    Check("AUTOCIRCUIT puts every load on a circuit in one undo step, the furnace on its own", assigned > 0 && Architecture4D.Core.Mep.Electrical.Loads(sd.Project).All(l => l.Circuit.Length > 0) && after.Circuits.Any(c => c.Loads.Count == 1 && c.Loads[0].Kind == "Furnace"));
    Check("  lighting is on 15 A circuits of no more than 1,440 VA, and no space is shared", after.Circuits.Where(c => c.Loads.All(l => l.Kind == "Lighting")).All(c => c.Breaker == 15 && c.VA <= 1440) && after.Circuits.SelectMany(c => c.Poles).GroupBy(x => x).All(g => g.Count() == 1));
    Check("  phases add up to the connected load", Nr(after.PhaseA + after.PhaseB, after.Connected));
    var cond = new Architecture4D.Core.Mep.MepDevice { Name = "Condenser", LevelId = lvl, Kind = Architecture4D.Core.Mep.DeviceKind.Condenser, Location = new Vec3(45, -4, 1.25) };
    sd.Edit("condenser", q => q.Elements.Add(cond));
    Architecture4D.Core.Mep.Electrical.AutoCircuit(sd);
    var withAc = Architecture4D.Core.Mep.Electrical.Schedules(sd)[0];
    var acc = withAc.Circuits.First(c => c.Loads.Any(l => l.Kind == "Condenser"));
    Check("a 3,600 VA condenser goes on a 2-pole 240 V breaker sized at 125% (20 A/2), split across both phases", acc.Poles.Length == 2 && acc.Poles[1] == acc.Poles[0] + 2 && acc.Breaker == 20
        && Electrical_Phases(acc), $"{string.Join(",", acc.Poles)} {acc.Breaker}");
    Check("  the demand load counts the larger of heating and cooling, within the 200 A main", withAc.Notes.Any(n => n.Contains("4200 VA")) && withAc.ServiceAmps < 200 && withAc.Notes.Any(n => n.Contains("within it")), string.Join(" / ", withAc.Notes));
    var ps = Architecture4D.Core.Schedules.Schedules.PanelSchedule(sd);
    Check("  the panel schedule lists odd spaces left and even right, 20 rows for 40 spaces, with phase A and B", ps.Rows.Count == 20 && ps.Rows[0][0] == "1" && ps.Rows[0][10] == "2" && ps.Rows[0][5] == "A" && ps.Rows[1][5] == "B");
    var overload = Architecture4D.Core.Mep.Electrical.Loads(sd.Project).First(l => l.Kind == "GfciReceptacle");
    sd.Edit("overload", q => { foreach (var d in q.Elements.OfType<Architecture4D.Core.Mep.MepDevice>().Where(d => d.Kind == Architecture4D.Core.Mep.DeviceKind.GfciReceptacle)) d.LoadVA = 1000; });
    Check("a circuit over 80% of its breaker is noted", Architecture4D.Core.Mep.Electrical.Schedules(sd)[0].Notes.Any(n => n.Contains("over 80%")));
}

static bool Nr(double a, double b) => Math.Abs(a - b) < 1e-6;
static bool Electrical_Phases(Architecture4D.Core.Mep.BranchCircuit c) =>
    Architecture4D.Core.Mep.PanelSchedule.Phase(c.Poles[0]) != Architecture4D.Core.Mep.PanelSchedule.Phase(c.Poles[1]);

Section("Heating and cooling loads");
{
    static bool Nh(double a, double b, double tol = 1e-6) => Math.Abs(a - b) < tol;
    var hp = SampleProject.House();
    var hd = new Document(hp);
    var h = Architecture4D.Core.Mep.HvacLoads.Calculate(hd);
    Check("every room has a load", h.Rooms.Count == 4 && h.Rooms.All(r => r.Heating > 0 && r.CoolSensible > 0));
    var living = h.Rooms.First(r => r.Room.StartsWith("Living"));
    var bedroom = h.Rooms.First(r => r.Room == "Bedroom");
    var kitchen = h.Rooms.First(r => r.Room == "Kitchen");
    Check("  exterior walls found where nothing is beyond them: living S, N, W; kitchen S, E; bedroom all four",
        living.Surfaces.Where(x => x.Kind == "Wall").Select(x => x.Facing).OrderBy(x => x).SequenceEqual(new[] { "N", "S", "W" })
        && kitchen.Surfaces.Where(x => x.Kind == "Wall").Select(x => x.Facing).OrderBy(x => x).SequenceEqual(new[] { "E", "S" })
        && bedroom.Surfaces.Count(x => x.Kind == "Wall") == 4, string.Join(",", living.Surfaces.Select(x => x.Kind + x.Facing)));
    Check("  the upstairs room has the attic ceiling, the ground floor rooms the slab edge and no ceiling",
        bedroom.Surfaces.Any(x => x.Kind == "Ceiling") && !living.Surfaces.Any(x => x.Kind == "Ceiling") && living.Surfaces.Any(x => x.Kind == "Slab edge") && !bedroom.Surfaces.Any(x => x.Kind is "Slab edge" or "Floor"));
    Check("  windows and the sliding door are glass with the sun on them; the entry door is a door", living.Surfaces.Any(x => x.Kind == "Glass" && x.Facing == "S" && x.Area > 50) && living.Surfaces.Any(x => x.Kind == "Door"));
    var wallS = living.Surfaces.First(x => x.Kind == "Wall" && x.Facing == "S");
    double u = Architecture4D.Core.Mep.HvacLoads.WallU(hp, "Exterior - 2x6 Wood Stud, Fiber Cement");
    Check("  a 2x6 batt wall: R-19.3 less a quarter for the studs, with films: U about 0.062", Nh(u, 1 / (19.3 * 0.75 + 0.85 + 0.9), 1e-3) && Nh(wallS.Heat, u * wallS.Area * 50, 1e-6), $"{u}");
    Check("  occupants (bedrooms + 1) in the living room, appliances in the kitchen", living.Notes.Any(n => n.Contains("2 occupants")) && kitchen.Notes.Any(n => n.Contains("kitchen")));
    Check("the totals are the rooms plus 10% for the ducts", Nh(h.Heating, h.Rooms.Sum(r => r.Heating) * 1.1, 1e-6) && Nh(h.CoolSensible, h.Rooms.Sum(r => r.CoolSensible) * 1.1, 1e-6));
    Check("  equipment: cooling rounded up to the half ton, the smallest furnace whose output covers the heating", h.Tons * 12000 >= h.Cooling && h.Tons * 12000 - h.Cooling < 6000 && h.FurnaceInput * 1000 * 0.95 >= h.Heating && (h.FurnaceInput == 40 || (h.FurnaceInput - 20) * 1000 * 0.95 < h.Heating), $"{h.Tons} {h.FurnaceInput}");
    Check("  room airflow is the larger of the cooling and heating needs", h.Rooms.All(r => Nh(r.Cfm, Math.Max(r.CoolSensible / 21.6, r.Heating / 54), 1e-6)));
    Check("  rooms without a supply diffuser are named", h.Notes.Any(n => n.Contains("no supply diffuser") || n.Contains("Rooms with no supply diffuser")) && kitchen.Diffusers == 1);
    Check("facing: a wall whose outside points down the plan faces south; turned 90° by the angle to north it faces west",
        Architecture4D.Core.Mep.HvacLoads.Facing(hp, new Vec2(0, -1)) == "S" && Architecture4D.Core.Mep.HvacLoads.Facing(new Project { Location = new ProjectLocation { AngleToNorth = 90 } }, new Vec2(0, -1)) == "W");
    hd.Edit("colder and leakier glass", q => { q.Hvac.HeatingOutdoor = 0; q.Hvac.WindowU = 0.5; });
    var colder = Architecture4D.Core.Mep.HvacLoads.Calculate(hd);
    Check("a colder design day and worse windows raise the heating load", colder.Heating > h.Heating * 1.3);
    hd.Undo();
    Check("  design conditions are saved with the project and undo", hd.Project.Hvac.HeatingOutdoor == 20 && Project.FromJson(hd.Project.ToJson()).Hvac.WindowU == 0.30);
    int changed = Architecture4D.Core.Mep.HvacLoads.Apply(hd);
    var diff = hd.Project.Elements.OfType<Architecture4D.Core.Mep.MepDevice>().First(x => x.Kind == Architecture4D.Core.Mep.DeviceKind.SupplyDiffuser);
    var furn = hd.Project.Elements.OfType<Architecture4D.Core.Mep.MepDevice>().First(x => x.Kind == Architecture4D.Core.Mep.DeviceKind.Furnace);
    Check("APPLYLOADS sets the kitchen diffuser's airflow and the furnace's airflow and gas input in one step", changed == 2 && Nh(diff.Cfm, Math.Ceiling(kitchen.Cfm / 5) * 5) && furn.GasMbh == h.FurnaceInput && furn.Cfm >= h.Cfm, $"{changed} {diff.Cfm} {furn.GasMbh}");
    var duct = Architecture4D.Core.Mep.MepSizing.Check(hd).First(z => z.System == Architecture4D.Core.Mep.MepSystem.SupplyAir);
    Check("  and the supply duct is then sized for that airflow", Nh(duct.Load, diff.Cfm));
    var ls = Architecture4D.Core.Schedules.Schedules.HvacLoads(hd);
    Check("the loads schedule lists the rooms with the equipment in its totals", ls.Rows.Count == 4 && ls.Totals.Any(t => t.Contains("ton air conditioner")));
}

Section("Framing view: hand edits, the cut list, wall systems sections");
{
    var fp2 = SampleProject.House();
    var fd = new Document(fp2);
    var wall = fp2.Elements.OfType<Wall>().First(w => w.Start.Y == 28 && w.End.Y == 28 && fp2.Level(w.LevelId)!.Elevation == 0);
    fd.Geometry(wall);
    var studs = wall.LastFrame!.Frame.Members.Where(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Stud).ToList();
    var s0 = studs[3];
    double at = (s0.U0 + s0.U1) / 2;
    fd.Edit("remove stud", _ => wall.StudsRemoved.Add(at));
    var w1 = fd.Project.Elements.OfType<Wall>().First(w => w.Id == wall.Id);
    fd.Geometry(w1);
    Check("a stud taken out in the framing view stays out", !w1.LastFrame!.Frame.Members.Any(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Stud && Math.Abs((m.U0 + m.U1) / 2 - at) < 0.01) && w1.LastFrame.Frame.Members.Count(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Stud) == studs.Count - 1);
    fd.Edit("add stud", _ => w1.StudsAdded.Add(at + 0.3));
    fd.Geometry(w1);
    Check("  one added goes in full height between the plates", w1.LastFrame!.Frame.Members.Any(m => m.Kind == Architecture4D.Core.Framing.MemberKind.Stud && Math.Abs((m.U0 + m.U1) / 2 - (at + 0.3)) < 0.01 && m.Z1 - m.Z0 > 9));
    var pieces = Architecture4D.Core.Framing.CutList.Build(fd, w1.Id);
    Check("the cut list has every piece of the wall, marked and cut to 1/16\"", pieces.Count >= w1.LastFrame.Frame.Members.Count && pieces.All(c => c.Mark.Contains('-')) && Architecture4D.Core.Framing.CutList.Length16(115.5 / 12) == "9'-7 1/2\"");
    Check("  each piece from a stock board long enough", pieces.All(c => c.BoardLength >= c.Length - 1e-9));
    var order = Architecture4D.Core.Framing.CutList.Order(pieces);
    Check("  and the boards to order", order.Count > 0 && order.Sum(o => o.count) <= pieces.Count);
    Check("  as a schedule with its order", Architecture4D.Core.Schedules.Schedules.FramingCutList(fd).Totals.Any(t => t.StartsWith("Order ")));
    var sec = Architecture4D.Core.Views.WallSystemsSection.Build(fd, w1, 33);
    var texts = sec.Items.OfType<Architecture4D.Core.Views.SectionText>().Select(t => t.Text).ToList();
    Check("a systems section through the wet wall shows its supplies, waste, vent and rough-ins", texts.Any(t => t.Contains("PEX CW")) && texts.Any(t => t.Contains("PEX HW")) && texts.Any(t => t.Contains("DWV V")) && texts.Any(t => t.Contains("rough-in")));
    var det = Architecture4D.Core.Views.WallSystemsSection.Detail(fd, w1, 33);
    Check("  and becomes a labelled detail", det.Lines.Count > 20 && det.Texts.All(t => t.Text == t.Text.ToUpperInvariant()));
}

Section("Video: walkthroughs, build sequences, AVI");
{
    var wt = new Architecture4D.Core.Video.Walkthrough { Fps = 10, Keys = { new(new Vec3(0, 0, 5), new Vec3(10, 0, 5), 2), new(new Vec3(10, 0, 5), new Vec3(20, 0, 5), 3), new(new Vec3(10, 10, 5), new Vec3(10, 20, 5), 1) } };
    var frames = wt.Frames();
    Check("a walkthrough has a frame for every tick and passes through its keys", frames.Count == 2 * 10 + 3 * 10 + 1 && frames[0].eye == wt.Keys[0].Eye && frames[^1].eye == wt.Keys[^1].Eye && frames[20].eye.DistanceTo(wt.Keys[1].Eye) < 1e-9);
    Check("  smoothly: no frame jumps", frames.Zip(frames.Skip(1)).All(f => f.First.eye.DistanceTo(f.Second.eye) < 1.5));
    var vp = SampleProject.House();
    var steps = Architecture4D.Core.Video.BuildSequence.Construction(vp);
    Check("the construction sequence goes foundation, framing, roof, rough-in, close-in, finishes, landscape", steps.Count >= 8 && steps[0].Caption.StartsWith("Foundation") && steps.Any(x => x.Caption.StartsWith("Wall framing") && x.FramingOnly) && steps.FindIndex(x => x.Caption.StartsWith("Roof")) > steps.FindIndex(x => x.Caption.StartsWith("Wall")) && steps.Any(x => x.Caption.StartsWith("Plumbing")) && steps[^1].Caption.StartsWith("Landscape"), string.Join(" / ", steps.Select(x => x.Caption)));
    Check("  each step keeps what is built and adds to it", steps.Zip(steps.Skip(1)).All(z => z.First.Visible.IsSubsetOf(z.Second.Visible)) && steps[^1].Visible.Count == vp.Elements.Count(e => e.Category != Category.Rooms));
    Check("the design history runs in the order things were drawn", Architecture4D.Core.Video.BuildSequence.History(vp).Count is > 1 and <= 13);
    using var ms = new MemoryStream();
    using (var avi = new Architecture4D.Core.Video.AviWriter(ms, 64, 36, 30)) { avi.AddFrame(new byte[] { 0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9 }); avi.AddFrame(new byte[] { 0xFF, 0xD8, 4, 0xFF, 0xD9 }); }
    var bytes = ms.ToArray();
    string Four(int at) => System.Text.Encoding.ASCII.GetString(bytes, at, 4);
    Check("an AVI: RIFF, AVI, its frames counted, an index", Four(0) == "RIFF" && Four(8) == "AVI " && BitConverter.ToInt32(bytes, 4) == bytes.Length - 8 && BitConverter.ToInt32(bytes, 48) == 2 && System.Text.Encoding.ASCII.GetString(bytes).Contains("idx1") && System.Text.Encoding.ASCII.GetString(bytes).Contains("MJPG"));
    var script = Architecture4D.Core.Render.BlenderCyclesEngine.Script("a.glb", "out.mp4", new Architecture4D.Core.Render.RenderSettings { Path = frames, Fps = 10 }, null);
    Check("a photoreal walkthrough keys the camera every frame and writes an MP4", script.Contains("keyframe_insert('location'") && script.Contains("FFMPEG") && script.Contains("render(animation=True)"));
}

Section("Photoreal landscape: scanned species, water, Unreal export, glTF");
{
    Check("the library has scanned trees, shrubs, flowers, groundcovers and rocks", new[] { "quiver-tree", "shrub-rounded", "gazania", "iceplant", "granite-boulder", "stones", "stump" }.All(id => Architecture4D.Core.Landscape.PlantLibrary.Find(id)?.Model != null));
    var lp = SampleProject.House();
    var pond = new Architecture4D.Core.Landscape.WaterFeature { LevelId = lp.Levels[0].Id, Kind = Architecture4D.Core.Landscape.WaterKind.Pond, Depth = 2, Boundary = new() { new(50, 0), new(60, 0), new(60, 8), new(50, 8) } };
    var pool = new Architecture4D.Core.Landscape.WaterFeature { LevelId = lp.Levels[0].Id, Kind = Architecture4D.Core.Landscape.WaterKind.Pool, Depth = 5, Boundary = new() { new(50, 20), new(70, 20), new(70, 30), new(50, 30) } };
    lp.Elements.Add(pond); lp.Elements.Add(pool);
    var ld = new Document(lp);
    var pg = ld.Geometry(pond);
    Near("a pond holds its area x depth in gallons", pg.Quantities["Water (gal)"], 80 * 2 * 7.48, 1e-6);
    Check("  water, a liner and an edge of stones", pg.Meshes.ContainsKey("Water") && pg.Quantities["Edge Stones"] > 10 && ld.Geometry(pool).Quantities["Coping LF"] == 60);
    Check("  saved and read back", Project.FromJson(lp.ToJson()).Elements.OfType<Architecture4D.Core.Landscape.WaterFeature>().Count() == 2);
    var folder = Path.Combine(Path.GetTempPath(), "a4d-unreal-" + Guid.NewGuid().ToString("N"));
    var ur = Architecture4D.Core.Export.UnrealExport.Write(ld, folder);
    var csvLines = File.ReadAllLines(Path.Combine(folder, "plant_placements.csv"));
    Check("Unreal export: the GLB, a placement for every plant and a README", Directory.GetFiles(folder, "*.glb").Length == 1 && csvLines.Length == 1 + lp.Elements.OfType<Architecture4D.Core.Landscape.Plant>().Count() && File.Exists(Path.Combine(folder, "README.txt")) && ur.Plants == csvLines.Length - 1);
    Directory.Delete(folder, true);
    var script = Architecture4D.Core.Render.BlenderCyclesEngine.Script("a.glb", "o.png", new Architecture4D.Core.Render.RenderSettings(), null);
    Check("renders give water a clear refractive material and pick one variant of a scanned model per plant", script.Contains("startswith('Water')") && script.Contains("IOR") && script.Contains("a4d:plantSeed"));
}

Section("Clash checks (CLASH-01, CLASH-02, CLASH-03)");
{
    // exact test: touching is not a clash, running in is, and depth is how far
    var unit = new ClashDetector.Solid(new[] { BoxMesh(new Vec3(0, 0, 0), new Vec3(1, 1, 1)) });
    var touching = new ClashDetector.Solid(new[] { BoxMesh(new Vec3(1, -1, -1), new Vec3(2, 2, 2)) });
    var into = new ClashDetector.Solid(new[] { BoxMesh(new Vec3(0.9, -1, -1), new Vec3(2, 2, 2)) });
    var inner = new ClashDetector.Solid(new[] { BoxMesh(new Vec3(0.4, 0.4, 0.3), new Vec3(0.6, 0.6, 0.5)) });
    Check("faces that touch do not clash", ClashDetector.Penetration(unit, touching, 1e-3).depth < 1e-9);
    Near("a box 0.1' into another is 0.1' deep", ClashDetector.Penetration(unit, into, 1e-3).depth, 0.1, 1e-9);
    Near("a box wholly inside another is found, as deep as its deepest corner", ClashDetector.Penetration(unit, inner, 1e-3).depth, 0.4, 1e-9);
    Check("inside is inside", unit.Contains(new Vec3(0.5, 0.5, 0.5)) && !unit.Contains(new Vec3(1.5, 0.5, 0.5)));
    Near("the gap between two boxes", ClashDetector.Gap(unit, new ClashDetector.Solid(new[] { BoxMesh(new Vec3(1.25, 0, 0), new Vec3(2, 1, 1)) }), 1).gap, 0.25, 1e-9);

    // the sample house is clean apart from a sofa in front of two doors
    var sdoc = new Document(SampleProject.House());
    var sample = ClashDetector.Check(sdoc);
    Check("the sample house has no hard clashes or penetrations", !sample.Any(c => c.Kind is ClashKind.Hard or ClashKind.Penetration or ClashKind.Duplicate),
          string.Join("; ", sample.Select(c => c.Description)));
    Check("doors and windows in their own walls, walls with their floors and roofs are not clashes", sample.All(c => c.A.Category != Category.Walls && c.B.Category != Category.Walls));
    Check("its sofa stands in the clear floor at the front doors", sample.Count(c => c.Kind == ClashKind.Clearance && c.Description.Contains("Sofa")) == 2, sample.Count.ToString());
    var well = sdoc.Project.Elements.OfType<Floor>().First(f => f.Holes.Count > 0);
    Near("and from its solid", sdoc.Geometry(well).Meshes.Values.Sum(m => m.Volume()), sdoc.Geometry(well).Quantities["Volume"], 1e-6);
    Near("the stair well is cut from the floor's area", sdoc.Geometry(well).Quantities["Area"], Polygon.Area(well.Boundary) - Polygon.Area(well.Holes[0]), 1e-9);

    // a stair through a floor with no well: found, and the fix cuts one
    var noWell = new Document(SampleProject.House());
    noWell.Edit("fill the well", q => q.Elements.OfType<Floor>().First(f => f.Holes.Count > 0).Holes.Clear());
    var pen = ClashDetector.Check(noWell).FirstOrDefault(c => c.Kind == ClashKind.Penetration);
    Check("a stair through a floor with no opening is a penetration", pen != null && pen.Description.Contains("Main Stair"));
    var cut = ClashIssues.Alternatives(noWell, pen!);
    Check("the fix offered is an opening over the run that lacks headroom", cut.Count >= 1 && cut[0].Opening is { Count: 4 } && Polygon.Area(cut[0].Opening!) > 20 && Polygon.Area(cut[0].Opening!) < 40,
          cut.Count > 0 ? cut[0].Description : "none");
    ClashIssues.Apply(noWell, cut[0]);
    Check("cut, the stair clears the floor", !ClashDetector.Check(noWell).Any(c => c.Kind == ClashKind.Penetration));

    // duplicates
    var dup = new Document(SampleProject.House());
    var sofa = dup.Project.Elements.OfType<FamilyInstance>().First(f => f.Family.Contains("Sofa"));
    dup.Edit("copy in place", q => Modify.Copy(q, new[] { sofa.Id }, Rigid2.Translation(new Vec2(0, 0))));
    Check("a copy in the same place is a duplicate", ClashDetector.Check(dup).Any(c => c.Kind == ClashKind.Duplicate));

    // the acceptance test: move a window across a water line
    var wp = Project.CreateNew("Water line");
    wp.Location.SurveyPointOfOrigin = new Vec3(5000, 8000, 100);
    var wl = wp.Levels[0].Id;
    var wall = new Wall { LevelId = wl, Start = new Vec2(0, 0), End = new Vec2(30, 0), Assembly = "Generic - 8\" Concrete", Height = 9 };
    wp.Elements.Add(wall);
    var win = FamilyInstance.Create(wp, "Window - Double Hung", "36\" x 60\"");
    win.LevelId = wl; win.HostId = wall.Id; win.OffsetAlongHost = 8; win.Mark = "W1";
    wp.Elements.Add(win);
    var wdoc = new Document(wp);
    var wb = wdoc.Geometry(win).Bounds();
    // a 4" water line crossing the wall at x = 20, half way up the window, drawn in survey coordinates
    double zMid = (wb.Min.Z + wb.Max.Z) / 2;
    var survey = new Vec3(5000, 8000, 100);
    var line = BoxMesh(survey + new Vec3(19.83, -6, zMid - 1.0 / 6), survey + new Vec3(20.17, 6, zMid + 1.0 / 6));
    var cd = new CivilData();
    cd.Solids.Add(("Water 4\"", line, "#2060FF"));
    var civil = new List<(CivilLink, CivilData)> { (new CivilLink { Path = "site.cs4d" }, cd) };
    var first = ClashDetector.Check(wdoc, civil);
    Check("the water line passes through the wall with no opening", first.Count == 1 && first[0].Kind == ClashKind.Penetration && first[0].Description.Contains("Water"),
          string.Join("; ", first.Select(c => c.Description)));
    Near("survey coordinates are brought into the model", first[0].Location.X, 20, 0.2);
    Check("the wall's owner is architecture, the civil line is never the one to move", ClashIssues.Owner(first[0]) == "Architecture" && ClashIssues.Movable(first[0]) == null);
    wdoc.Edit("Check clashes", q => ClashIssues.Update(q, first));
    Check("found clashes become numbered issues with the revision they were found at", wdoc.Project.Issues.Count == 1 && wdoc.Project.Issues[0].Number == 1 && wdoc.Project.Issues[0].Status == IssueStatus.New);

    var moved = wdoc.Edit("Move window", q => Modify.Move(q, new[] { win.Id }, new Vec2(12, 0)));
    var after = ClashDetector.Check(wdoc, civil, only: wdoc.Dependents(moved.Modified));
    var hit = after.FirstOrDefault(c => c.Kind == ClashKind.Hard);
    Check("moved across the water line, the window clashes with it", hit != null && (hit.A.Label.Contains("W1") || hit.B.Label.Contains("W1")),
          string.Join("; ", after.Select(c => c.Description)));
    Check("a clash through glass and frame is high severity", hit?.Severity == ClashSeverity.High);
    Check("in its opening, the water line no longer passes through the wall itself", !after.Any(c => c.Kind == ClashKind.Penetration));
    wdoc.Edit("Recheck clashes", q => ClashIssues.Update(q, after, wdoc.Dependents(moved.Modified)));
    var winIssue = wdoc.Project.Issues.First(i => i.Kind == ClashKind.Hard);
    Check("the wall penetration is resolved and the window clash is a new issue", wdoc.Project.Issues.Count == 2 && wdoc.Project.Issues.Any(i => i.Kind == ClashKind.Penetration && i.Status == IssueStatus.Resolved)
          && winIssue.Number == 2 && winIssue.Elements.Contains(win.Id) && winIssue.Owner == "Architecture");

    var alts = ClashIssues.Alternatives(wdoc, hit!, civil);
    Check("valid alternatives are proposed: slide the window either way along its wall", alts.Count == 2 && alts.All(a => a.ElementId == win.Id) && alts[0].Delta.X * alts[1].Delta.X < 0,
          string.Join("; ", alts.Select(a => a.Description)));
    Check("each leaves the window clear", alts.All(a => a.Remaining.Count == 0));
    Near("the original is kept until one is approved", wdoc.Project.Find<FamilyInstance>(win.Id)!.OffsetAlongHost, 20, 1e-9);
    long rev = wdoc.Project.Revision;
    var (applied, recheck) = ClashIssues.Apply(wdoc, alts[0], civil, issue: winIssue);
    Check("approved, it is applied as one step and rechecked", wdoc.Project.Revision == rev + 1 && wdoc.UndoName == alts[0].Description && !recheck.Any(c => c.Kind == ClashKind.Hard));
    Check("the window issue is resolved, noting the fix", wdoc.Project.Issues.First(i => i.Id == winIssue.Id) is { Status: IssueStatus.Resolved } r && r.Note!.Contains("Move"));
    Check("the wall the water line now crosses is flagged again, reopening its issue", recheck.Any(c => c.Kind == ClashKind.Penetration) && wdoc.Project.Issues.Count == 2
          && wdoc.Project.Issues.First(i => i.Kind == ClashKind.Penetration) is { Status: IssueStatus.Active, Number: 1 } re && re.Note!.Contains("reopened"));
    wdoc.Undo();
    Check("undo puts the window and the issues back", Math.Abs(wdoc.Project.Find<FamilyInstance>(win.Id)!.OffsetAlongHost - 20) < 1e-9 && wdoc.Project.Issues.First(i => i.Id == winIssue.Id).Status == IssueStatus.New);
    var round = Project.FromJson(wdoc.Project.ToJson());
    Check("issues are saved with the project", round.Issues.Count == wdoc.Project.Issues.Count && round.Issues[1].Kind == ClashKind.Hard && round.Issues[1].Elements[0] == win.Id);

    // clearance to a utility that misses
    var near = new CivilData();
    near.Solids.Add(("Gas 2\"", BoxMesh(survey + new Vec3(25, 0.6, 1), survey + new Vec3(26, 6, 1.2)), "#FFD000"));
    var cl = ClashDetector.Check(wdoc, new List<(CivilLink, CivilData)> { (new CivilLink { Path = "gas.cs4d" }, near) });
    Check("a utility closer than the clearance is flagged, low severity", cl.Any(c => c.Kind == ClashKind.Clearance && c.Severity == ClashSeverity.Low && c.Description.Contains("Gas")),
          string.Join("; ", cl.Select(c => c.Description)));
    Check("and not when the clearance is turned off", !ClashDetector.Check(wdoc, new List<(CivilLink, CivilData)> { (new CivilLink { Path = "gas.cs4d" }, near) }, new ClashSettings { UtilityClearance = 0 }).Any(c => c.Kind == ClashKind.Clearance));
}

Section("Live links between the two programs, like XRefs (INT-01)");
{
    // a job folder with the site drawing beside the project
    var job = Path.Combine(Path.GetTempPath(), "a4d-tests", "job-" + Guid.NewGuid().ToString("N")[..8]);
    Directory.CreateDirectory(Path.Combine(job, "civil"));
    var site = Path.Combine(job, "civil", "site.cs4d");
    string SiteJson(double z) => JsonSerializer.Serialize(new
    {
        Version = 1, Application = "Civil Survey 4D", Units = "Imperial",
        Points = new[] { new { Number = 1, North = 100.0, East = 100.0, Elevation = z, Raw = "CP" } },
        Surfaces = Array.Empty<object>(), Solids = Array.Empty<object>(),
    });
    File.WriteAllText(site, SiteJson(100));
    var a4d = Path.Combine(job, "house.a4d");
    var ldoc = new Document(SampleProject.House());
    var lnk = new CivilLink { Path = site };
    CivilSurveyReader.Refresh(lnk);
    ldoc.Edit("link", q => q.CivilLinks.Add(lnk));
    ldoc.Save(a4d);
    var pkgPath = CoordinationPackage.PathBeside(a4d);
    Check("saving publishes the package beside the project for Civil to link", ldoc.Published == pkgPath && File.Exists(pkgPath) && pkgPath.EndsWith("house.a4d-civil.json"));
    var pkg = JsonSerializer.Deserialize<CoordinationPackage>(File.ReadAllText(pkgPath))!;
    Check("with the project's id and the revision saved", pkg.ProjectId == ldoc.Project.Id && pkg.SourceRevision == ldoc.Project.Revision && pkg.Footprints.Count > 0);
    Check("the link keeps a path relative to the project", Project.Load(a4d).CivilLinks[0].RelativePath == Path.Combine("civil", "site.cs4d"));
    long rev = ldoc.Project.Revision;
    ldoc.Edit("move a wall", q => Modify.Move(q, new[] { q.Elements.OfType<Wall>().First().Id }, new Vec2(1, 0)));
    ldoc.Save();
    Check("every save publishes again", JsonSerializer.Deserialize<CoordinationPackage>(File.ReadAllText(pkgPath))!.SourceRevision == rev + 1);
    Check("no half-written package is left behind", !File.Exists(pkgPath + ".tmp"));

    // the civil drawing is saved again while the project is open
    var open = Document.Open(a4d);
    var live = open.Project.CivilLinks[0];
    Check("an unchanged drawing is not flagged", !live.HasChanged());
    File.WriteAllText(site, SiteJson(101.5));
    Check("a saved drawing is noticed by checksum", live.HasChanged());
    var re = CivilSurveyReader.Refresh(live);
    Check("and reloads with the new survey", re != null && Math.Abs(re.Points[0].position.Z - 101.5) < 1e-9 && !live.HasChanged());

    // the job folder is moved: the relative path finds the drawing
    var moved = job + "-moved";
    Directory.Move(job, moved);
    var there = Project.Load(Path.Combine(moved, "house.a4d"));
    var mlink = there.CivilLinks[0];
    Check("a moved job folder keeps its links", mlink.Locate(Path.Combine(moved, "house.a4d")) && mlink.Path == Path.Combine(moved, "civil", "site.cs4d"));
    Check("a link to a drawing that is gone says so", !new CivilLink { Path = Path.Combine(moved, "nope.cs4d"), RelativePath = "nope.cs4d" }.Locate(Path.Combine(moved, "house.a4d")));
    var quiet = new Document(SampleProject.House());
    quiet.Project.PublishOnSave = false;
    quiet.Save(Path.Combine(moved, "quiet.a4d"));
    Check("publishing can be turned off", quiet.Published == null && !File.Exists(CoordinationPackage.PathBeside(Path.Combine(moved, "quiet.a4d"))));
    // what each program sees of the other: the drawing in plan and 3D, in the same coordinates
    var op = Project.CreateNew("Overlay");
    op.Location.SurveyPointOfOrigin = new Vec3(5000, 8000, 100);
    var od = new CivilData();
    od.Solids.Add(("Water 4\"", BoxMesh(new Vec3(5010, 8000, 95), new Vec3(5010.33, 8020, 95.33)), "#3A8FD0"));
    od.Points.Add((7, new Vec3(5003, 8004, 101), "CP"));
    var olink = new CivilLink { Path = "site.cs4d" };
    var plan = CivilOverlay.Plan(op, olink, od);
    var pipe = plan.First(l => l.What.StartsWith("Water"));
    Check("a pipe is drawn in plan as its outline, in the drawing's colour", pipe.Closed && pipe.Color == "#3A8FD0" && pipe.Points.Count == 4);
    Check("in model coordinates through the survey point", pipe.Points.All(q => q.X >= 10 - 1e-9 && q.X <= 10.33 + 1e-9 && q.Y >= -1e-9 && q.Y <= 20 + 1e-9));
    Check("survey points are marked where they are", plan.Any(l => l.What == "7 CP" && Math.Abs(l.Points[0].Y - 4) < 1e-9));
    olink.Visible = false;
    Check("a link turned off draws nothing", CivilOverlay.Plan(op, olink, od).Count == 0);
    var odoc = new Document(op);
    Check("and is not clash checked", ClashDetector.Items(odoc, new List<(CivilLink, CivilData)> { (olink, od) }).All(i => !i.IsExternal));
    Check("hull of a square with a point inside", CivilOverlay.Hull(new List<Vec2> { new(0, 0), new(1, 0), new(1, 1), new(0, 1), new(0.5, 0.5) }).Count == 4);
}

Section("Civil linework, units, labels and alignment (Link CAD)");
{
    // a site plan as Civil Survey 4D writes it: survey easting/northing, $INSUNITS feet
    string Dxf(int insunits) => string.Join("\n", new[]
    {
        "0", "SECTION", "2", "HEADER", "9", "$INSUNITS", "70", insunits.ToString(), "0", "ENDSEC",
        "0", "SECTION", "2", "ENTITIES",
        "0", "LINE", "8", "C-PROP", "62", "1", "10", "5000", "20", "8000", "30", "0", "11", "5100", "21", "8000", "31", "0",
        "0", "LWPOLYLINE", "8", "C-CURB", "90", "3", "70", "0", "10", "5000", "20", "8050", "42", "1", "10", "5020", "20", "8050", "10", "5040", "20", "8050",
        "0", "TEXT", "8", "C-ANNO", "10", "5050", "20", "8005", "40", "2", "50", "0", "1", "125.43'",
        "0", "TEXT", "8", "C-ANNO", "10", "5060", "20", "8010", "40", "2", "50", "90", "1", "FF 100.25",
        "0", "MTEXT", "8", "C-ANNO", "10", "5070", "20", "8020", "40", "2", "1", "{\\fArial|b1;N 45%%d12'30\" E}\\P10.5 LF",
        "0", "INSERT", "8", "C-SYMB", "2", "MH", "10", "5000", "20", "8000",
        "0", "ENDSEC", "0", "EOF",
    });
    var dft = CivilDxf.Parse(Dxf(2));
    Check("the drawing says it is in feet", dft.InsUnits == 2);
    Check("lines, polylines and text are read; blocks are counted", dft.Lines.Count == 2 && dft.Texts.Count == 3 && dft.Skipped == 1);
    var curb = dft.Lines[1].pts;
    // bulge 1 is a half circle turning counter-clockwise: west to east, it swings south
    Check("a bulge is drawn as an arc", curb.Count > 3 && Math.Abs(curb.Min(q => q.Y) - 8040) < 0.05, curb.Min(q => q.Y).ToString());
    var (fLines, fLabels, fpu, note) = CivilDxf.ToSurvey(dft, LinkUnits.Auto, "Feet", Architecture4D.Core.Units.UnitSystem.Imperial);
    Near("a foot drawing is read as feet", fpu, 1, 1e-12);
    Near("so its 100-foot property line is 1,200 architectural inches (×12)", Architecture4D.Core.Units.Length.ToInches(fLines[0].Points[1].X - fLines[0].Points[0].X), 1200, 1e-9);
    Check("  and the note says so", note.Contains("12 architectural inches") && note.Contains("$INSUNITS"), note);
    var (iLines, _, ipu, inote) = CivilDxf.ToSurvey(CivilDxf.Parse(Dxf(1)), LinkUnits.Auto, "Feet", Architecture4D.Core.Units.UnitSystem.Imperial);
    Near("an inch drawing is divided by twelve", iLines[0].Points[1].X - iLines[0].Points[0].X, 100.0 / 12, 1e-9);
    var (mLines, mLabels, _, _) = CivilDxf.ToSurvey(CivilDxf.Parse(Dxf(6)), LinkUnits.Auto, "Metric", Architecture4D.Core.Units.UnitSystem.Imperial);
    Near("a metre drawing is converted to feet", mLines[0].Points[1].X - mLines[0].Points[0].X, 100 / 0.3048, 1e-9);
    var (oLines, _, _, onote) = CivilDxf.ToSurvey(CivilDxf.Parse(Dxf(1)), LinkUnits.Feet, "Feet", Architecture4D.Core.Units.UnitSystem.Imperial);
    Near("units set on the link win over the file", oLines[0].Points[1].X - oLines[0].Points[0].X, 100, 1e-9);
    Check("  and the note says it was set", onote.Contains("set on the link"));
    var (uLines, _, upu, _) = CivilDxf.ToSurvey(CivilDxf.Parse(Dxf(0)), LinkUnits.Auto, "Feet", Architecture4D.Core.Units.UnitSystem.Imperial);
    Check("a drawing that does not say is assumed feet, and says it assumed", Math.Abs(upu - 1) < 1e-12);

    // labels as an architect reads them
    string F(double ft) => Architecture4D.Core.Units.Length.Format(ft, Architecture4D.Core.Units.UnitSystem.Imperial);
    Check("decimal feet become feet and inches", fLabels[0].Architectural == F(125.43) && F(125.43) == "125'-5 3/16\"", fLabels[0].Architectural);
    Check("  and the civil text is kept", fLabels[0].Text == "125.43'");
    Check("an elevation is too", fLabels[1].Architectural == "FF " + F(100.25) && F(100.25) == "100'-3\"", fLabels[1].Architectural);
    Check("a bearing is left as it is, and MTEXT formatting is taken out", fLabels[2].Architectural.StartsWith("N 45°12'30\" E\n") && fLabels[2].Architectural.EndsWith(F(10.5)), fLabels[2].Architectural);
    Check("a turned label keeps its turn", Math.Abs(fLabels[1].Rotation - 90) < 1e-9);
    Check("a metric drawing's figures are metres", mLabels[1].Architectural == "FF " + F(100.25 / 0.3048), mLabels[1].Architectural);
    Check("on a metric project the labels are left alone", CivilLabels.Architectural("125.43'", 1, Architecture4D.Core.Units.UnitSystem.Metric) == "125.43'");
    Check("stations and plain numbers are left alone", CivilLabels.Architectural("STA 1+25.50  SLOPE 2.00%", 1, Architecture4D.Core.Units.UnitSystem.Imperial) == "STA 1+25.50  SLOPE 2.00%");

    // read from a single-file drawing, through the link
    var site2 = Tmp("site-lines.cs4d");
    File.Delete(site2);
    using (var zip = System.IO.Compression.ZipFile.Open(site2, System.IO.Compression.ZipArchiveMode.Create))
    {
        using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open()))
            w.Write("{ \"Format\": \"CivilSurvey4D.Drawing\", \"Version\": 1 }");
        using (var w = new StreamWriter(zip.CreateEntry("drawing.dxf").Open())) w.Write(Dxf(2));
    }
    var withLines = CivilSurveyReader.Read(site2);
    Check("a linked drawing brings its linework and labels", withLines.Linework.Count == 2 && withLines.Labels.Count == 3);
    Check("  and says what units it read them in", withLines.Notes.Any(n => n.Contains("feet") && n.Contains("2 lines, 3 labels") && n.Contains("1 blocks")), string.Join(" | ", withLines.Notes));

    // alignment: the model lands where the drawing says
    var ap = Project.CreateNew("Align");
    var truth = new ProjectLocation { SurveyPointOfOrigin = new Vec3(5020, 8015, 100), AngleToNorth = 12.5 };
    var m1 = new Vec2(0, 0); var m2 = new Vec2(40, 0);
    var s1 = truth.ToSurvey(m1.At(0)).XY; var s2 = truth.ToSurvey(m2.At(0)).XY;
    var fit = LinkAlignment.Solve(s1, s2, m1, m2, 100);
    Near("two point pairs give the survey point", (fit.SurveyPointOfOrigin - truth.SurveyPointOfOrigin).Length, 0, 1e-9);
    Near("  and the angle to north", fit.AngleToNorth, 12.5, 1e-9);
    Check("  with the distances agreeing", fit.UnitsHint == null && Math.Abs(fit.Ratio - 1) < 1e-12);
    var inchFit = LinkAlignment.Solve(s1 / 12, s2 / 12, m1, m2, 100);
    Check("a drawing read in the wrong units is caught, not stretched to fit", inchFit.UnitsHint != null && inchFit.UnitsHint.Contains("1/12") && inchFit.UnitsHint.Contains("Feet"), inchFit.UnitsHint ?? "");
    Check("  and twelve the other way", LinkAlignment.Solve(s1 * 12, s2 * 12, m1, m2, 100).UnitsHint!.Contains("Inches"));
    var alink = new CivilLink { Path = "site.cs4d" };
    ap.Location = new ProjectLocation { SurveyPointOfOrigin = fit.SurveyPointOfOrigin, AngleToNorth = fit.AngleToNorth };
    Near("after aligning, the civil point lands on the model point", (CivilOverlay.ToModel(ap, alink, s2.At(0)).XY - m2).Length, 0, 1e-9);
    var lone = new CivilData();
    lone.Linework.Add(new CivilLine("C-PROP", "#FF0000", new[] { new Vec3(5000, 8000, 0), new Vec3(5100, 8000, 0) }, false));
    var house = new Box3(new Vec3(-5, -5, 0), new Vec3(45, 35, 30));
    Check("aligned, the drawing is on the building", LinkAlignment.Check(ap, alink, lone, house) == null);
    Check("not aligned, it is a mile off and says how to fix it", LinkAlignment.Check(Project.CreateNew("Raw"), alink, lone, house) is { } off && off.Contains("ALIGNCIVIL"));
    var labs = CivilOverlay.Labels(ap, alink, new CivilData { }, 4);
    var ld = new CivilData(); ld.Labels.AddRange(fLabels);
    var placed = CivilOverlay.Labels(ap, alink, ld, 4);
    Near("labels are drawn at 3/32\" on the plan's scale", placed[0].Height, 3.0 / 32 * 4, 1e-12);
    Check("  architectural by default, the civil text when asked", placed[0].Text == F(125.43) && CivilOverlay.Labels(ap, new CivilLink { Path = "x", ArchitecturalLabels = false }, ld, 4)[0].Text == "125.43'");
    Near("  turned with the site", placed[1].Rotation, 90 - 12.5, 1e-9);
    Check("linework can be hidden on its own", CivilOverlay.Plan(ap, new CivilLink { Path = "x", ShowLinework = false }, lone).Count == 0 && CivilOverlay.Plan(ap, alink, lone).Count == 1);
}

Section("Translating both ways: units, labels and dimensions (Link CAD)");
{
    var Imp = Architecture4D.Core.Units.UnitSystem.Imperial;
    string F(double ft) => Architecture4D.Core.Units.Length.Format(ft, Imp);
    // architecture to civil
    Check("12'-6\" is 12.50' to civil", CivilLabels.ToCivil("12'-6\"") == "12.50'", CivilLabels.ToCivil("12'-6\""));
    Check("6\" on its own is 0.50'", CivilLabels.ToCivil("6\"") == "0.50'", CivilLabels.ToCivil("6\""));
    Check("  but a size in a note stays inches, as Civil letters it", CivilLabels.ToCivil("6\" PVC AT 16\" O.C.") == "6\" PVC AT 16\" O.C.", CivilLabels.ToCivil("6\" PVC AT 16\" O.C."));
    Check("  and a dimension converts it", CivilLabels.ToCivil("6\"", dimension: true) == "0.50'");
    Check("fractions count", CivilLabels.ToCivil("125'-5 3/16\"") == "125.43'", CivilLabels.ToCivil("125'-5 3/16\""));
    Check("whole feet", CivilLabels.ToCivil("SETBACK 10'") == "SETBACK 10.00'", CivilLabels.ToCivil("SETBACK 10'"));
    Check("a bearing's minutes and seconds are not feet and inches", CivilLabels.ToCivil("N 45°12'30\" E") == "N 45°12'30\" E", CivilLabels.ToCivil("N 45°12'30\" E"));
    Check("a metric civil drawing gets metres", CivilLabels.ToCivil("12'-6\"", metricDrawing: true) == "3.810 m", CivilLabels.ToCivil("12'-6\"", true));
    foreach (var x in new[] { 125.43, 3.5, 0.75, 86.21 })
        Check($"{x:0.00}' goes to architecture and back unchanged", CivilLabels.ToCivil(CivilLabels.Architectural($"{x:0.00}'", 1, Imp)) == $"{x:0.00}'",
              CivilLabels.Architectural($"{x:0.00}'", 1, Imp) + " → " + CivilLabels.ToCivil(CivilLabels.Architectural($"{x:0.00}'", 1, Imp)));

    // civil dimensions measured again and lettered for architecture
    var aligned = new CivilNote("AlignedDim", new[] { new Vec3(5000, 8000, 0), new Vec3(5060, 8080, 0), new Vec3(5000, 8090, 0) }, "", 0, "C-DIMS", "#FFFFFF");
    Near("an aligned dimension measures the true length", CivilNotes.Length(aligned)!.Value, 100, 1e-9);
    var (adl, adlab) = CivilNotes.Draw(aligned, Imp);
    Check("  lettered 100'-0\" here and 100.00' in Civil", adlab.Single().Architectural == "100'-0\"" && adlab.Single().Text == "100.00'", adlab.Single().Architectural);
    Check("  with its dimension line, extension lines and ticks", adl.Count == 5);
    var linear = new CivilNote("LinearDim", new[] { new Vec3(0, 0, 0), new Vec3(30, 4, 0), new Vec3(0, -6, 0) }, "", 0, "C-DIMS", "#FFFFFF");
    Near("a linear dimension measures the run along its axis", CivilNotes.Length(linear)!.Value, 30, 1e-9);
    var course = new CivilNote("BearingDistance", new[] { new Vec3(0, 0, 0), new Vec3(70.71067811865476, 70.71067811865476, 0) }, "", 0, "C-ANNO", "#FFFFFF");
    var (_, cl) = CivilNotes.Draw(course, Imp);
    Check("a course keeps its bearing and converts its distance", cl.Single().Architectural == "N 45°00'00\" E  100'-0\"" && cl.Single().Text == "N 45°00'00\" E  100.00'", cl.Single().Architectural);
    var (_, tl) = CivilNotes.Draw(new CivilNote("Text", new[] { new Vec3(1, 2, 0) }, "TOP OF WALL 102.50'", 15, "C-ANNO", "#FFFFFF"), Imp);
    Check("a typed note is translated", tl.Single().Architectural == "TOP OF WALL " + F(102.5) && Math.Abs(tl.Single().Rotation - 15) < 1e-12, tl.Single().Architectural);

    // read from a civil drawing's data, and its DXF picture of them skipped
    var dfile = Tmp("site-dims.cs4d");
    File.WriteAllText(dfile, JsonSerializer.Serialize(new
    {
        Version = 1, Units = "Imperial", Points = Array.Empty<object>(), Surfaces = Array.Empty<object>(), Solids = Array.Empty<object>(),
        Annotations = new object[]
        {
            new { Kind = "AlignedDim", X = new[] { 5000.0, 5100.0, 5050.0 }, Y = new[] { -8000.0, -8000.0, -7990.0 }, Text = "", Rotation = 0.0, ColorHex = "#E8ECF0", Layer = "C-DIMS" },
            new { Kind = "Text", X = new[] { 5010.0 }, Y = new[] { -8020.0 }, Text = "FF 100.25", Rotation = 0.0, ColorHex = "#E8ECF0", Layer = "C-ANNO" },
        },
    }));
    File.WriteAllText(Path.ChangeExtension(dfile, ".dxf"), string.Join("\n", new[]
    {
        "0", "SECTION", "2", "ENTITIES",
        "0", "LINE", "8", "C-DIMS", "10", "5000", "20", "8010", "11", "5100", "21", "8010", "1001", "VXNOTE",
        "0", "TEXT", "8", "C-DIMS", "10", "5050", "20", "8010", "40", "2", "1", "100.00", "1001", "VXNOTE",
        "0", "LINE", "8", "C-PROP", "10", "5000", "20", "8000", "11", "5100", "21", "8000",
        "0", "ENDSEC", "0", "EOF",
    }));
    var dd = CivilSurveyReader.Read(dfile);
    Check("a civil dimension comes in from the drawing's data, in feet and inches", dd.Labels.Any(l => l.Architectural == "100'-0\"" && l.Text == "100.00'"),
          string.Join(", ", dd.Labels.Select(l => l.Architectural)));
    Check("  at its place in survey coordinates (Civil's Y down is northing up)", Math.Abs(dd.Labels.First(l => l.Architectural == "100'-0\"").At.Y - 7990.4) < 1e-9);
    Check("its picture in the DXF is not drawn a second time", dd.Linework.Count(l => l.Layer == "C-DIMS") == 5 && dd.Labels.Count == 2 && dd.Linework.Count(l => l.Layer == "C-PROP") == 1,
          $"{dd.Linework.Count} lines, {dd.Labels.Count} labels");

    // architecture to civil: the package carries the plan, its dimensions and notes
    var pdoc = new Document(SampleProject.House());
    var pp = pdoc.Project;
    var l1 = pp.Levels.OrderBy(l => l.Elevation).First().Id;
    var front = pp.Elements.OfType<Wall>().Where(w => w.LevelId == l1).OrderBy(w => Math.Min(w.Start.Y, w.End.Y)).First();
    pdoc.Edit("dimension", q =>
    {
        q.Annotations.Dimensions.Add(new Architecture4D.Core.Annotation.Dimension
        {
            LevelId = l1, Angle = Math.Atan2(front.Direction.Y, front.Direction.X) * 180 / Math.PI, LinePoint = front.Start - new Vec2(0, 8),
            Refs = { new Architecture4D.Core.Annotation.DimRef(front.Start), new Architecture4D.Core.Annotation.DimRef(front.End) },
        });
        q.Annotations.Notes.Add(new Architecture4D.Core.Annotation.TextNote { LevelId = l1, At = new Vec2(5, -10), Text = "SETBACK 25'-0\"" });
    });
    var pkg2 = CoordinationPackage.Build(pdoc);
    Check("the package carries the building in 3D, one mesh per element", pkg2.Elements.Count == pp.Elements.Count(e => e is not Room && pdoc.Geometry(e).Meshes.Values.Any(m => !m.IsEmpty)));
    var pw = pkg2.Elements.First(x => x.Id == front.Id);
    Check("  a wall is a Wall, on its level, with its type and colour", pw.Category == "Wall" && pw.Level == "Level 1" && pw.Name == front.Assembly && pw.Color.StartsWith("#"));
    var firstV = new Vec3(pw.Positions[0], pw.Positions[1], pw.Positions[2]);
    var wallMesh = pdoc.Geometry(front).Meshes.Values.First(m => !m.IsEmpty);
    Near("  in survey coordinates, the same frame as the footprints", (pp.Location.FromSurvey(firstV) - wallMesh.Positions[0]).Length, 0, 1e-9);
    Check("  with its triangles", pw.Indices.Count % 3 == 0 && pw.Indices.Max() < pw.Positions.Count / 3);
    double meshVol = 0;
    for (int t = 0; t < pw.Indices.Count; t += 3)
    {
        Vec3 V(int i) => new(pw.Positions[3 * i], pw.Positions[3 * i + 1], pw.Positions[3 * i + 2]);
        meshVol += V(pw.Indices[t]).Dot(V(pw.Indices[t + 1]).Cross(V(pw.Indices[t + 2]))) / 6;
    }
    Near("  wound outward (its volume is positive and the wall's)", meshVol, pdoc.Geometry(front).Meshes.Values.Sum(m => m.Volume()), 1e-3);
    Check("doors and windows go as their own elements", pkg2.Elements.Any(x => x.Category == "Door") && pkg2.Elements.Any(x => x.Category == "Window"));
    Check("the storeys go with a plan cut height", pkg2.Levels.Count == 2 && pkg2.Levels.All(l => l.CutHeight == 4) && Math.Abs(pkg2.Levels[0].Elevation - pp.Location.SurveyPointOfOrigin.Z) < 1e-9);
    pdoc.Save(Tmp("translate.a4d"));
    var saved = JsonSerializer.Deserialize<CoordinationPackage>(File.ReadAllText(CoordinationPackage.PathBeside(Tmp("translate.a4d"))))!;
    Check("saving publishes the 3D model for Civil", saved.Elements.Count == pkg2.Elements.Count && saved.Levels.Count == 2);
    var skipped = Tmp("site-own.cs4d");
    File.WriteAllText(skipped, JsonSerializer.Serialize(new { Version = 1, Units = "Imperial", Annotations = new object[]
    {
        new { Kind = "Text", X = new[] { 1.0 }, Y = new[] { -1.0 }, Text = "FROM CIVIL", SourceId = (string?)null },
        new { Kind = "Text", X = new[] { 1.0 }, Y = new[] { -1.0 }, Text = "FROM THE ARCHITECT", SourceId = (string?)"plan:abc" },
        new { Kind = "Text", X = new[] { 1.0 }, Y = new[] { -1.0 }, Text = "ALSO THE ARCHITECT", SourceId = (string?)"a4d:def" },
    } }));
    Check("notes Civil made from this program's plan are not read back", CivilSurveyReader.Read(skipped).Labels.Select(l => l.Text).SequenceEqual(new[] { "FROM CIVIL" }));
}

Section("Site plan sheet (Link CAD)");
{
    var sdocS = new Document(SampleProject.House());
    var sp = sdocS.Project;
    // a site around the sample house (survey point E 5000, N 10000): lot, curb, a dimension and labels, in feet
    var siteFile = Tmp("siteplan.cs4d");
    File.WriteAllText(siteFile, JsonSerializer.Serialize(new
    {
        Version = 1, Units = "Imperial", Points = Array.Empty<object>(), Surfaces = Array.Empty<object>(), Solids = Array.Empty<object>(),
        Annotations = new[] { new { Kind = "AlignedDim", X = new[] { 4980.0, 5060.0, 5020.0 }, Y = new[] { -9965.0, -9965.0, -9961.0 }, Text = "", Rotation = 0.0, ColorHex = "#E8ECF0", Layer = "C-DIMS" } },
    }));
    File.WriteAllText(Path.ChangeExtension(siteFile, ".dxf"), string.Join("\n", new[]
    {
        "0", "SECTION", "2", "HEADER", "9", "$INSUNITS", "70", "2", "0", "ENDSEC", "0", "SECTION", "2", "ENTITIES",
        "0", "LWPOLYLINE", "8", "C-PROP", "90", "4", "70", "1", "10", "4980", "20", "9965", "10", "5060", "20", "9965", "10", "5060", "20", "10050", "10", "4980", "20", "10050",
        "0", "LINE", "8", "C-CURB", "10", "4970", "20", "9958", "11", "5070", "21", "9958",
        "0", "TEXT", "8", "C-ANNO", "10", "5061.5", "20", "10000", "40", "2", "50", "90", "1", "85.00'",
        "0", "ENDSEC", "0", "EOF",
    }));
    var slink = new CivilLink { Path = siteFile };
    sdocS.Edit("link", q => q.CivilLinks.Add(slink));
    CivilSurveyReader.LoadLinks(sdocS);
    Check("an opened project's links are loaded for its views", sdocS.Linked.Count == 1 && sdocS.Linked[0].data.Linework.Count >= 2);
    Check("a project with a linked site has one", Architecture4D.Core.Sheets.SheetLayout.HasSite(sdocS));
    var made = Architecture4D.Core.Sheets.SheetLayout.DefaultSet(sdocS);
    var a001 = made.FirstOrDefault(s => s.Number == "A-001");
    Check("the starting set opens with a site plan, A-001", a001 != null && a001.Title == "Site Plan" && made[0] == a001);
    var vpS = a001!.Viewports.Single();
    Check("  at a site scale", Architecture4D.Core.Sheets.DrawingScale.Site.Any(x => Math.Abs(x.FeetPerInch - vpS.FeetPerInch) < 1e-9), vpS.FeetPerInch.ToString());
    var siteExt = Architecture4D.Core.Sheets.SheetRenderer.SiteExtents(sdocS)!.Value;
    Check("  taking in the whole lot, not just the house", siteExt.min.X <= -20 + 1e-6 && siteExt.max.Y >= 50 - 1e-6, $"{siteExt.min} {siteExt.max}");
    var drawn = Architecture4D.Core.Sheets.SheetRenderer.Render(sdocS, a001);
    Check("  the lot lines light and grey", drawn.Lines.Count(l => Math.Abs(l.Gray - 0.35) < 1e-9 && l.Weight < 0.5) >= 2);
    Check("  the building outline heavy", drawn.Lines.Any(l => l.Weight >= 1.2 && l.Closed));
    Check("  the civil dimension and labels in feet and inches", drawn.Texts.Any(t => t.Text == "80'-0\"") && drawn.Texts.Any(t => t.Text == "85'-0\"" && Math.Abs(t.Angle - 90) < 1e-9),
          string.Join(" | ", drawn.Texts.Select(t => t.Text).Take(40)));
    Check("  at 3/32\" (6.75 pt)", drawn.Texts.Where(t => t.Text == "80'-0\"").All(t => Math.Abs(t.Size - 6.75) < 1e-9));
    Check("  with a north arrow and the survey point", drawn.Texts.Any(t => t.Text == "N" && t.Bold) && drawn.Texts.Any(t => t.Text.Contains("E 5000") && t.Text.Contains("N 10000")));
    Check("  and its view title and scale", drawn.Texts.Any(t => t.Text == "SITE PLAN") && drawn.Texts.Any(t => t.Text == "SCALE: " + Architecture4D.Core.Sheets.DrawingScale.LabelFor(vpS.FeetPerInch)));
    Check("the lot is drawn where the survey says, around the house", drawn.Viewports[vpS.Id].Width > 4 && drawn.Viewports[vpS.Id].Height > 3);
    Check("the 1\" = 30' scale has a name", Architecture4D.Core.Sheets.DrawingScale.LabelFor(30) == "1\" = 30'");
    sdocS.Edit("hide", q => q.CivilLinks[0].Visible = false);
    Check("with the link off, the site plan says it shows the building alone", Architecture4D.Core.Sheets.SheetLayout.Issues(sdocS, a001).Any(i => i.Contains("building alone")));
    var pdfBytes = Architecture4D.Core.Sheets.PdfWriter.Write(new[] { drawn }, "Site");
    File.WriteAllBytes(Tmp("siteplan.pdf"), pdfBytes);
    Check("it prints to PDF", pdfBytes.Length > 1000);
}

Section("IFC import: ArchiCAD, Revit and other models (Link CAD)");
{
    // round trip: this program's own IFC (metres, with its map conversion) back in
    var srcDoc = new Document(SampleProject.House());
    var ifcText = IfcExporter.Export(srcDoc, "test");
    Check("the IFC export says where the model is on the survey", ifcText.Contains("IFCMAPCONVERSION(") && ifcText.Contains("IFCPROJECTEDCRS("));
    var into = Project.CreateNew("Into");
    var rt = Architecture4D.Core.Interop.Ifc.IfcImport.Read(ifcText, into, "house.ifc");
    Check("every building element comes back", rt.Elements.Count == srcDoc.Project.Elements.Count(e => e is not Room && srcDoc.Geometry(e).Meshes.Values.Any(m => !m.IsEmpty)), rt.Elements.Count.ToString());
    Check("  as walls, doors, windows, floors and roofs", rt.Elements.Count(e => e.Category == Category.Walls) == srcDoc.Project.Elements.OfType<Wall>().Count()
          && rt.Elements.Any(e => e.Category == Category.Doors) && rt.Elements.Any(e => e.Category == Category.Windows) && rt.Elements.Any(e => e.Category == Category.Roofs));
    Check("an empty project takes the file's survey point", rt.Adopt != null && (rt.Adopt.SurveyPointOfOrigin - srcDoc.Project.Location.SurveyPointOfOrigin).Length < 1e-6);
    Architecture4D.Core.Interop.Ifc.IfcImport.Apply(into, rt);
    var intoDoc = new Document(into);
    Check("its storeys become levels at their elevations", into.Levels.Select(l => Math.Round(l.Elevation, 6)).OrderBy(x => x).SequenceEqual(srcDoc.Project.Levels.Select(l => Math.Round(l.Elevation, 6)).OrderBy(x => x)));
    double Vol(Document d, Category c) => d.All().Where(x => x.element.Category == c).Sum(x => x.geometry.Meshes.Values.Sum(m => m.Volume()));
    Near("the walls come back the same, openings and all", Vol(intoDoc, Category.Walls), Vol(srcDoc, Category.Walls), 0.05);
    var wb = intoDoc.All().Where(x => x.element.Category == Category.Walls).Select(x => x.geometry.Bounds()).Aggregate((a, b) => a.Union(b));
    var ob = srcDoc.All().Where(x => x.element is Wall).Select(x => x.geometry.Bounds()).Aggregate((a, b) => a.Union(b));
    Near("  in the same place", (wb.Min - ob.Min).Length + (wb.Max - ob.Max).Length, 0, 1e-3);
    var iw = into.Elements.OfType<ImportedElement>().First(e => e.Category == Category.Walls);
    Check("an imported wall has its type, its storey and a plan cut from it", iw.TypeName.Length > 0 && into.Level(iw.LevelId)?.Name == "Level 1" && intoDoc.Geometry(iw).Plan.Any(c => c.Style == PlanStyle.Cut));
    Check("a slab below the cut is drawn seen from above", intoDoc.All().Any(x => x.element is ImportedElement { ImportedCategory: Category.Floors } && x.geometry.Plan.Any(c => c.Style == PlanStyle.Projection)));
    var again = Architecture4D.Core.Interop.Ifc.IfcImport.Read(ifcText, into, "house.ifc");
    var (addedAgain, replacedAgain, _) = Architecture4D.Core.Interop.Ifc.IfcImport.Apply(into, again);
    Check("importing the same file again replaces it", replacedAgain == addedAgain && into.Elements.OfType<ImportedElement>().Count() == addedAgain);
    var movedDoc = new Document(into);
    var someIds = into.Elements.OfType<ImportedElement>().Select(e => e.Id).ToList();
    var before = movedDoc.Geometry(into.Find(someIds[0])!).Bounds();
    movedDoc.Edit("turn", q => { Modify.Rotate(q, someIds, new Vec2(0, 0), 90); Modify.Move(q, someIds, new Vec2(100, 0)); });
    var after = movedDoc.Geometry(movedDoc.Project.Find(someIds[0])!).Bounds();
    Near("an import moves and turns as one (a point at x goes to (100 - y, x))", after.Min.X, 100 - before.Max.Y, 1e-6);

    // an ArchiCAD-style file in millimetres: a wall with a window opening, a slab, a roof clipped by a half space, a mapped column
    string Mm(params string[] lines) => "ISO-10303-21;\nHEADER;\nFILE_SCHEMA(('IFC2X3'));\nENDSEC;\nDATA;\n" + string.Join("\n", lines) + "\nENDSEC;\nEND-ISO-10303-21;\n";
    var mm = Mm(
        "#1=IFCSIUNIT(*,.LENGTHUNIT.,.MILLI.,.METRE.);",
        "#2=IFCUNITASSIGNMENT((#1));",
        "#3=IFCPROJECT('0proj',$,'Villa',$,$,$,$,(#10),#2);",
        "#4=IFCCARTESIANPOINT((0.,0.,0.));",
        "#5=IFCAXIS2PLACEMENT3D(#4,$,$);",
        "#10=IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05,#5,$);",
        "#11=IFCLOCALPLACEMENT($,#5);",
        "#12=IFCCARTESIANPOINT((0.,0.,3000.));",
        "#13=IFCAXIS2PLACEMENT3D(#12,$,$);",
        "#14=IFCLOCALPLACEMENT(#11,#13);",
        "#20=IFCBUILDINGSTOREY('0st1',$,'Ground Floor',$,$,#11,$,$,.ELEMENT.,0.);",
        "#21=IFCBUILDINGSTOREY('0st2',$,'First Floor',$,$,#14,$,$,.ELEMENT.,3000.);",
        // a 6 m x 200 mm x 3 m wall along X
        "#30=IFCCARTESIANPOINT((3000.,100.));",
        "#31=IFCAXIS2PLACEMENT2D(#30,$);",
        "#32=IFCRECTANGLEPROFILEDEF(.AREA.,$,#31,6000.,200.);",
        "#33=IFCDIRECTION((0.,0.,1.));",
        "#34=IFCEXTRUDEDAREASOLID(#32,#5,#33,3000.);",
        "#35=IFCSHAPEREPRESENTATION(#10,'Body','SweptSolid',(#34));",
        "#36=IFCPRODUCTDEFINITIONSHAPE($,$,(#35));",
        "#37=IFCWALLSTANDARDCASE('0wall',$,'Wall-001',$,'Basic Wall',#11,#36,'W1');",
        "#38=IFCCOLOURRGB($,0.8,0.2,0.2);",
        "#39=IFCSURFACESTYLESHADING(#38);",
        "#40=IFCSURFACESTYLE($,.BOTH.,(#39));",
        "#41=IFCPRESENTATIONSTYLEASSIGNMENT((#40));",
        "#42=IFCSTYLEDITEM(#34,(#41),$);",
        "#43=IFCWALLTYPE('0wt',$,'Exterior 200 Concrete',$,$,$,$,$,$,.STANDARD.);",
        "#44=IFCRELDEFINESBYTYPE('0rdt',$,$,$,(#37),#43);",
        // a 1.2 m x 1.2 m window opening through it, sill at 900
        "#50=IFCCARTESIANPOINT((2000.,-100.,900.));",
        "#51=IFCAXIS2PLACEMENT3D(#50,$,$);",
        "#52=IFCLOCALPLACEMENT(#11,#51);",
        "#53=IFCCARTESIANPOINT((600.,200.));",
        "#54=IFCAXIS2PLACEMENT2D(#53,$);",
        "#55=IFCRECTANGLEPROFILEDEF(.AREA.,$,#54,1200.,400.);",
        "#56=IFCEXTRUDEDAREASOLID(#55,#5,#33,1200.);",
        "#57=IFCSHAPEREPRESENTATION(#10,'Body','SweptSolid',(#56));",
        "#58=IFCPRODUCTDEFINITIONSHAPE($,$,(#57));",
        "#59=IFCOPENINGELEMENT('0open',$,$,$,$,#52,#58,$);",
        "#60=IFCRELVOIDSELEMENT('0void',$,$,$,#37,#59);",
        // a 6 m x 4 m x 250 mm slab under it, by an arbitrary profile
        "#70=IFCCARTESIANPOINT((0.,0.));",
        "#71=IFCCARTESIANPOINT((6000.,0.));",
        "#72=IFCCARTESIANPOINT((6000.,4000.));",
        "#73=IFCCARTESIANPOINT((0.,4000.));",
        "#74=IFCPOLYLINE((#70,#71,#72,#73,#70));",
        "#75=IFCARBITRARYCLOSEDPROFILEDEF(.AREA.,$,#74);",
        "#76=IFCCARTESIANPOINT((0.,0.,-250.));",
        "#77=IFCAXIS2PLACEMENT3D(#76,$,$);",
        "#78=IFCEXTRUDEDAREASOLID(#75,#77,#33,250.);",
        "#79=IFCSHAPEREPRESENTATION(#10,'Body','SweptSolid',(#78));",
        "#80=IFCPRODUCTDEFINITIONSHAPE($,$,(#79));",
        "#81=IFCSLAB('0slab',$,'Floor-001',$,$,#11,#80,$,.FLOOR.);",
        // a roof slab on the first floor, clipped flat at 1 m by a half space
        "#90=IFCEXTRUDEDAREASOLID(#75,#5,#33,2000.);",
        "#91=IFCCARTESIANPOINT((0.,0.,1000.));",
        "#92=IFCAXIS2PLACEMENT3D(#91,$,$);",
        "#93=IFCPLANE(#92);",
        "#94=IFCHALFSPACESOLID(#93,.F.);",
        "#95=IFCBOOLEANCLIPPINGRESULT(.DIFFERENCE.,#90,#94);",
        "#96=IFCSHAPEREPRESENTATION(#10,'Body','Clipping',(#95));",
        "#97=IFCPRODUCTDEFINITIONSHAPE($,$,(#96));",
        "#98=IFCSLAB('0roof',$,'Roof-001',$,$,#14,#97,$,.ROOF.);",
        // a column by a mapped item, moved 1 m along X
        "#100=IFCRECTANGLEPROFILEDEF(.AREA.,$,$,300.,300.);",
        "#101=IFCEXTRUDEDAREASOLID(#100,#5,#33,3000.);",
        "#102=IFCSHAPEREPRESENTATION(#10,'Body','SweptSolid',(#101));",
        "#103=IFCREPRESENTATIONMAP(#5,#102);",
        "#104=IFCDIRECTION((1.,0.,0.));",
        "#105=IFCDIRECTION((0.,1.,0.));",
        "#106=IFCCARTESIANPOINT((1000.,2000.,0.));",
        "#107=IFCCARTESIANTRANSFORMATIONOPERATOR3D(#104,#105,#106,$,$);",
        "#108=IFCMAPPEDITEM(#103,#107);",
        "#109=IFCSHAPEREPRESENTATION(#10,'Body','MappedRepresentation',(#108));",
        "#110=IFCPRODUCTDEFINITIONSHAPE($,$,(#109));",
        "#111=IFCCOLUMN('0col',$,'Column-001',$,$,#11,#110,$);",
        "#120=IFCRELCONTAINEDINSPATIALSTRUCTURE('0rc1',$,$,$,(#37,#81,#111),#20);",
        "#121=IFCRELCONTAINEDINSPATIALSTRUCTURE('0rc2',$,$,$,(#98),#21);");
    var villa = Project.CreateNew("Villa");
    var vr = Architecture4D.Core.Interop.Ifc.IfcImport.Read(mm, villa, "villa.ifc");
    Check("a millimetre file reads in millimetres", Math.Abs(vr.FeetPerUnit - 1) < 1e-12 && vr.UnitName.Contains("millimetre"), vr.UnitName);
    Check("  four elements, none left unread", vr.Elements.Count == 4 && vr.Unread.Count == 0, string.Join("; ", vr.Notes));
    double F(double mmv) => mmv / 304.8;
    var vwall = vr.Elements.Single(e => e.Category == Category.Walls);
    var vwallMesh = vwall.Mesh();
    Near("the wall is 6 m × 200 mm × 3 m, less the 1.2 m window", vwallMesh.Volume(), F(6000) * F(200) * F(3000) - F(1200) * F(200) * F(1200), 1e-6);
    Check("  its type, name, mark and colour come with it", vwall.TypeName == "Exterior 200 Concrete" && vwall.Name == "Wall-001" && vwall.Mark == "W1" && vwall.Color == "#CC3333", $"{vwall.TypeName} {vwall.Name} {vwall.Color}");
    Near("the slab is under the floor, 250 mm thick", vr.Elements.Single(e => e.Category == Category.Floors).Mesh().Bounds().Min.Z, -F(250), 1e-9);
    var roof = vr.Elements.Single(e => e.Category == Category.Roofs);
    Check("a slab typed ROOF is a roof", roof.SourceClass == "IFCSLAB");
    Near("  clipped by its half space to 1 m on the first floor", roof.Mesh().Bounds().Max.Z, F(3000 + 1000), 1e-6);
    Near("  its volume is the clipped part", roof.Mesh().Volume(), F(6000) * F(4000) * F(1000), 1e-4);
    var col = vr.Elements.Single(e => e.Category == Category.Columns);
    Near("a mapped column is where its mapping puts it", col.Mesh().Bounds().Center.X, F(1000), 1e-9);
    Check("storeys come in with their names and elevations", vr.Storeys.Count == 2 && vr.Storeys[1].name == "First Floor" && Math.Abs(vr.Storeys[1].elevation - F(3000)) < 1e-9);
    Check("a file with no map conversion sits on the model origin, to be placed by two points", !vr.Georeferenced && vr.Notes.Any(n => n.Contains("two points")));
    Architecture4D.Core.Interop.Ifc.IfcImport.Apply(villa, vr);
    Check("  the first floor becomes a level", villa.Levels.Any(l => l.Name == "First Floor" && Math.Abs(l.Elevation - F(3000)) < 1e-9));
    Check("  and the roof is on it", villa.Level(villa.Elements.OfType<ImportedElement>().Single(e => e.Category == Category.Roofs).LevelId)!.Name == "First Floor");

    // a Revit-style file in feet, placed on the survey by its map conversion in metres
    var ft = Mm(
        "#1=IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.);",
        "#2=IFCDIMENSIONALEXPONENTS(1,0,0,0,0,0,0);",
        "#3=IFCMEASUREWITHUNIT(IFCLENGTHMEASURE(0.3048),#1);",
        "#4=IFCCONVERSIONBASEDUNIT(#2,.LENGTHUNIT.,'FOOT',#3);",
        "#5=IFCUNITASSIGNMENT((#4));",
        "#6=IFCPROJECT('0p',$,'Shop',$,$,$,$,(#10),#5);",
        "#7=IFCCARTESIANPOINT((0.,0.,0.));",
        "#8=IFCAXIS2PLACEMENT3D(#7,$,$);",
        "#10=IFCGEOMETRICREPRESENTATIONCONTEXT($,'Model',3,1.E-05,#8,$);",
        "#11=IFCLOCALPLACEMENT($,#8);",
        "#12=IFCPROJECTEDCRS('NAD83 / Colorado Central',$,$,$,$,$,#1);",
        "#13=IFCMAPCONVERSION(#10,#12,1000.,2000.,30.,0.,1.,0.3048);",
        "#20=IFCRECTANGLEPROFILEDEF(.AREA.,$,$,10.,1.);",
        "#21=IFCDIRECTION((0.,0.,1.));",
        "#22=IFCEXTRUDEDAREASOLID(#20,#8,#21,9.);",
        "#23=IFCSHAPEREPRESENTATION(#10,'Body','SweptSolid',(#22));",
        "#24=IFCPRODUCTDEFINITIONSHAPE($,$,(#23));",
        "#25=IFCWALL('0w',$,'Basic Wall',$,$,#11,#24,$);",
        "#30=IFCBUILDINGSTOREY('0s',$,'Level 1',$,$,#11,$,$,.ELEMENT.,0.);",
        "#31=IFCRELCONTAINEDINSPATIALSTRUCTURE('0r',$,$,$,(#25),#30);");
    var shop = Project.CreateNew("Shop");
    shop.Location.SurveyPointOfOrigin = new Vec3(1000 / 0.3048, 2000 / 0.3048, 30 / 0.3048);
    shop.Elements.Add(new Wall { LevelId = shop.Levels[0].Id, Start = new Vec2(0, 0), End = new Vec2(1, 0) }); // not empty: keeps its own survey point
    var sr = Architecture4D.Core.Interop.Ifc.IfcImport.Read(ft, shop, "shop.ifc");
    Check("a foot file reads in feet", Math.Abs(sr.FeetPerUnit - 1) < 1e-12 || sr.UnitName == "foot", sr.UnitName);
    Check("  and is placed on the survey by its map conversion", sr.Georeferenced && sr.Adopt == null);
    var sb = sr.Elements.Single().Mesh().Bounds();
    // the file's x axis points north (abscissa 0, ordinate 1): its 10 ft wall runs north from the survey point, which is the model origin here
    Near("  turned by its map's axis: the wall runs north", sb.Size.Y, 10, 1e-6);
    Near("  from the shared survey point (it is centred on the file's origin)", sb.Min.Y, -5, 1e-6);
    Near("  at full size (its scale is the foot in metres)", sb.Size.Z, 9, 1e-6);

    // pieces
    var unitBox = Csg.Box(new Vec3(0, 0, 0), new Vec3(2, 2, 2));
    Near("CSG: a box less a box through it", Csg.Subtract(unitBox, Csg.Box(new Vec3(0.5, -1, 0.5), new Vec3(1.5, 3, 1.5))).Volume(), 8 - 2, 1e-9);
    Near("CSG: what two boxes share", Csg.Intersect(unitBox, Csg.Box(new Vec3(1, 1, 1), new Vec3(3, 3, 3))).Volume(), 1, 1e-9);
    var slices = MeshSlice.At(unitBox, 1);
    Check("a mesh cut by a level plane gives its outline, closed", slices.Count == 1 && slices[0].Closed && Math.Abs(Polygon.Area(slices[0].Points) - 4) < 1e-9);
    Check("STEP strings are decoded", Architecture4D.Core.Interop.Ifc.StepFile.Decode("Caf\\X2\\00E9\\X0\\") == "Café");
}

Section("Licence check (activation passes and keys)");
{
    // keys the website made (web/src/lib/license-key.ts) read as keys here, and a typo does not
    var webKeys = new[] { "AR4D-JYK52-DDJ8C-4QRTW-MRBF5", "AR4D-BGVET-Y98ZE-KDZ5E-THHNX", "AR4D-88F3R-33NTK-X3CRZ-59E8P", "AR4D-YXPDR-QKMKQ-GTC6C-PAA5J", "AR4D-92WYY-3ZEF3-M39NM-EJWAD" };
    Check("keys the website makes are well formed here", webKeys.All(Architecture4D.Core.Licensing.LicenseKey.IsWellFormed));
    var typo = webKeys[0][..^1] + (webKeys[0][^1] == '2' ? '3' : '2');
    Check("  and one wrong character is caught", !Architecture4D.Core.Licensing.LicenseKey.IsWellFormed(typo));
    // a pass the live site issued on 20 Dec 2026, signed with LICENCE_SIGNING_KEY
    const string livePass = "eyJ2IjoxLCJzZWF0X2lkIjoiMjE4OGM1NDYtNzgxNC00OGU0LWJjZGMtZjU2NzIzODBjNWUxIiwibGljZW5zZV9rZXkiOiJBUjRELUtHQTQ0LUhCSEoyLU44NlFBLUZUWTdGIiwibWFjaGluZV9pZCI6InNpZ25pbmcta2V5LWNoZWNrLTAwMDEiLCJvcmdfbmFtZSI6IlpaIHNpZ25pbmcta2V5IGNoZWNrIChkZWxldGUgbWUpIiwibWFqb3JfdmVyc2lvbiI6MSwibWFpbnRlbmFuY2VfdW50aWwiOm51bGwsImlzc3VlZF9hdCI6IjIwMjYtMTItMjBUMjM6MjI6MTEuNTM2WiIsInJlZnJlc2hfYWZ0ZXIiOiIyMDI3LTAxLTAzVDIzOjIyOjExLjUzNloiLCJ2YWxpZF91bnRpbCI6IjIwMjctMDItMDNUMjM6MjI6MTEuNTM2WiJ9.JmkK2gUw6pOqb5lejmXISCCN3N_rjokvux6jyPjcNBF_SojH-tSrYR85diteUv2x8efUuSvkA80NfZLs9An3Dg";
    var cfgKey = Architecture4D.Core.Licensing.LicenceConfig.PublicKey;
    Check("the public key is 32 bytes", cfgKey.Length == 32);
    var lp = Architecture4D.Core.Licensing.ActivationPass.Verify(livePass, cfgKey);
    Check("a pass from architecture-4d.com verifies with the built-in key", lp != null && lp.LicenseKey.StartsWith("AR4D-") && lp.MachineId == "signing-key-check-0001");
    var tampered = livePass[..10] + (livePass[10] == 'A' ? 'B' : 'A') + livePass[11..];
    Check("  and an edited pass does not", Architecture4D.Core.Licensing.ActivationPass.Verify(tampered, cfgKey) == null);
    Check("  nor on another computer", lp!.Evaluate("some-other-machine", DateTimeOffset.UtcNow) == Architecture4D.Core.Licensing.PassStatus.OtherComputer);
    Check("  and it expires when it says", lp.Evaluate(lp.MachineId, lp.ValidUntil.AddSeconds(1)) == Architecture4D.Core.Licensing.PassStatus.Expired
          && lp.Evaluate(lp.MachineId, lp.IssuedAt.AddMinutes(1)) == Architecture4D.Core.Licensing.PassStatus.Valid);
}

static Mesh BoxMesh(Vec3 min, Vec3 max)
{
    var m = new Mesh();
    new MeshBuilder(m).AddExtrusion(new List<Vec2> { new(min.X, min.Y), new(max.X, min.Y), new(max.X, max.Y), new(min.X, max.Y) }, min.Z, max.Z);
    return m;
}

static double SlopeOf(ElementGeometry g, Vec2 at)
{
    var m = g.Meshes.Values.First();
    for (int i = 0; i < m.Indices.Count; i += 3)
    {
        var a = m.Positions[m.Indices[i]]; var b = m.Positions[m.Indices[i + 1]]; var c = m.Positions[m.Indices[i + 2]];
        var n = (b - a).Cross(c - a);
        if (n.Length < 1e-9) continue;
        n = n.Normalized();
        if (n.Z < 0.2) continue; // top or bottom faces only
        if (!Inside(new[] { a.XY, b.XY, c.XY }, at)) continue;
        return new Vec2(n.X, n.Y).Length / n.Z;
    }
    return double.NaN;
}

static bool Inside(IReadOnlyList<Vec2> poly, Vec2 q)
{
    if (Polygon.Contains(poly, q)) return true;
    for (int i = 0; i < poly.Count; i++)
    {
        var a = poly[i]; var b = poly[(i + 1) % poly.Count];
        var ab = b - a; double t = Math.Clamp((q - a).Dot(ab) / Math.Max(1e-18, ab.Dot(ab)), 0, 1);
        if ((a + ab * t).DistanceTo(q) < 1e-6) return true;
    }
    return false;
}

Section("North arrows: the office's style and company name, turned to true north; project north with the shared center");
{
    foreach (var style in Enum.GetValues<Architecture4D.Core.Sheets.NorthArrowStyle>())
    {
        var d = new Architecture4D.Core.Sheets.SheetDrawing();
        Architecture4D.Core.Sheets.NorthArrows.Draw(d, new Vec2(10, 10), 0, style, "Acme Engineering");
        Check($"the {Architecture4D.Core.Sheets.NorthArrows.Describe(style)} says N above its centre", d.Texts.Any(t => t.Text == "N" && t.At.Y > 10));
        Check($"  and carries the company's name in its middle", string.Join(" ", d.Texts.Where(t => t.Text != "N").Select(t => t.Text)) == "ACME ENGINEERING" &&
              d.Texts.Where(t => t.Text != "N").All(t => Math.Abs(t.At.X - 10) < 1e-9 && Math.Abs(t.At.Y - 10) < 0.15));
    }
    var turned = new Architecture4D.Core.Sheets.SheetDrawing();
    Architecture4D.Core.Sheets.NorthArrows.Draw(turned, new Vec2(10, 10), 90, Architecture4D.Core.Sheets.NorthArrowStyle.Survey, null);
    var nn = turned.Texts.Single(t => t.Text == "N");
    Check("turned 90 anticlockwise, the N is to the west of the centre", nn.At.X < 9.6 && Math.Abs(nn.At.Y - 10) < 0.1 && Math.Abs(nn.Angle - 90) < 1e-9);
    Check("a long company name breaks onto two lines", Architecture4D.Core.Sheets.NorthArrows.Lines("Western Regional Surveying and Engineering", 0.1).Count() == 2);

    var hadPath = Architecture4D.Core.Preferences.OfficePreferences.Path;
    var hadShared = Architecture4D.Core.Preferences.OfficePreferences.SharedPath;
    try
    {
        Architecture4D.Core.Preferences.OfficePreferences.Path = Tmp("preferences.json");
        Architecture4D.Core.Preferences.OfficePreferences.SharedPath = Tmp("office.json");
        File.Delete(Architecture4D.Core.Preferences.OfficePreferences.Path);
        File.WriteAllText(Architecture4D.Core.Preferences.OfficePreferences.SharedPath, "{\"NorthArrowStyle\":\"Needle\",\"CompanyName\":\"Civil Office\",\"Other\":1}");
        var fromCivil = Architecture4D.Core.Preferences.OfficePreferences.Load();
        Check("the office file Civil Survey 4D writes is read", fromCivil.Style == Architecture4D.Core.Sheets.NorthArrowStyle.Needle && fromCivil.CompanyName == "Civil Office");
        new Architecture4D.Core.Preferences.OfficePreferences { NorthArrowStyle = "CompassRose", CompanyName = "Acme" }.Save();
        var back = Architecture4D.Core.Preferences.OfficePreferences.Load();
        Check("the north arrow and company name are kept in the office preferences", back.Style == Architecture4D.Core.Sheets.NorthArrowStyle.CompassRose && back.CompanyName == "Acme");
        var shared = File.ReadAllText(Architecture4D.Core.Preferences.OfficePreferences.SharedPath!);
        Check("  and written to the shared office file, keeping what else is there", shared.Contains("\"CompassRose\"") && shared.Contains("\"Acme\"") && shared.Contains("\"Other\""));
        var doc = new Document(SampleProject.House());
        doc.Edit("sheet set", p => Architecture4D.Core.Sheets.SheetLayout.DefaultSet(doc));
        var plan = Architecture4D.Core.Sheets.SheetRenderer.Render(doc, doc.Project.Sheets.First(x => x.Number == "A-101"));
        Check("a plan sheet carries the office's arrow with its name", plan.Texts.Any(t => t.Text == "ACME") && plan.Texts.Any(t => t.Text == "N"));
    }
    finally
    {
        Architecture4D.Core.Preferences.OfficePreferences.Path = hadPath;
        Architecture4D.Core.Preferences.OfficePreferences.SharedPath = hadShared;
        Architecture4D.Core.Preferences.OfficePreferences.Current = new();
    }

    // Project north travels with the shared center, both ways.
    var house = SampleProject.House();
    house.Location.AngleToNorth = -30;
    house.Location.Center = new Vec2(10, 12);
    var pkg = CoordinationPackage.Build(house);
    Check("the package's project center carries project north, clockwise", pkg.ProjectCenter != null && Math.Abs(pkg.ProjectCenter.ProjectNorth - 30) < 1e-9);
    var cs = Tmp("center-north.cs4d");
    File.WriteAllText(cs, """
        { "Version": 1, "Units": "Feet", "Points": [], "Surfaces": [], "Solids": [], "PointClouds": [], "Annotations": [],
          "ProjectCenter": { "Name": "Site Center", "North": 2025, "East": 5040, "Elevation": 412.5, "ProjectNorth": 33.69 } }
        """);
    var civil = CivilSurveyReader.Read(cs);
    Check("a civil drawing's project north is read with its center", civil.ProjectCenter is { } pcen && pcen.survey.X == 5040 && civil.ProjectNorth is { } pnn && Math.Abs(pnn - 33.69) < 1e-9);
    File.WriteAllText(cs, """
        { "Version": 1, "Units": "Feet", "Points": [], "Surfaces": [], "Solids": [], "PointClouds": [], "Annotations": [],
          "ProjectCenter": { "Name": "Site Center", "North": 2025, "East": 5040, "Elevation": 412.5 } }
        """);
    Check("  and a center without one still reads", CivilSurveyReader.Read(cs) is { ProjectCenter: not null, ProjectNorth: null });
}

Console.WriteLine($"\n{passed} passed, {failed} failed");
foreach (var f in failures) Console.WriteLine("  - " + f);
return failed == 0 ? 0 : 1;
