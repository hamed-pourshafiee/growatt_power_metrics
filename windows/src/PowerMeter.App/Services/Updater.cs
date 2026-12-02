using System.Reflection;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Sources;

namespace PowerMeter.App.Services;

/// <summary>
/// Finds and downloads new versions from the repository's GitHub releases, a minute after start and
/// every six hours after, without interrupting: Settings shows "ready" with a restart button, and a
/// downloaded update also applies by itself the next time the app starts. Only the installed app
/// updates; a development build reports its version and nothing else.
/// </summary>
public sealed class Updater
{
    /// <summary>Releases without a Windows feed (the macOS ones) are skipped by Velopack.</summary>
    public const string Repository = "https://github.com/hamed-pourshafiee/growatt_power_metrics";

    /// <summary>A folder or URL to update from instead of GitHub, for testing a release before publishing it.</summary>
    public const string SourceVariable = "POWERMETER_UPDATE_SOURCE";

    private static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    private readonly ILogger logger;
    private readonly UpdateManager manager;
    private readonly DispatcherTimer timer = new();
    private UpdateInfo? ready;

    public Updater(ILogger<Updater> logger)
    {
        this.logger = logger;
        string? custom = Environment.GetEnvironmentVariable(SourceVariable);
        manager = string.IsNullOrWhiteSpace(custom)
            ? new UpdateManager(new GithubSource(Repository, accessToken: null, prerelease: false))
            : new UpdateManager(custom);
        Version = manager.CurrentVersion?.ToString()
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "unknown";
        Status = IsInstalled
            ? "Checks for updates in the background."
            : "Development build. Updates come with the installed app.";
        logger.LogInformation(
            "Power Meter {Version}, {Kind}, updates from {Source}",
            Version, IsInstalled ? "installed" : "development build", custom ?? Repository);
    }

    /// <summary>Raised on the UI thread whenever <see cref="Status"/> or the buttons should change.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised after Velopack has been told to update: the app should quit now, and is restarted updated.</summary>
    public event EventHandler? ExitRequested;

    public string Version { get; }

    public bool IsInstalled => manager.IsInstalled;

    public bool IsBusy { get; private set; }

    public bool IsReady => ready is not null;

    public string Status { get; private set; }

    public void Start()
    {
        if (!IsInstalled)
        {
            return;
        }

        timer.Interval = FirstCheck;
        timer.Tick += async (_, _) =>
        {
            timer.Interval = Every;
            await CheckAsync().ConfigureAwait(true);
        };
        timer.Start();
    }

    public async Task CheckAsync()
    {
        if (!IsInstalled || IsBusy || ready is not null)
        {
            return;
        }

        SetStatus("Checking for updates…", busy: true);
        try
        {
            UpdateInfo? found = await manager.CheckForUpdatesAsync().ConfigureAwait(true);
            if (found is null)
            {
                logger.LogInformation("No update available");
                SetStatus($"Up to date. Last checked at {DateTime.Now:HH:mm}.", busy: false);
                return;
            }

            string version = found.TargetFullRelease.Version.ToString();
            SetStatus($"Downloading version {version}…", busy: true);
            await manager.DownloadUpdatesAsync(found).ConfigureAwait(true);
            ready = found;
            logger.LogInformation("Update {Version} downloaded and ready", version);
            SetStatus($"Version {version} is ready. Restart Power Meter to finish updating.", busy: false);
        }
        catch (Exception error)
        {
            // Velopack surfaces network, file and feed failures as many types; each is just "try later".
            logger.LogError(error, "Update check failed");
            SetStatus($"Could not check for updates: {error.Message}", busy: false);
        }
    }

    /// <summary>Velopack's updater waits for this process to exit, applies the update and starts the new version.</summary>
    public void RestartToUpdate()
    {
        if (ready is null)
        {
            return;
        }

        logger.LogInformation("Restarting to apply update {Version}", ready.TargetFullRelease.Version);
        manager.WaitExitThenApplyUpdates(ready.TargetFullRelease, silent: true, restart: true);
        ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    private void SetStatus(string status, bool busy)
    {
        Status = status;
        IsBusy = busy;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
