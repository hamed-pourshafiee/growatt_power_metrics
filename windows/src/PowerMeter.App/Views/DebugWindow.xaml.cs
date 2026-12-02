using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PowerMeter.Core;

namespace PowerMeter.App.Views;

/// <summary>
/// Milestone-3 scaffolding: every decoded value as plain text, so the BLE client can be checked
/// against the Android app before any of the real UI exists. Replaced by the Fluent window.
/// </summary>
public partial class DebugWindow : Window
{
    private static readonly (string Label, Func<TelemetryStore, string> Value)[] Rows =
    [
        ("Input AC", store => Format.Watts(store.Telemetry.InputACW)),
        ("Input Solar", store => Format.Watts(store.Telemetry.InputSolarW)),
        ("Input Total", store => Format.Watts(store.Telemetry.InputTotalW)),
        ("Output AC", store => Format.Watts(store.Telemetry.OutputACW)),
        ("Output USB", store => Format.Watts(store.Telemetry.OutputUSBW)),
        ("Output Total", store => Format.Watts(store.Telemetry.OutputTotalW)),
        ("Voltage", store => Format.Decimal(store.Telemetry.BatteryVoltageV, 2, "V")),
        ("Current", store => Format.Decimal(store.Telemetry.BatteryCurrentA, 2, "A")),
        ("Power", store => Format.Decimal(store.Telemetry.BatteryPowerW, 0, "W")),
        ("Temperature", store => Format.Decimal(store.Telemetry.BatteryTemperatureC, 1, "°C")),
        ("Tray tooltip", store => store.TrayTooltip),
        ("Level", store => store.Level.ToString()),
    ];

    private readonly TelemetryStore store;
    private readonly TextBlock[] values;
    private readonly DispatcherTimer tick;

    public DebugWindow(TelemetryStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        InitializeComponent();
        this.store = store;
        values = BuildRows();

        store.PropertyChanged += OnStorePropertyChanged;
        tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => Refresh(), Dispatcher);
        Closed += (_, _) =>
        {
            tick.Stop();
            store.PropertyChanged -= OnStorePropertyChanged;
        };
        Refresh();
    }

    private TextBlock[] BuildRows()
    {
        TextBlock[] created = new TextBlock[Rows.Length];
        for (int index = 0; index < Rows.Length; index++)
        {
            Readings.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock label = new() { Text = Rows[index].Label, Style = (Style)FindResource("Label") };
            Grid.SetRow(label, index);
            Grid.SetColumn(label, 0);
            Readings.Children.Add(label);

            TextBlock value = new() { Style = (Style)FindResource("Value") };
            Grid.SetRow(value, index);
            Grid.SetColumn(value, 1);
            Readings.Children.Add(value);
            created[index] = value;
        }

        return created;
    }

    private void OnStorePropertyChanged(object? sender, PropertyChangedEventArgs e) => Refresh();

    private void Refresh()
    {
        DeviceText.Text = store.DeviceName;
        ConnectionText.Text = store.Connection.Label();
        PercentText.Text = Format.Percent(store.Telemetry.BatteryPercent);
        StatusText.Text = store.StatusLine;

        for (int index = 0; index < Rows.Length; index++)
        {
            values[index].Text = Rows[index].Value(store);
        }

        FooterText.Text = store.Telemetry.UpdatedAt is { } updated
            ? $"Updated {Math.Max(0, (int)(DateTimeOffset.UtcNow - updated).TotalSeconds)} s ago"
            : "No readings yet";
    }
}
