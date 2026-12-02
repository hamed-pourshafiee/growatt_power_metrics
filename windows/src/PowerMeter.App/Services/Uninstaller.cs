using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Windows.UI.Notifications;

namespace PowerMeter.App.Services;

/// <summary>
/// Run by Velopack just before it deletes the install folder. Removes what the app registered
/// outside it, so Windows doesn't keep listing a Power Meter that is gone. The settings, logs and
/// recordings stay: they are the user's, and a reinstall picks them up again.
/// </summary>
public static class Uninstaller
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ToastIdentityKey = @"Software\Classes\AppUserModelId\" + Notifier.AppId;
    private const string ToastSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\" + Notifier.AppId;

    public static void RemoveTraces()
    {
        // Velopack gives this 30 s and shows no output, so the log file is the only witness.
        using ILoggerFactory loggers = LoggerFactory.Create(builder => builder.AddProvider(new FileLoggerProvider()));
        ILogger logger = loggers.CreateLogger("uninstall");

        DeleteValue(RunKey, LaunchAtLogin.ValueName, logger);
        DeleteValue(ApprovedKey, LaunchAtLogin.ValueName, logger);
        DeleteKey(ToastIdentityKey, logger);
        DeleteKey(ToastSettingsKey, logger);
        try
        {
            ToastNotificationManager.History.Clear(Notifier.AppId);
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not clear Power Meter's toasts from the notification centre");
        }

        logger.LogInformation("Uninstall: startup entry and notification registration removed");
    }

    private static void DeleteValue(string keyPath, string name, ILogger logger)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not delete {Key}\\{Name}", keyPath, name);
        }
    }

    private static void DeleteKey(string keyPath, ILogger logger)
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not delete {Key}", keyPath);
        }
    }
}
