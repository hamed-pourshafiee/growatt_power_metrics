using System.Globalization;

namespace PowerMeter.Core;

/// <summary>
/// The raw-capture format: one line per BLE notification, <c>epoch-seconds(3dp) TAB lowercase-hex</c>.
/// Identical to scripts/protocol/ble_record.py and the macOS recorder, so scripts/protocol/analyze.py
/// reads what this app writes. Always invariant: the user's locale must not change the separator.
/// </summary>
public static class FrameLog
{
    public static string FormatLine(ReadOnlySpan<byte> bytes, DateTimeOffset at)
    {
        double seconds = (at - DateTimeOffset.UnixEpoch).TotalSeconds;
        return seconds.ToString("F3", CultureInfo.InvariantCulture)
            + "\t"
            + Convert.ToHexString(bytes).ToLowerInvariant()
            + "\n";
    }

    /// <summary>Parses one line. Tolerates a trailing carriage return from a CRLF checkout.</summary>
    public static bool TryParseLine(string line, out DateTimeOffset at, out byte[] bytes)
    {
        at = default;
        bytes = [];
        string[] parts = line.Trim().Split('\t');
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromHexString(parts[1]);
        }
        catch (FormatException)
        {
            return false;
        }

        at = DateTimeOffset.UnixEpoch.AddSeconds(seconds);
        return true;
    }
}
