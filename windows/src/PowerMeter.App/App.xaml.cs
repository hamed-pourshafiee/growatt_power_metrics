using System.IO;
using System.Windows;
using Microsoft.Extensions.Logging;
using PowerMeter.App.Ble;
using PowerMeter.App.Services;
using PowerMeter.App.Views;
using PowerMeter.Core;

namespace PowerMeter.App;

public partial class App : Application
{
    private ILoggerFactory? loggerFactory;
    private ITelemetrySource? source;
    private TelemetryStore? store;
    private FrameRecorder? recorder;

    /// <summary>
    /// <c>PowerMeter.exe --replay path\to\capture.tsv [--loop]</c> drives the whole UI from a
    /// recording, so it can be built and demonstrated with the station switched off — which matters
    /// because the station only accepts one BLE connection at a time.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e?.Args ?? [];

        loggerFactory = LoggerFactory.Create(builder => builder
            .SetMinimumLevel(LogLevel.Debug)
            .AddProvider(new FileLoggerProvider(LogLevel.Debug)));
        ILogger log = loggerFactory.CreateLogger("startup");

        AppSettings settings = AppSettings.Load(log);

        try
        {
            source = CreateSource(args, settings, log);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            log.LogError(error, "Could not start the telemetry source");
            MessageBox.Show(error.Message, "Power Meter", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        ITelemetrySource onUiThread = new DispatcherSource(source, Dispatcher);
        store = new TelemetryStore(onUiThread, loggerFactory.CreateLogger<TelemetryStore>())
        {
            CapacityWh = settings.CapacityWh,
        };

        recorder = new FrameRecorder(loggerFactory.CreateLogger<FrameRecorder>());
        store.RawBytesReceived += (_, received) => recorder.Write(received);

        Window window = args.Contains("--debug-window", StringComparer.OrdinalIgnoreCase)
            ? new DebugWindow(store)
            : new MainWindow(store, recorder, settings);
        window.Show();
        store.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        recorder?.Dispose();
        store?.Dispose();
        (source as IDisposable)?.Dispose();
        loggerFactory?.Dispose();
        base.OnExit(e);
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
        bool loop = args.Contains("--loop", StringComparer.OrdinalIgnoreCase);
        log.LogInformation("Replaying {Path}{Loop}", path, loop ? " on a loop" : string.Empty);
        return new ReplaySource(path, loop);
    }
}
