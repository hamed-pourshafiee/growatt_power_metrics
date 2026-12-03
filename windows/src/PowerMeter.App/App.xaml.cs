using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Extensions.Logging;
using PowerMeter.App.Ble;
using PowerMeter.App.Services;
using PowerMeter.App.Tray;
using PowerMeter.App.Views;
using PowerMeter.Core;

namespace PowerMeter.App;

public partial class App : Application
{
    private ILoggerFactory? loggerFactory;
    private ITelemetrySource? source;
    private TelemetryStore? store;
    private FrameRecorder? recorder;
    private TrayController? tray;
    private SingleInstance? instance;
    private ThemeService? theme;

    /// <summary>
    /// <c>PowerMeter.exe [--minimized] [--replay path\to\capture.tsv [--loop]] [--debug-window]</c>.
    /// <c>--replay</c> drives the whole UI from a recording, so it can be built and demonstrated with
    /// the station switched off — which matters because the station only accepts one BLE connection
    /// at a time. <c>--minimized</c> starts in the tray, as Launch at Login will.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e?.Args ?? [];

        // Only the live app is single-instance: a --replay copy never touches Bluetooth.
        if (!HasFlag(args, "--replay"))
        {
            instance = SingleInstance.Claim();
            if (instance is null)
            {
                Shutdown(0);
                return;
            }
        }

        // The tray, not the window, keeps the app alive; only Quit ends it.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        loggerFactory = LoggerFactory.Create(builder => builder
            .SetMinimumLevel(LogLevel.Debug)
            .AddProvider(new FileLoggerProvider(LogLevel.Debug)));
        ILogger log = loggerFactory.CreateLogger("startup");
        AppSettings settings = AppSettings.Load(log);

        // Before any window exists, so none of them flashes the wrong theme.
        theme = new ThemeService(loggerFactory.CreateLogger<ThemeService>());
        theme.Apply(settings.Theme);

        if (!TryCreatePipeline(args, settings, log))
        {
            return;
        }

        if (HasFlag(args, "--debug-window"))
        {
            DebugWindow debug = new(store!);
            debug.Closed += (_, _) => Shutdown();
            debug.Show();
        }
        else
        {
            ShowShell(args, settings, log);
        }

        store!.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        tray?.Dispose();
        recorder?.Dispose();
        store?.Dispose();
        (source as IDisposable)?.Dispose();
        loggerFactory?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Contains(flag, StringComparer.OrdinalIgnoreCase);

    /// <summary>Source → store → recorder. False, after telling the user, if the source can't start.</summary>
    private bool TryCreatePipeline(string[] args, AppSettings settings, ILogger log)
    {
        ILoggerFactory loggers = loggerFactory!;
        try
        {
            source = CreateSource(args, settings, log);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            log.LogError(error, "Could not start the telemetry source");
            MessageBox.Show(error.Message, "Power Meter", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return false;
        }

        ITelemetrySource onUiThread = new DispatcherSource(source, Dispatcher);
        store = new TelemetryStore(onUiThread, loggers.CreateLogger<TelemetryStore>())
        {
            CapacityWh = settings.CapacityWh,
        };

        FrameRecorder frames = new(loggers.CreateLogger<FrameRecorder>());
        recorder = frames;
        store.RawBytesReceived += (_, received) => frames.Write(received);
        return true;
    }

    /// <summary>
    /// Toasts for the store's alerts (a click opens the window), the tray icon, and the window
    /// unless asked to start hidden. If the tray icon can't be made,
    /// the window always shows and closing it quits, so the app is never running out of reach.
    /// </summary>
    private void ShowShell(string[] args, AppSettings settings, ILogger log)
    {
        TelemetryStore live = store!;
        ILoggerFactory loggers = loggerFactory!;
        Notifier notifier = new(settings, loggers.CreateLogger<Notifier>());
        live.AlertRaised += (_, alert) => notifier.Post(alert, live.HoursRemaining);

        // Fix an autostart entry left pointing at a moved copy before anything else reads it.
        LaunchAtLogin launch = new(loggers.CreateLogger<LaunchAtLogin>());
        launch.RepairIfMoved();

        Updater updater = new(loggers.CreateLogger<Updater>());
        AppCommands commands = new(live, recorder!, settings, new SettingsServices(notifier, launch, theme, updater));
        updater.ExitRequested += (_, _) => commands.Quit();
        updater.Start();
        notifier.Activated += (_, _) => Dispatcher.InvokeAsync(commands.ShowMainWindow);
        try
        {
            tray = new TrayController(commands, loggers.CreateLogger<TrayController>());
        }
        catch (Exception error) when (error is InvalidOperationException or ExternalException)
        {
            log.LogError(error, "Could not create the tray icon; showing the window instead");
            commands.CloseHidesToTray = false;
        }

        bool startHidden = settings.StartMinimised || HasFlag(args, "--minimized");
        log.LogInformation("Starting {Mode}", startHidden ? "in the tray" : "with the window open");
        if (!startHidden || tray is null)
        {
            commands.ShowMainWindow();
        }

        instance?.OnShowRequested(() => Dispatcher.InvokeAsync(commands.ShowMainWindow));
    }

    private ITelemetrySource CreateSource(string[] args, AppSettings settings, ILogger log)
    {
        int index = Array.FindIndex(args, argument => argument.Equals("--replay", StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            return new BleClient(settings, loggerFactory!.CreateLogger<BleClient>());
        }

        if (index + 1 >= args.Length)
        {
            throw new InvalidDataException("--replay needs the path to a capture .tsv file.");
        }

        string path = args[index + 1];
        bool loop = HasFlag(args, "--loop");
        log.LogInformation("Replaying {Path}{Loop}", path, loop ? " on a loop" : string.Empty);
        return new ReplaySource(path, loop);
    }
}
