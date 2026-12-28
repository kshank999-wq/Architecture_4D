using System.Globalization;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// How a scale bar is divided, as Civil Survey 4D divides it: four round divisions coming to about two and a
/// half inches of paper.
/// </summary>
public readonly record struct ScaleBarSetup(double Division, int Divisions, string Label)
{
    public double Length => Division * Divisions;
    public double Inches(double unitsPerInch) => unitsPerInch > 0 ? Length / unitsPerInch : 0;

    public static ScaleBarSetup For(double unitsPerInch)
    {
        if (unitsPerInch <= 0) return new ScaleBarSetup(10, 4, "0  10  20  30  40");
        double[] steps = { 0.1, 0.25, 0.5, 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000 };
        double want = unitsPerInch * 2.5 / 4;
        double division = steps[0];
        foreach (double step in steps)
            if (Math.Abs(step - want) < Math.Abs(division - want)) division = step;
        var made = new ScaleBarSetup(division, 4, "");
        return made with { Label = string.Join("   ", Enumerable.Range(0, 5).Select(i => (division * i).ToString("0.##", CultureInfo.InvariantCulture))) };
    }
}

/// <summary>
/// A sheet's furniture from its template, as ink in sheet inches measured down from the top-left (Civil
/// Survey 4D's frame): the border and zones or the margin, borrowed lines and lettering, the title block, every
/// field, the revision block, the map regions and the scale bar. The same pieces Civil Survey 4D draws, so a
/// template looks alike in both programs.
/// </summary>
public static class TemplateArt
{
    public static SheetArt For(Sheet sheet, SheetTemplate template, SheetSize paper)
    {
        var art = template.Design is { } design ? SheetArt.Of(design, paper, sheet) : new SheetArt();
        if (template.Design == null)
        {
            // the printable margin, which is all an undesigned template draws round the sheet
            double m = template.Margin;
            Box(art, new Rect(m, m, paper.WidthIn - 2 * m, paper.HeightIn - 2 * m), SheetArt.ThinWeight);
        }
        foreach (var stroke in template.Borrowed)
            art.Lines.Add(new ArtLine(stroke.A, stroke.B, SheetArt.ThinWeight * Math.Max(stroke.Weight, 0.5)));
        foreach (var w in template.Lettering)
            art.Texts.Add(new ArtText(w.Text, w.At, w.Height, false, FieldJustify.Left));

        var block = template.TitleBlock;
        if (template.TitleBlockWidth > 0 && !block.IsEmpty && block.Width > 0)
            Box(art, block, SheetArt.MediumWeight);

        foreach (var placed in template.Fields)
            if (SheetParts.Shows(sheet, SheetParts.Field(placed.Key)))
                SheetArt.Field(art, sheet, placed);

        if (template.Revisions is { } rev && SheetParts.Shows(sheet, SheetParts.Revisions))
            RevisionBlock(art, sheet, rev);

        foreach (var map in template.Maps)
        {
            if (map.Region.Width <= 0 || !SheetParts.Shows(sheet, SheetParts.Map(map.Name))) continue;
            Box(art, map.Region, SheetArt.ThinWeight);
            if (map.Caption)
                art.Texts.Add(new ArtText(map.Name, new Point(map.Region.X + map.Region.Width / 2, map.Region.Bottom + 0.05), 0.1, true, FieldJustify.Centre));
        }

        var bar = sheet.ScaleBar is { Length: 2 } sb ? new Point(sb[0], sb[1])
                : template.Design?.ScaleBar is { Length: 2 } db ? new Point(db[0], db[1]) : (Point?)null;
        var source = sheet.Viewports.FirstOrDefault(v => v.Kind is not (ViewportKind.Schedule));
        if (bar is { } at && source != null && SheetParts.Shows(sheet, SheetParts.ScaleBar))
            ScaleBar(art, at, source.FeetPerInch, source.ScaleName);
        return art;
    }

