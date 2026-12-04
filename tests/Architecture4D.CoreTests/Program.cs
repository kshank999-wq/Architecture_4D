using System.Text;
using System.Text.Json;
using Architecture4D.Core.AsBuilt;
using Architecture4D.Core.Export;
using Architecture4D.Core.Families;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Interiors;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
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

Console.WriteLine($"\n{passed} passed, {failed} failed");
foreach (var f in failures) Console.WriteLine("  - " + f);
return failed == 0 ? 0 : 1;
