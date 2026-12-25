using Architecture4D.Core.AsBuilt;
using Architecture4D.Core.Clash;
using Architecture4D.Core.Export;
using Architecture4D.Core.Families;
using Architecture4D.Core.Interop;
using Architecture4D.Core.Model;
using Architecture4D.Core.Render;
using Architecture4D.Core.Schedules;
using Architecture4D.Core.Sheets;

const string Usage = """
    a4d — Architecture 4D command line

      a4d sample <out.a4d> [--landscape|--site]    write the sample house (yard planted; or planted, graded, irrigated)
      a4d info <project.a4d>                       levels, element counts, warnings
      a4d export <project.a4d> <out.glb|.gltf|.obj|.ifc>
      a4d import-ifc <project.a4d> <model.ifc>     bring in an ArchiCAD, Revit or other IFC model (saves the project)
      a4d sheets <project.a4d> <out.pdf> [--size NAME] [--save]
                                                   print the sheets to PDF; with none, a plan sheet
                                                   per storey and a schedule sheet (--save keeps them)
      a4d schedules <project.a4d> [folder]         door, window, room, lighting, furniture, cut list, paint,
                                               planting, earthwork, irrigation (CSV)
      a4d families [search]                        the built-in family library
      a4d link-civil <project.a4d> <drawing.cs4d>  link a Civil Survey 4D drawing (read only)
      a4d publish-civil <project.a4d> [out.json]   footprint, floors and utility ports for Civil Survey 4D
      a4d clash <project.a4d> [out.csv] [--save]   clash check against itself and its linked civil drawings;
                                                   --save records the issues in the project
      a4d render <project.a4d> <out.png> [--samples N] [--size WxH] [--camera NAME] [--blender PATH]
                 [--sky ID] [--sky-rotate DEG] [--exposure STOPS] [--textures] [--plants]
                                                   photoreal render; --sky picks an HDRI from the library,
                                                   --textures puts photographed textures on the materials
      a4d fit-wall <cloud.las|.xyz> x1,y1,z1 x2,y2,z2 x3,y3,z3   propose an as-built wall from three picks
      a4d wall-section <project.a4d | preset N> <out.svg> [assembly] [--profile]
                                                   draw a wall assembly's section (or profile) as SVG

    Lengths are feet. Survey files are never written.
    """;

