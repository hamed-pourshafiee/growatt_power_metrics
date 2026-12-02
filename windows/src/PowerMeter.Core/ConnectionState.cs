namespace PowerMeter.Core;

public enum ConnectionState
{
    Starting,
    BluetoothOff,
    Unauthorized,
    Scanning,
    Connecting,
    Connected,
    Released,
}

public static class ConnectionStates
{
    /// <summary>The wording the macOS app shows, verbatim.</summary>
    public static string Label(this ConnectionState state) => state switch
    {
        ConnectionState.Starting => "Starting",
        ConnectionState.BluetoothOff => "Bluetooth is off",
        ConnectionState.Unauthorized => "Bluetooth not allowed",
        ConnectionState.Scanning => "Searching",
        ConnectionState.Connecting => "Waiting for device",
        ConnectionState.Connected => "Connected",
        ConnectionState.Released => "Released for Android app",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };
}
