using System.Text.Json.Serialization;
using Architecture4D.Core.Geometry;
using Architecture4D.Core.Model;

namespace Architecture4D.Core.Model
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum CabinetKind { Base, Wall, Tall, Vanity, Island }

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum DoorStyle { Slab, Shaker }

    /// <summary>
    /// A built-to-order cabinet (ID-03 casework). Every panel is generated from the rules below, so a
    /// change to any size re-cuts the box, the fronts and the cut list together.
    /// Local frame: origin at the front-left corner on the floor (or at the mounting height for
    /// wall cabinets), X along the front, Y toward the back, Z up.
    /// </summary>
    public sealed class Cabinet : Element
    {
        public CabinetKind Kind { get; set; } = CabinetKind.Base;
        public Vec2 Location { get; set; }
        public double Rotation { get; set; }
        /// <summary>Bottom of the box above the level; wall cabinets default to 54".</summary>
        public double Elevation { get; set; }

        public double Width { get; set; } = 3;
        public double Height { get; set; } = 34.5 / 12;
        public double Depth { get; set; } = 24.0 / 12;
        public double ToeKickHeight { get; set; } = 4.5 / 12;
        public double ToeKickDepth { get; set; } = 3.0 / 12;
        public double PanelThickness { get; set; } = 0.75 / 12;
        public double BackThickness { get; set; } = 0.25 / 12;
        public double FrontThickness { get; set; } = 0.75 / 12;
        public double Reveal { get; set; } = 0.125 / 12;

        public int Doors { get; set; } = 2;
        public int Drawers { get; set; } = 1;
        /// <summary>Height of each drawer front; the doors take whatever is left.</summary>
        public double DrawerHeight { get; set; } = 6.0 / 12;
        public int Shelves { get; set; } = 1;
        public DoorStyle DoorStyle { get; set; } = DoorStyle.Shaker;
        public bool Pulls { get; set; } = true;

        public bool Countertop { get; set; } = true;
        public double CountertopThickness { get; set; } = 1.25 / 12;
        public double CountertopOverhang { get; set; } = 1.0 / 12;

        public string CarcassMaterial { get; set; } = "Plywood - Birch";
        public string FrontMaterial { get; set; } = "MDF - Painted Navy";
        public string CountertopMaterial { get; set; } = "Quartz - White";
        public string HardwareMaterial { get; set; } = "Brass";

        public override Category Category => Category.Casework;

        /// <summary>Standard proportions for each kind; sizes stay editable afterwards.</summary>
        public static Cabinet Standard(CabinetKind kind, double width)
        {
            var c = new Cabinet { Kind = kind, Width = width };
            switch (kind)
            {
                case CabinetKind.Wall:
                    c.Height = 30.0 / 12; c.Depth = 12.0 / 12; c.Elevation = 54.0 / 12; c.Drawers = 0; c.Countertop = false;
                    c.ToeKickHeight = 0; c.Shelves = 2; break;
                case CabinetKind.Tall:
                    c.Height = 84.0 / 12; c.Depth = 24.0 / 12; c.Drawers = 0; c.Countertop = false; c.Shelves = 4; break;
                case CabinetKind.Vanity:
                    c.Height = 31.5 / 12; c.Depth = 21.0 / 12; c.Drawers = 1; break;
                case CabinetKind.Island:
                    c.Depth = 36.0 / 12; c.CountertopOverhang = 12.0 / 12; break;
            }
            c.Doors = width <= 1.5 + 1e-6 ? 1 : 2;
            return c;
        }

        public override ElementGeometry Generate(RegenContext ctx)
        {
            var g = new ElementGeometry();
            double W = Width, H = Height, D = Depth, t = PanelThickness;
            if (W < 2 * t + 1.0 / 12 || H < 2 * t + ToeKickHeight || D < 2 * t)
            {
                g.Warnings.Add("cabinet is too small for its panels");
                return g;
            }
            var m = Mat4.Translation(Location.At(ctx.Elevation(LevelId) + Elevation)) * Mat4.RotationZ(Rotation * Math.PI / 180);
            var carcass = g.For(CarcassMaterial);
            var fronts = g.For(FrontMaterial);

            void Panel(MeshBuilder b, string name, string mat, double x, double y, double z, double sx, double sy, double sz, bool cut = true)
            {
                if (sx <= 1e-6 || sy <= 1e-6 || sz <= 1e-6) return;
                b.AddBox(new Vec3(x, y, z), new Vec3(x + sx, y + sy, z + sz), m);
                if (cut)
                {
                    var d = new[] { sx, sy, sz }.OrderByDescending(v => v).ToArray();
                    g.CutList.Add(new CutPart(name, mat, d[0], d[1], d[2]));
                }
            }

            double kick = Kind is CabinetKind.Wall ? 0 : ToeKickHeight;
            double boxH = H - kick;
            double zb = kick; // bottom of the box
            // sides run full height (to the floor for base units, with the kick notched out by the board below)
            Panel(carcass, "Side", CarcassMaterial, 0, 0, 0, t, D, H);
            Panel(carcass, "Side", CarcassMaterial, W - t, 0, 0, t, D, H);
            Panel(carcass, "Bottom", CarcassMaterial, t, 0, zb, W - 2 * t, D - BackThickness, t);
            if (Kind is CabinetKind.Wall or CabinetKind.Tall)
                Panel(carcass, "Top", CarcassMaterial, t, 0, H - t, W - 2 * t, D - BackThickness, t);
            else
            {
                double s = 4.0 / 12; // front and back stretchers under the countertop
                Panel(carcass, "Stretcher", CarcassMaterial, t, 0, H - t, W - 2 * t, s, t);
                Panel(carcass, "Stretcher", CarcassMaterial, t, D - BackThickness - s, H - t, W - 2 * t, s, t);
            }
            Panel(carcass, "Back", CarcassMaterial, t, D - BackThickness, zb, W - 2 * t, BackThickness, boxH);
            if (kick > 0)
                Panel(carcass, "Toe Kick", CarcassMaterial, t, ToeKickDepth, 0, W - 2 * t, t, kick);

            // fronts: drawers stacked from the top, doors below
            double r = Reveal;
            int drawers = Math.Max(0, Drawers), doors = Math.Clamp(Doors, 0, 4);
            double frontTop = H - r, frontBottom = zb + r;
            double y0 = -FrontThickness;
            double drawerZone = drawers * DrawerHeight;
            if (drawerZone > (frontTop - frontBottom) + 1e-6)
            {
                g.Warnings.Add("drawers do not fit; the front is all drawers");
                drawerZone = frontTop - frontBottom;
            }
            double dh = drawers > 0 ? drawerZone / drawers : 0;
            for (int i = 0; i < drawers; i++)
            {
                double z1 = frontTop - i * dh, z0 = z1 - dh + r;
                AddFront("Drawer Front", r, y0, z0, W - 2 * r, z1 - z0, horizontalPull: true);
                // drawer box
                double bx = t + 0.5 / 12, bw = W - 2 * bx, bd = D - BackThickness - 2.0 / 12, bh = Math.Max(dh - 1.5 / 12, 2.0 / 12);
                Panel(carcass, "Drawer Side", CarcassMaterial, bx, 0.25 / 12, z0 + 0.5 / 12, 0.5 / 12, bd, bh);
                Panel(carcass, "Drawer Side", CarcassMaterial, bx + bw - 0.5 / 12, 0.25 / 12, z0 + 0.5 / 12, 0.5 / 12, bd, bh);
                Panel(carcass, "Drawer Bottom", CarcassMaterial, bx + 0.5 / 12, 0.25 / 12, z0 + 0.5 / 12, bw - 1.0 / 12, bd, 0.25 / 12);
            }
            double doorTop = frontTop - drawerZone - (drawers > 0 ? 0 : 0);
            if (doors > 0 && doorTop - frontBottom > 2.0 / 12)
            {
                double dw = (W - r * (doors + 1)) / doors;
                for (int i = 0; i < doors; i++)
                {
                    double x = r + i * (dw + r);
                    bool hingeLeft = doors == 1 || i % 2 == 0;
                    AddFront("Door", x, y0, frontBottom, dw, doorTop - frontBottom - (drawers > 0 ? r : 0),
                             horizontalPull: false, pullAtRight: hingeLeft);
                }
                double inside = boxH - 2 * t;
                for (int s = 1; s <= Shelves; s++)
                {
                    double zs = zb + t + inside * s / (Shelves + 1) - t / 2;
                    if (zs + t < doorTop)
                        Panel(carcass, "Shelf", CarcassMaterial, t + 1.0 / 96, 0.5 / 12, zs, W - 2 * t - 1.0 / 48, D - BackThickness - 1.0 / 12, t);
                }
            }

            if (Countertop && Kind is not (CabinetKind.Wall or CabinetKind.Tall))
            {
                double o = CountertopOverhang;
                Panel(g.For(CountertopMaterial), "Countertop", CountertopMaterial, 0, -o - FrontThickness, H, W, D + o + FrontThickness, CountertopThickness);
            }

            Vec2 P(double x, double y) => m.TransformPoint(new Vec3(x, y, 0)).XY;
            var style = Kind == CabinetKind.Wall ? PlanStyle.Hidden : PlanStyle.Projection;
            g.Plan.Add(new PlanCurve(new[] { P(0, -FrontThickness), P(W, -FrontThickness), P(W, D), P(0, D) }, true, style));
            g.Quantities["Count"] = 1;
            g.Quantities["Width"] = W;
            g.Quantities["Front Area"] = W * (H - kick);
            return g;

            void AddFront(string name, double x, double y, double z, double sx, double sz, bool horizontalPull, bool pullAtRight = true)
            {
                if (sx <= 1e-6 || sz <= 1e-6) return;
                if (DoorStyle == DoorStyle.Shaker && sx > 6.0 / 12 && sz > 6.0 / 12)
                {
                    // five-piece: rails and stiles proud of a recessed centre panel
                    double rail = Math.Min(2.5 / 12, Math.Min(sx, sz) / 4), inset = 0.25 / 12;
                    Panel(fronts, name + " Stile", FrontMaterial, x, y, z, rail, FrontThickness, sz);
                    Panel(fronts, name + " Stile", FrontMaterial, x + sx - rail, y, z, rail, FrontThickness, sz);
                    Panel(fronts, name + " Rail", FrontMaterial, x + rail, y, z, sx - 2 * rail, FrontThickness, rail);
                    Panel(fronts, name + " Rail", FrontMaterial, x + rail, y, z + sz - rail, sx - 2 * rail, FrontThickness, rail);
                    Panel(fronts, name + " Panel", FrontMaterial, x + rail, y + inset, z + rail, sx - 2 * rail, FrontThickness - inset, sz - 2 * rail);
                }
                else Panel(fronts, name, FrontMaterial, x, y, z, sx, FrontThickness, sz);

                if (!Pulls) return;
                var hw = g.For(HardwareMaterial);
                double len = Math.Min(horizontalPull ? 6.0 / 12 : 5.0 / 12, (horizontalPull ? sx : sz) * 0.6);
                double d = 0.375 / 12, proj = 1.25 / 12;
                if (horizontalPull)
                {
                    double cx = x + sx / 2, cz = z + sz / 2;
                    hw.AddBox(new Vec3(cx - len / 2, y - proj, cz - d / 2), new Vec3(cx + len / 2, y - proj + d, cz + d / 2), m);
                }
                else
                {
                    double px = pullAtRight ? x + sx - 1.5 / 12 : x + 1.5 / 12;
                    double pz = Kind == CabinetKind.Wall ? z + 2.0 / 12 : z + sz - 2.0 / 12 - len;
                    hw.AddBox(new Vec3(px - d / 2, y - proj, pz), new Vec3(px + d / 2, y - proj + d, pz + len), m);
                }
                g.AddQuantity("Pulls", 1);
            }
        }
    }
}

