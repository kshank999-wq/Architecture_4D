using System.Windows;
using System.Windows.Threading;

namespace Architecture4D.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // --smoke <folder>: the run-time smoke test (see MainWindow.Smoke.cs)
        int at = Array.IndexOf(e.Args, "--smoke");
        if (at >= 0) Architecture4D.App.MainWindow.SmokeFolder = at + 1 < e.Args.Length ? e.Args[at + 1] : "smoke";
        // A failed command must not take the user's unsaved model with it: report and carry on.
        DispatcherUnhandledException += (_, ev) =>
        {
            if (Architecture4D.App.MainWindow.SmokeFolder != null)
            {
                (Current.MainWindow as MainWindow)?.SmokeUnhandled(ev.Exception);
                ev.Handled = true;
                return;
            }
            MessageBox.Show(ev.Exception.Message, "Architecture 4D", MessageBoxButton.OK, MessageBoxImage.Warning);
            ev.Handled = true;
        };
        // The licence check, before the main window exists (Licensing/LicenceGate.cs). It may show a
        // window of its own, and closing that must not end the application before the main window is
        // made, so the application is held open explicitly while it runs. Debug builds, builds without
        // the public key and the smoke run skip it (Core/Licensing/LicenceConfig.cs).
        if (Architecture4D.App.MainWindow.SmokeFolder != null) Core.Licensing.LicenceConfig.Suspended = true;
        var shutdownMode = ShutdownMode;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (!Licensing.LicenceGate.Check())
        {
            Shutdown();
            return;
        }
        ShutdownMode = shutdownMode;

        base.OnStartup(e);
    }
}
