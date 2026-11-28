/// Turns BLE notification bytes into validated frames. Handles frames split across notifications,
/// several frames in one notification, and garbage or corrupted frames (drop a byte, resync on "WL").
public struct FrameStream: Sendable {
    public static let headerLength = 7
    public static let crcLength = 2
    /// The largest payload seen is 73 bytes; anything far larger is a corrupted length field.
    public static let maxPayloadLength = 256
    private static let magic: [UInt8] = [0x57, 0x4C]  // "WL"

    private var buffer: [UInt8] = []
    /// Frames whose checksum or length was invalid.
    public private(set) var rejectedFrames = 0
    /// Bytes thrown away while looking for the next "WL".
    public private(set) var skippedBytes = 0

    public init() {}

    public mutating func append<S: Sequence>(_ bytes: S) -> [Frame] where S.Element == UInt8 {
        buffer.append(contentsOf: bytes)
        var frames: [Frame] = []
        while let outcome = nextFrame() {
            if case .frame(let frame) = outcome { frames.append(frame) }
        }
        return frames
    }

    private enum Outcome {
        case frame(Frame)
        case rejected
    }

    /// Returns nil when more bytes are needed.
    private mutating func nextFrame() -> Outcome? {
        alignToMagic()
        guard buffer.count >= Self.headerLength else { return nil }
        let length = Int(buffer[5]) << 8 | Int(buffer[6])
        guard length <= Self.maxPayloadLength else { return reject() }
        let total = Self.headerLength + length + Self.crcLength
        guard buffer.count >= total else { return nil }
        let expected = UInt16(buffer[total - 2]) | UInt16(buffer[total - 1]) << 8
        guard CRC16.modbus(buffer[0..<(total - 2)]) == expected else { return reject() }
        let frame = Frame(type: buffer[4], payload: Array(buffer[Self.headerLength..<(Self.headerLength + length)]))
        buffer.removeFirst(total)
        return .frame(frame)
    }

    private mutating func reject() -> Outcome {
        rejectedFrames += 1
        buffer.removeFirst(1)
        return .rejected
    }

    /// Drops bytes until the buffer starts with "WL". Keeps a trailing "W" that may begin a frame.
    private mutating func alignToMagic() {
        var index = 0
        while index < buffer.count {
            if buffer[index] == Self.magic[0] {
                if index + 1 == buffer.count || buffer[index + 1] == Self.magic[1] { break }
            }
            index += 1
        }
        if index > 0 {
            skippedBytes += index
            buffer.removeFirst(index)
        }
    }
}
