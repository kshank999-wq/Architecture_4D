using System.Windows;

using Architecture4D.Core.Licensing;

namespace Architecture4D.App.Licensing;

/// <summary>
/// The check made once, at startup, before the main window: may this copy run?
///
/// A saved, signed pass for this computer that has not expired means yes, with no network at all. A
/// pass past its refresh date still means yes, and a refresh is sent in the background. Anything else
/// — no pass, an expired one, one copied from another computer — shows the activation window.
///
/// Does nothing unless <see cref="LicenceConfig.Enforced"/>: Debug builds and builds without the public
/// key start exactly as they always have.
/// </summary>
public static class LicenceGate
{
    /// <summary>The pass this session is running on, when licensing is enforced.</summary>
    public static ActivationPass? Current { get; private set; }

    /// <returns>True to carry on starting; false to quit.</returns>
    public static bool Check()
    {
        if (!LicenceConfig.Enforced) return true;

        var pass = ActivationPass.Verify(LicenceStore.ReadPass(), LicenceConfig.PublicKey);
        var status = pass?.Evaluate(MachineIdentity.Id, DateTimeOffset.UtcNow);

        if (status == PassStatus.Valid)
        {
            Current = pass;
            return true;
        }

        if (status == PassStatus.ValidRefreshDue)
        {
            Current = pass;
            _ = RefreshInBackground(pass!.LicenseKey);
            return true;
        }

        // Expired after a long time offline: the key is known, so offer it again rather than asking
        // for it to be found and typed. Copied or unreadable passes start from an empty box.
        string? knownKey = status == PassStatus.Expired ? pass!.LicenseKey : null;
        string reason = status switch
        {
            PassStatus.Expired => "Architecture 4D hasn't been able to check its licence for a while. Connect to the internet and press Activate.",
            PassStatus.OtherComputer => "This licence was activated on a different computer. Enter your key to activate it here.",
            _ => "Enter your licence key to activate Architecture 4D on this computer.",
        };

        var dialog = new ActivationDialog(knownKey, reason);
        bool ok = dialog.ShowDialog() == true;
        if (ok) Current = dialog.ActivatedPass;
        return ok;
    }

    private static async Task RefreshInBackground(string key)
    {
        try
        {
            var result = await ActivationClient.ActivateAsync(key);
            if (result.Success) Current = result.Pass;
            // Anything else is left alone: the saved pass keeps working until it expires, and the
            // next start tries again. A refresh that cannot connect is not the customer's problem yet.
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Release this computer from its seat and forget the pass: moving to a new computer.</summary>
    public static async Task<bool> DeactivateThisComputer()
    {
        var pass = Current ?? ActivationPass.Verify(LicenceStore.ReadPass(), LicenceConfig.PublicKey);
        if (pass is null) return false;
        bool released = await ActivationClient.ReleaseAsync(pass.LicenseKey, MachineIdentity.Id);
        if (released)
        {
            LicenceStore.Forget();
            Current = null;
        }
        return released;
    }
}
