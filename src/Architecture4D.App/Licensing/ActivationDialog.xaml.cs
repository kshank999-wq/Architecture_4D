using System.Windows;
using System.Windows.Controls;

using Architecture4D.Core.Licensing;

namespace Architecture4D.App.Licensing;

/// <summary>
/// Asks for a licence key and activates this computer with it. Shown at startup by
/// <see cref="LicenceGate"/> when there is no usable pass; DialogResult true means the program may run.
///
/// The key is checked as it is typed (<see cref="LicenseKey.IsWellFormed"/>, no network), so Activate is
/// only offered for something that is a key, and a typo is said to be a typo straight away.
/// </summary>
public partial class ActivationDialog : Window
{
    public ActivationPass? ActivatedPass { get; private set; }

    private sealed record MachineRow(string MachineId, string Label);

    public ActivationDialog(string? key, string reason)
    {
        InitializeComponent();
        ReasonText.Text = reason;
        if (key is not null) KeyBox.Text = key;
        Loaded += (_, _) => { KeyBox.Focus(); KeyBox.SelectAll(); };
    }

    private void KeyBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string typed = KeyBox.Text.Trim();
        bool ok = LicenseKey.IsWellFormed(typed);
        ActivateButton.IsEnabled = ok;
        // Only complain once there are enough characters to be a whole key.
        int characters = typed.Replace("-", "").Replace(" ", "").Length;
        StatusText.Text = !ok && characters >= 20 ? "That key has a mistake in it. Check it against your order." : "";
        MachineList.Visibility = Visibility.Collapsed;
    }

    private async void Activate_Click(object sender, RoutedEventArgs e)
    {
        string? key = LicenseKey.Canonical(KeyBox.Text);
        if (key is null) return;

        SetBusy(true, "Activating…");
        var result = await ActivationClient.ActivateAsync(key);
        SetBusy(false, result.Message);

        if (result.Success)
        {
            ActivatedPass = result.Pass;
            DialogResult = true;
            Close();
            return;
        }

        if (result.AtSeatLimit)
        {
            MachineList.ItemsSource = result.Machines
                .Select(m => new MachineRow(
                    m.MachineId,
                    $"{m.MachineName ?? "Unnamed computer"} — last used {m.LastSeenAt.LocalDateTime:d MMM yyyy}"))
                .ToList();
            MachineList.Visibility = Visibility.Visible;
        }
    }

    private async void Release_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string machineId }) return;
        string? key = LicenseKey.Canonical(KeyBox.Text);
        if (key is null) return;

        SetBusy(true, "Releasing that computer…");
        bool released = await ActivationClient.ReleaseAsync(key, machineId);
        SetBusy(false, released
            ? "Released. Press Activate to use the seat on this computer."
            : "Couldn't release that computer. Check the internet connection and try again.");
        if (released) MachineList.Visibility = Visibility.Collapsed;
    }

    private void Quit_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void SetBusy(bool busy, string message)
    {
        ActivateButton.IsEnabled = !busy && LicenseKey.IsWellFormed(KeyBox.Text);
        KeyBox.IsEnabled = !busy;
        MachineList.IsEnabled = !busy;
        StatusText.Text = message;
        Cursor = busy ? System.Windows.Input.Cursors.Wait : null;
    }
}
