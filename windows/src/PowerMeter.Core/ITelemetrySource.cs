namespace PowerMeter.Core;

/// <summary>One BLE notification's bytes, with the moment they arrived.</summary>
public readonly record struct TelemetryBytes(byte[] Bytes, DateTimeOffset At);

/// <summary>
/// Where readings come from: the real station (BleClient) or a recording (ReplaySource). The store
/// is written against this alone, so the whole UI can run from a capture with the station switched
/// off or in someone else's hands.
/// </summary>
public interface ITelemetrySource
{
    event EventHandler<TelemetryBytes>? BytesReceived;

    event EventHandler<ConnectionState>? ConnectionChanged;

    event EventHandler<string>? DeviceNameChanged;

    ConnectionState Connection { get; }

    void Start();

    /// <summary>Disconnect and stop reconnecting, so the Android app can take the single BLE slot.</summary>
    void Release();

    void Reconnect();
}
