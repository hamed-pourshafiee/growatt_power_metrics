import Foundation
import PowerMeterCore

/// `PowerMeter --headless` prints decoded telemetry to stdout instead of showing the menu-bar app,
/// for live checks from a terminal.
@main
enum Entry {
    @MainActor
    static func main() {
        if CommandLine.arguments.contains("--headless") {
            HeadlessRunner.run()
        } else {
            PowerMeterApp.main()
        }
    }
}

@MainActor
final class HeadlessRunner {
    private let client = BLEClient()
    private var stream = FrameStream()
    private var decoder = TelemetryDecoder()
    private var lastUnmapped: [String: [UInt8]] = [:]

    static func run() -> Never {
        let runner = HeadlessRunner()
        runner.client.onStateChange = { print("state: \($0.label)") }
        runner.client.onDeviceName = { print("device: \($0)") }
        runner.client.onBytes = { runner.handle($0) }
        runner.client.start()
        RunLoop.main.run()
        exit(0)
    }

    private func handle(_ bytes: [UInt8]) {
        for frame in stream.append(bytes) {
            if case .malformed(let reason) = decoder.apply(frame, at: Date()) { print("malformed: \(reason)") }
            reportUnmapped(frame)
            if frame.type == FrameType.battery { printLine() }
        }
    }

    private func printLine() {
        let t = decoder.telemetry
        let time = Date().formatted(date: .omitted, time: .standard)
        print("\(time)  \(Format.percent(t.batteryPercent))  \(Format.decimal(t.batteryTemperatureC, digits: 1, unit: "°C"))  "
            + "\(Format.decimal(t.batteryVoltageV, digits: 2, unit: "V"))  \(Format.decimal(t.batteryCurrentA, digits: 2, unit: "A"))  "
            + "out \(Format.watts(t.outputTotalW)) (ac \(Format.watts(t.outputACW)))")
        fflush(stdout)
    }

    /// Prints the not-yet-mapped blocks whenever they change, to help map USB / AC input / solar.
    private func reportUnmapped(_ frame: Frame) {
        var parts: [String: [UInt8]] = [:]
        if frame.type == FrameType.status || frame.type == FrameType.flags {
            parts[String(format: "frame 0x%02X", frame.type)] = frame.payload
        } else if frame.type == FrameType.power, let blocks = TLV.parse(frame.payload) {
            for tag: UInt8 in [0xAB, 0xBA] { parts[String(format: "tag 0x%02X", tag)] = blocks[tag] }
        }
        for (name, bytes) in parts where lastUnmapped[name] != bytes {
            let hex = bytes.map { String(format: "%02x", $0) }.joined()
            print("unmapped \(name) \(lastUnmapped[name] == nil ? "is" : "CHANGED to") \(hex)")
            lastUnmapped[name] = bytes
        }
    }
}
