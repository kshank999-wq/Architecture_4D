using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.Core.Model;
using Architecture4D.Core.Views;
using Microsoft.Win32;

namespace Architecture4D.App.Views;

/// <summary>
/// A wall's section view (WALL-01): the vertical section through the wall on its base, with every
/// layer named at its thickness, and its plan profile, for the wall type a wall is built with.
/// </summary>
public sealed class WallSectionWindow : Window
{
    public WallSectionWindow(Window owner, Project project, AssemblyType asm, Action? editInBuilder)
    {
        Owner = owner;
        Title = $"Wall Section — {asm.Name}";
        Width = 1000; Height = 900;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");

        string Color(string m) => project.Material(m)?.Color ?? StandardMaterials.All().FirstOrDefault(x => x.Name == m)?.Color ?? "#BFBFBF";
        var kinds = LayerColors.Current;
        var section = WallSection.Section(asm, Color, kinds.For);
        var profile = WallSection.Profile(asm, Color, layerColor: kinds.For);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 8, 12, 4) };
        bar.Children.Add(new TextBlock
        {
            Text = $"{asm.Name}   ·   {WallSection.Inches(asm.Thickness * 12)} overall   ·   {asm.Layers.Count} layers",
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0),
        });
        var export = new Button { Content = "Export SVG…", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0) };
        export.Click += (_, _) =>
        {
            var dlg = new SaveFileDialog { Filter = "SVG drawing|*.svg", FileName = string.Concat(asm.Name.Split(Path.GetInvalidFileNameChars())) + " section.svg" };
            if (dlg.ShowDialog(this) == true) File.WriteAllText(dlg.FileName, SectionSvg.Write(section));
        };
        bar.Children.Add(export);
        if (owner is MainWindow main)
        {
            var asDetail = new Button { Content = "Add to Details", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0), ToolTip = "Labelled linework in the project's details, placed on the detail sheet" };
            asDetail.Click += (_, _) => main.AddWallSectionDetail(asm);
            bar.Children.Add(asDetail);
            var lines = new Button { Content = "Export Linework…", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 8, 0), ToolTip = "DXF for CAD, SVG, or a PNG/JPEG picture of the labelled detail" };
            lines.Click += (_, _) => main.ExportWallSectionDetail(asm, this);
            bar.Children.Add(lines);
        }
        if (editInBuilder != null)
        {
            var edit = new Button { Content = "Edit in Wall Builder…", Padding = new Thickness(10, 2, 10, 2) };
            edit.Click += (_, _) => { Close(); editInBuilder(); };
            bar.Children.Add(edit);
        }

        var dock = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        dock.Children.Add(bar);
        var prof = new StackPanel { Margin = new Thickness(12, 4, 12, 12) };
        prof.Children.Add(new TextBlock { Text = "PROFILE", Foreground = subtle, FontSize = 11, Margin = new Thickness(0, 0, 0, 4) });
        prof.Children.Add(new SectionCanvas { Drawing = profile, Height = 190, MaxScale = 12 });
        DockPanel.SetDock(prof, Dock.Bottom);
        dock.Children.Add(prof);
        dock.Children.Add(new SectionCanvas { Drawing = section, Margin = new Thickness(12, 4, 12, 4), MaxScale = 12 });
        Content = dock;
    }
}
