namespace PowerMeter.App.Services;

/// <summary>
/// One live Power Meter per Windows session. The station takes a single BLE connection, so a second
/// copy would only fight the first for it; instead the second copy asks the first to show its
/// window — it may be hidden in the tray — and exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\GrowattPowerMeter.Instance";
    private const string ShowSignalName = @"Local\GrowattPowerMeter.Show";

    private readonly Mutex mutex;
    private readonly EventWaitHandle showSignal;
    private RegisteredWaitHandle? registration;

    private SingleInstance(Mutex mutex, EventWaitHandle showSignal)
    {
        this.mutex = mutex;
        this.showSignal = showSignal;
    }

    /// <summary>The claim for this process, or null after telling the running copy to show itself.</summary>
    public static SingleInstance? Claim()
    {
        Mutex mutex = new(initiallyOwned: true, MutexName, out bool createdNew);
        EventWaitHandle showSignal = new(initialState: false, EventResetMode.AutoReset, ShowSignalName);
        if (createdNew)
        {
            return new SingleInstance(mutex, showSignal);
        }

        showSignal.Set();
        showSignal.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <summary>Calls <paramref name="show"/> on a pool thread whenever another copy is started.</summary>
    public void OnShowRequested(Action show)
    {
        ArgumentNullException.ThrowIfNull(show);
        registration = ThreadPool.RegisterWaitForSingleObject(
            showSignal, (_, _) => show(), state: null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        registration?.Unregister(null);
        showSignal.Dispose();
        mutex.Dispose();
    }
}
