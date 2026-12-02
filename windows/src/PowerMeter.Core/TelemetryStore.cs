using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace PowerMeter.Core;

/// <summary>One sample on the history chart.</summary>
public readonly record struct HistoryPoint(DateTimeOffset At, int? InputW, int? OutputW, int? BatteryPercent);

/// <summary>How the battery reads at a glance; the UI maps these to colours.</summary>
public enum BatteryLevel
{
    Healthy,
    Warning,
    Critical,
}

/// <summary>
/// The app's single source of truth: owns a telemetry source and turns its bytes into telemetry,
/// power state, a runtime estimate and alerts. Deliberately free of WPF and WinRT so it can be
/// driven from a recording in tests.
/// </summary>
/// <remarks>Not thread-safe: callers marshal source callbacks onto the UI thread first.</remarks>
public sealed partial class TelemetryStore : ObservableBase, IDisposable
{
    private static readonly TimeSpan ProblemReportInterval = TimeSpan.FromSeconds(60);

    /// <summary>How much history the chart shows, kept in memory only.</summary>
    public static readonly TimeSpan HistoryWindow = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan HistoryInterval = TimeSpan.FromSeconds(1);

    private readonly ITelemetrySource source;
    private readonly ILogger logger;
    private readonly AlertPolicy alertPolicy = new();
    private readonly RuntimeEstimator runtime = new();
    private readonly PowerStateMachine powerState = new();

    private readonly List<HistoryPoint> history = [];
    private DateTimeOffset lastHistoryPoint = DateTimeOffset.MinValue;

    private FrameStream stream = new();
    private TelemetryDecoder decoder = new();
    private int malformedFrames;
    private int reportedProblems;
    private DateTimeOffset lastProblemReport;

    private Telemetry telemetry = new();
    private ConnectionState connection = ConnectionState.Starting;
    private PowerSource powerSource = PowerSource.Unknown;
    private double? hoursRemaining;
    private string deviceName = "INFINITY 1000";

    public TelemetryStore(ITelemetrySource source, ILogger<TelemetryStore>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        this.source = source;
        this.logger = logger ?? NullLogger<TelemetryStore>.Instance;
        connection = source.Connection;
        source.BytesReceived += OnBytesReceived;
        source.ConnectionChanged += OnConnectionChanged;
        source.DeviceNameChanged += OnDeviceNameChanged;
    }

    /// <summary>Raised for each alert the policy decides on; the app turns these into toasts.</summary>
    public event EventHandler<PowerAlert>? AlertRaised;

    /// <summary>Every notification's raw bytes, for the frame recorder.</summary>
    public event EventHandler<TelemetryBytes>? RawBytesReceived;

    /// <summary>Raised once a second with a fresh chart sample, after old ones have been dropped.</summary>
    public event EventHandler<HistoryPoint>? HistoryAppended;

    /// <summary>The last <see cref="HistoryWindow"/> of readings, oldest first.</summary>
    public IReadOnlyList<HistoryPoint> History => history;

    public Telemetry Telemetry
    {
        get => telemetry;
        private set
        {
            if (SetProperty(ref telemetry, value))
            {
                RaiseDerived();
            }
        }
    }

    public ConnectionState Connection
    {
        get => connection;
        private set
        {
            if (SetProperty(ref connection, value))
            {
                Raise(nameof(IsReleased));
                RaiseDerived();
            }
        }
    }

    public PowerSource PowerSource
    {
        get => powerSource;
        private set
        {
            if (SetProperty(ref powerSource, value))
            {
                RaiseDerived();
            }
        }
    }

    public double? HoursRemaining
    {
        get => hoursRemaining;
        private set
        {
            if (SetProperty(ref hoursRemaining, value))
            {
                RaiseDerived();
            }
        }
    }

    public string DeviceName
    {
        get => deviceName;
        private set => SetProperty(ref deviceName, value);
    }

    /// <summary>Battery capacity used for the time-left estimate; the Settings page writes it.</summary>
    public double CapacityWh { get; set; } = CapacitySetting.DefaultWh;

