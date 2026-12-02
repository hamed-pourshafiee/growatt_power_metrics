using System.Globalization;

namespace PowerMeter.Core;

/// <summary>Display strings, kept here so they are tested.</summary>
public static class Format
{
    public const string Missing = "—";

    public static string Watts(int? value) =>
        value is { } watts ? watts.ToString(CultureInfo.InvariantCulture) + " W" : Missing;

    public static string Percent(int? value) =>
        value is { } percent ? percent.ToString(CultureInfo.InvariantCulture) + "%" : Missing;

    public static string Decimal(double? value, int digits, string unit) =>
        value is { } number
            ? number.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
                + " " + unit
            : Missing;

    /// <summary>"9 h 30 m", or "45 m" under an hour.</summary>
    /// <remarks>
    /// Away-from-zero on purpose: .NET rounds midpoints to even by default, where Swift's
    /// <c>rounded()</c> rounds away from zero, and the two disagree on exact half-minutes.
    /// </remarks>
    public static string Duration(double hours)
    {
        int minutes = Math.Max(0, (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero));
        (int wholeHours, int rest) = Math.DivRem(minutes, 60);
        return wholeHours == 0
            ? rest.ToString(CultureInfo.InvariantCulture) + " m"
            : wholeHours.ToString(CultureInfo.InvariantCulture) + " h "
                + rest.ToString(CultureInfo.InvariantCulture) + " m";
    }

    /// <summary>
    /// "Updated 4 s ago" under a minute, then "Updated 2 m ago" / "Updated 1 h 5 m ago", or
    /// "No readings yet" — the macOS panel's footer. Seconds truncate, as Swift's <c>Int()</c> does.
    /// </summary>
    public static string Updated(DateTimeOffset? at, DateTimeOffset now)
    {
        if (at is not { } updated)
        {
            return "No readings yet";
        }

        int seconds = Math.Max(0, (int)(now - updated).TotalSeconds);
        return seconds < 60
            ? $"Updated {seconds.ToString(CultureInfo.InvariantCulture)} s ago"
            : $"Updated {Duration(seconds / 3600.0)} ago";
    }
}
