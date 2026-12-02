using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PowerMeter.Core;

namespace PowerMeter.App.Controls;

/// <summary>
/// The battery gauge: a 250° arc opening at the bottom, green while healthy, with the percentage in the
/// middle. It echoes the app icon, and the arc eases to new values so a reading that ticks every
/// second doesn't jump.
/// </summary>
public partial class BatteryRing : UserControl
{
    public static readonly DependencyProperty PercentProperty = DependencyProperty.Register(
        nameof(Percent), typeof(double?), typeof(BatteryRing), new PropertyMetadata(null, OnPercentChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(BatteryLevel), typeof(BatteryRing),
        new PropertyMetadata(BatteryLevel.Healthy, OnVisualChanged));

    private static readonly DependencyProperty AnimatedPercentProperty = DependencyProperty.Register(
        nameof(AnimatedPercent), typeof(double), typeof(BatteryRing), new PropertyMetadata(0.0, OnVisualChanged));

    /// <summary>250° of sweep, so the gap sits symmetrically at the bottom.</summary>
    private const double StartAngle = 145;
    private const double TotalSweep = 250;

    public BatteryRing() => InitializeComponent();

    public double? Percent
    {
        get => (double?)GetValue(PercentProperty);
        set => SetValue(PercentProperty, value);
    }

    public BatteryLevel Level
    {
        get => (BatteryLevel)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private double AnimatedPercent
    {
        get => (double)GetValue(AnimatedPercentProperty);
        set => SetValue(AnimatedPercentProperty, value);
    }

    private static void OnPercentChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        BatteryRing ring = (BatteryRing)sender;
        double target = (double?)e.NewValue ?? 0;
        ring.PercentText.Text = ring.Percent is { } value
            ? Format.Percent((int)Math.Round(value, MidpointRounding.AwayFromZero))
            : Format.Missing;

        // Honour the Windows "Animation effects" setting rather than always animating.
        if (!SystemParameters.ClientAreaAnimation)
        {
            ring.BeginAnimation(AnimatedPercentProperty, null);
            ring.AnimatedPercent = target;
            return;
        }

        DoubleAnimation ease = new(target, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        ring.BeginAnimation(AnimatedPercentProperty, ease);
    }

    private static void OnVisualChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((BatteryRing)sender).Redraw();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        double size = Math.Min(Root.ActualWidth, Root.ActualHeight);
        if (size <= 0)
        {
            return;
        }

        double thickness = Math.Max(10, size * 0.085);
        Track.StrokeThickness = thickness;
        Glow.StrokeThickness = thickness;
        Value.StrokeThickness = thickness;

        Point centre = new(Root.ActualWidth / 2, Root.ActualHeight / 2);
        double radius = (size - thickness) / 2 - 2;

        Track.Data = Arc(centre, radius, StartAngle, TotalSweep);

        double fraction = Math.Clamp(AnimatedPercent, 0, 100) / 100;
        Geometry value = Percent is null ? Geometry.Empty : Arc(centre, radius, StartAngle, TotalSweep * fraction);
        Value.Data = value;
        Glow.Data = value;

        Brush stroke = Stroke();
        Value.Stroke = stroke;
        Glow.Stroke = stroke;
    }

    /// <summary>
    /// A deep-to-light green sweep while healthy; solid amber at ≤ 20 % and red at ≤ 10 %. Amber is
    /// kept out of the healthy gradient so the colour alone always means "running low".
    /// </summary>
    private Brush Stroke()
    {
        if (Level == BatteryLevel.Critical)
        {
            return (Brush)FindResource("RedBrush");
        }

        if (Level == BatteryLevel.Warning)
        {
            return (Brush)FindResource("AmberBrush");
        }

        LinearGradientBrush gradient = new()
        {
            StartPoint = new Point(0, 1),
            EndPoint = new Point(1, 0),
        };
        gradient.GradientStops.Add(new GradientStop((Color)FindResource("GrowattGreenColor"), 0));
        gradient.GradientStops.Add(new GradientStop((Color)FindResource("GrowattGreenLightColor"), 1));
        gradient.Freeze();
        return gradient;
    }

    private static Geometry Arc(Point centre, double radius, double startDegrees, double sweepDegrees)
    {
        if (sweepDegrees <= 0.01 || radius <= 0)
        {
            return Geometry.Empty;
        }

        double sweep = Math.Min(sweepDegrees, 359.9);
        PathFigure figure = new() { StartPoint = PointAt(centre, radius, startDegrees), IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment(
            PointAt(centre, radius, startDegrees + sweep),
            new Size(radius, radius),
            0,
            sweep > 180,
            SweepDirection.Clockwise,
            true));

        PathGeometry geometry = new();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    private static Point PointAt(Point centre, double radius, double degrees)
    {
        double radians = degrees * Math.PI / 180;
        return new Point(centre.X + (radius * Math.Cos(radians)), centre.Y + (radius * Math.Sin(radians)));
    }
}
