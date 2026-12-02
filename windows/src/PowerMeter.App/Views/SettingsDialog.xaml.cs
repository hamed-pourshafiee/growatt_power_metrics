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
    private readonly ThemeService? theme;
    private readonly Updater? updater;

    public SettingsDialog(AppSettings settings, SettingsServices services)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(services);
        InitializeComponent();
        this.settings = settings;
        notifier = services.Notifier;
        launch = services.Launch;
        theme = services.Theme;
        updater = services.Updater;

        CapacityBox.Text = settings.CapacityWh.ToString("G", CultureInfo.InvariantCulture);
        OutageToggle.IsChecked = settings.NotifyOutage;
        LowBatteryToggle.IsChecked = settings.NotifyLowBattery;
        MinimisedToggle.IsChecked = settings.StartMinimised;
        ThemeBox.SelectedIndex = settings.Theme switch { AppTheme.Dark => 1, AppTheme.Light => 2, _ => 0 };
        ThemeBox.IsEnabled = theme is not null;

        // Coming back from Windows Settings should show what Windows allows now.
        Activated += (_, _) =>
        {
            RefreshNotificationStatus();
            RefreshLaunch();
        };
        RefreshNotificationStatus();
        RefreshLaunch();

        if (updater is not null)
        {
            updater.Changed += OnUpdaterChanged;
            Closed += (_, _) => updater.Changed -= OnUpdaterChanged;
        }

        RefreshUpdates();
    }

    /// <summary>Switches apply at once, as on macOS; only the capacity waits for Save, since it is validated.</summary>
    private void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        settings.NotifyOutage = OutageToggle.IsChecked ?? true;
        settings.NotifyLowBattery = LowBatteryToggle.IsChecked ?? true;
        settings.StartMinimised = MinimisedToggle.IsChecked ?? false;
        settings.Save();
    }

    /// <summary>Applies at once, to every window, so the choice can be judged before closing.</summary>
    private void OnThemeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (theme is null || ThemeBox.SelectedItem is not System.Windows.Controls.ComboBoxItem { Tag: string tag }
            || !Enum.TryParse(tag, out AppTheme chosen) || chosen == settings.Theme)
        {
            return;
        }

        settings.Theme = chosen;
        settings.Save();
        theme.Apply(chosen);
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (updater is null)
        {
            return;
        }

        if (updater.IsReady)
        {
            updater.RestartToUpdate();
            return;
        }

        _ = updater.CheckAsync();
    }

    private void OnUpdaterChanged(object? sender, EventArgs e) => RefreshUpdates();

    private void RefreshUpdates()
    {
        VersionText.Text = $"Power Meter {updater?.Version ?? "(version unknown)"}";
        UpdateStatus.Text = updater?.Status ?? "Updates are not available.";
        UpdateButton.Visibility = updater is { IsInstalled: true } ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.IsEnabled = updater is { IsBusy: false };
        UpdateButton.Content = updater is { IsReady: true } ? "Restart to Update" : "Check Now";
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
        LaunchNote.SetResourceReference(ForegroundProperty, problem is null ? "AmberTextBrush" : "RedTextBrush");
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
