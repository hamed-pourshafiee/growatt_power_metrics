using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using PowerMeter.Core;
using Windows.UI.Notifications;

namespace PowerMeter.App.Services;

/// <summary>
/// Posts Windows toasts for outage, restored and low-battery alerts, worded as the macOS app does.
/// An unpackaged app has no identity of its own, so this registers one — an AppUserModelID with a
/// display name and icon under HKCU — which is what makes toasts show "Power Meter" and lets the
/// user find it under Settings → System → Notifications. If that fails, <see cref="StatusText"/>
/// says so, so alerts never just vanish.
/// </summary>
public sealed class Notifier
{
    /// <summary>Also the registry key name; the Velopack uninstall hook must delete it.</summary>
    public const string AppId = "Growatt.PowerMeter";

    private const int KeptToasts = 8;

    /// <summary>ERROR_NOT_FOUND: Windows keeps no notification entry for the app until its first toast.</summary>
    private const int NotListedYet = unchecked((int)0x80070490);

    private readonly AppSettings settings;
    private readonly ILogger logger;

    // WinRT drops the Activated handler once its toast is collected, so keep the recent ones alive.
    private readonly Queue<ToastNotification> recent = new();
    private ToastNotifier? toasts;
    private string? unavailableReason;

    public Notifier(AppSettings settings, ILogger<Notifier> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this.settings = settings;
        this.logger = logger;
        Register();
    }

    /// <summary>Raised, on a pool thread, when the user clicks one of the app's toasts.</summary>
    public event EventHandler? Activated;

    public void Post(PowerAlert alert, double? hoursRemaining)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (!AlertText.IsEnabled(alert, settings.NotifyOutage, settings.NotifyLowBattery))
        {
            logger.LogInformation("Not showing {Alert}: that kind of alert is switched off", alert);
            return;
        }

        (string title, string body) = AlertText.For(alert, hoursRemaining);

        // High priority lets an outage or low battery through Do Not Disturb's priority list.
        Show(title, body, alert is not PowerAlert.PowerRestored);
    }

    /// <summary>Shows the test toast whatever the switches say. Returns a problem to show, or null.</summary>
    public string? PostTest() => Show(AlertText.TestTitle, AlertText.TestBody, urgent: false);

    /// <summary>What Windows currently allows, read fresh each time: the user can change it at any moment.</summary>
    public string StatusText()
    {
        if (toasts is null)
        {
            return unavailableReason ?? "Notifications are not available.";
        }

        try
        {
            return toasts.Setting switch
            {
                NotificationSetting.Enabled => "Allowed.",
                NotificationSetting.DisabledForApplication =>
                    "Blocked by Windows. Turn on Power Meter in Settings → System → Notifications.",
                NotificationSetting.DisabledForUser =>
                    "Notifications are off for all apps. Turn them on in Settings → System → Notifications.",
                NotificationSetting.DisabledByGroupPolicy => "Blocked by your organisation's policy.",
                _ => "Blocked by Windows.",
            };
        }
        catch (COMException error) when (error.HResult == NotListedYet)
        {
            // Nothing has blocked it: Windows only lists an unpackaged app once it has shown a toast.
            return "Allowed. Power Meter appears in Windows notification settings after its first alert.";
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not read the notification setting");
            return $"Could not check: {error.Message}";
        }
    }

    /// <summary>Opens Settings → System → Notifications. Returns a problem to show, or null.</summary>
    public string? OpenWindowsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
            return null;
        }
        catch (Win32Exception error)
        {
            logger.LogError(error, "Could not open Windows notification settings");
            return $"Could not open Windows settings: {error.Message}";
        }
    }

    private void Register()
    {
        string icon = Path.Combine(AppContext.BaseDirectory, "Assets", "icon.png");
        try
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
            key.SetValue("DisplayName", "Power Meter");
            key.SetValue("IconUri", icon);
            toasts = ToastNotificationManager.CreateToastNotifier(AppId);
            logger.LogInformation("Notifications registered as {AppId}", AppId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
            or COMException or ArgumentException)
        {
            unavailableReason = $"Notifications could not be set up: {error.Message}";
            logger.LogError(error, "Could not register {AppId} for notifications", AppId);
        }

        if (!File.Exists(icon))
        {
            logger.LogWarning("Toast icon {Path} is missing; toasts will show a blank icon", icon);
        }
    }

    private string? Show(string title, string body, bool urgent)
    {
        if (toasts is null)
        {
            logger.LogError("Could not show \"{Title}\": {Reason}", title, unavailableReason);
            return unavailableReason ?? "Notifications are not available.";
        }

        try
        {
            Windows.Data.Xml.Dom.XmlDocument content = new();
            content.LoadXml(
                "<toast><visual><binding template=\"ToastGeneric\">"
                + $"<text>{SecurityElement.Escape(title)}</text><text>{SecurityElement.Escape(body)}</text>"
                + "</binding></visual><audio src=\"ms-winsoundevent:Notification.Default\"/></toast>");

            ToastNotification toast = new(content)
            {
                Priority = urgent ? ToastNotificationPriority.High : ToastNotificationPriority.Default,
            };
            toast.Activated += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
            toast.Failed += (_, failure) =>
                logger.LogError(failure.ErrorCode, "Windows could not show the toast \"{Title}\"", title);
            toasts.Show(toast);
            Remember(toast);
            logger.LogInformation("Toast shown: {Title} / {Body}", title, body);
            return null;
        }
        catch (Exception error) when (error is COMException or ArgumentException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not show the toast \"{Title}\"", title);
            return $"Could not show the alert: {error.Message}";
        }
    }

    private void Remember(ToastNotification toast)
    {
        recent.Enqueue(toast);
        while (recent.Count > KeptToasts)
        {
            recent.Dequeue();
        }
    }
}
