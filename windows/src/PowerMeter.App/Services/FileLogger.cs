using System.IO;
using Microsoft.Extensions.Logging;

namespace PowerMeter.App.Services;

/// <summary>
/// A small rolling-file sink: one file per day in %LOCALAPPDATA%\PowerMeter\Logs, keeping the last
/// fortnight. Enough to diagnose a reconnect or a bad frame after the fact without a log framework.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const int KeepDays = 14;

    private readonly Lock gate = new();
    private readonly LogLevel minimum;

    public FileLoggerProvider(LogLevel minimum = LogLevel.Information)
    {
        this.minimum = minimum;
        Directory.CreateDirectory(LogDirectory);
        Prune();
    }

    public static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerMeter", "Logs");

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
    }

    private void Write(string line)
    {
        lock (gate)
        {
            try
            {
                File.AppendAllText(
                    Path.Combine(LogDirectory, $"powermeter-{DateTime.Now:yyyyMMdd}.log"), line);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down; the UI still shows what is happening.
                System.Diagnostics.Debug.WriteLine($"log write failed: {error.Message}");
            }
        }
    }

    private void Prune()
    {
        try
        {
            DateTime cutoff = DateTime.Now.AddDays(-KeepDays);
            foreach (string file in Directory.EnumerateFiles(LogDirectory, "powermeter-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"log prune failed: {error.Message}");
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= provider.minimum;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(formatter);
            string stamp = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", null);
            string short_ = category[(category.LastIndexOf('.') + 1)..];
            string line = $"{stamp} [{logLevel,-11}] {short_}: {formatter(state, exception)}";
            provider.Write(exception is null ? line + Environment.NewLine : $"{line}{Environment.NewLine}{exception}{Environment.NewLine}");
        }
    }
}
