using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using PowerMeter.Core;

namespace PowerMeter.App.Controls;

/// <summary>
/// Where the watts are going: grid and solar in, battery in the middle, AC and USB out. Live paths
/// show dashes travelling in the direction of flow, faster the more power there is; idle paths dim.
/// </summary>
public partial class PowerFlowDiagram : UserControl
{
    public static readonly DependencyProperty TelemetryProperty = DependencyProperty.Register(
        nameof(Telemetry), typeof(Telemetry), typeof(PowerFlowDiagram), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty PowerSourceProperty = DependencyProperty.Register(
        nameof(PowerSource), typeof(PowerSource), typeof(PowerFlowDiagram),
        new PropertyMetadata(PowerSource.Unknown, OnChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(BatteryLevel), typeof(PowerFlowDiagram),
        new PropertyMetadata(BatteryLevel.Healthy, OnChanged));

    public PowerFlowDiagram()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        SizeChanged += (_, _) => Refresh();
    }

    public Telemetry? Telemetry
    {
        get => (Telemetry?)GetValue(TelemetryProperty);
        set => SetValue(TelemetryProperty, value);
    }

    public PowerSource PowerSource
    {
        get => (PowerSource)GetValue(PowerSourceProperty);
        set => SetValue(PowerSourceProperty, value);
    }

    /// <summary>The store's battery band, so the station's charge bar matches the ring's colour.</summary>
    public BatteryLevel Level
    {
        get => (BatteryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private static void OnChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((PowerFlowDiagram)sender).Refresh();

    private void Refresh()
    {
        Telemetry? telemetry = Telemetry;
        bool onBattery = PowerSource == PowerSource.Battery;

        GridValue.Text = onBattery ? Format.Missing : Format.Watts(telemetry?.InputACW);
        SolarValue.Text = Format.Watts(telemetry?.InputSolarW);
        AcValue.Text = Format.Watts(telemetry?.OutputACW);
        UsbValue.Text = Format.Watts(telemetry?.OutputUSBW);
        BatteryValue.Text = Format.Percent(telemetry?.BatteryPercent);
        BatteryWatts.Text = Format.Decimal(telemetry?.BatteryPowerW, 0, "W");
        OutageChip.Visibility = onBattery ? Visibility.Visible : Visibility.Collapsed;
        ShowStationFace(telemetry, onBattery);

        Flow(GridFlow, onBattery ? 0 : telemetry?.InputACW ?? 0, "GrowattGreenBrush");
        Flow(SolarFlow, telemetry?.InputSolarW ?? 0, "AmberBrush");
        Flow(AcFlow, telemetry?.OutputACW ?? 0, "GrowattGreenBrush");
        Flow(UsbFlow, telemetry?.OutputUSBW ?? 0, "GrowattGreenBrush");
    }

    /// <summary>
    /// The station's own face: a charge bar in the ring's colours, a status light (green on grid,
    /// amber on battery, grey with no data) and outlets that light up while they deliver power.
    /// </summary>
    private void ShowStationFace(Telemetry? telemetry, bool onBattery)
    {
        int percent = Math.Clamp(telemetry?.BatteryPercent ?? 0, 0, 100);
        LevelFilled.Width = new GridLength(percent, GridUnitType.Star);
        LevelEmpty.Width = new GridLength(100 - percent, GridUnitType.Star);
        LevelFill.Background = Resource(Level switch
        {
            BatteryLevel.Critical => "RedBrush",
            BatteryLevel.Warning => "AmberBrush",
            _ => "GrowattGreenBrush",
        });

        // The store keeps an empty Telemetry, not null, until the first battery frame arrives.
        string light = telemetry?.BatteryPercent is null ? "DeviceIdleBrush" : onBattery ? "AmberBrush" : "GrowattGreenBrush";
        StatusLight.Fill = Resource(light);
        LightPorts(AcPorts, telemetry?.OutputACW ?? 0);
        LightPorts(UsbPorts, telemetry?.OutputUSBW ?? 0);
    }

    private void LightPorts(Panel ports, int watts)
    {
        Brush brush = Resource(watts > 0 ? "GrowattGreenBrush" : "DeviceIdleBrush");
        foreach (Control port in ports.Children.OfType<Control>())
        {
            port.Foreground = brush;
        }
    }

    private Brush Resource(string key) => (Brush)FindResource(key);

    /// <summary>Draws one connector and animates its dashes at a speed set by the watts.</summary>
    private void Flow(Path path, int watts, string brushKey)
    {
        double width = Math.Max(24, path.ActualWidth > 0 ? path.ActualWidth : ((ActualWidth - 342) / 2));
        LineGeometry line = new(new Point(0, 0), new Point(width, 0));
        line.Freeze();
        path.Data = line;
        path.Stroke = Resource(brushKey);
        path.StrokeDashArray = [2, 3];

        path.BeginAnimation(Shape.StrokeDashOffsetProperty, null);

        if (watts <= 0)
        {
            path.Opacity = 0.18;
            path.StrokeDashOffset = 0;
            return;
        }

        path.Opacity = 0.95;
        if (!SystemParameters.ClientAreaAnimation)
        {
            return;
        }

        // 20 W crawls, 500 W races; one dash period is 5 units long.
        double seconds = Math.Clamp(2.4 - (Math.Log10(watts + 1) * 0.5), 0.35, 2.4);
        DoubleAnimation travel = new(0, -5, TimeSpan.FromSeconds(seconds))
        {
            RepeatBehavior = RepeatBehavior.Forever,
        };
        path.BeginAnimation(Shape.StrokeDashOffsetProperty, travel);
    }
}
