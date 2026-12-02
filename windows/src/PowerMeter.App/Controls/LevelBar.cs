using System.Windows;
using System.Windows.Media;
using PowerMeter.Core;

namespace PowerMeter.App.Controls;

/// <summary>
/// A thin charge bar: a track, filled to the percentage in the store's battery band colour — green,
/// amber at ≤ 20 %, red at ≤ 10 % — the same rule the ring uses. Shared by the station drawing and
/// the tray flyout so the two can never disagree.
/// </summary>
public sealed class LevelBar : FrameworkElement
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(int?), typeof(LevelBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(BatteryLevel), typeof(LevelBar),
        new FrameworkPropertyMetadata(BatteryLevel.Healthy, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(LevelBar),
        new FrameworkPropertyMetadata(
            new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), FrameworkPropertyMetadataOptions.AffectsRender));

    public int? Percent
    {
        get => (int?)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public BatteryLevel Level
    {
        get => (BatteryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        double width = ActualWidth;
        double height = ActualHeight;
        double radius = height / 2;
        drawingContext.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, width, height), radius, radius);

        double filled = width * Math.Clamp(Percent ?? 0, 0, 100) / 100.0;
        if (filled <= 0)
        {
            return;
        }

        // Never narrower than it is tall, so 1 % still reads as a rounded dot rather than a sliver.
        Rect bar = new(0, 0, Math.Max(filled, height), height);
        drawingContext.DrawRoundedRectangle(BandBrush(), null, bar, radius, radius);
    }

    private Brush BandBrush()
    {
        string key = Level switch
        {
            BatteryLevel.Critical => "RedBrush",
            BatteryLevel.Warning => "AmberBrush",
            _ => "GrowattGreenBrush",
        };
        return TryFindResource(key) as Brush ?? Brushes.Gray;
    }
}
