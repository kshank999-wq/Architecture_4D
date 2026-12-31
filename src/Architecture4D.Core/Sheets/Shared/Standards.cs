using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Architecture4D.Core.Sheets.Shared;

/// <summary>
/// A job's own standards, as a file an office can share.
///
/// The spec lists standards sharing under this phase and cloud libraries under future work, and this is the
/// half that can be done honestly now: a file somebody puts on a server and everybody imports. A cloud
/// library is the same bundle with somebody else holding it, so getting the bundle right is the part that
/// lasts.
///
/// Only the job's own go in. The office standards are what the program ships with and are the same at both
/// ends, so sending copies would be sending one job's frozen idea of what the office standard was on the
/// day that job started - which is the fault the two tiers exist to prevent, and it would be a shame to
/// reintroduce it in the sharing.
/// </summary>
public static class Standards
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>What a standards file holds.</summary>
    private sealed class Bundle
    {
        public int Version { get; set; } = 1;
        public string Application { get; set; } = "Architecture 4D";
        public string Written { get; set; } = "";

        public List<TemplateDto> Templates { get; set; } = new();
        public List<FieldDto> Fields { get; set; } = new();
        public List<SetDto> Sets { get; set; } = new();
        public List<LibraryDto> Library { get; set; } = new();
        public List<DetailDto> Details { get; set; } = new();
    }

    private sealed class TemplateDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Category { get; set; } = "Civil";
        public string Size { get; set; } = "";
        public double Margin { get; set; } = 0.5;
        public double TitleBlockWidth { get; set; } = 3;
        public bool Imported { get; set; }
        public List<PlacementDto> Fields { get; set; } = new();
        public List<FrameDto> Frames { get; set; } = new();
        public List<RegionDto> Maps { get; set; } = new();
        public BlockDto? Revisions { get; set; }
        public List<double> BorderX1 { get; set; } = new();
        public List<double> BorderY1 { get; set; } = new();
        public List<double> BorderX2 { get; set; } = new();
        public List<double> BorderY2 { get; set; } = new();
        public List<double> BorderWeight { get; set; } = new();
        public List<WordsDto> Lettering { get; set; } = new();
        public double[]? Logo { get; set; }
        public SheetDesign? Design { get; set; }
    }

    private sealed class PlacementDto
    {
        public string Key { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public string Label { get; set; } = "";
        public bool ShowLabel { get; set; } = true;
        public double TextHeight { get; set; } = 0.13;
        public double LeastHeight { get; set; } = 0.08;
        public bool Wrap { get; set; } = true;
        public string Justify { get; set; } = "Left";
        public bool Ruled { get; set; } = true;
        public bool Heavy { get; set; }
    }

    private sealed class FrameDto
    {
        public string Name { get; set; } = "PLAN";
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public double Scale { get; set; } = 40;
        public double Rotation { get; set; }
        public bool Locked { get; set; } = true;
    }

    private sealed class RegionDto
    {
        public string Name { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public bool Caption { get; set; } = true;
    }

    private sealed class BlockDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public int Rows { get; set; } = 6;
        public bool NewestFirst { get; set; } = true;
        public double TextHeight { get; set; } = 0.09;
    }

    private sealed class WordsDto
    {
        public string Text { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public double Height { get; set; } = 0.1;
    }

    private sealed class FieldDto
    {
        public string Key { get; set; } = "";
        public string Label { get; set; } = "";
        public string Group { get; set; } = "Custom";
        public string Scope { get; set; } = "Project";
        public string Type { get; set; } = "Text";
        public string Default { get; set; } = "";
        public bool Required { get; set; }
        public int Order { get; set; }
        public bool Hidden { get; set; }
        public string Hint { get; set; } = "";
    }

    private sealed class SetDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Discipline { get; set; } = "Civil";
        public List<ItemDto> Items { get; set; } = new();
    }

    private sealed class ItemDto
    {
        public string Prefix { get; set; } = "";
        public string Title { get; set; } = "";
        public string TemplateId { get; set; } = "";
        public bool Repeats { get; set; }
    }

    private sealed class LibraryDto
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Category { get; set; } = "Drainage";
        public string Subtype { get; set; } = "";
        public string Source { get; set; } = "Office";
        public string Status { get; set; } = "Approved";
        public string Units { get; set; } = "each";
        public string DetailId { get; set; } = "";
        public string Manufacturer { get; set; } = "";
        public string ProductNumber { get; set; } = "";
        public string SourceDocument { get; set; } = "";
        public List<string> Keywords { get; set; } = new();
        public List<string> MadeOf { get; set; } = new();
        public List<RuleDto> Rules { get; set; } = new();
    }

    private sealed class RuleDto
    {
        public string Material { get; set; } = "";
        public string Units { get; set; } = "each";
        public string Basis { get; set; } = "Length";
        public double Factor { get; set; } = 1;
        public double Spacing { get; set; }
        public double Waste { get; set; }
        public double Lap { get; set; }
        public double UnitCost { get; set; }
        public string Note { get; set; } = "";
    }

    private sealed class DetailDto
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Art { get; set; } = "None";
        public string Of { get; set; } = "";
        public int Revision { get; set; } = 1;
        public double Scale { get; set; } = 2;
    }

    private static TemplateDto ToDto(SheetTemplate t)
    {
        var dto = new TemplateDto
        {
            Id = t.Id, Name = t.Name, Category = t.Category.ToString(),
            Size = t.Size.Name, Margin = t.Margin, TitleBlockWidth = t.TitleBlockWidth,
            Imported = t.Imported,
            Logo = t.LogoRegion.IsEmpty ? null
                : new[] { t.LogoRegion.X, t.LogoRegion.Y, t.LogoRegion.Width, t.LogoRegion.Height },
            Design = t.Design?.Copy(),
        };

        foreach (var f in t.Fields)
            dto.Fields.Add(new PlacementDto
            {
                Key = f.Key, X = f.Region.X, Y = f.Region.Y,
                W = f.Region.Width, H = f.Region.Height,
                Label = f.Label, ShowLabel = f.ShowLabel,
                TextHeight = f.TextHeight, LeastHeight = f.LeastHeight,
                Wrap = f.Wrap, Justify = f.Justify.ToString(), Ruled = f.Ruled, Heavy = f.Heavy,
            });

        foreach (var v in t.Frames)
            dto.Frames.Add(new FrameDto
            {
                Name = v.Name, X = v.Region.X, Y = v.Region.Y,
                W = v.Region.Width, H = v.Region.Height,
                Scale = v.Scale, Rotation = v.Rotation, Locked = v.Locked,
            });

        foreach (var m in t.Maps)
            dto.Maps.Add(new RegionDto
            {
                Name = m.Name, X = m.Region.X, Y = m.Region.Y,
                W = m.Region.Width, H = m.Region.Height, Caption = m.Caption,
            });

        if (t.Revisions is { } rev)
            dto.Revisions = new BlockDto
            {
                X = rev.Region.X, Y = rev.Region.Y, W = rev.Region.Width, H = rev.Region.Height,
                Rows = rev.Rows, NewestFirst = rev.NewestFirst, TextHeight = rev.TextHeight,
            };

        foreach (var b in t.Borrowed)
        {
            dto.BorderX1.Add(b.A.X); dto.BorderY1.Add(b.A.Y);
            dto.BorderX2.Add(b.B.X); dto.BorderY2.Add(b.B.Y);
            dto.BorderWeight.Add(b.Weight);
        }

        foreach (var w in t.Lettering)
            dto.Lettering.Add(new WordsDto
            {
                Text = w.Text, X = w.At.X, Y = w.At.Y, Height = w.Height,
            });

        return dto;
    }

    private static FieldDto ToDto(SmartFieldDefinition f) => new()
    {
        Key = f.Key, Label = f.Label, Group = f.Group.ToString(),
        Scope = f.Scope.ToString(), Type = f.Type.ToString(),
        Default = f.Default, Required = f.Required, Order = f.Order,
        Hidden = f.Hidden, Hint = f.Hint,
    };

    private static SmartFieldDefinition FromDto(FieldDto f) => new()
    {
        Key = f.Key,
        Label = f.Label.Length > 0 ? f.Label : f.Key,
        Group = Enum.TryParse<FieldGroup>(f.Group, true, out var g) ? g : FieldGroup.Custom,
        Scope = Enum.TryParse<FieldScope>(f.Scope, true, out var s) ? s : FieldScope.Project,
        Type = Enum.TryParse<FieldType>(f.Type, true, out var t) ? t : FieldType.Text,
        Default = f.Default, Required = f.Required, Order = f.Order,
        Hidden = f.Hidden, Hint = f.Hint,
    };

    /// <summary>
    /// One template as a standards file of its own, with the definitions of any fields it places that are not
    /// standard ones - so it carries its custom fields wherever it goes. What the template library is made of.
    /// </summary>
    public static string WriteTemplate(SheetTemplate template)
    {
        var bundle = new Bundle { Written = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };

        bundle.Templates.Add(ToDto(template));

        foreach (string key in template.Asks)
            if (!SmartFields.Standard.Any(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)) &&
                SmartFields.Find(key) is { } custom)
                bundle.Fields.Add(ToDto(custom));

        return JsonSerializer.Serialize(bundle, Json);
    }

    /// <summary>
    /// Read the first template in a standards file, and the fields it brings, without keeping either.
    /// </summary>
    public static SheetTemplate? ReadTemplate(string json, out List<SmartFieldDefinition> fields)
    {
        fields = new List<SmartFieldDefinition>();

        var bundle = JsonSerializer.Deserialize<Bundle>(json, Json);
        var t = bundle?.Templates.FirstOrDefault(x => x.Id.Trim().Length > 0);

        if (t == null) return null;

        foreach (var f in bundle!.Fields)
            if (f.Key.Trim().Length > 0) fields.Add(FromDto(f));

        return FromDto(t);
    }

    private static SheetTemplate FromDto(TemplateDto t)
    {
        var made = new SheetTemplate
        {
            Id = t.Id,
            Name = t.Name.Length > 0 ? t.Name : t.Id,
            Category = Enum.TryParse<TemplateCategory>(t.Category, true, out var c)
                ? c : TemplateCategory.Civil,
            Size = SheetSize.Find(t.Size),
            Margin = t.Margin,
            TitleBlockWidth = t.TitleBlockWidth,
            Imported = t.Imported,
            LogoRegion = t.Logo is { Length: 4 }
                ? new Rect(t.Logo[0], t.Logo[1], t.Logo[2], t.Logo[3]) : Rect.Empty,
            Design = t.Design?.Copy(),
        };

        foreach (var f in t.Fields)
            made.Fields.Add(new FieldPlacement
            {
                Key = f.Key,
                Region = new Rect(f.X, f.Y, Math.Max(f.W, 0), Math.Max(f.H, 0)),
                Label = f.Label, ShowLabel = f.ShowLabel,
                TextHeight = f.TextHeight > 0 ? f.TextHeight : 0.13,
                LeastHeight = f.LeastHeight > 0 ? f.LeastHeight : 0.08,
                Wrap = f.Wrap,
                Justify = Enum.TryParse<FieldJustify>(f.Justify, true, out var j)
                    ? j : FieldJustify.Left,
                Ruled = f.Ruled, Heavy = f.Heavy,
            });

        foreach (var v in t.Frames)
            made.Frames.Add(new ViewportFrame
            {
                Name = v.Name,
                Region = new Rect(v.X, v.Y, Math.Max(v.W, 0), Math.Max(v.H, 0)),
                Scale = v.Scale > 0 ? v.Scale : 40,
                Rotation = v.Rotation, Locked = v.Locked,
            });

        foreach (var m in t.Maps)
            made.Maps.Add(new MapRegion
            {
                Name = m.Name,
                Region = new Rect(m.X, m.Y, Math.Max(m.W, 0), Math.Max(m.H, 0)),
                Caption = m.Caption,
            });

        if (t.Revisions is { } rev)
            made.Revisions = new RevisionBlock
            {
                Region = new Rect(rev.X, rev.Y, Math.Max(rev.W, 0), Math.Max(rev.H, 0)),
                Rows = Math.Max(rev.Rows, 1),
                NewestFirst = rev.NewestFirst,
                TextHeight = rev.TextHeight > 0 ? rev.TextHeight : 0.09,
            };

        for (int k = 0; k < t.BorderX1.Count && k < t.BorderY1.Count &&
                            k < t.BorderX2.Count && k < t.BorderY2.Count; k++)
            made.Borrowed.Add(new TemplateStroke(
                new Point(t.BorderX1[k], t.BorderY1[k]),
                new Point(t.BorderX2[k], t.BorderY2[k]),
                k < t.BorderWeight.Count ? t.BorderWeight[k] : 1));

        foreach (var w in t.Lettering)
            if (w.Text.Length > 0)
                made.Lettering.Add(new TemplateWords(
                    w.Text, new Point(w.X, w.Y), w.Height > 0 ? w.Height : 0.1));

        return made;
    }

    // ================= out =================

    /// <summary>Everything this job has added, as a standards file.</summary>
    public static string Write()
    {
        var bundle = new Bundle
        {
            Written = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
        };

        foreach (var t in SheetTemplates.Project)
            bundle.Templates.Add(ToDto(t));

        foreach (var f in SmartFields.Project)
            bundle.Fields.Add(ToDto(f));

        foreach (var s in SheetSets.Project)
        {
            var dto = new SetDto { Id = s.Id, Name = s.Name, Discipline = s.Discipline };

            foreach (var i in s.Items)
                dto.Items.Add(new ItemDto
                {
                    Prefix = i.Prefix, Title = i.Title,
                    TemplateId = i.TemplateId, Repeats = i.Repeats,
                });

            bundle.Sets.Add(dto);
        }

        // Civil Survey 4D's parts library and details have no counterpart here; they stay out of what this program writes.
        return JsonSerializer.Serialize(bundle, Json);
    }

    // ================= in =================

    /// <summary>What an import brought in.</summary>
    /// <param name="Templates">How many sheet templates.</param>
    /// <param name="Fields">How many fields.</param>
    /// <param name="Sets">How many sheet sets.</param>
    /// <param name="Library">How many library items.</param>
    /// <param name="Details">How many details.</param>
    /// <param name="Replaced">What it replaced, by name, so a silent overwrite is not possible.</param>
    public sealed record Taken(int Templates, int Fields, int Sets, int Library, int Details,
                               List<string> Replaced)
    {
        public bool Nothing => Templates + Fields + Sets + Library + Details == 0;

        public string Describe
        {
            get
            {
                var said = new List<string>();

                if (Templates > 0) said.Add($"{Templates} sheet template(s)");
                if (Fields > 0) said.Add($"{Fields} field(s)");
                if (Sets > 0) said.Add($"{Sets} sheet set(s)");
                if (Library > 0) said.Add($"{Library} library item(s)");
                if (Details > 0) said.Add($"{Details} detail(s)");

                return said.Count == 0 ? "nothing" : string.Join(", ", said);
            }
        }
    }

    /// <summary>
    /// Read a standards file into this job.
    ///
    /// Everything comes in as the job's own, which is the honest tier for it: a bundle somebody sent is not
    /// this program's office standard and must not pretend to be one. What it replaced is named rather than
    /// quietly overwritten, because a template that silently changed under somebody is the worst thing a
    /// sharing feature can do.
    /// </summary>
    public static Taken Read(string json)
    {
        var bundle = JsonSerializer.Deserialize<Bundle>(json, Json);

        if (bundle == null)
            return new Taken(0, 0, 0, 0, 0, new List<string>());

        var replaced = new List<string>();

        // ---- the fields first, because templates place them ----
        foreach (var f in bundle.Fields)
        {
            if (f.Key.Trim().Length == 0) continue;

            if (SmartFields.Project.Any(
                    x => string.Equals(x.Key, f.Key, StringComparison.OrdinalIgnoreCase)))
                replaced.Add("field " + f.Key);

            SmartFields.Keep(FromDto(f));
        }

        foreach (var t in bundle.Templates)
        {
            if (t.Id.Trim().Length == 0) continue;

            if (SheetTemplates.Project.Any(
                    x => string.Equals(x.Id, t.Id, StringComparison.OrdinalIgnoreCase)))
                replaced.Add("template " + t.Id);

            var made = FromDto(t);

            SheetTemplates.Keep(made);
        }

        foreach (var s in bundle.Sets)
        {
            if (s.Id.Trim().Length == 0) continue;

            if (SheetSets.Project.Any(x => string.Equals(x.Id, s.Id, StringComparison.OrdinalIgnoreCase)))
                replaced.Add("sheet set " + s.Id);

            var made = new SheetSetPreset
            {
                Id = s.Id,
                Name = s.Name.Length > 0 ? s.Name : s.Id,
                Discipline = s.Discipline,
            };

            foreach (var i in s.Items)
                if (i.Prefix.Trim().Length > 0)
                    made.Items.Add(new SheetSetItem(i.Prefix, i.Title, i.TemplateId, i.Repeats));

            if (made.Items.Count > 0) SheetSets.Keep(made);
        }

        // the parts library and details are Civil Survey 4D's own and are left for it
        return new Taken(bundle.Templates.Count, bundle.Fields.Count, bundle.Sets.Count,
                         0, 0, replaced);
    }
}
