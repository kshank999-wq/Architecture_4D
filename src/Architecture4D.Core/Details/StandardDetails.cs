using Architecture4D.Core.Model;
using Architecture4D.Core.Views;

namespace Architecture4D.Core.Details;

/// <summary>
/// The standard details every set of drawings needs, drawn as drafters draw them - cut members heavy with an X,
/// members beyond light, concrete stippled, insulation as batts, notes in capitals on leaders to the right - and
/// a wall section for every wall type in the project. Each can be added to the project and to its detail sheets.
/// </summary>
public static class StandardDetails
{
    public const string WallSections = "Wall Sections", Foundations = "Foundations", FloorFraming = "Floor Framing",
        Connections = "Connections", RoofEave = "Roof and Eave", Ceilings = "Ceilings", Openings = "Openings", Stairs = "Stairs", Stormwater = "Stormwater and LID";

    public static readonly string[] Categories = { WallSections, Foundations, FloorFraming, Connections, RoofEave, Ceilings, Openings, Stairs, Stormwater };

    /// <summary>The catalog: every standard detail, and a section of every wall type the project uses (or has).</summary>
    public static List<Detail> All(Project p)
    {
        var list = new List<Detail>();
        var used = p.Elements.OfType<Wall>().Select(w => w.Assembly).ToHashSet();
        foreach (var a in p.Assemblies.Where(a => a.Category == Category.Walls).OrderByDescending(a => used.Contains(a.Name)).ThenBy(a => a.Name))
            list.Add(WallSection(p, a));
        list.Add(SlabEdgeFooting());
        list.Add(PadFooting());
        list.Add(FloorAtBearingWall());
        list.Add(JoistHanger());
        list.Add(BeamOnPost());
        list.Add(Eave());
        list.Add(CeilingAtBearingWall());
        list.Add(WindowHead());
        list.Add(WindowSill());
        list.Add(WindowJamb());
        list.Add(DoorThreshold());
        list.Add(StairAtFloor());
        list.Add(GutterAtEave());
        list.Add(DownspoutSplashBlock());
        list.Add(RainBarrel());
        list.Add(Cistern());
        list.Add(RainGarden());
        return list;
    }

    /// <summary>A wall type's section from its assembly, as labelled linework at 1" = 1'-0".</summary>
    public static Detail WallSection(Project p, AssemblyType a)
    {
        var s = Views.WallSection.Section(a, m => p.Material(m)?.Color ?? "#BFBFBF");
        var d = Detail.FromDrawing(s, $"Wall Section - {a.Name}", WallSections, $"Wall: {a.Name}", 1);
        return d;
    }

    // ------------------------------------------------------------------ the drafting kit
    private sealed class Sk
    {
        public readonly SectionDrawing D = new();
        private readonly List<(double x, double y, string text)> _notes = new();
        public void Rect(double x0, double y0, double x1, double y1) => D.Add(new SectionRect(x0, y0, x1, y1, "#E8E8E8"));
        public void Line(double x0, double y0, double x1, double y1, double w = 0.8, bool dashed = false) => D.Add(new SectionLine(x0, y0, x1, y1, "#202020", w, dashed));
        public void Heavy(double x0, double y0, double x1, double y1) => Line(x0, y0, x1, y1, 1.4);
        public void Poly(double w, params double[] xy) { for (int i = 0; i + 3 < xy.Length; i += 2) Line(xy[i], xy[i + 1], xy[i + 2], xy[i + 3], w); }
        /// <summary>A member cut by the section: heavy outline and an X.</summary>
        public void Cut(double x0, double y0, double x1, double y1)
        {
            Heavy(x0, y0, x1, y0); Heavy(x1, y0, x1, y1); Heavy(x1, y1, x0, y1); Heavy(x0, y1, x0, y0);
            Views.WallSection.X(D, x0, y0, x1, y1);
        }
        /// <summary>A member beyond the cut: a light outline.</summary>
        public void Beyond(double x0, double y0, double x1, double y1) => Rect(x0, y0, x1, y1);
        public void Concrete(double x0, double y0, double x1, double y1)
        {
            Heavy(x0, y0, x1, y0); Heavy(x1, y0, x1, y1); Heavy(x1, y1, x0, y1); Heavy(x0, y1, x0, y0);
            Views.WallSection.Stipple(D, x0, y0, x1, y1, double.NaN, double.NaN);
        }
        public void Batt(double x0, double y0, double x1, double y1) => Views.WallSection.Batt(D, x0, y0, x1, y1);
        public void Grade(double x0, double x1, double y) => Views.WallSection.Grade(D, x0, x1, y);
        public void Rebar(double x, double y) { var r = 0.3; for (int i = 0; i < 8; i++) { double a0 = i * Math.PI / 4, a1 = (i + 1) * Math.PI / 4; Line(x + r * Math.Cos(a0), y + r * Math.Sin(a0), x + r * Math.Cos(a1), y + r * Math.Sin(a1), 1.4); } }
        public void BreakV(double x, double y0, double y1)
        {
            double m = (y0 + y1) / 2;
            Poly(0.8, x, y0, x, m - 1, x + 1.2, m - 0.4, x - 1.2, m + 0.4, x, m + 1, x, y1);
        }
        public void BreakH(double x0, double x1, double y)
        {
            double m = (x0 + x1) / 2;
            Poly(0.8, x0, y, m - 1, y, m - 0.4, y + 1.2, m + 0.4, y - 1.2, m + 1, y, x1, y);
        }
        public void Note(double x, double y, string text) => _notes.Add((x, y, text));
        public void Label(double x, double y, string text, bool bold = true) => D.Add(new SectionText(x, y, text, 8, TextAnchor.Center, bold));

