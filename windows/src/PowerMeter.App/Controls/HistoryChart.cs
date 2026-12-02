using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using LiveChartsCore.SkiaSharpView.WPF;
using PowerMeter.Core;
using SkiaSharp;
using Wpf.Ui.Appearance;

namespace PowerMeter.App.Controls;

/// <summary>
/// The last half hour of input and output watts, with battery % on its own axis. Memory only —
/// nothing about the history is written to disk. The time axis always spans the half hour ending
/// now, so a few seconds of data sit at the right edge instead of stretching across the card.
/// </summary>
public sealed class HistoryChart : ContentControl
{
    private static readonly SKColor Green = SKColor.Parse("#7EC137");
    private static readonly SKColor Blue = SKColor.Parse("#5AA9E6");
    private static readonly SKColor Grey = SKColor.Parse("#9AA0A6");

    // Axis text: the dark theme's grey is too faint on the light theme's white.
    private static readonly SKColor InkOnDark = SKColor.Parse("#9AA0A6");
    private static readonly SKColor InkOnLight = SKColor.Parse("#5F6368");

    private readonly ObservableCollection<DateTimePoint> input = [];
    private readonly ObservableCollection<DateTimePoint> output = [];
    private readonly ObservableCollection<DateTimePoint> battery = [];

    private readonly DateTimeAxis time = new(TimeSpan.FromMinutes(1), date => date.ToString("HH:mm"))
    {
        TextSize = 11,
        SeparatorsPaint = null,
    };

    private readonly Axis watts = new()
    {
        MinLimit = 0,
        // The card is short; without a floor on the step the labels pile on top of each other.
        MinStep = 100,
        TextSize = 11,
        Labeler = value => $"{value:0} W",
    };

    private readonly Axis percent = new()
    {
        MinLimit = 0,
        MaxLimit = 100,
        // Three labels are enough on a short card; at 25 % they collide.
        MinStep = 50,
        Position = AxisPosition.End,
        TextSize = 11,
        SeparatorsPaint = null,
        Labeler = value => $"{value:0}%",
    };

    // Slides the window along while no readings arrive, e.g. while disconnected.
    private readonly DispatcherTimer slide = new() { Interval = TimeSpan.FromSeconds(15) };

    private TelemetryStore? store;

    public HistoryChart()
    {
        // The chart has to sit on the Mica backdrop, not LiveCharts' default white card.
        Background = System.Windows.Media.Brushes.Transparent;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        ApplyInk(ApplicationThemeManager.GetAppTheme() != ApplicationTheme.Light);
        SlideWindow(DateTime.Now);
        Content = BuildChart();

        ApplicationThemeManager.Changed += (theme, _) => ApplyInk(theme != ApplicationTheme.Light);
        slide.Tick += (_, _) => SlideWindow(DateTime.Now);
        IsVisibleChanged += (_, _) =>
        {
            slide.IsEnabled = IsVisible;
            SlideWindow(DateTime.Now);
        };
    }

    public TelemetryStore? Store
    {
        get => store;
        set
        {
            if (store is not null)
            {
                store.HistoryAppended -= OnHistoryAppended;
            }

            store = value;
            if (store is null)
            {
                return;
            }

            foreach (HistoryPoint point in store.History)
            {
                Append(point);
            }

            store.HistoryAppended += OnHistoryAppended;
        }
    }

    private void OnHistoryAppended(object? sender, HistoryPoint point)
    {
        Append(point);
        Trim();
        SlideWindow(point.At.LocalDateTime);
    }

    private void SlideWindow(DateTime now)
    {
        time.MinLimit = (now - TelemetryStore.HistoryWindow).Ticks;
        time.MaxLimit = now.Ticks;
    }

    private void ApplyInk(bool dark)
    {
        SKColor ink = dark ? InkOnDark : InkOnLight;
        time.LabelsPaint = new SolidColorPaint(ink.WithAlpha(190));
        watts.LabelsPaint = new SolidColorPaint(ink.WithAlpha(190));
        watts.SeparatorsPaint = new SolidColorPaint(ink.WithAlpha(dark ? (byte)38 : (byte)46)) { StrokeThickness = 1 };
        percent.LabelsPaint = new SolidColorPaint(ink.WithAlpha(150));
    }

    private void Append(HistoryPoint point)
    {
        DateTime at = point.At.LocalDateTime;
        input.Add(new DateTimePoint(at, point.InputW));
        output.Add(new DateTimePoint(at, point.OutputW));
        battery.Add(new DateTimePoint(at, point.BatteryPercent));
    }

    private void Trim()
    {
        int keep = store?.History.Count ?? 0;
        while (input.Count > keep && input.Count > 0)
        {
            input.RemoveAt(0);
            output.RemoveAt(0);
            battery.RemoveAt(0);
        }
    }

    private CartesianChart BuildChart() => new()
    {
        Series = Series(),
        XAxes = [time],
        YAxes = [watts, percent],
        // The legend lives in the card's title row (MainWindow.xaml), not inside the plot.
        LegendPosition = LegendPosition.Hidden,
        TooltipPosition = TooltipPosition.Top,
        Background = System.Windows.Media.Brushes.Transparent,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };

    private ISeries[] Series() =>
    [
        Line("Input", input, Green),
        Line("Output", output, Blue),
        new LineSeries<DateTimePoint>
        {
            Name = "Battery",
            Values = battery,
            ScalesYAt = 1,
            GeometrySize = 0,
            LineSmoothness = 0.5,
            Fill = null,
            Stroke = new SolidColorPaint(Grey.WithAlpha(170))
            {
                StrokeThickness = 1.5f,
                PathEffect = new DashEffect([5, 4]),
            },
        },
    ];

    private static LineSeries<DateTimePoint> Line(string name, ObservableCollection<DateTimePoint> values, SKColor colour)
        => new()
        {
            Name = name,
            Values = values,
            GeometrySize = 0,
            LineSmoothness = 0.5,
            Stroke = new SolidColorPaint(colour) { StrokeThickness = 2 },
            Fill = new LinearGradientPaint(
                [colour.WithAlpha(70), colour.WithAlpha(0)],
                new SKPoint(0.5f, 0),
                new SKPoint(0.5f, 1)),
        };
}
