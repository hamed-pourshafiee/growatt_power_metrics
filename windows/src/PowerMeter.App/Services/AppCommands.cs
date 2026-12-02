using System.Windows;
using PowerMeter.App.Views;
using PowerMeter.Core;

namespace PowerMeter.App.Services;

/// <summary>
/// The actions the main window, the tray flyout and the tray menu share, and the main window's
/// lifecycle: closing the window hides it to the tray, and only <see cref="Quit"/> ends the app —
/// it has to keep running in the background to catch an outage.
/// </summary>
public sealed class AppCommands
{
    private readonly AppSettings settings;
    private readonly Notifier? notifier;
    private readonly LaunchAtLogin? launch;
    private MainWindow? window;
    private bool quitting;

    public AppCommands(
        TelemetryStore store, FrameRecorder recorder, AppSettings settings, Notifier? notifier, LaunchAtLogin? launch)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(settings);
        Store = store;
        Recorder = recorder;
        this.settings = settings;
        this.notifier = notifier;
        this.launch = launch;
    }

    /// <summary>Raised after the recording or release state changes, whichever surface changed it.</summary>
    public event EventHandler? Changed;

    public TelemetryStore Store { get; }

    public FrameRecorder Recorder { get; }

    /// <summary>False when there is no tray icon to come back from: then closing the window quits.</summary>
    public bool CloseHidesToTray { get; set; } = true;

    public void ShowMainWindow()
    {
        window ??= CreateWindow();
        if (!window.IsVisible)
        {
            window.Show();
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    public void ToggleRelease()
    {
        Store.ToggleRelease();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleRecording()
    {
        if (Recorder.IsRecording)
        {
            Recorder.Stop();
        }
        else
        {
            Recorder.Start();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Owned by the main window when it is showing, centred on screen when opened from the tray.</summary>
    public void OpenSettings()
    {
        SettingsDialog dialog = new(settings, notifier, launch);
        if (window is { IsVisible: true })
        {
            dialog.Owner = window;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        if (dialog.ShowDialog() == true)
        {
            Store.CapacityWh = settings.CapacityWh;
        }
    }

    public void Quit()
    {
        quitting = true;
        Application.Current.Shutdown();
    }

    private MainWindow CreateWindow()
    {
        MainWindow created = new(Store, Recorder, this);
        created.Closing += (_, e) =>
        {
            if (quitting)
            {
                return;
            }

            if (CloseHidesToTray)
            {
                e.Cancel = true;
                created.Hide();
            }
            else
            {
                quitting = true;
                created.Dispatcher.InvokeAsync(() => Application.Current.Shutdown());
            }
        };
        return created;
    }
}