        /// <summary>The notes down the right, each on a leader with an arrowhead to what it names.</summary>
        public Detail Done(string name, string category, double feetPerInch)
        {
            double right = D.MaxX + 6, step = 11.0 / 72 * feetPerInch * 12;
            double top = Math.Max(D.MaxY, _notes.Count > 0 ? _notes.Max(n => n.y) : 0);
            var ordered = _notes.OrderByDescending(n => n.y).ToList();
            double y = Math.Min(top, ordered.Count > 0 ? ordered[0].y + step : top);
            foreach (var (x, ny, text) in ordered)
            {
                double ty = Math.Min(y, ny + step * 0.5);
                D.Add(new SectionLine(x, ny, right - 1.5, ty, "#707070", 0.6));
                D.Add(new SectionLine(right - 1.5, ty, right - 0.4, ty, "#707070", 0.6));
                var dir = new Geometry.Vec2(right - 1.5 - x, ty - ny).Normalized();
                var n = dir.Perp;
                double ah = 0.9;
                D.Add(new SectionLine(x, ny, x + dir.X * ah + n.X * ah * 0.3, ny + dir.Y * ah + n.Y * ah * 0.3, "#707070", 0.6));
                D.Add(new SectionLine(x, ny, x + dir.X * ah - n.X * ah * 0.3, ny + dir.Y * ah - n.Y * ah * 0.3, "#707070", 0.6));
                D.Add(new SectionText(right, ty - step * 0.25, text, 8));
                y = ty - step;
            }
            return Detail.FromDrawing(D, name, category, "Standard", feetPerInch);
        }
    }

    private const double Scale = 2.0 / 3;   // 1 1/2" = 1'-0"

    // ------------------------------------------------------------------ foundations
    public static Detail SlabEdgeFooting()
    {
        var k = new Sk();
        k.Concrete(0, -4, 40, 0);
        k.Concrete(0, -18, 16, -4);
        k.Line(16, -4.4, 40, -4.4, 0.8, dashed: true);
        k.Rebar(4, -15); k.Rebar(12, -15);
        k.Cut(0, 0, 5.5, 1.5);                              // PT sill
        k.Beyond(0, 1.5, 5.5, 24);                          // stud
        k.Batt(0.3, 1.8, 5.2, 23.5);
        k.Line(-0.5, -6, -0.5, 24, 1.4);                    // sheathing
        k.Line(-1.4, -6, -1.4, 24, 0.8);                    // cladding
        k.Line(6, 1.5, 6, 24, 0.8);                         // gypsum board
        k.Line(2.75, 1.5, 2.75, -11, 1.4); k.Line(2.75, -11, 4.5, -11, 1.4); // anchor bolt
        k.Grade(-24, -1.4, -8);
        k.BreakH(-1.4, 6, 24);
        k.Note(-1.4, 18, "Exterior finish over WRB on 7/16\" OSB sheathing");
        k.Note(3, 12, "2x6 studs @ 16\" O.C. with R-21 batt insulation");
        k.Note(6, 8, "5/8\" gypsum board");
        k.Note(2.75, 0.75, "PT 2x6 sill plate, 1/2\" dia. anchor bolts @ 6'-0\" O.C., 7\" min. embedment, 12\" max. from ends");
        k.Note(30, -2, "4\" concrete slab on 10 mil vapor retarder on 4\" compacted gravel");
        k.Note(8, -10, "16\" x 14\" continuous concrete footing, 12\" min. into undisturbed soil");
        k.Note(12, -15, "(2) #4 bars continuous, 3\" clear");
        k.Note(-16, -8, "Finish grade, slope away 6\" in the first 10'-0\"");
        return k.Done("Continuous Footing at Slab Edge", Foundations, Scale);
    }

