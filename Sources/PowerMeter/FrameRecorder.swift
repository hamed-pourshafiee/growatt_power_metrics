import Foundation
import os

/// Writes every BLE notification as `epoch<TAB>hex` to ~/Library/Logs/PowerMeter/, the same format
/// as `scripts/protocol/ble_record.py`, so `analyze.py` reads it. Used to map AC/solar input later.
@MainActor
final class FrameRecorder {
    private static let log = Logger(subsystem: "local.powermeter", category: "recorder")
    private var handle: FileHandle?

    static var directory: URL {
        FileManager.default.homeDirectoryForCurrentUser.appending(path: "Library/Logs/PowerMeter")
    }

    func start() throws -> URL {
        try FileManager.default.createDirectory(at: Self.directory, withIntermediateDirectories: true)
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyyMMdd-HHmmss"
        let url = Self.directory.appending(path: "frames-\(formatter.string(from: Date())).tsv")
        guard FileManager.default.createFile(atPath: url.path, contents: nil) else {
            throw CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: url.path])
        }
        handle = try FileHandle(forWritingTo: url)
        Self.log.info("Recording raw frames to \(url.path, privacy: .public)")
        return url
    }

    func write(_ bytes: [UInt8], at date: Date) throws {
        guard let handle else { return }
        let hex = bytes.map { String(format: "%02x", $0) }.joined()
        let line = String(format: "%.3f\t", date.timeIntervalSince1970) + hex + "\n"
        try handle.write(contentsOf: Data(line.utf8))
    }

    func stop() {
        guard let handle else { return }
        do {
            try handle.close()
        } catch {
            Self.log.error("Closing the recording failed: \(error.localizedDescription, privacy: .public)")
        }
        self.handle = nil
    }
}
