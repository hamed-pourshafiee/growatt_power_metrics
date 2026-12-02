using System.Globalization;
using System.Windows;
using System.Windows.Input;
using PowerMeter.App.Services;
using PowerMeter.Core;
using Wpf.Ui.Controls;

namespace PowerMeter.App.Views;

public partial class SettingsDialog : FluentWindow
{
    private readonly AppSettings settings;
    private readonly Notifier? notifier;

    public SettingsDialog(AppSettings settings, Notifier? notifier)
    {
        ArgumentNullException.ThrowIfNull(settings);
        InitializeComponent();
        this.settings = settings;
        this.notifier = notifier;

        CapacityBox.Text = settings.CapacityWh.ToString("G", CultureInfo.InvariantCulture);
        OutageToggle.IsChecked = settings.NotifyOutage;
        LowBatteryToggle.IsChecked = settings.NotifyLowBattery;
        LaunchToggle.IsChecked = settings.LaunchAtLogin;
        MinimisedToggle.IsChecked = settings.StartMinimised;

        // Coming back from Windows' notification settings should show what is allowed now.
        Activated += (_, _) => RefreshNotificationStatus();
        RefreshNotificationStatus();
    }

    /// <summary>Switches apply at once, as on macOS; only the capacity waits for Save, since it is validated.</summary>
    private void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        settings.NotifyOutage = OutageToggle.IsChecked ?? true;
        settings.NotifyLowBattery = LowBatteryToggle.IsChecked ?? true;
        settings.LaunchAtLogin = LaunchToggle.IsChecked ?? false;
        settings.StartMinimised = MinimisedToggle.IsChecked ?? false;
        settings.Save();
    }

    private void RefreshNotificationStatus() =>
        NotificationStatus.Text = notifier?.StatusText() ?? "Notifications are not available.";

    private void OnTestAlertClick(object sender, RoutedEventArgs e)
    {
        ShowNotificationProblem(notifier is null ? "Notifications are not available." : notifier.PostTest());
        RefreshNotificationStatus();
    }

    private void OnNotificationSettingsClick(object sender, RoutedEventArgs e) =>
        ShowNotificationProblem(notifier is null ? "Notifications are not available." : notifier.OpenWindowsSettings());

    private void ShowNotificationProblem(string? problem)
    {
        NotificationProblem.Text = problem ?? string.Empty;
        NotificationProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCapacityKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Save();
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    /// <summary>Validates on Save or Enter and shows the error under the field — never clamps silently.</summary>
    private void Save()
    {
        if (!CapacitySetting.TryValidate(CapacityBox.Text, out double capacity, out CapacityValidationError error))
        {
            CapacityError.Text = CapacitySetting.Message(error);
            CapacityError.Visibility = Visibility.Visible;
            return;
        }

        CapacityError.Visibility = Visibility.Collapsed;
        settings.CapacityWh = capacity;
        settings.NotifyOutage = OutageToggle.IsChecked ?? true;
        settings.NotifyLowBattery = LowBatteryToggle.IsChecked ?? true;
        settings.LaunchAtLogin = LaunchToggle.IsChecked ?? false;
        settings.StartMinimised = MinimisedToggle.IsChecked ?? false;
        settings.Save();
        DialogResult = true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