    public static Detail PadFooting()
    {
        var k = new Sk();
        k.Concrete(-12, -12, 12, 0);
        k.Concrete(-24, 0, 24, 4);
        for (double x = -9; x <= 9; x += 6) k.Rebar(x, -9);
        k.Poly(1.4, -3.5, 4, -3.5, 5.5, 3.5, 5.5, 3.5, 4);  // post base
        k.Beyond(-2.75, 5.5, 2.75, 30);                     // 6x6 post
        k.Line(-2.75, 5.5, 2.75, 30, 0.5); k.Line(2.75, 5.5, -2.75, 30, 0.5);
        k.BreakH(-4, 4, 30);
        k.Grade(-34, -24, 2); k.Grade(24, 34, 2);
        k.Note(0, 18, "6x6 post (or as noted on plan)");
        k.Note(3, 4.8, "Post base, galvanized, set in slab, 1\" standoff");
        k.Note(20, 2, "4\" concrete slab on grade");
        k.Note(6, -6, "24\" x 24\" x 12\" concrete pad footing");
        k.Note(9, -9, "(3) #4 bars each way, 3\" clear");
        return k.Done("Isolated Pad Footing at Post", Foundations, Scale);
    }

    // ------------------------------------------------------------------ floor framing
    public static Detail FloorAtBearingWall()
    {
        var k = new Sk();
        // the wall below: studs and a double top plate
        k.Beyond(0, -36, 5.5, -15.25);
        k.Batt(0.3, -35.5, 5.2, -15.5);
        k.Cut(0, -15.25, 5.5, -13.75); k.Cut(0, -13.75, 5.5, -12.25);
        // rim joist, joist beyond, subfloor
        k.Cut(0, -12.25, 1.5, -1);
        k.Beyond(1.5, -12.25, 40, -1);
        k.Batt(1.8, -11.8, 5.5, -1.4);
        k.Heavy(0, -1, 40, -1); k.Heavy(0, 0, 40, 0); k.Line(0, -1, 0, 0, 1.4); k.Line(40, -1, 40, 0, 0.8);
        // the wall above
        k.Cut(0, 0, 5.5, 1.5);
        k.Beyond(0, 1.5, 5.5, 18);
        k.Batt(0.3, 1.8, 5.2, 17.5);
        k.Line(-0.5, -36, -0.5, 18, 1.4); k.Line(-1.4, -36, -1.4, 18, 0.8);
        k.Line(6, -36, 6, -15.25, 0.8); k.Line(6, 1.5, 6, 18, 0.8);
        k.BreakH(-1.4, 6, 18); k.BreakH(-1.4, 6, -36); k.BreakV(40, -12.25, 0);
        k.Note(-1.4, 10, "Exterior finish and sheathing continuous past the floor; nail sheathing to rim");
        k.Note(3, 0.75, "2x6 bottom plate, 16d nails @ 16\" O.C. into rim");
        k.Note(30, -0.5, "3/4\" T&G plywood subfloor, glued and nailed");
        k.Note(0.75, -8, "2x12 rim joist, toe-nailed to plate @ 6\" O.C.");
        k.Note(25, -6, "2x12 floor joists @ 16\" O.C. (see framing plan)");
        k.Note(3.5, -6, "R-21 batt at rim");
        k.Note(3, -13.75, "Double 2x6 top plate, laps 48\" min.");
        k.Note(6, -26, "5/8\" gypsum board");
        return k.Done("Floor Framing at Exterior Bearing Wall", FloorFraming, Scale);
    }

    // ------------------------------------------------------------------ connections
    public static Detail JoistHanger()
    {
        var k = new Sk();
        // glulam beam cut, its laminations
        k.Heavy(0, 0, 5.5, 0); k.Heavy(5.5, 0, 5.5, 11.25); k.Heavy(5.5, 11.25, 0, 11.25); k.Heavy(0, 11.25, 0, 0);
        for (double y = 1.5; y < 11.25; y += 1.5) k.Line(0, y, 5.5, y, 0.5);
        // joist beyond, framing in from the right, top flush
        k.Beyond(5.5, 0, 36, 11.25);
        // hanger: seat and sides
        k.Poly(1.4, 5.5, 9.5, 5.5, -0.15, 8.5, -0.15, 8.5, 9.5);
        for (double y = 1.5; y < 9; y += 2.5) { k.Line(4.6, y, 6.4, y, 1.2); k.Line(7.5, y + 1, 9.5, y + 1, 1.2); }
        k.Heavy(0, 11.25, 36, 11.25); k.Heavy(0, 12, 36, 12); k.Line(36, 11.25, 36, 12);
        k.BreakV(36, 0, 11.25);
        k.Note(2.75, 5, "5-1/2\" x 11-1/4\" GL beam (see framing plan)");
        k.Note(20, 6, "2x12 joist @ 16\" O.C., top flush with beam");
        k.Note(8.5, 4, "Face-mount joist hanger sized for 2x12, all holes filled with the maker's nails");
        k.Note(20, 11.6, "3/4\" plywood subfloor");
        return k.Done("Joist to Beam - Face-Mount Hanger", Connections, Scale);
    }

