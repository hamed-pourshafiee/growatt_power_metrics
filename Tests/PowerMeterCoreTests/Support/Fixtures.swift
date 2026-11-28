import Foundation

/// One BLE notification as captured by `scripts/protocol/ble_record.py`.
struct RecordedChunk {
    let time: Double
    let bytes: [UInt8]
}

enum FixtureError: Error {
    case missing(String)
    case malformedLine(String)
}

enum Fixtures {
    /// Frames captured from the device on 2026-11-28, one per line.
    static let statusFrame = hex("574c00105000040000002afe6c")
    static let flagsFrame = hex(
        "574c001052002400000000000000000000000000000000000000010000000000000000000000000000000072fd"
    )
    /// Battery 98 %, current -3.50 A, temperature 32.3 °C, voltage 33.14 V.
    static let batteryFrame = hex(
        "574c0010530035626400000019fffffea2000000000000000000000000000000000000000101430000"
            + "00000000000000000000000000000000010cf27210"
    )
    /// Output 107 W (both 0xAA values), nothing on USB.
    static let powerFrame = hex(
        "574c0010510049aa180000000000000000006b006b000000000000000000000000ab1a00000000000000"
            + "00000000000000000000000000000000000000ac0a0143018102260226019aba05140000015e17bb"
    )

    static func hex(_ string: String) -> [UInt8] {
        var bytes: [UInt8] = []
        var index = string.startIndex
        while index < string.endIndex {
            let next = string.index(index, offsetBy: 2)
            bytes.append(UInt8(string[index..<next], radix: 16)!)
            index = next
        }
        return bytes
    }

    /// Loads a capture (`epoch<TAB>hex` per line) with times relative to the first chunk.
    static func load(_ name: String) throws -> [RecordedChunk] {
        guard let url = Bundle.module.url(forResource: name, withExtension: "tsv", subdirectory: "Fixtures") else {
            throw FixtureError.missing(name)
        }
        let lines = try String(contentsOf: url, encoding: .utf8).split(separator: "\n")
        var chunks: [RecordedChunk] = []
        for line in lines {
            let parts = line.split(separator: "\t")
            guard parts.count == 2, let time = Double(parts[0]) else {
                throw FixtureError.malformedLine(String(line))
            }
            chunks.append(RecordedChunk(time: time, bytes: hex(String(parts[1]))))
        }
        let start = chunks.first?.time ?? 0
        return chunks.map { RecordedChunk(time: $0.time - start, bytes: $0.bytes) }
    }
}
