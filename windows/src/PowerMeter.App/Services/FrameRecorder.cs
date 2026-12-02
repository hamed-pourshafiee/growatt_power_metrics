using System.IO;
using Microsoft.Extensions.Logging;
using PowerMeter.Core;

namespace PowerMeter.App.Services;

/// <summary>
/// Writes every BLE notification as <c>epoch TAB hex</c> to %LOCALAPPDATA%\PowerMeter\Logs, the same
/// format as scripts/protocol/ble_record.py and the macOS recorder, so analyze.py reads it. It is
/// how the remaining unmapped fields (the AC/USB switch states, the solar split) get captured.
/// </summary>
public sealed class FrameRecorder : IDisposable
{
    private readonly ILogger logger;
    private StreamWriter? writer;

    public FrameRecorder(ILogger<FrameRecorder> logger) => this.logger = logger;

    public static string Directory => FileLoggerProvider.LogDirectory;

    public string? CurrentFileName { get; private set; }

    public string? LastError { get; private set; }

    public bool IsRecording => writer is not null;

    /// <summary>Returns the file name being written, or null if it could not be started.</summary>
    public string? Start()
    {
        Stop();
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            string name = $"frames-{DateTime.Now:yyyyMMdd-HHmmss}.tsv";
            writer = new StreamWriter(Path.Combine(Directory, name), append: false) { AutoFlush = true };
            CurrentFileName = name;
            LastError = null;
            logger.LogInformation("Recording raw frames to {Path}", Path.Combine(Directory, name));
            return name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not start recording");
            LastError = $"Could not start recording: {error.Message}";
            return null;
        }
    }

    public void Write(TelemetryBytes received)
    {
        if (writer is null)
        {
            return;
        }

        try
        {
            writer.Write(FrameLog.FormatLine(received.Bytes, received.At));
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            logger.LogError(error, "Recording stopped");
            LastError = $"Recording stopped: {error.Message}";
            Stop();
        }
    }

    public void Stop()
    {
        writer?.Dispose();
        writer = null;
        CurrentFileName = null;
    }

    public void Dispose() => Stop();
}
