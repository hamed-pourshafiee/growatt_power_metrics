/// One validated frame: `"WL" | 00 10 | type | length (BE16) | payload | CRC16 (LE)`.
public struct Frame: Equatable, Sendable {
    public let type: UInt8
    public let payload: [UInt8]

    public init(type: UInt8, payload: [UInt8]) {
        self.type = type
        self.payload = payload
    }
}

/// Frame types seen on the device. Only `power` and `battery` carry decoded fields so far.
public enum FrameType {
    public static let status: UInt8 = 0x50
    public static let power: UInt8 = 0x51
    public static let flags: UInt8 = 0x52
    public static let battery: UInt8 = 0x53
}

extension Array where Element == UInt8 {
    func uint16BE(at offset: Int) -> UInt16? {
        guard offset >= 0, offset + 2 <= count else { return nil }
        return UInt16(self[offset]) << 8 | UInt16(self[offset + 1])
    }

    func int16BE(at offset: Int) -> Int16? {
        uint16BE(at: offset).map { Int16(bitPattern: $0) }
    }

    func int32BE(at offset: Int) -> Int32? {
        guard let high = uint16BE(at: offset), let low = uint16BE(at: offset + 2) else { return nil }
        return Int32(bitPattern: UInt32(high) << 16 | UInt32(low))
    }
}
