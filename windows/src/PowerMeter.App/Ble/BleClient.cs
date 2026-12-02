using Microsoft.Extensions.Logging;
using PowerMeter.App.Services;
using PowerMeter.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Radios;

namespace PowerMeter.App.Ble;

/// <summary>
/// WinRT central for the power station: finds it, connects, subscribes to 0xABF1 and hands every
/// notification's bytes on. Read-only — the only write it ever performs is the CCCD descriptor that
/// turns notifications on, which is the standard way to subscribe and is not a write to 0xABF1.
/// </summary>
/// <remarks>
/// The device, service, characteristic and session are held in fields on purpose: if WinRT objects
/// are collected, ValueChanged silently stops firing.
/// </remarks>
public sealed partial class BleClient : ITelemetrySource, IDisposable
{
    public const string NamePrefix = "YIchu";

    private static readonly Guid ServiceUuid = new("0000abf0-0000-1000-8000-00805f9b34fb");
    private static readonly Guid CharacteristicUuid = new("0000abf1-0000-1000-8000-00805f9b34fb");
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ScanReportInterval = TimeSpan.FromSeconds(30);

    private readonly ILogger logger;
    private readonly AppSettings settings;
    private readonly SemaphoreSlim gate = new(1, 1);

    private BluetoothLEAdvertisementWatcher? watcher;
    private BluetoothLEDevice? device;
    private GattDeviceService? service;
    private GattCharacteristic? characteristic;
    private GattSession? session;
    private Radio? radio;
    private TimeSpan backoff = FirstBackoff;
    private bool released;
    private bool disposed;
    private int advertsHeard;
    private DateTimeOffset lastScanReport;

    public BleClient(AppSettings settings, ILogger<BleClient> logger)
    {
        this.settings = settings;
        this.logger = logger;
    }

    public event EventHandler<TelemetryBytes>? BytesReceived;

    public event EventHandler<ConnectionState>? ConnectionChanged;

    public event EventHandler<string>? DeviceNameChanged;

    public ConnectionState Connection { get; private set; } = ConnectionState.Starting;

    public void Start() => _ = StartAsync();

    public void Release()
    {
        released = true;
        logger.LogInformation("Releasing the station so the Android app can connect");
        _ = TearDownAsync(ConnectionState.Released);
    }

    public void Reconnect()
    {
        released = false;
        backoff = FirstBackoff;
        _ = StartAsync();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        _ = TearDownAsync(Connection);
        gate.Dispose();
    }

    private async Task StartAsync()
    {
        if (!await WatchRadioAsync().ConfigureAwait(false))
        {
            return;
        }

        if (settings.DeviceAddress is { } remembered)
        {
            BluetoothAddressType type = (BluetoothAddressType)settings.DeviceAddressType;
            logger.LogInformation("Trying the remembered station at {Address:X12} ({Type})", remembered, type);
            if (await ConnectAsync(remembered, type).ConfigureAwait(false))
            {
                return;
            }
        }

        StartWatching();
    }

    /// <summary>Reports "Bluetooth is off" and reconnects when the radio comes back.</summary>
    private async Task<bool> WatchRadioAsync()
    {
        BluetoothAdapter? adapter = await BluetoothAdapter.GetDefaultAsync();
        if (adapter is null)
        {
            logger.LogError("No Bluetooth adapter found");
            SetConnection(ConnectionState.Unauthorized);
            return false;
        }

        if (!adapter.IsLowEnergySupported)
        {
            logger.LogError("The Bluetooth adapter has no Low Energy support");
            SetConnection(ConnectionState.Unauthorized);
            return false;
        }

        if (radio is null)
        {
            radio = await adapter.GetRadioAsync();
            if (radio is not null)
            {
                radio.StateChanged += OnRadioStateChanged;
            }
        }

        if (radio is not null && radio.State != RadioState.On)
        {
            logger.LogWarning("Bluetooth radio is {State}", radio.State);
            SetConnection(ConnectionState.BluetoothOff);
            return false;
        }

        return true;
    }