    /// <summary>Where the sheet's north arrow goes from its template, if the sheet or template places one.</summary>
    public static Point? NorthArrowAt(Sheet sheet, SheetTemplate template) =>
        !SheetParts.Shows(sheet, SheetParts.NorthArrow) ? null
        : sheet.NorthArrow is { Length: 2 } a ? new Point(a[0], a[1])
        : template.Design?.NorthArrow is { Length: 2 } d ? new Point(d[0], d[1]) : null;

    private static void Box(SheetArt art, Rect r, double weight)
    {
        art.Lines.Add(new ArtLine(r.TopLeft, r.TopRight, weight));
        art.Lines.Add(new ArtLine(r.TopRight, r.BottomRight, weight));
        art.Lines.Add(new ArtLine(r.BottomRight, r.BottomLeft, weight));
        art.Lines.Add(new ArtLine(r.BottomLeft, r.TopLeft, weight));
    }

    /// <summary>The revision block: a heading, then a row each - number, date, what changed, by whom.</summary>
    private static void RevisionBlock(SheetArt art, Sheet sheet, RevisionBlock block)
    {
        var r = block.Region;
        if (r.Width <= 0 || r.Height <= 0) return;
        Box(art, r, SheetArt.ThinWeight);
        art.Texts.Add(new ArtText("REVISIONS", new Point(r.X + 0.05, r.Y + 0.02), 0.085, false, FieldJustify.Left));
        var rows = Revisions.Shown(sheet.Name, block);
        double head = 0.16, rowH = Math.Max((r.Height - head) / Math.Max(block.Rows, 1), 0.01);
        double noW = 0.3, dateW = 0.62, byW = 0.3, textW = Math.Max(r.Width - noW - dateW - byW - 0.1, 0.2);
        for (int i = 0; i < rows.Count; i++)
        {
            var one = rows[i];
            double y = r.Y + head + i * rowH, x = r.X + 0.05;
            art.Lines.Add(new ArtLine(new Point(r.X, y), new Point(r.Right, y), SheetArt.ThinWeight));
            void Cell(string text, double cx, double w, bool wrap)
            {
                if (text.Trim().Length == 0) return;
                var fit = FieldFit.Of(text, w, rowH, block.TextHeight, Math.Max(block.TextHeight * 0.7, 0.05), wrap);
                if (fit.Lines.Count > 0) art.Texts.Add(new ArtText(fit.Lines[0], new Point(cx, y + rowH * 0.15), fit.Height, false, FieldJustify.Left));
            }
            Cell(one.Id, x, noW, false);
            Cell(one.Date, x + noW, dateW, false);
            Cell(one.Description, x + noW + dateW, textW, true);
            Cell(one.By, x + noW + dateW + textW, byW, false);
        }
        int hidden = Revisions.Hidden(sheet.Name, block);
        if (hidden > 0)
            art.Texts.Add(new ArtText($"+{hidden} EARLIER", new Point(r.Right - 0.75, r.Y + 0.02), 0.075, false, FieldJustify.Left));
    }

    /// <summary>The scale bar, divided as <see cref="ScaleBarSetup"/> says: alternate black and white, the distances under it, the scale over it.</summary>
    public static void ScaleBar(SheetArt art, Point at, double unitsPerInch, string scaleName)
    {
        var bar = ScaleBarSetup.For(unitsPerInch);
        double len = bar.Inches(unitsPerInch), h = 0.11;
        if (len <= 0) return;
        for (int i = 0; i < bar.Divisions; i++)
        {
            var cell = new Rect(at.X + i * len / bar.Divisions, at.Y, len / bar.Divisions, h);
            if (i % 2 == 0) art.Fills.Add(new ArtFill(cell, 0));
            Box(art, cell, SheetArt.ThinWeight);
        }
        for (int i = 0; i <= bar.Divisions; i++)
            art.Texts.Add(new ArtText((bar.Division * i).ToString("0.##", CultureInfo.InvariantCulture) + (i == bar.Divisions ? "'" : ""),
                                      new Point(at.X + i * len / bar.Divisions, at.Y + h + 0.04), 0.09, false, FieldJustify.Centre));
        art.Texts.Add(new ArtText(scaleName, new Point(at.X, at.Y - 0.18), 0.11, true, FieldJustify.Left));
    }
}