try
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help") { Console.WriteLine(Usage); return 0; }
    switch (args[0])
    {
        case "sample":
        {
            var house = SampleProject.House();
            if (args.Contains("--landscape")) SampleProject.Landscape(house);
            if (args.Contains("--site")) { SampleProject.Landscape(house); SampleProject.GradeAndIrrigate(house); }
            var doc = new Document(house);
            doc.Save(Arg(1));
            Console.WriteLine($"wrote {Arg(1)} ({doc.Project.Elements.Count} elements)");
            return 0;
        }
        case "info":
        {
            var doc = Document.Open(Arg(1));
            var p = doc.Project;
            Console.WriteLine($"{p.Name}  revision {p.Revision}  units {p.Units}");
            foreach (var l in p.Levels.OrderBy(l => l.Elevation))
                Console.WriteLine($"  level {l.Name,-12} {l.Elevation,8:0.###}'  {p.Elements.Count(e => e.LevelId == l.Id)} elements");
            foreach (var g in p.Elements.GroupBy(e => e.Category).OrderBy(g => g.Key.ToString()))
                Console.WriteLine($"  {g.Key,-20} {g.Count()}");
            doc.RegenerateAll();
            var warnings = doc.All().SelectMany(x => x.geometry.Warnings.Select(w => $"{x.element.Category} {x.element.Name}: {w}")).ToList();
            Console.WriteLine(warnings.Count == 0 ? "  no warnings" : $"  {warnings.Count} warnings:");
            foreach (var w in warnings) Console.WriteLine("    " + w);
            foreach (var l in p.CivilLinks) Console.WriteLine($"  civil link {l.Path} (sha256 {l.Checksum?[..12]}…)");
            return 0;
        }
        case "export":
        {
            var doc = Document.Open(Arg(1));
            string outPath = Arg(2);
            string ext = Path.GetExtension(outPath).ToLowerInvariant();
            switch (ext)
            {
                case ".glb":
                    File.WriteAllBytes(outPath, GltfExporter.ToGlb(Scene.From(doc)));
                    break;
                case ".obj":
                {
                    string mtl = Path.ChangeExtension(Path.GetFileName(outPath), ".mtl");
                    var (obj, m) = ObjExporter.Write(Scene.From(doc), mtl);
                    File.WriteAllText(outPath, obj);
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, mtl), m);
                    break;
                }
                case ".ifc":
                    File.WriteAllText(outPath, IfcExporter.Export(doc, Environment.UserName));
                    foreach (var loss in IfcExporter.Losses) Console.WriteLine("  note: " + loss);
                    break;
                default:
                    throw new ArgumentException($"unknown export type '{ext}' (use .glb, .obj or .ifc)");
            }
            Console.WriteLine($"wrote {outPath} ({new FileInfo(outPath).Length:N0} bytes)");
            return 0;
        }
        case "sheets":
        {
            var doc = Document.Open(Arg(1));
            foreach (var problem in CivilSurveyReader.LoadLinks(doc)) Console.WriteLine($"  ! linked drawing {problem}");
            string outPath = Arg(2);
            string size = SheetSize.Standard[0].Name;
            bool save = false;
            for (int i = 3; i < args.Length; i++)
                switch (args[i])
                {
                    case "--size": size = SheetSize.Find(args[++i]).Name; break;
                    case "--save": save = true; break;
                    default: throw new ArgumentException($"unknown option '{args[i]}'");
                }
            if (doc.Project.Sheets.Count == 0)
            {
                doc.Edit("sheet set", _ => SheetLayout.DefaultSet(doc, size));
                if (save) { doc.Save(doc.FilePath!); Console.WriteLine($"added {doc.Project.Sheets.Count} sheets to {doc.FilePath}"); }
            }
            var sheets = doc.Project.Sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList();
            File.WriteAllBytes(outPath, PdfWriter.Write(sheets.Select(s => SheetRenderer.Render(doc, s)), doc.Project.Name));
            foreach (var sh in sheets)
            {
                Console.WriteLine($"  {sh.Number}  {sh.Title}  ({sh.Size}, {sh.Viewports.Count} view(s))");
                foreach (var issue in SheetLayout.Issues(doc, sh)) Console.WriteLine($"    ! {issue}");
            }
            Console.WriteLine($"wrote {outPath} ({new FileInfo(outPath).Length:N0} bytes)");
            return 0;
        }
        case "schedules":
        {
            var doc = Document.Open(Arg(1));
            string dir = args.Length > 2 ? args[2] : ".";
            Directory.CreateDirectory(dir);
            var all = new (string file, Schedule s)[]
            {
                ("doors.csv", Schedules.Openings(doc, Category.Doors)),
                ("windows.csv", Schedules.Openings(doc, Category.Windows)),
                ("rooms.csv", Schedules.Rooms(doc)),
                ("lighting.csv", Schedules.Lighting(doc)),
                ("furniture.csv", Schedules.Furniture(doc)),
                ("casework-cut-list.csv", Schedules.CaseworkCutList(doc)),
                ("walls-paint.csv", Schedules.WallsAndPaint(doc)),
                ("framing-takeoff.csv", Schedules.FramingTakeoff(doc)),
                ("planting.csv", Schedules.Planting(doc)),
                ("earthwork.csv", Schedules.Earthwork(doc)),
                ("irrigation.csv", Schedules.Irrigation(doc)),
            };
            foreach (var (file, s) in all)
            {
                File.WriteAllText(Path.Combine(dir, file), s.ToCsv());
                Console.WriteLine(s);
            }
            return 0;
        }
        case "import-ifc":
        {
            var doc = Document.Open(Arg(1));
            var path = Arg(2);
            var r = Architecture4D.Core.Interop.Ifc.IfcImport.Read(File.ReadAllText(path), doc.Project, Path.GetFileName(path));
            (int added, int replaced, int levels) done = default;
            doc.Edit($"import {Path.GetFileName(path)}", p => done = Architecture4D.Core.Interop.Ifc.IfcImport.Apply(p, r));
            doc.Save();
            Console.WriteLine($"imported {done.added} elements ({done.replaced} replaced, {done.levels} new levels) into {doc.FilePath}");
            foreach (var g in r.Elements.GroupBy(e => e.Category).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Count(),4} {g.Key}");
            foreach (var n in r.Notes) Console.WriteLine("  " + n);
            return 0;
        }
        case "clash":
        {
            var doc = Document.Open(Arg(1));
            bool save = args.Contains("--save");
            string? csv = args.Skip(2).FirstOrDefault(a => !a.StartsWith("--"));
            foreach (var problem in CivilSurveyReader.LoadLinks(doc)) Console.WriteLine($"  ! linked drawing {problem}");
            var civil = doc.Linked;
            var found = ClashDetector.Check(doc, civil);
            (int added, int resolved) r = default;
            doc.Edit("Check clashes", p => r = ClashIssues.Update(p, found));
            foreach (var c in found) Console.WriteLine($"  {c.Severity,-6} {c.Kind,-11} {c.Description}");
            Console.WriteLine($"{found.Count} clash(es); {r.added} new issue(s), {r.resolved} resolved");
            if (csv != null) { File.WriteAllText(csv, ClashIssues.Report(doc.Project).ToCsv()); Console.WriteLine($"wrote {csv}"); }
            if (save) { doc.Save(); Console.WriteLine($"saved the issues to {doc.FilePath}"); }
            return found.Any(c => c.Severity == ClashSeverity.High) ? 2 : 0;
        }
        case "families":
        {
            var lib = FamilyLibrary.BuiltIn();
            var list = args.Length > 1 ? lib.Search(args[1]) : lib.All;
            foreach (var f in list.OrderBy(f => f.Category.ToString()).ThenBy(f => f.Name))
                Console.WriteLine($"{f.Category,-18} {f.Name,-34} {string.Join(" | ", f.Types.Keys)}");
            return 0;
        }
        case "link-civil":
        {
            var doc = Document.Open(Arg(1));
            var path = Path.GetFullPath(Arg(2));
            var data = CivilSurveyReader.Read(path);
            doc.Edit("link Civil Survey 4D drawing", p =>
            {
                p.CivilLinks.RemoveAll(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase));
                var link = new CivilLink { Path = path };
                CivilSurveyReader.Refresh(link);
                p.CivilLinks.Add(link);
            });
            doc.Save();
            Console.WriteLine($"linked {path}: {data.Points.Count} points, {data.Surfaces.Count} surfaces, {data.Solids.Count} solids");
            foreach (var n in data.Notes) Console.WriteLine("  note: " + n);
            return 0;
        }
        case "publish-civil":
        {
            var doc = Document.Open(Arg(1));
            var pkg = CoordinationPackage.Build(doc);
            string outPath = args.Length > 2 ? args[2] : Path.ChangeExtension(Arg(1), ".a4d-civil.json");
            pkg.Write(outPath);
            Console.WriteLine($"wrote {outPath}: {pkg.Footprints.Count} footprints, {pkg.FinishedFloors.Count} floors, {pkg.UtilityPorts.Count} utility ports");
            return 0;
        }
        case "render":
        {
            var doc = Document.Open(Arg(1));
            var s = new RenderSettings();
            string? blender = null;
            for (int i = 3; i < args.Length; i++)
                switch (args[i])
                {
                    case "--samples": s.Samples = int.Parse(args[++i]); break;
                    case "--size": var wh = args[++i].Split('x'); s.Width = int.Parse(wh[0]); s.Height = int.Parse(wh[1]); break;
                    case "--camera": s.Camera = args[++i]; break;
                    case "--blender": blender = args[++i]; break;
                    case "--sky":
                    {
                        var sky = RenderAssets.Sky(args[++i]) ?? throw new ArgumentException("skies: " + string.Join(", ", RenderAssets.Skies.Select(x => x.Id)));
                        s.SkyImage = await RenderAssets.EnsureSkyAsync(sky.Id);
                        s.SkyKind = sky.Kind; s.SkyStrength = sky.Strength; s.SiteSun = sky.KeepSun;
                        break;
                    }
                    case "--sky-rotate": s.SkyRotation = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                    case "--exposure": s.Exposure = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
                    case "--plants":
                        foreach (var id in Scene.From(doc).Objects.Select(o => o.Properties.GetValueOrDefault("a4d:plantModel")).Where(x => x != null).Distinct())
                        {
                            Console.WriteLine($"getting plant model {id}…");
                            s.PlantModels[id!] = await RenderAssets.EnsurePlantModelAsync(id!);
                        }
                        break;
                    case "--textures":
                        foreach (var m in Scene.From(doc).Objects.SelectMany(o => o.Meshes.Keys).Distinct())
                            if (RenderAssets.TextureFor(m) is { } t) s.Textures[m] = await RenderAssets.EnsureTextureAsync(t);
                        if (RenderAssets.TextureFor("Grass") is { } lawn) s.Textures["Grass"] = await RenderAssets.EnsureTextureAsync(lawn);   // the ground
                        break;
                    default: throw new ArgumentException($"unknown option {args[i]}");
                }
            var engine = new BlenderCyclesEngine(blender);
            if (engine.BlenderPath == null)
            {
                Console.Error.WriteLine("Blender was not found. Install Blender 4.x, or set A4D_BLENDER or pass --blender.");
                return 2;
            }
            var r = await engine.RenderAsync(Scene.From(doc), s, Path.GetFullPath(Arg(2)));
            Console.WriteLine(r.Success ? $"rendered {r.ImagePath} in {r.Elapsed.TotalSeconds:0}s" : "render failed:\n" + r.Log);
            return r.Success ? 0 : 1;
        }
        case "fit-wall":
        {
            var cloud = PointReader.Read(Arg(1));
            var picks = args.Skip(2).Take(3).Select(a => a.Split(',').Select(double.Parse).ToArray()).Select(v => new Architecture4D.Core.Geometry.Vec3(v[0], v[1], v[2])).ToArray();
            if (picks.Length != 3) throw new ArgumentException("give three picked points x,y,z");
            var w = ScanFitting.WallFromPicks(picks[0], picks[1], picks[2], cloud);
            Console.WriteLine($"face {w.Start} -> {w.End}, height {w.Height:0.###}', thickness {(w.Thickness is { } t ? $"{t * 12:0.##}\"" : "unknown")}, confidence {w.Confidence:P0}");
            foreach (var n in w.Notes) Console.WriteLine("  " + n);
            return 0;
        }
        case "wall-section":
        {
            AssemblyType asm; Project wp;
            int rest = 3;
            if (Arg(1) == "preset")
            {
                var presets = WallBuilder.Presets;
                int n = int.Parse(Arg(2));
                if (n < 0 || n >= presets.Count) throw new ArgumentException($"presets are 0..{presets.Count - 1}: " + string.Join("; ", presets.Select((x, i) => $"{i} {x.name}")));
                wp = Project.CreateNew("Wall");
                asm = WallBuilder.SaveTo(wp, presets[n].make());
                rest = 4;
            }
            else
            {
                wp = Project.Load(Arg(1));
                string name = args.Length > 3 && !args[3].StartsWith("--") ? args[3] : wp.Assemblies.First(a => a.Category == Category.Walls).Name;
                asm = wp.Assembly(name) ?? throw new ArgumentException($"no assembly '{name}'");
            }
            string outPath = Arg(rest - 1);
            string Color(string m) => wp.Material(m)?.Color ?? "#BFBFBF";
            var drawing = args.Contains("--profile") ? Architecture4D.Core.Views.WallSection.Profile(asm, Color) : Architecture4D.Core.Views.WallSection.Section(asm, Color);
            File.WriteAllText(outPath, Architecture4D.Core.Views.SectionSvg.Write(drawing));
            Console.WriteLine($"{asm.Name}: {Architecture4D.Core.Views.WallSection.Inches(asm.Thickness * 12)} thick, {asm.Layers.Count} layers -> {outPath}");
            return 0;
        }
        default:
            Console.Error.WriteLine($"unknown command '{args[0]}'\n");
            Console.Error.WriteLine(Usage);
            return 1;
    }
}
catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException or FormatException or System.Text.Json.JsonException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("a4d: " + e.Message);
    return 1;
}

string Arg(int i) => args.Length > i ? args[i] : throw new ArgumentException($"missing argument {i}; run a4d --help");