    public static Detail BeamOnPost()
    {
        var k = new Sk();
        // beam running across, seen
        k.Beyond(-24, 0, 24, 11.25);
        for (double y = 1.5; y < 11.25; y += 1.5) k.Line(-24, y, 24, y, 0.5);
        // 6x6 post below, cap plates both sides
        k.Beyond(-2.75, -30, 2.75, 0);
        k.Poly(1.4, -3, -8, -3, 0, -3, 7, 3, 7, 3, 0, 3, -8);
        k.Heavy(-3, 0, 3, 0);
        foreach (double y in new[] { 3.5, -4.0 }) { k.Line(-1.2, y, 1.2, y, 1.2); k.Line(0, y - 1.2, 0, y + 1.2, 1.2); }
        k.BreakV(-24, 0, 11.25); k.BreakV(24, 0, 11.25); k.BreakH(-4, 4, -30);
        k.Note(-12, 6, "5-1/2\" x 11-1/4\" GL beam, continuous over post");
        k.Note(3, 5, "Post cap, galvanized, (2) 5/8\" bolts into beam");
        k.Note(1, -4, "(2) 5/8\" bolts into post");
        k.Note(0, -20, "6x6 post");
        return k.Done("Beam to Post - Post Cap", Connections, Scale);
    }

    // ------------------------------------------------------------------ roof
    public static Detail Eave()
    {
        var k = new Sk();
        double pitch = 6.0 / 12, depth = 9.25, cos = 1 / Math.Sqrt(1 + pitch * pitch);
        double vd = depth / cos;   // the rafter's vertical depth
        // the wall and double top plate
        k.Beyond(0, -30, 5.5, -3);
        k.Batt(0.3, -29.5, 5.2, -3.3);
        k.Cut(0, -3, 5.5, -1.5); k.Cut(0, -1.5, 5.5, 0);
        k.Line(-0.5, -30, -0.5, 0, 1.4); k.Line(-1.4, -30, -1.4, -6, 0.8); k.Line(6, -30, 6, -3, 0.8);
        // ceiling joist on the plate, beyond
        k.Beyond(0.5, 0, 40, 5.5);
        // the rafter: bearing on the outer edge of the plate with a birdsmouth, out to the tail
        double y0 = 0, xIn = 40, xTail = -18;
        double Bot(double x) => y0 + (x - 0) * pitch;           // underside line passes the plate's outer corner
        k.Poly(1.4, xTail, Bot(xTail), 0, Bot(0));
        k.Line(0, 0, 5.5 * 0.4, 0, 1.4);
        k.Poly(1.4, 5.5 * 0.4, 0, 5.5 * 0.4, Bot(5.5 * 0.4), xIn, Bot(xIn));
        k.Poly(1.4, xTail, Bot(xTail) + vd, xIn, Bot(xIn) + vd);
        k.Line(xTail, Bot(xTail), xTail, Bot(xTail) + vd, 1.4);
        // sheathing and roofing
        double s1 = vd + 0.7, s2 = vd + 1.1;
        k.Line(xTail - 1.5, Bot(xTail - 1.5) + s1, xIn, Bot(xIn) + s1, 0.8);
        k.Line(xTail - 2, Bot(xTail - 2) + s2, xIn, Bot(xIn) + s2, 1.4);
        // fascia and soffit
        k.Cut(xTail - 1.5, Bot(xTail) - 1, xTail, Bot(xTail) + vd + 0.6);
        k.Heavy(xTail, Bot(xTail) - 0.6, -1.4, Bot(xTail) - 0.6);
        k.Line(-1.4, Bot(xTail) - 0.6, -1.4, -6, 0.8);
        // blocking between rafters over the plate, vented
        k.Rect(0, 5.5, 5.5, Bot(5.5) + vd - 0.2);
        k.Line(1.5, 7.5, 4, 7.5, 0.5); k.Line(1.5, 8.5, 4, 8.5, 0.5);
        // insulation over the ceiling, held back from the eave with a baffle
        k.Batt(8, 5.5, 40, 5.5 + 10);
        k.Line(5.5, Bot(5.5) + 1.5, 30, Bot(30) + 1.5, 0.8, dashed: true);
        k.Line(6, 0, 40, 0, 0.8);
        k.BreakV(40, -1, Bot(40) + s2); k.BreakH(-1.4, 6, -30);
        k.Note(20, Bot(20) + s2, "Roofing on underlayment on 5/8\" plywood sheathing");
        k.Note(30, Bot(30) + vd * 0.5, "2x10 rafters @ 24\" O.C., 6:12 pitch, birdsmouth on plate");
        k.Note(xTail - 0.75, Bot(xTail) + 2, "2x fascia, primed and painted");
        k.Note(-8, Bot(xTail) - 0.6, "Vented soffit");
        k.Note(2.75, 8, "Vented blocking between rafters");
        k.Note(20, Bot(20) + 1.5, "Ventilation baffle, 1\" min. airspace");
        k.Note(28, 10, "R-38 insulation");
        k.Note(25, 2.75, "2x6 ceiling joists @ 16\" O.C.");
        k.Note(3, -1.5, "Double 2x6 top plate; hurricane tie each rafter to plate");
        k.Note(6, -15, "5/8\" gypsum board");
        return k.Done("Eave at Exterior Wall", RoofEave, Scale);
    }