    private void OnRadioStateChanged(Radio sender, object args)
    {
        if (released || disposed)
        {
            return;
        }

        if (sender.State == RadioState.On)
        {
            logger.LogInformation("Bluetooth radio came back on; reconnecting");
            _ = StartAsync();
        }
        else
        {
            SetConnection(ConnectionState.BluetoothOff);
        }
    }

    private void StartWatching()
    {
        if (watcher is not null)
        {
            return;
        }

        // The station advertises 0x1811, not 0xABF0, and its name may arrive only in the scan
        // response, so scan actively and match by name rather than filtering by service.
        watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += OnAdvertisementReceived;
        watcher.Stopped += OnWatcherStopped;
        advertsHeard = 0;
        lastScanReport = DateTimeOffset.Now;
        watcher.Start();
        logger.LogInformation("Scanning for a device named {Prefix}*", NamePrefix);
        SetConnection(ConnectionState.Scanning);
    }

    private void StopWatching()
    {
        if (watcher is null)
        {
            return;
        }

        watcher.Received -= OnAdvertisementReceived;
        watcher.Stopped -= OnWatcherStopped;
        watcher.Stop();
        watcher = null;
    }

    private async void OnAdvertisementReceived(
        BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        string name = args.Advertisement.LocalName;
        if (released || disposed)
        {
            return;
        }

        if (!name.StartsWith(NamePrefix, StringComparison.Ordinal))
        {
            ReportScanProgress();
            return;
        }

        logger.LogInformation(
            "Found {Name} at {Address:X12}, {Rssi} dBm", name, args.BluetoothAddress, args.RawSignalStrengthInDBm);
        StopWatching();

        settings.DeviceAddress = args.BluetoothAddress;
        settings.DeviceAddressType = (int)args.BluetoothAddressType;
        settings.DeviceName = name;
        settings.Save(logger);
        DeviceNameChanged?.Invoke(this, name);

        if (!await ConnectAsync(args.BluetoothAddress, args.BluetoothAddressType).ConfigureAwait(false))
        {
            await RetryLaterAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// While searching, says every 30 s how many advertisements the radio has heard, so the log tells
    /// "the station isn't advertising" (another central holds it, or it's out of range) apart from
    /// "the scanner isn't working".
    /// </summary>
    private void ReportScanProgress()
    {
        int heard = Interlocked.Increment(ref advertsHeard);
        DateTimeOffset now = DateTimeOffset.Now;
        if (now - lastScanReport < ScanReportInterval)
        {
            return;
        }

        lastScanReport = now;
        logger.LogInformation(
            "Still searching: heard {Count} advertisements, none from a {Prefix}* device. If the Android "
            + "or macOS app is connected, the station stops advertising until it is released.",
            heard, NamePrefix);
    }

    /// <summary>
    /// Windows can abort a scan on its own (radio turned off, adapter reset). Without this the app
    /// would sit on "Searching" forever.
    /// </summary>
    private async void OnWatcherStopped(
        BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
    {
        if (!ReferenceEquals(sender, watcher) || released || disposed)
        {
            return;
        }

        logger.LogWarning("The Bluetooth scan stopped unexpectedly: {Error}", args.Error);
        sender.Received -= OnAdvertisementReceived;
        sender.Stopped -= OnWatcherStopped;
        watcher = null;
        await RetryLaterAsync().ConfigureAwait(false);
    }

    private async Task RetryLaterAsync()
    {
        TimeSpan wait = backoff;
        backoff = backoff >= MaxBackoff ? MaxBackoff : backoff * 2;
        logger.LogInformation("Retrying in {Seconds} s", wait.TotalSeconds);
        await Task.Delay(wait).ConfigureAwait(false);
        if (!released && !disposed)
        {
            await StartAsync().ConfigureAwait(false);
        }
    }

    private void SetConnection(ConnectionState state)
    {
        if (Connection == state)
        {
            return;
        }

        logger.LogInformation("Connection: {From} → {To}", Connection.Label(), state.Label());
        Connection = state;
        ConnectionChanged?.Invoke(this, state);
    }
}
