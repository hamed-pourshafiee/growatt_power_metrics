namespace PowerMeter.Core.Tests;

/// <summary>One BLE notification as captured by scripts/protocol/ble_record.py.</summary>
internal readonly record struct RecordedChunk(double Time, byte[] Bytes);

internal static class Fixtures
{
    /// <summary>Frames captured from the device on 2026-11-28.</summary>
    public const string StatusFrameHex = "574c00105000040000002afe6c";

    public const string FlagsFrameHex =
        "574c001052002400000000000000000000000000000000000000010000000000000000000000000000000072fd";

    /// <summary>Battery 98 %, current -3.50 A, temperature 32.3 °C, voltage 33.14 V.</summary>
    public const string BatteryFrameHex =
        "574c0010530035626400000019fffffea200000000000000000000000000000000000000010143000000"
        + "000000000000000000000000000000010cf27210";

    /// <summary>Output 107 W (both 0xAA values), nothing on USB.</summary>
    public const string PowerFrameHex =
        "574c0010510049aa180000000000000000006b006b000000000000000000000000ab1a00000000000000"
        + "00000000000000000000000000000000000000ac0a0143018102260226019aba05140000015e17bb";

    public static byte[] StatusFrame => Hex(StatusFrameHex);

    public static byte[] FlagsFrame => Hex(FlagsFrameHex);

    public static byte[] BatteryFrame => Hex(BatteryFrameHex);

    public static byte[] PowerFrame => Hex(PowerFrameHex);

    public static byte[] Hex(string text) => Convert.FromHexString(text);

    public static string Path(string name) =>
        System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".tsv");

    /// <summary>Loads a capture (epoch TAB hex per line) with times relative to the first chunk.</summary>
    public static IReadOnlyList<RecordedChunk> Load(string name)
    {
        string path = Path(name);
        List<RecordedChunk> chunks = [];
        foreach (string rawLine in File.ReadLines(path))
        {
            // Trim \r too: if these ever land CRLF on a Windows checkout, splitting on \n alone
            // would leave the carriage return inside the hex and every frame would fail.
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (!FrameLog.TryParseLine(line, out DateTimeOffset at, out byte[] bytes))
            {
                throw new InvalidDataException($"malformed fixture line: {line}");
            }

            chunks.Add(new RecordedChunk((at - DateTimeOffset.UnixEpoch).TotalSeconds, bytes));
        }

        double start = chunks.Count > 0 ? chunks[0].Time : 0;
        return [.. chunks.Select(chunk => chunk with { Time = chunk.Time - start })];
    }
}