    // ------------------------------------------------------------------ ceilings
    public static Detail CeilingAtBearingWall()
    {
        var k = new Sk();
        k.Beyond(0, -24, 3.5, -3);
        k.Cut(0, -3, 3.5, -1.5); k.Cut(0, -1.5, 3.5, 0);
        k.Beyond(-30, 0, 2.5, 5.5);    // joist from the left, lapping
        k.Beyond(1, 0, 33.5, 5.5);     // joist from the right
        k.Line(-0.6, -24, -0.6, -0.6, 0.8); k.Line(4.1, -24, 4.1, -0.6, 0.8);
        k.Heavy(-30, -0.6, -0.6, -0.6); k.Heavy(4.1, -0.6, 33.5, -0.6);
        k.Batt(-28, 5.5, 31, 15.5);
        foreach (double x in new[] { 1.2, 2.2 }) { k.Line(x, 1, x, 4.5, 1.2); }
        k.BreakV(-30, -0.6, 5.5); k.BreakV(33.5, -0.6, 5.5); k.BreakH(-0.6, 4.1, -24);
        k.Note(-14, 2.75, "2x6 ceiling joists @ 16\" O.C., lapped 12\" min. over the wall");
        k.Note(1.7, 3, "(3) 16d nails at the lap");
        k.Note(20, 10, "R-38 insulation");
        k.Note(1.75, -1.5, "Double 2x4 top plate");
        k.Note(-15, -0.6, "5/8\" gypsum board ceiling, screws @ 12\" O.C.");
        k.Note(2, -14, "2x4 bearing wall, studs @ 16\" O.C.");
        return k.Done("Ceiling Joists at Interior Bearing Wall", Ceilings, Scale);
    }

    // ------------------------------------------------------------------ openings
    public static Detail WindowHead()
    {
        var k = new Sk();
        k.Cut(0, 0, 5.5, 9.25); k.Cut(0, 9.25, 5.5, 10.75);   // header and plate below
        k.Line(1.5, 0, 1.5, 9.25, 0.5); k.Line(3, 0, 3, 9.25, 0.5);
        k.Cut(0, 10.75, 5.5, 12.25); k.Cut(0, 12.25, 5.5, 13.75);
        k.Line(-0.5, -12, -0.5, 18, 1.4); k.Line(-1.4, 0.6, -1.4, 18, 0.8);
        k.Line(6, -0.6, 6, 18, 0.8);
        // window frame below the header, glass
        k.Poly(1.4, -1, -0.4, 4, -0.4, 4, -12, 2.5, -12, 2.5, -1.8, -1, -1.8, -1, -0.4);
        k.Line(1.2, -1.8, 1.2, -12, 0.8); k.Line(1.6, -1.8, 1.6, -12, 0.8);
        // head flashing and trim
        k.Poly(1.4, -0.4, 6, -0.4, 0.2, -2.2, -0.4, -2.2, -0.9);
        k.Cut(4, -1.1, 6, 0); k.Line(6, -1.1, 6.6, -1.1, 0.8);
        k.BreakH(-1.4, 6.6, 18); k.BreakH(-1.4, 4, -12);
        k.Note(2.75, 4.5, "(2) 2x10 header with 1/2\" spacer, or as noted");
        k.Note(-0.4, 3, "Head flashing over the window flange, lapped under the WRB");
        k.Note(-1.4, 12, "Exterior finish; 1/4\" gap above the flashing");
        k.Note(1.4, -7, "Window unit (see window schedule)");
        k.Note(-1, -1, "Window nailing flange, sealant behind");
        k.Note(5, -0.5, "Interior trim, painted");
        k.Note(6, 12, "5/8\" gypsum board");
        return k.Done("Window Head", Openings, Scale);
    }

