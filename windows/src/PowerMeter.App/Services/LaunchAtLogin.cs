using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace PowerMeter.App.Services;

/// <summary>
/// Starts Power Meter in the tray when the user signs in, through the per-user Run key: no admin
/// rights, and it is listed (and can be switched off) under Settings → Apps → Startup like any other
/// app. The registry, not settings.json, is the truth, because the user can change it from Windows.
/// </summary>
public sealed class LaunchAtLogin
{
    /// <summary>Matches the Velopack pack id; the uninstall hook must delete this value too.</summary>
    public const string ValueName = "GrowattPowerMeter";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private readonly ILogger logger;

    public LaunchAtLogin(ILogger<LaunchAtLogin> logger) => this.logger = logger;

    /// <summary>What Windows runs at sign-in: this copy, straight to the tray.</summary>
    public static string Command => $"\"{TargetPath()}\" --minimized";

    public bool IsRegistered => ReadCommand() is not null;

    /// <summary>
    /// True when the user switched Power Meter off under Settings → Apps → Startup or Task Manager.
    /// Windows records that beside the Run key (first byte odd = off) and then ignores our entry; the
    /// app reports it rather than overriding the user's choice.
    /// </summary>
    public bool IsTurnedOffInWindows
    {
        get
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                return key?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) == 1;
            }
            catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
            {
                logger.LogError(error, "Could not read Windows' startup approval for {Name}", ValueName);
                return false;
            }
        }
    }

    /// <summary>Turns it on or off. Returns a problem to show, or null.</summary>
    public string? Set(bool enabled)
    {
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
            {
                key.SetValue(ValueName, Command);
                logger.LogInformation("Launch at login on: {Command}", Command);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                logger.LogInformation("Launch at login off");
            }

            return null;
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not turn launch at login {State}", enabled ? "on" : "off");
            return $"Could not change Launch at Login: {error.Message}";
        }
    }

    /// <summary>Opens Settings → Apps → Startup. Returns a problem to show, or null.</summary>
    public string? OpenWindowsStartupSettings() => WindowsSettings.Open(WindowsSettings.StartupApps, logger);

    /// <summary>
    /// At startup: if the registered exe no longer exists (the app was moved), point the entry at this
    /// copy. An entry for another copy that still exists is left alone, so a dev build never takes
    /// over the installed app's autostart.
    /// </summary>
    public void RepairIfMoved()
    {
        if (ReadCommand() is not { } command)
        {
            return;
        }

        string path = ExePath(command);
        if (File.Exists(path))
        {
            return;
        }

        logger.LogWarning("Launch at login pointed at {Old}, which is gone; repointing it at {New}", path, Command);
        Set(true);
    }

    /// <summary>
    /// A framework-dependent build that finds .NET only through a DOTNET_ROOT set in its launching
    /// shell — the dev build — cannot start at sign-in, where Windows sets no such variable. Null when
    /// this copy will start fine (self-contained, machine-wide .NET, or a persistent DOTNET_ROOT).
    /// </summary>
    public static string? Caveat()
    {
        string runtime = RuntimeEnvironment.GetRuntimeDirectory();
        string machineWide = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");
        bool persistentRoot =
            Environment.GetEnvironmentVariable("DOTNET_ROOT", EnvironmentVariableTarget.User) is not null
            || Environment.GetEnvironmentVariable("DOTNET_ROOT", EnvironmentVariableTarget.Machine) is not null;

        bool startsAtLogin = runtime.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase)
            || runtime.StartsWith(machineWide, StringComparison.OrdinalIgnoreCase)
            || persistentRoot;
        return startsAtLogin
            ? null
            : "This development build can't find .NET at sign-in, so it won't start then. The installed app can.";
    }

    /// <summary>
    /// Velopack runs the app from &lt;root&gt;\current\ and keeps a launcher stub in &lt;root&gt;, named after
    /// the pack title ("Power Meter.exe"), beside its Update.exe. The shortcuts use the stub, and so
    /// does autostart: it is what every update leaves in place.
    /// </summary>
    private static string TargetPath()
    {
        string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "PowerMeter.exe");
        string? folder = Path.GetDirectoryName(exe);
        if (folder is null || !Path.GetFileName(folder).Equals("current", StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(folder) is not { } root || !File.Exists(Path.Combine(root, "Update.exe")))
        {
            return exe;
        }

        string[] stubs = Directory.GetFiles(root, "*.exe")
            .Where(path => !Path.GetFileName(path).Equals("Update.exe", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return stubs.Length == 1 ? stubs[0] : exe;
    }

    /// <summary>The exe in a Run command: the quoted first part, or everything up to the first space.</summary>
    private static string ExePath(string command)
    {
        string trimmed = command.Trim();
        if (trimmed.StartsWith('"'))
        {
            int close = trimmed.IndexOf('"', 1);
            return close > 0 ? trimmed[1..close] : trimmed.Trim('"');
        }

        int space = trimmed.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? trimmed[..space] : trimmed;
    }

    private string? ReadCommand()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) as string;
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not read the Run key");
            return null;
        }
    }
}