namespace Architecture4D.Core.Interiors
{
    /// <summary>Lays out cabinet runs the way a kitchen designer does: fill a wall with standard widths.</summary>
    public static class CaseworkLayout
    {
        /// <summary>Standard box widths, 3" steps from 9" to 36".</summary>
        public static readonly double[] StandardWidths = Enumerable.Range(3, 10).Select(k => k * 3 / 12.0).ToArray();

        /// <summary>
        /// Splits <paramref name="length"/> into standard widths, widest first, with a filler for any
        /// remainder narrower than the smallest box (9"). Returns the widths and the filler.
        /// </summary>
        public static (List<double> widths, double filler) Fill(double length, double maxWidth = 3.0)
        {
            var widths = new List<double>();
            double left = length;
            var choices = StandardWidths.Where(w => w <= maxWidth + 1e-9).OrderByDescending(w => w).ToArray();
            while (left >= choices[^1] - 1e-9)
            {
                double w = choices.First(c => c <= left + 1e-9);
                widths.Add(w);
                left -= w;
                if (widths.Count > 100) break;
            }
            return (widths, Math.Max(0, left));
        }

        /// <summary>Places a run of cabinets from <paramref name="start"/> along <paramref name="directionDeg"/>.</summary>
        public static List<Cabinet> Run(Guid levelId, Vec2 start, double directionDeg, IEnumerable<double> widths, CabinetKind kind)
        {
            var dir = new Vec2(Math.Cos(directionDeg * Math.PI / 180), Math.Sin(directionDeg * Math.PI / 180));
            var list = new List<Cabinet>();
            double u = 0;
            int n = 1;
            foreach (var w in widths)
            {
                var c = Cabinet.Standard(kind, w);
                c.LevelId = levelId;
                c.Location = start + dir * u;
                c.Rotation = directionDeg;
                c.Mark = $"{(kind == CabinetKind.Wall ? "W" : kind == CabinetKind.Tall ? "T" : "B")}{n++}";
                c.Name = $"{kind} {w * 12:0}\"";
                list.Add(c);
                u += w;
            }
            return list;
        }
    }
}
