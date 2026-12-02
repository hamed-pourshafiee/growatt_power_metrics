using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using LiveChartsCore.SkiaSharpView.WPF;
using PowerMeter.Core;
using SkiaSharp;

namespace PowerMeter.App.Controls;

/// <summary>
/// The last half hour of input and output watts, with battery % on its own axis. Memory only —
/// nothing about the history is written to disk.
/// </summary>
public sealed class HistoryChart : ContentControl
{
    private static readonly SKColor Green = SKColor.Parse("#7EC137");
    private static readonly SKColor Blue = SKColor.Parse("#5AA9E6");
    private static readonly SKColor Grey = SKColor.Parse("#9AA0A6");

    private readonly ObservableCollection<DateTimePoint> input = [];
    private readonly ObservableCollection<DateTimePoint> output = [];
    private readonly ObservableCollection<DateTimePoint> battery = [];

    private TelemetryStore? store;

    public HistoryChart()
    {
        // The chart has to sit on the Mica backdrop, not LiveCharts' default white card.
        Background = System.Windows.Media.Brushes.Transparent;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Content = BuildChart();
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
        XAxes = [new DateTimeAxis(TimeSpan.FromMinutes(1), date => date.ToString("HH:mm"))
        {
            LabelsPaint = new SolidColorPaint(Grey.WithAlpha(190)),
            TextSize = 11,
            SeparatorsPaint = null,
        }],
        YAxes =
        [
            new Axis
            {
                MinLimit = 0,
                // The card is short; without a floor on the step the labels pile on top of each other.
                MinStep = 100,
                LabelsPaint = new SolidColorPaint(Grey.WithAlpha(190)),
                TextSize = 11,
                SeparatorsPaint = new SolidColorPaint(Grey.WithAlpha(38)) { StrokeThickness = 1 },
                Labeler = watts => $"{watts:0} W",
            },
            new Axis
            {
                MinLimit = 0,
                MaxLimit = 100,
                // Three labels are enough on a short card; at 25 % they collide.
                MinStep = 50,
                Position = AxisPosition.End,
                LabelsPaint = new SolidColorPaint(Grey.WithAlpha(150)),
                TextSize = 11,
                SeparatorsPaint = null,
                Labeler = percent => $"{percent:0}%",
            },
        ],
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
