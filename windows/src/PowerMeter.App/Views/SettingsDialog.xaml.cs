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
    private readonly LaunchAtLogin? launch;

    public SettingsDialog(AppSettings settings, Notifier? notifier, LaunchAtLogin? launch)
    {
        ArgumentNullException.ThrowIfNull(settings);
        InitializeComponent();
        this.settings = settings;
        this.notifier = notifier;
        this.launch = launch;

        CapacityBox.Text = settings.CapacityWh.ToString("G", CultureInfo.InvariantCulture);
        OutageToggle.IsChecked = settings.NotifyOutage;
        LowBatteryToggle.IsChecked = settings.NotifyLowBattery;
        MinimisedToggle.IsChecked = settings.StartMinimised;

        // Coming back from Windows Settings should show what Windows allows now.
        Activated += (_, _) =>
        {
            RefreshNotificationStatus();
            RefreshLaunch();
        };
        RefreshNotificationStatus();
        RefreshLaunch();
    }

    /// <summary>Switches apply at once, as on macOS; only the capacity waits for Save, since it is validated.</summary>
    private void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        settings.NotifyOutage = OutageToggle.IsChecked ?? true;
        settings.NotifyLowBattery = LowBatteryToggle.IsChecked ?? true;
        settings.StartMinimised = MinimisedToggle.IsChecked ?? false;
        settings.Save();
    }

    private void OnLaunchClick(object sender, RoutedEventArgs e) =>
        RefreshLaunch(launch is null ? "Launch at Login is not available." : launch.Set(LaunchToggle.IsChecked == true));

    private void OnStartupSettingsClick(object sender, RoutedEventArgs e) =>
        RefreshLaunch(launch is null ? null : launch.OpenWindowsStartupSettings());

    /// <summary>
    /// The switch shows what Windows will really do, read back from the registry, and the note says
    /// why it won't start when it won't: a failed change, Windows' own Startup switch, or a dev build.
    /// </summary>
    private void RefreshLaunch(string? problem = null)
    {
        bool registered = launch?.IsRegistered ?? false;
        bool offInWindows = registered && launch!.IsTurnedOffInWindows;
        LaunchToggle.IsChecked = registered;
        if (settings.LaunchAtLogin != registered)
        {
            settings.LaunchAtLogin = registered;
            settings.Save();
        }

        string? note = problem
            ?? (offInWindows ? "Turned off in Windows. Switch Power Meter on under Startup apps for it to start at sign-in." : null)
            ?? (registered ? LaunchAtLogin.Caveat() : null);
        LaunchNote.Text = note ?? string.Empty;
        LaunchNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        LaunchNote.Foreground = (System.Windows.Media.Brush)FindResource(problem is null ? "AmberBrush" : "RedBrush");
        StartupLinkLine.Visibility = offInWindows ? Visibility.Visible : Visibility.Collapsed;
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
        settings.StartMinimised = MinimisedToggle.IsChecked ?? false;
        settings.Save();
        DialogResult = true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
