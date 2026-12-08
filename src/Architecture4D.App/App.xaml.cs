using System.Windows;
using System.Windows.Threading;

namespace Architecture4D.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // A failed command must not take the user's unsaved model with it: report and carry on.
        DispatcherUnhandledException += (_, ev) =>
        {
            MessageBox.Show(ev.Exception.Message, "Architecture 4D", MessageBoxButton.OK, MessageBoxImage.Warning);
            ev.Handled = true;
        };
        base.OnStartup(e);
    }
}
