namespace PowerMeter.Core;

/// <summary>Tag-length-value blocks, as in the payload of frame 0x51: <c>tag (1) | length (1) | value</c>.</summary>
public static class Tlv
{
    /// <summary>The blocks by tag, or null if any block runs past the end of the payload.</summary>
    public static IReadOnlyDictionary<byte, byte[]>? Parse(ReadOnlySpan<byte> bytes)
    {
        Dictionary<byte, byte[]> blocks = [];
        int index = 0;
        while (index < bytes.Length)
        {
            if (index + 2 > bytes.Length)
            {
                return null;
            }

            byte tag = bytes[index];
            int start = index + 2;
            int end = start + bytes[index + 1];
            if (end > bytes.Length)
            {
                return null;
            }

            blocks[tag] = bytes[start..end].ToArray();
            index = end;
        }

        return blocks;
    }
}
