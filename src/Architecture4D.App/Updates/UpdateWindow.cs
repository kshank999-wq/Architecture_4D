using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Architecture4D.App.Licensing;
using Architecture4D.Core.Licensing;

namespace Architecture4D.App.Updates;

/// <summary>
/// Help ▸ Check for Updates (and Help ▸ Licence): the version, the licence this copy runs on, and
/// whether there is a newer version the licence covers. Install downloads the installer and checks
/// its hash and signature; <see cref="InstallerReady"/> then holds it, and the main window saves the
/// project, runs it and closes. The installer replaces the program and starts the new version.
/// </summary>
public sealed class UpdateWindow : Window
{
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 12, 0, 0) };
    private readonly TextBox _notes = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Height = 180, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ProgressBar _progress = new() { Height = 8, Maximum = 1, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _check = new() { Content = "Check again", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _install = new() { Content = "Install and restart", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0), Visibility = Visibility.Collapsed, IsDefault = true };
    private readonly Button _deactivate = new() { Content = "Release this computer…", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(0, 0, 8, 0) };
    private UpdateCheck? _result;
    private CancellationTokenSource? _download;

    /// <summary>Set when a verified installer is ready to run.</summary>
    public string? InstallerReady { get; private set; }

    public UpdateWindow(Window owner, bool checkNow)
    {
        Owner = owner;
        Title = "Updates and Licence";
        Width = 560; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        Background = (Brush)owner.FindResource("PanelBrush");
        Foreground = (Brush)owner.FindResource("TextBrush");
        var subtle = (Brush)owner.FindResource("TextSubtleBrush");

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = $"Architecture 4D {UpdateService.CurrentVersion}", FontSize = 16, FontWeight = FontWeights.SemiBold });
        var pass = LicenceGate.Current ?? ActivationPass.Verify(LicenceStore.ReadPass(), string.IsNullOrEmpty(LicenceConfig.PublicKeyBase64) ? new byte[32] : LicenceConfig.PublicKey);
        if (pass == null)
        {
            panel.Children.Add(new TextBlock { Text = "This copy isn't activated (a development build, or not yet activated).", Foreground = subtle, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            _deactivate.Visibility = Visibility.Collapsed;
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = $"Licensed to {pass.OrgName}", Margin = new Thickness(0, 4, 0, 0) });
            panel.Children.Add(new TextBlock
            {
                Text = pass.MaintenanceUntil is { } until ? $"Updates included until {until.LocalDateTime:d MMMM yyyy}"
                     : "Maintenance not active: this version keeps working; updates need maintenance renewed.",
                Foreground = subtle,
            });
            panel.Children.Add(new TextBox { Text = pass.LicenseKey, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = subtle, FontFamily = new FontFamily("Consolas") });
        }
        panel.Children.Add(_status);
        panel.Children.Add(_notes);
        panel.Children.Add(_progress);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        var close = new Button { Content = "Close", Padding = new Thickness(12, 4, 12, 4), IsCancel = true };
        buttons.Children.Add(_install); buttons.Children.Add(_check); buttons.Children.Add(_deactivate); buttons.Children.Add(close);
        panel.Children.Add(buttons);
        Content = panel;

        _status.Text = "Check looks for a newer version on architecture-4d.com.";
        _check.Click += async (_, _) => await RunCheck();
        _install.Click += async (_, _) => await Install();
        _deactivate.Click += async (_, _) => await Deactivate();
        close.Click += (_, _) => Close();
        Closing += (_, _) => _download?.Cancel();
        if (checkNow) Loaded += async (_, _) => await RunCheck();
    }

    private async Task RunCheck()
    {
        Busy(true);
        _status.Text = "Checking architecture-4d.com…";
        _notes.Visibility = _install.Visibility = Visibility.Collapsed;
        _result = await UpdateService.CheckAsync();
        Busy(false);
        switch (_result.State)
        {
            case UpdateState.UpToDate:
                _status.Text = $"You have the latest version ({UpdateService.CurrentVersion}).";
                break;
            case UpdateState.Available:
                var r = _result.Release!;
                string size = r.FileBytes is { } b ? $", {b / 1048576.0:0} MB" : "";
                _status.Text = $"Version {r.Version} is available (published {r.PublishedAt.LocalDateTime:d MMMM yyyy}{size}). " +
                               "Install downloads it, checks its signature, closes Architecture 4D, installs it and starts the new version.";
                if (!string.IsNullOrWhiteSpace(r.Notes)) { _notes.Text = r.Notes; _notes.Visibility = Visibility.Visible; }
                _install.Visibility = Visibility.Visible;
                break;
            case UpdateState.NotCovered:
                string until = _result.CoveredUntil is { } u ? $" Your maintenance covered releases until {u.LocalDateTime:d MMMM yyyy}." : "";
                _status.Text = $"Version {_result.LatestVersion} is available, but your licence's maintenance doesn't cover it.{until} " +
                               "Renew maintenance in your account at architecture-4d.com to get it; this version keeps working either way.";
                break;
            default:
                _status.Text = _result.Message;
                break;
        }
    }

    private async Task Install()
    {
        if (_result?.Release is not { } release) return;
        Busy(true);
        _install.IsEnabled = false;
        _progress.Value = 0;
        _progress.Visibility = Visibility.Visible;
        _status.Text = $"Downloading version {release.Version}…";
        _download = new CancellationTokenSource();
        try
        {
            InstallerReady = await UpdateService.DownloadAsync(release, new Progress<double>(p => _progress.Value = p), _download.Token);
            _status.Text = $"Version {release.Version} is downloaded and its signature checks out.";
            DialogResult = true;
            Close();
        }
        catch (OperationCanceledException) { _status.Text = "Download cancelled."; }
        catch (Exception ex) { _status.Text = ex is InvalidOperationException ? ex.Message : $"The download didn't finish: {ex.Message}"; }
        finally
        {
            _progress.Visibility = Visibility.Collapsed;
            _install.IsEnabled = true;
            Busy(false);
        }
    }

    private async Task Deactivate()
    {
        if (MessageBox.Show(this, "Release this computer from its licence seat?\n\nUse this when moving Architecture 4D to another computer. " +
                "The program will close, and will ask for a licence key the next time it starts here.",
                "Release this computer", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Busy(true);
        bool released = await LicenceGate.DeactivateThisComputer();
        Busy(false);
        if (!released)
        {
            MessageBox.Show(this, "Couldn't reach architecture-4d.com to release this computer. Check the internet connection and try again.",
                "Release this computer", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        MessageBox.Show(this, "This computer is released. Architecture 4D will now close.", "Release this computer", MessageBoxButton.OK, MessageBoxImage.Information);
        Application.Current.Shutdown();
    }

    private void Busy(bool busy)
    {
        _check.IsEnabled = !busy;
        _deactivate.IsEnabled = !busy;
        Cursor = busy ? System.Windows.Input.Cursors.Wait : null;
    }
}
