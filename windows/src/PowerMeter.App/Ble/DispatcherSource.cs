using System.Windows.Threading;
using PowerMeter.Core;

namespace PowerMeter.App.Ble;

/// <summary>
/// Wraps a telemetry source so its events arrive on the UI thread. WinRT raises ValueChanged on a
/// thread-pool thread and the replay timer does the same, while the store is deliberately not
/// thread-safe, so every source goes through this on the way to the view model.
/// </summary>
public sealed class DispatcherSource : ITelemetrySource, IDisposable
{
    private readonly ITelemetrySource inner;
    private readonly Dispatcher dispatcher;

    public DispatcherSource(ITelemetrySource inner, Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(inner);
        this.inner = inner;
        this.dispatcher = dispatcher;
        inner.BytesReceived += (sender, value) => Marshal(() => BytesReceived?.Invoke(this, value));
        inner.ConnectionChanged += (sender, value) => Marshal(() => ConnectionChanged?.Invoke(this, value));
        inner.DeviceNameChanged += (sender, value) => Marshal(() => DeviceNameChanged?.Invoke(this, value));
    }

    public event EventHandler<TelemetryBytes>? BytesReceived;

    public event EventHandler<ConnectionState>? ConnectionChanged;

    public event EventHandler<string>? DeviceNameChanged;

    public ConnectionState Connection => inner.Connection;

    public void Start() => inner.Start();

    public void Release() => inner.Release();

    public void Reconnect() => inner.Reconnect();

    public void Dispose() => (inner as IDisposable)?.Dispose();

    private void Marshal(Action action)
    {
        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
