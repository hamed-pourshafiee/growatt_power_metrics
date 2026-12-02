using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace PowerMeter.App.Services;

/// <summary>Opens pages of the Windows Settings app, such as <c>ms-settings:notifications</c>.</summary>
public static class WindowsSettings
{
    public const string Notifications = "ms-settings:notifications";

    public const string StartupApps = "ms-settings:startupapps";

    /// <summary>Returns a problem to show, or null.</summary>
    public static string? Open(string page, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        try
        {
            Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
            return null;
        }
        catch (Win32Exception error)
        {
            logger.LogError(error, "Could not open Windows settings page {Page}", page);
            return $"Could not open Windows settings: {error.Message}";
        }
    }
}