    public bool IsReleased => Connection == ConnectionState.Released;

    public void Start() => source.Start();

    public void ToggleRelease()
    {
        if (IsReleased)
        {
            source.Reconnect();
        }
        else
        {
            source.Release();
        }
    }

    public void Dispose()
    {
        source.BytesReceived -= OnBytesReceived;
        source.ConnectionChanged -= OnConnectionChanged;
        source.DeviceNameChanged -= OnDeviceNameChanged;
    }

    private void OnBytesReceived(object? sender, TelemetryBytes received)
    {
        RawBytesReceived?.Invoke(this, received);
        foreach (Frame frame in stream.Append(received.Bytes))
        {
            DecodeOutcome outcome = decoder.Apply(frame, received.At);
            if (outcome.Kind == DecodeOutcomeKind.Malformed)
            {
                malformedFrames++;
                logger.LogDebug("Malformed frame 0x{Type:X2}: {Reason}", frame.Type, outcome.Reason);
            }
            else if (outcome.Kind == DecodeOutcomeKind.Decoded && frame.Type == FrameType.Battery)
            {
                BatteryUpdated(received.At);
            }
        }

        Telemetry = decoder.Telemetry;
        AppendHistory(received.At);
        ReportProblemsIfDue(received.At);
    }

    private void BatteryUpdated(DateTimeOffset now)
    {
        Telemetry current = decoder.Telemetry;
        if (current.BatteryCurrentA is not { } amps)
        {
            return;
        }

        PowerSource = powerState.Update(amps, current.InputACW, now);
        if (current.BatteryPowerW is { } watts)
        {
            runtime.Add(watts, now);
        }

        HoursRemaining = PowerSource == PowerSource.Battery && current.BatteryPercent is { } percent
            ? runtime.HoursRemaining(percent, CapacityWh)
            : null;

        foreach (PowerAlert alert in alertPolicy.Evaluate(PowerSource, current.BatteryPercent))
        {
            logger.LogInformation("Alert: {Alert}", alert);
            AlertRaised?.Invoke(this, alert);
        }
    }

    /// <summary>
    /// One sample a second at most — the station sends four frames a second, and half an hour of
    /// those would be 7 000 points for a chart a few hundred pixels wide.
    /// </summary>
    private void AppendHistory(DateTimeOffset now)
    {
        if (now - lastHistoryPoint < HistoryInterval || Telemetry.UpdatedAt is null)
        {
            return;
        }

        lastHistoryPoint = now;
        HistoryPoint point = new(now, Telemetry.InputTotalW, Telemetry.OutputTotalW, Telemetry.BatteryPercent);
        history.Add(point);
        history.RemoveAll(old => now - old.At > HistoryWindow);
        HistoryAppended?.Invoke(this, point);
    }

    private void OnConnectionChanged(object? sender, ConnectionState state)
    {
        Connection = state;
        if (state == ConnectionState.Connected)
        {
            return;
        }

        // Readings stop: forget partial frames and the debounce, but keep the last telemetry on screen.
        stream = new FrameStream();
        powerState.Reset();
        runtime.Reset();
        PowerSource = PowerSource.Unknown;
        HoursRemaining = null;
    }

    private void OnDeviceNameChanged(object? sender, string name) => DeviceName = DisplayName(name);

    /// <summary>Logs bad frames at most once a minute, so a firmware mismatch doesn't flood the log.</summary>
    private void ReportProblemsIfDue(DateTimeOffset now)
    {
        if (now - lastProblemReport < ProblemReportInterval)
        {
            return;
        }

        lastProblemReport = now;
        int total = stream.RejectedFrames + malformedFrames;
        if (total <= reportedProblems)
        {
            return;
        }

        logger.LogWarning(
            "Bad frames so far: {Rejected} failed checksum, {Malformed} malformed, {Skipped} bytes skipped",
            stream.RejectedFrames,
            malformedFrames,
            stream.SkippedBytes);
        reportedProblems = total;
    }
}
