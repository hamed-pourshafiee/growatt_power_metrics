using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using PowerMeter.Core;

namespace PowerMeter.App.Views;

/// <summary>
/// Formats readings through <see cref="Format"/> so the XAML and the tray agree, and so every
/// string the user reads comes from the tested code rather than a binding StringFormat.
/// Parameter is "watts", "percent", or "&lt;digits&gt; &lt;unit&gt;" such as "2 V".
/// </summary>
public sealed class ReadingConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string kind = parameter as string ?? "watts";
        return kind switch
        {
            "watts" => Format.Watts((int?)value),
            "percent" => Format.Percent((int?)value),
            _ => Decimal(value, kind),
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static string Decimal(object? value, string kind)
    {
        string[] parts = kind.Split(' ', 2);
        int digits = int.Parse(parts[0], CultureInfo.InvariantCulture);
        string unit = parts.Length > 1 ? parts[1] : string.Empty;
        return Format.Decimal(value as double?, digits, unit);
    }
}

/// <summary>The connection pill's wording — the same seven labels the macOS app uses.</summary>
public sealed class ConnectionLabelConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ConnectionState state ? state.Label() : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Green when connected, amber while it is still trying, red when it cannot.</summary>
public sealed class ConnectionBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        Color colour = value switch
        {
            ConnectionState.Connected => Color.FromRgb(0x7E, 0xC1, 0x37),
            ConnectionState.Scanning or ConnectionState.Connecting or ConnectionState.Starting =>
                Color.FromRgb(0xFF, 0xC5, 0x42),
            ConnectionState.Released => Color.FromRgb(0x9A, 0xA0, 0xA6),
            _ => Color.FromRgb(0xE5, 0x48, 0x4D),
        };

        SolidColorBrush brush = new(colour);
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Percent as a double for the gauge, which animates and so cannot take an int?.</summary>
public sealed class PercentToDoubleConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int percent ? (double?)percent : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
