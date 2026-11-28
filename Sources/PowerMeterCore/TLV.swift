/// Tag-length-value blocks, as in the payload of frame 0x51: `tag (1) | length (1) | value`.
public enum TLV {
    /// Returns the blocks by tag, or nil if any block runs past the end of the payload.
    public static func parse(_ bytes: [UInt8]) -> [UInt8: [UInt8]]? {
        var blocks: [UInt8: [UInt8]] = [:]
        var index = 0
        while index < bytes.count {
            guard index + 2 <= bytes.count else { return nil }
            let tag = bytes[index]
            let start = index + 2
            let end = start + Int(bytes[index + 1])
            guard end <= bytes.count else { return nil }
            blocks[tag] = Array(bytes[start..<end])
            index = end
        }
        return blocks
    }
}