    public static Detail WindowSill()
    {
        var k = new Sk();
        k.Cut(0, -1.5, 5.5, 0); k.Cut(0, -3, 5.5, -1.5);          // double sill plate
        k.Beyond(0, -18, 5.5, -3);
        k.Line(-0.5, -18, -0.5, -1.5, 1.4); k.Line(-1.4, -18, -1.4, -2, 0.8);
        k.Line(6, -18, 6, -0.5, 0.8);
        // sill pan sloping out, frame, glass
        k.Poly(1.4, 5.5, 0.6, 5.5, 0.1, -0.5, -0.4, -0.5, -2.6);
        k.Poly(1.4, -1, 0.8, 4, 0.8, 4, 12, 2.5, 12, 2.5, 2.2, -1, 2.2, -1, 0.8);
        k.Line(1.2, 2.2, 1.2, 12, 0.8); k.Line(1.6, 2.2, 1.6, 12, 0.8);
        k.Cut(4, -0.4, 7.5, 0.6);                                  // stool
        k.Line(6, -0.4, 6, -3.5, 0.8); k.Line(6, -3.5, 7, -3.5, 0.8);
        k.BreakH(-1.4, 6, -18); k.BreakH(-1, 4, 12);
        k.Note(2, 6, "Window unit (see window schedule)");
        k.Note(2, 0.35, "Sill pan flashing, sloped out, back dam and end dams, turned down over the WRB");
        k.Note(-1, 1.5, "Sealant at the sill: leave gaps for drainage");
        k.Note(6, 0.1, "Window stool");
        k.Note(3, -2.25, "Double 2x6 sill");
        k.Note(-1.4, -12, "Exterior finish over WRB");
        return k.Done("Window Sill", Openings, Scale);
    }

    public static Detail WindowJamb()
    {
        var k = new Sk();
        // a plan: wall left of the window, studs cut
        k.Cut(-1.5, 0, 0, 5.5); k.Cut(-3, 0, -1.5, 5.5); k.Cut(-11, 0, -9.5, 5.5);
        k.Batt(-9.5, 0.3, -3, 5.2);
        k.Line(-14, -0.5, 0.6, -0.5, 1.4); k.Line(-14, -1.4, -0.4, -1.4, 0.8);
        k.Line(-14, 6, 0, 6, 0.8);
        // window frame and glass running right
        k.Poly(1.4, -0.4, -1, -0.4, 4, 14, 4, 14, 2.5, 1.2, 2.5, 1.2, -1, -0.4, -1);
        k.Line(1.2, 1.2, 14, 1.2, 0.8); k.Line(1.2, 1.6, 14, 1.6, 0.8);
        k.Cut(0, 4, 1, 6.6);
        k.BreakV(-14, -1.4, 6); k.BreakV(14, -1, 4);
        k.Note(-0.75, 3, "King stud and jack stud (trimmer)");
        k.Note(-6, 2.75, "Insulation, fill the cavity; low-expansion foam at the rough opening");
        k.Note(-0.4, -1, "Flashing tape over the flange, shingle-lapped");
        k.Note(7, 2, "Window unit");
        k.Note(0.5, 5.5, "Interior jamb trim");
        k.Note(-8, -1.4, "Exterior finish over WRB on sheathing");
        return k.Done("Window Jamb (Plan)", Openings, Scale);
    }

    public static Detail DoorThreshold()
    {
        var k = new Sk();
        k.Concrete(-20, -4, 30, 0);
        k.Concrete(-30, -10, -20, -5);                            // stoop below
        k.Heavy(-20, -5, -20, -4);
        // threshold, door bottom, sweep
        k.Poly(1.4, -1.5, 0, 0.5, 0.75, 4.5, 0.75, 6, 0);
        k.Cut(1.25, 1.2, 3, 24);
        k.Line(1.25, 1.2, 3, 1.2, 1.4);
        k.Line(5.5, 0, 5.5, 24, 0.8); k.Cut(5.5, 0, 6.5, 3.5);  // jamb beyond, base trim
        k.Grade(-40, -30, -12);
        k.BreakH(1.25, 5.5, 24); k.BreakV(30, -4, 0); k.BreakV(-40, -14, -10);
        k.Note(2, 18, "Exterior door (see door schedule)");
        k.Note(2.5, 0.75, "Aluminum threshold set in sealant, 1/2\" max. height");
        k.Note(1.5, 1.2, "Door sweep");
        k.Note(-10, -2, "Exterior landing, 1-1/2\" max. below the threshold; slope 1/4\" per foot away");
        k.Note(20, -2, "Interior slab and finish floor");
        k.Note(6, 2, "Base trim");
        return k.Done("Exterior Door Threshold", Openings, Scale);
    }

