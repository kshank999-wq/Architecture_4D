using System.IO;
using System.Reflection;
using System.Windows;
using Architecture4D.App.Licensing;
using Architecture4D.App.Updates;
using Architecture4D.App.Views;
using Architecture4D.Core.Licensing;

namespace Architecture4D.App;

/// <summary>
/// The Help tab: help for every command (F1), What's New, suggestions and problem reports, and
/// updates — checked once a day by itself, announced in the status bar, installed with one click.
/// </summary>
public partial class MainWindow
{
    private ReleaseInfo? _updateWaiting;

    /// <summary>HELP (F1): the help window, at the command in use when there is one.</summary>
    private void ShowHelp(string? command = null) =>
        new HelpWindow(this, c => Run(c, Array.Empty<string>()), command ?? _tool).Show();

    private void ShowFeedback(FeedbackKind kind) => new FeedbackWindow(this, kind).ShowDialog();

    /// <summary>WHATSNEW: this version's release notes, shipped inside the program.</summary>
    private void ShowWhatsNew()
    {
        var asm = Assembly.GetExecutingAssembly();
        var notes = asm.GetManifestResourceNames().Where(n => n.StartsWith("ReleaseNotes.")).Select(n =>
        {
            string v = n["ReleaseNotes.".Length..^".md".Length];
            using var s = asm.GetManifestResourceStream(n)!;
            using var r = new StreamReader(s);
            return (version: Version.TryParse(v, out var pv) ? pv : new Version(0, 0), v, text: r.ReadToEnd().Trim());
        }).OrderByDescending(x => x.version).ToList();
        string body = notes.Count == 0 ? "No release notes in this build."
            : string.Join("\n\n", notes.Take(5).Select(x => $"Version {x.v}\n{new string('─', 24)}\n{x.text}"));
        var w = new Window
        {
            Owner = this, Title = "What's New in Architecture 4D", Width = 680, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = (System.Windows.Media.Brush)FindResource("PanelBrush"),
            Content = new System.Windows.Controls.TextBox
            {
                Text = body, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), FontSize = 13,
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto, BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent, Foreground = (System.Windows.Media.Brush)FindResource("TextBrush"),
            },
        };
        w.Show();
    }

    /// <summary>CHECKUPDATES checks straight away; LICENCE opens the same window without going online.</summary>
    private void ShowUpdates(bool checkNow)
    {
        var w = new UpdateWindow(this, checkNow);
        if (w.ShowDialog() == true && w.InstallerReady is { } installer) InstallUpdate(installer);
    }

    /// <summary>Saves (or deliberately discards) the project, starts the installer quietly and closes; the installer starts the new version.</summary>
    private void InstallUpdate(string installer)
    {
        if (!ConfirmDiscard()) { Log("Update postponed; the downloaded installer is kept for next time."); return; }
        try { UpdateService.Install(installer); }
        catch (Exception ex)
        {
            // most often: the Windows permission prompt was declined
            MessageBox.Show(this, $"The installer didn't start: {ex.Message}", "Architecture 4D", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Application.Current.Shutdown();
    }

    private static string UpdateStampFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Architecture4D", "last-update-check.txt");

    /// <summary>
    /// At most once a day, after the window is up: look for an update without interrupting anyone. If
    /// there is one, the status bar says so and a click installs it. Only for an activated copy, so
    /// development builds never reach out.
    /// </summary>
    private async void QuietUpdateCheck()
    {
        if (LicenceGate.Current is null || SmokeFolder != null) return;
        try
        {
            if (File.Exists(UpdateStampFile) && DateTime.TryParse(File.ReadAllText(UpdateStampFile), null, System.Globalization.DateTimeStyles.RoundtripKind, out var last)
                && DateTime.UtcNow - last < TimeSpan.FromHours(20)) return;
        }
        catch (IOException) { }
        var check = await UpdateService.CheckAsync();
        if (check.State == UpdateState.Problem) return; // offline: try again next time
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(UpdateStampFile)!);
            File.WriteAllText(UpdateStampFile, DateTime.UtcNow.ToString("o"));
        }
        catch (IOException) { }
        if (check.State != UpdateState.Available) return;
        _updateWaiting = check.Release;
        UpdateNotice.Content = $"⬇  Architecture 4D {check.Release!.Version} is available — Install";
        UpdateNotice.Visibility = Visibility.Visible;
        Log($"Architecture 4D {check.Release.Version} is available. Click the notice in the status bar (or CHECKUPDATES) to install it.");
    }

    private void UpdateNotice_Click(object sender, RoutedEventArgs e) => ShowUpdates(checkNow: true);

    private string AboutText()
    {
        var pass = LicenceGate.Current;
        return $"Architecture 4D {ActivationClient.AppVersion}\nBuilding design and BIM on Windows, linked to the site — the companion to Civil Survey 4D.\n\n" +
               (pass != null ? $"Licensed to {pass.OrgName}\n{pass.LicenseKey}\n\n" : "Not activated (development build).\n\n") +
               "Rendering uses Blender's Cycles path tracer when Blender is installed (GPL, run as a separate program). " +
               "Stair and other rule checks use sample limits and are not code compliance.\n\n© VC Entertainment LLC · architecture-4d.com";
    }
}
