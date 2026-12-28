using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

using Architecture4D.Core.Sheets;
using Architecture4D.Core.Sheets.Shared;
using Color = System.Windows.Media.Color;

namespace Architecture4D.App.Views;

/// <summary>
/// The project data form, generated from whatever fields the sheets actually ask for.
///
/// Nobody designs this dialog. The spec is explicit about that and it is the right call: a template that
/// gains a field would otherwise need the dialog changed to match, and the two would drift. So the fields
/// the active templates place are collected, grouped by what they are about, and laid out a page per group -
/// which also means a template with sixty fields gets eight readable pages rather than one list nobody
/// fills in.
///
/// Project-scope fields are entered once for the job. Sheet-scope fields are entered against the sheet being
/// looked at, and a project field may be overridden on one sheet, which the page marks so it is clear that
/// sheet has stopped following the job.
/// </summary>
public sealed class ProjectDataDialog : Window
{
    private readonly Sheet? _sheet;
    private readonly TabControl _pages = new();
    private readonly TextBlock _reading = new();

    private readonly Dictionary<string, TextBox> _boxes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckBox> _own = new(StringComparer.OrdinalIgnoreCase);

    private bool _filling;

    /// <summary>True where anything was entered.</summary>
    public bool Changed { get; private set; }

    /// <param name="sheet">The sheet whose own values are being entered, or nothing for the job alone.</param>
    public ProjectDataDialog(Sheet? sheet)
    {
        _sheet = sheet;

        Title = sheet == null ? "Project data" : $"Project data — {sheet.Name}";
        Width = 760;
        Height = 640;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Tone("WindowBrush", Color.FromRgb(0x23, 0x27, 0x2D));
        Foreground = Tone("TextBrush", Color.FromRgb(0xE8, 0xEC, 0xF0));

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        if (Application.Current?.TryFindResource("DialogTabControl") is Style tabs)
            _pages.Style = tabs;

        _pages.Background = Brushes.Transparent;
        _pages.Foreground = Foreground;
        AutomationProperties.SetName(_pages, "Project data pages");

        Grid.SetRow(_pages, 0);
        root.Children.Add(_pages);

        _reading.TextWrapping = TextWrapping.Wrap;
        _reading.Margin = new Thickness(0, 10, 0, 0);
        _reading.Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6));
        Grid.SetRow(_reading, 1);
        root.Children.Add(_reading);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0),
        };

        var apply = Push("_Apply", 100);
        apply.Click += (_, _) => { Keep(); Restate(); };
        buttons.Children.Add(apply);

        var close = Push("Close", 90);
        close.IsCancel = true;
        close.Margin = new Thickness(0);
        close.Click += (_, _) => { Keep(); Close(); };
        buttons.Children.Add(close);

        Grid.SetRow(buttons, 2);
        root.Children.Add(buttons);

        Content = root;

        Fill();
        Restate();
    }

    /// <summary>
    /// Which fields to ask for: everything the sheets in the set actually place.
    ///
    /// Asked of the templates rather than of the whole catalogue, because the catalogue has fifty fields and
    /// a job using one plan template needs eleven of them. A dialog that asked for the other thirty-nine
    /// would be a dialog people learn to skip.
    /// </summary>
    public static List<SmartFieldDefinition> Wanted()
    {
        var keys = new List<string>();

        foreach (var sheet in SheetStore.Sheets)
            foreach (string key in SheetTemplates.For(sheet.TemplateId).Asks)
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    keys.Add(key);

        // A job with no sheets yet still has data worth entering, so the standard template's fields stand in.
        if (keys.Count == 0)
            keys.AddRange(SheetTemplates.For(SheetTemplates.Standard).Asks);

        return keys
            .Select(SmartFields.Find)
            .Where(f => f is { Hidden: false })
            .Select(f => f!)
            .OrderBy(f => f.Group)
            .ThenBy(f => f.Order)
            .ToList();
    }

    private void Fill()
    {
        _filling = true;
        _pages.Items.Clear();
        _boxes.Clear();
        _own.Clear();

        var wanted = Wanted();

        // A page per group, in the order the groups are declared, which runs from the project outward to the
        // sheet - the order somebody actually knows the answers in.
        foreach (var group in wanted.Select(f => f.Group).Distinct())
        {
            var side = new StackPanel { Margin = new Thickness(12) };

            foreach (var field in wanted.Where(f => f.Group == group))
                side.Children.Add(Row(field));

            _pages.Items.Add(new TabItem
            {
                Header = SmartFields.Spaced(group),
                Content = new ScrollViewer
                {
                    Content = side,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                },
            });
        }

        if (_pages.Items.Count > 0) _pages.SelectedIndex = 0;

        _filling = false;
    }

    private UIElement Row(SmartFieldDefinition field)
    {
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        var head = new StackPanel { Orientation = Orientation.Horizontal };

        head.Children.Add(new TextBlock
        {
            Text = field.Label + (field.Required ? " *" : ""),
            Foreground = Foreground,
            Width = 200,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });

        var box = new TextBox
        {
            Width = 380,
            Background = Tone("ConsoleBrush", Color.FromRgb(0x1E, 0x21, 0x26)),
            Foreground = Foreground,
            BorderBrush = Tone("BorderBrush", Color.FromRgb(0x3A, 0x40, 0x48)),
            Padding = new Thickness(4, 2, 4, 2),
            VerticalAlignment = VerticalAlignment.Center,
        };

        if (field.Type == FieldType.Paragraph)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.Height = 56;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }

        bool perSheet = field.Scope == FieldScope.Sheet && _sheet != null;

        box.Text = perSheet
            ? ProjectData.On(_sheet!.Name).TryGetValue(field.Key, out string? v) ? v : ""
            : _sheet != null && ProjectData.Overrides(_sheet.Name, field.Key)
                ? ProjectData.On(_sheet.Name)[field.Key]
                : ProjectData.Value(field.Key);

        box.IsEnabled = !field.Locked;

        AutomationProperties.SetName(box, field.Key);
        _boxes[field.Key] = box;

        head.Children.Add(box);

        // A project field may be given a value on this sheet alone, which the spec's closing principle asks
        // for: the automation has to stay editable. Ticked, the box is this sheet's; unticked, it reads the
        // job's again.
        if (!perSheet && _sheet != null && field.Scope == FieldScope.Project)
        {
            var own = new CheckBox
            {
                Content = "on this sheet only",
                Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = ProjectData.Overrides(_sheet.Name, field.Key),
            };

            AutomationProperties.SetName(own, field.Key + " on this sheet only");
            _own[field.Key] = own;
            head.Children.Add(own);
        }

        row.Children.Add(head);

        string note = field.Hint;

        if (field.Scope == FieldScope.Sheet)
            note = (note.Length > 0 ? note + ". " : "") + "This sheet's own.";

        if (note.Length > 0)
            row.Children.Add(new TextBlock
            {
                Text = "    " + note,
                Foreground = Tone("TextSubtleBrush", Color.FromRgb(0x9A, 0xA7, 0xB6)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(200, 2, 0, 0),
            });

        return row;
    }

    /// <summary>Write what was typed back, to the job or to the sheet as the field's scope says.</summary>
    private void Keep()
    {
        if (_filling) return;

        foreach (var (key, box) in _boxes)
        {
            var field = SmartFields.Find(key);
            if (field == null || field.Locked) continue;

            string value = box.Text ?? "";

            if (field.Scope == FieldScope.Sheet)
            {
                if (_sheet != null) ProjectData.SetOn(_sheet.Name, key, value);
                else ProjectData.Set(key, value);

                Changed = true;
                continue;
            }

            bool own = _own.TryGetValue(key, out var tick) && tick.IsChecked == true;

            if (own && _sheet != null)
            {
                ProjectData.SetOn(_sheet.Name, key, value);
            }
            else
            {
                if (_sheet != null) ProjectData.StopOverriding(_sheet.Name, key);
                ProjectData.Set(key, value);
            }

            Changed = true;
        }
    }

    /// <summary>
    /// What is still wanted, and what is wrong with what has been entered.
    ///
    /// At the foot of the dialog rather than in a message box, because it is a running state and not an
    /// event: a job half entered has blanks and that is normal. The warning before issuing a sheet is where
    /// it matters.
    /// </summary>
    private void Restate()
    {
        var said = new System.Text.StringBuilder();

        var wanted = Wanted();

        int have = wanted.Count(f => ProjectData.Value(f.Key, _sheet?.Name).Trim().Length > 0);

        said.Append($"{have} of {wanted.Count} field(s) entered, over {_pages.Items.Count} page(s).");

        var blank = wanted
            .Where(f => f.Required && ProjectData.Value(f.Key, _sheet?.Name).Trim().Length == 0)
            .ToList();

        if (blank.Count > 0)
            said.Append($"\nStill wanted: {string.Join(", ", blank.Select(f => f.Label))}.");

        var faults = ProjectData.Faults();

        if (faults.Count > 0)
            said.Append($"\n{faults.Count} value(s) do not read as what they should: " +
                        string.Join("; ", faults.Take(3).Select(f => $"{f.Key} on {f.Where} — {f.Fault}")));

        // How far this goes, which is the thing worth saying about a system like this.
        int sheets = SheetStore.Sheets.Count;

        if (sheets > 1)
            said.Append($"\nThe job's values are read by all {sheets} sheets. " +
                        "Changing one here changes every sheet that carries it.");

        _reading.Text = said.ToString();
    }

    private Button Push(string text, double width) => new()
    {
        Content = text,
        Width = width,
        Height = 28,
        Margin = new Thickness(0, 0, 8, 0),
        Background = Tone("AccentDimBrush", Color.FromRgb(0x2E, 0x5C, 0x99)),
        Foreground = Foreground,
        BorderThickness = new Thickness(0),
    };

    private static Brush Tone(string key, Color fallback)
    {
        if (Application.Current?.TryFindResource(key) is Brush found) return found;

        var b = new SolidColorBrush(fallback);
        b.Freeze();
        return b;
    }
}