    // ------------------------------------------------------------------ stairs
    public static Detail StairAtFloor()
    {
        var k = new Sk();
        double riser = 7.5, tread = 10;
        // header joist and floor at the top
        k.Cut(0, -11.25, 3, 0);                                  // (2) 2x12 header
        k.Line(1.5, -11.25, 1.5, 0, 0.5);
        k.Heavy(0, 0, 30, 0); k.Heavy(0, 0.75, 30, 0.75);
        k.Beyond(3, -11.25, 30, 0);
        // stringer below, coming up to the header, treads and risers
        double x = 0, y = 0;
        var pts = new List<double> { x, y + 0.75 };
        for (int i = 0; i < 4; i++) { y -= riser; pts.AddRange(new[] { x, y }); x -= tread; pts.AddRange(new[] { x, y }); }
        k.Poly(1.4, pts.ToArray());
        k.Line(-4 * tread, -4 * riser - 11.25, 0, -11.25, 1.4);
        k.Poly(0.8, -1, -11.25 - 1.2, -1, -11.25, 3, -11.25);   // hanger
        for (int i = 1; i <= 4; i++) k.Line(-i * tread - 1.1, -i * riser + 0.75, -(i - 1) * tread, -i * riser + 0.75, 1.4); // treads with nosing
        k.BreakV(30, -11.25, 0.75);
        k.BreakH(-4 * tread - 2, -4 * tread + 6, -4 * riser - 6);
        k.Note(1.5, -6, "(2) 2x12 header at the stair opening");
        k.Note(-2 * tread, -2 * riser + 0.75, "1\" treads, 1\" nosing; 7-3/4\" max. riser, 10\" min. tread");
        k.Note(-30, -4 * riser - 11.25 + 9, "2x12 stringers @ 16\" O.C. max., 3-1/2\" min. throat");
        k.Note(0, -12.5, "Stair stringer hanger or ledger to the header");
        k.Note(20, 0.4, "Floor framing and subfloor (see detail at floor)");
        return k.Done("Stair Stringer at Floor Framing", Stairs, Scale);
    }

    // ------------------------------------------------------------------ stormwater and LID
    public static Detail GutterAtEave()
    {
        var k = new Sk();
        // rafter tail and fascia, roofing over, the gutter on the fascia
        k.Poly(1.4, 0, 0, 30, 15); k.Poly(1.4, 0, 9.25 * 1.12, 30, 15 + 9.25 * 1.12);
        k.Cut(-1.5, -1, 0, 11.4);
        k.Line(-1.5, 12.2, 30, 12.2 + 31.5 * 0.5, 1.4);
        k.Poly(1.4, -1.6, 10.5, -1.6, 5.5, -5.4, 5.5, -6.1, 7.0, -5.8, 8.0, -6.6, 9.3, -6.6, 10.5);
        k.Poly(0.8, -1.6, 10.2, -3, 11.6, -5.5, 10.5);                  // hidden hanger
        k.Line(-2.2, 12.6, -3.4, 11, 0.8);                               // drip edge
        k.BreakV(30, 15, 15 + 9.25 * 1.12);
        k.Note(-4, 6, "5\" K-style aluminum gutter, slope 1/16\" per foot to outlets");
        k.Note(-3, 11, "Hidden hanger @ 24\" O.C., screwed through fascia into rafter tail");
        k.Note(-2.8, 11.8, "Drip edge lapped into gutter");
        k.Note(-0.75, 3, "2x fascia");
        k.Note(12, 6.5, "Rafter tail");
        k.Note(15, 12.2 + 16.5 * 0.5, "Roofing on underlayment on sheathing");
        return k.Done("Gutter at Eave", Stormwater, Scale);
    }

    public static Detail DownspoutSplashBlock()
    {
        var k = new Sk();
        k.Line(0, -6, 0, 40, 1.4); k.Line(-0.5, -6, -0.5, 40, 0.8);      // wall face
        k.Rect(0.5, 8, 3.5, 40);                                         // downspout
        k.Poly(0.8, 0.5, 8, 0.5, 5, 6, 2.5, 12, 2.5); k.Poly(0.8, 3.5, 8, 3.5, 6.5, 6.5, 5.5, 12, 5.5);
        k.Concrete(8, -2, 32, 0);
        k.Line(8, 0, 32, -1.5, 0.8);
        k.Grade(-20, 0, -2); k.Grade(32, 50, -2.5);
        k.BreakH(-0.5, 3.5, 40);
        k.Note(2, 30, "2x3 downspout, straps @ 6'-0\" O.C. max.");
        k.Note(6, 4.5, "Elbow out to the splash block");
        k.Note(20, -1, "Precast concrete splash block, slope away from the building");
        k.Note(42, -2.5, "Finish grade sloped 5% min. away for 10'-0\"");
        return k.Done("Downspout at Splash Block", Stormwater, Scale);
    }

