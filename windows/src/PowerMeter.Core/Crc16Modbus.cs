namespace PowerMeter.Core;

/// <summary>CRC-16/MODBUS (poly 0xA001 reflected, init 0xFFFF), as used by the power station's frames.</summary>
public static class Crc16Modbus
{
    public static ushort Compute(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xFFFF;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0xA001) : (ushort)(crc >> 1);
            }
        }

        return crc;
    }
}
