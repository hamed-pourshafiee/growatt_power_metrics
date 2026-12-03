using PowerMeter.App.Services;
using Velopack;

namespace PowerMeter.App;

/// <summary>
/// The entry point, ahead of WPF's generated one: Velopack re-runs the exe with install, update and
/// uninstall hooks, and has to get them back before any window, tray icon or Bluetooth work starts.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build()
            // One identity for the process, the Start menu shortcut and the toasts.
            .SetAppUserModelId(Notifier.AppId)
            .OnBeforeUninstallFastCallback(_ => Uninstaller.RemoveTraces())
            .Run();

        App app = new();
        app.InitializeComponent();
        app.Run();
    }
}
