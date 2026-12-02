namespace PowerMeter.Core;

/// <summary>
/// Folds validated frames into <see cref="Telemetry"/>. Frame 0x53 carries the battery; frame 0x51's
/// 0xAA block carries input total/AC at v[0..3] and output total/AC at v[8..11] (USB also shows alone
/// at v[20..21]).
/// </summary>
public sealed class TelemetryDecoder
{
    internal const int BatteryPayloadLength = 53;

    private const byte PowerTag = 0xAA;

    public Telemetry Telemetry { get; private set; } = new();

    public DecodeOutcome Apply(Frame frame, DateTimeOffset date)
    {
        ArgumentNullException.ThrowIfNull(frame);
        DecodeOutcome outcome = frame.Type switch
        {
            FrameType.Battery => DecodeBattery(frame.Payload),
            FrameType.Power => DecodePower(frame.Payload),
            _ => DecodeOutcome.Ignored,
        };

        if (outcome == DecodeOutcome.Decoded)
        {
            Telemetry = Telemetry with { UpdatedAt = date };
        }

        return outcome;
    }

    private DecodeOutcome DecodeBattery(byte[] payload)
    {
        ReadOnlySpan<byte> span = payload;
        if (payload.Length < BatteryPayloadLength
            || BigEndian.ReadInt32(span, 6) is not { } current
            || BigEndian.ReadInt16(span, 30) is not { } temperature
            || BigEndian.ReadUInt16(span, 51) is not { } voltage)
        {
            return DecodeOutcome.Malformed(
                $"battery frame has {payload.Length} bytes, expected {BatteryPayloadLength}");
        }

        if (payload[0] > 100)
        {
            return DecodeOutcome.Malformed($"battery percent {payload[0]} is out of range");
        }

        Telemetry = Telemetry with
        {
            BatteryPercent = payload[0],
            BatteryCurrentA = current / 100.0,
            BatteryTemperatureC = temperature / 10.0,
            BatteryVoltageV = voltage / 100.0,
        };
        return DecodeOutcome.Decoded;
    }

    private DecodeOutcome DecodePower(byte[] payload)
    {
        if (Tlv.Parse(payload) is not { } blocks)
        {
            return DecodeOutcome.Malformed("power frame blocks overrun the payload");
        }

        if (!blocks.TryGetValue(PowerTag, out byte[]? block)
            || BigEndian.ReadUInt16(block, 0) is not { } inputTotal
            || BigEndian.ReadUInt16(block, 2) is not { } inputAC
            || BigEndian.ReadUInt16(block, 8) is not { } outputTotal
            || BigEndian.ReadUInt16(block, 10) is not { } outputAC)
        {
            return DecodeOutcome.Malformed("power frame has no complete 0xAA block");
        }

        Telemetry = Telemetry with
        {
            InputTotalW = inputTotal,
            InputACW = inputAC,
            InputSolarW = Math.Max(0, inputTotal - inputAC),
            OutputTotalW = outputTotal,
            OutputACW = outputAC,
            OutputUSBW = Math.Max(0, outputTotal - outputAC),
        };
        return DecodeOutcome.Decoded;
    }
}
