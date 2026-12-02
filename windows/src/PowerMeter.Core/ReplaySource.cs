namespace PowerMeter.Core;

/// <summary>
/// Replays a recorded capture as if the station were sending it, at the recorded spacing. Lets the
/// whole UI be built and demonstrated without the device — and the station only accepts one BLE
/// connection at a time, so that matters more than usual here.
/// </summary>
public sealed class ReplaySource : ITelemetrySource, IDisposable
{
    private readonly IReadOnlyList<(TimeSpan Offset, byte[] Bytes)> chunks;
    private readonly bool loop;
    private readonly TimeProvider time;
    private CancellationTokenSource? running;

    public ReplaySource(string path, bool loop = false, TimeProvider? timeProvider = null)
    {
        chunks = Read(path);
        this.loop = loop;
        time = timeProvider ?? TimeProvider.System;
        Name = Path.GetFileNameWithoutExtension(path);
    }

    public event EventHandler<TelemetryBytes>? BytesReceived;

    public event EventHandler<ConnectionState>? ConnectionChanged;

    public event EventHandler<string>? DeviceNameChanged;

    public ConnectionState Connection { get; private set; } = ConnectionState.Starting;

    /// <summary>The capture's file name, shown instead of a device name so a replay is never mistaken for live data.</summary>
    public string Name { get; }

    public int ChunkCount => chunks.Count;

    public TimeSpan Duration => chunks.Count == 0 ? TimeSpan.Zero : chunks[^1].Offset;

    public void Start()
    {
        if (running is not null)
        {
            return;
        }

        running = new CancellationTokenSource();
        SetConnection(ConnectionState.Connected);
        DeviceNameChanged?.Invoke(this, $"Replay: {Name}");
        _ = PumpAsync(running.Token);
    }

    public void Release()
    {
        Stop();
        SetConnection(ConnectionState.Released);
    }

    public void Reconnect() => Start();

    /// <summary>
    /// Pushes every chunk at once, stamped with its recorded time. Tests use this so a two-minute
    /// capture drives the store in milliseconds, deterministically and with no timers.
    /// </summary>
    public void ReplayImmediately()
    {
        SetConnection(ConnectionState.Connected);
        DeviceNameChanged?.Invoke(this, $"Replay: {Name}");
        DateTimeOffset start = DateTimeOffset.UnixEpoch;
        foreach ((TimeSpan offset, byte[] bytes) in chunks)
        {
            BytesReceived?.Invoke(this, new TelemetryBytes(bytes, start + offset));
        }
    }

    public void Dispose() => Stop();

    private void Stop()
    {
        running?.Cancel();
        running?.Dispose();
        running = null;
    }

    private async Task PumpAsync(CancellationToken token)
    {
        try
        {
            do
            {
                DateTimeOffset start = time.GetUtcNow();
                foreach ((TimeSpan offset, byte[] bytes) in chunks)
                {
                    TimeSpan wait = start + offset - time.GetUtcNow();
                    if (wait > TimeSpan.Zero)
                    {
                        await Task.Delay(wait, time, token).ConfigureAwait(false);
                    }

                    BytesReceived?.Invoke(this, new TelemetryBytes(bytes, time.GetUtcNow()));
                }
            }
            while (loop && !token.IsCancellationRequested);
        }
        catch (OperationCanceledException)
        {
            // Stop() or Release() asked for it.
        }
    }

    private void SetConnection(ConnectionState state)
    {
        if (Connection == state)
        {
            return;
        }

        Connection = state;
        ConnectionChanged?.Invoke(this, state);
    }

    private static List<(TimeSpan Offset, byte[] Bytes)> Read(string path)
    {
        List<(DateTimeOffset At, byte[] Bytes)> rows = [];
        foreach (string line in File.ReadLines(path))
        {
            if (line.Trim().Length == 0)
            {
                continue;
            }

            if (!FrameLog.TryParseLine(line, out DateTimeOffset at, out byte[] bytes))
            {
                throw new InvalidDataException($"{path}: malformed capture line: {line}");
            }

            rows.Add((at, bytes));
        }

        DateTimeOffset start = rows.Count > 0 ? rows[0].At : DateTimeOffset.UnixEpoch;
        return [.. rows.Select(row => (row.At - start, row.Bytes))];
    }
}
