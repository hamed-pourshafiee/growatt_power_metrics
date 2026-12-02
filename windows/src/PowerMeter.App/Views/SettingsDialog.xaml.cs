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

    public SettingsDialog(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        InitializeComponent();
        this.settings = settings;

        CapacityBox.Text = settings.CapacityWh.ToString("G", CultureInfo.InvariantCulture);
        OutageToggle.IsChecked = settings.NotifyOutage;
        LowBatteryToggle.IsChecked = settings.NotifyLowBattery;
        LaunchToggle.IsChecked = settings.LaunchAtLogin;
        MinimisedToggle.IsChecked = settings.StartMinimised;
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