    public static Detail RainBarrel()
    {
        var k = new Sk();
        double r = 12, h = 36, st = 16;
        k.Concrete(-13, 0, -5, st); k.Concrete(5, 0, 13, st);
        k.Heavy(-r, st, r, st); k.Heavy(r, st, r, st + h); k.Heavy(-r, st + h, r, st + h); k.Heavy(-r, st, -r, st + h);
        k.Line(-r + 1, st + h - 1, r - 1, st + h - 1, 0.5);
        k.Poly(1.4, -4, st + h, -4, st + h + 2, 4, st + h + 2, 4, st + h);  // screened inlet
        k.Rect(-1.5, st + h + 2, 1.5, st + h + 30);                         // downspout into it
        k.Poly(1.4, r, st + 4, r + 4, st + 4, r + 4, st + 2.5);             // spigot
        k.Poly(1.4, r, st + h - 4, r + 8, st + h - 4, r + 8, -2);           // overflow hose
        k.Grade(-30, 40, 0);
        k.Line(-r, st + h * 0.6, r, st + h * 0.6, 0.5, dashed: true);
        k.BreakH(-1.5, 1.5, st + h + 30);
        k.Note(0, st + h + 15, "Downspout cut to a diverter or into the screened inlet");
        k.Note(3, st + h + 1, "Screened lid: mosquito-proof, child-resistant");
        k.Note(-6, st + h * 0.4, "Rain barrel, 50-80 gal (see LID schedule for size and product)");
        k.Note(r + 2, st + 4, "Hose spigot near the bottom");
        k.Note(r + 8, st + h * 0.4, "Overflow hose to a rain garden or splash block, away from the foundation");
        k.Note(9, st * 0.6, "Level stand, 16\" high: CMU or a rated stand on a compacted base");
        return k.Done("Rain Barrel at Downspout", Stormwater, 1.0);
    }

    public static Detail Cistern()
    {
        var k = new Sk();
        double r = 32, h = 60;
        k.Rect(-r - 6, -6, r + 6, 0);
        k.Heavy(-r, 0, r, 0); k.Heavy(r, 0, r, h); k.Heavy(-r, h, r, h); k.Heavy(-r, 0, -r, h);
        k.Poly(0.8, -r, h, -r * 0.4, h + 6, r * 0.4, h + 6, r, h);
        k.Poly(1.4, -6, h + 6, -6, h + 9, 6, h + 9, 6, h + 6);
        k.Rect(-1.5, h + 9, 1.5, h + 40);
        k.Poly(1.4, r, 6, r + 10, 6); k.Poly(1.4, r, h - 6, r + 14, h - 6, r + 14, -3);
        k.Grade(-60, -r - 6, 0); k.Grade(r + 6, 70, 0);
        k.BreakH(-1.5, 1.5, h + 40);
        k.Note(0, h + 25, "Downspout with first-flush diverter");
        k.Note(0, h + 7.5, "Screened inlet and access lid");
        k.Note(-r / 2, h * 0.5, "Above-ground cistern, polyethylene, 165-1,500 gal (see LID schedule)");
        k.Note(r + 6, 6, "Outlet valve and hose bib");
        k.Note(r + 14, h * 0.4, "Overflow to a rain garden or approved discharge");
        k.Note(-r, -3, "6\" compacted gravel pad, level, 6\" wider than the tank all round");
        return k.Done("Cistern on Gravel Pad", Stormwater, 1.5);
    }

    public static Detail RainGarden()
    {
        var k = new Sk();
        // berms, the basin, soil and rock layers
        k.Poly(1.4, -60, 0, -40, 4, -30, -6, 30, -6, 40, 4, 60, 0);
        k.Line(-30, -6, 30, -6, 0.5);
        k.Line(-28, -1, 28, -1, 0.8, dashed: true);
        k.Rect(-30, -24, 30, -6);
        k.Rect(-30, -36, 30, -24);
        for (double x = -26; x < 28; x += 5) { k.Line(x, -30, x + 1, -29, 0.5); k.Line(x + 2, -33, x + 3, -32, 0.5); }
        k.Batt(-30, -24, -10, -6);
        k.Grade(-80, -60, 0); k.Grade(60, 80, 0);
        k.Note(-45, 2, "Berm, compacted, 4\" above the overflow");
        k.Note(20, -1, "Ponding depth 6\" max., drains in 24-48 hours");
        k.Note(0, -6, "3\" shredded hardwood mulch; native plants tolerant of wet and dry");
        k.Note(10, -15, "18\" bioretention soil mix (sand, compost, topsoil)");
        k.Note(-10, -30, "12\" washed drain rock; perforated underdrain where soils drain slowly");
        k.Note(55, 1, "Overflow at a stable armored outlet");
        return k.Done("Rain Garden Section", Stormwater, 2.0);
    }
}
