import Foundation
import Testing
@testable import PowerMeterCore

/// Decodes every chunk of a capture, returning the telemetry after each chunk with its time.
private func replay(_ chunks: [RecordedChunk]) -> (frames: Int, rejected: Int, states: [(Double, Telemetry)]) {
    var stream = FrameStream()
    var decoder = TelemetryDecoder()
    var frames = 0
    var states: [(Double, Telemetry)] = []
    for chunk in chunks {
        for frame in stream.append(chunk.bytes) {
            frames += 1
            _ = decoder.apply(frame, at: Date(timeIntervalSince1970: chunk.time))
        }
        states.append((chunk.time, decoder.telemetry))
    }
    return (frames, stream.rejectedFrames, states)
}

private func singleFrame(_ bytes: [UInt8]) throws -> Frame {
    var stream = FrameStream()
    return try #require(stream.append(bytes).first)
}

@Suite("TelemetryDecoder")
struct TelemetryDecoderTests {
    @Test func decodesTheBatteryFrame() throws {
        var decoder = TelemetryDecoder()
        let now = Date()
        #expect(decoder.apply(try singleFrame(Fixtures.batteryFrame), at: now) == .decoded)
        let telemetry = decoder.telemetry
        #expect(telemetry.batteryPercent == 98)
        #expect(telemetry.batteryCurrentA == -3.50)
        #expect(telemetry.batteryTemperatureC == 32.3)
        #expect(telemetry.batteryVoltageV == 33.14)
        #expect(telemetry.updatedAt == now)
    }

    @Test func decodesThePowerFrame() throws {
        var decoder = TelemetryDecoder()
        #expect(decoder.apply(try singleFrame(Fixtures.powerFrame), at: Date()) == .decoded)
        // Recorded during the outage: no input, nothing on USB.
        #expect(decoder.telemetry.outputTotalW == 107)
        #expect(decoder.telemetry.outputACW == 107)
        #expect(decoder.telemetry.outputUSBW == 0)
        #expect(decoder.telemetry.inputTotalW == 0)
        #expect(decoder.telemetry.inputACW == 0)
        #expect(decoder.telemetry.inputSolarW == 0)
    }

    /// Grid back, charging; a phone on USB from t ≈ 42 s to 80 s (recorded by the app, 12:56).
    @Test func replaysTheGridChargingRecordingWithAPhoneOnUSB() throws {
        let chunks = try Fixtures.load("grid-charging-usb-phone")
        let result = replay(chunks)
        #expect(result.frames == 405)
        #expect(result.rejected == 0)
        let decoded = result.states.filter { $0.1.outputTotalW != nil }
        #expect(decoded.allSatisfy { (437...445).contains($0.1.inputACW!) })
        #expect(decoded.allSatisfy { $0.1.inputTotalW == $0.1.inputACW && $0.1.inputSolarW == 0 })
        #expect(decoded.allSatisfy { $0.1.outputTotalW == $0.1.outputACW! + $0.1.outputUSBW! })
        let phoneOn = decoded.filter { (45.0...78.0).contains($0.0) }.map { $0.1.outputUSBW! }
        let phoneOff = decoded.filter { $0.0 < 41 || $0.0 > 81 }.map { $0.1.outputUSBW! }
        #expect(!phoneOn.isEmpty && phoneOn.allSatisfy { (20...23).contains($0) })
        #expect(!phoneOff.isEmpty && phoneOff.allSatisfy { $0 == 0 })
    }

    /// Total − AC must agree with the USB value the device also reports alone at 0xAA v[20..21].
    @Test func derivedUSBMatchesTheDevicesOwnUSBValue() throws {
        var stream = FrameStream()
        var decoder = TelemetryDecoder()
        var checked = 0
        for chunk in try Fixtures.load("grid-charging-usb-phone") {
            for frame in stream.append(chunk.bytes) where frame.type == FrameType.power {
                _ = decoder.apply(frame, at: Date())
                let block = try #require(TLV.parse(frame.payload)?[0xAA])
                #expect(decoder.telemetry.outputUSBW == Int(try #require(block.uint16BE(at: 20))))
                checked += 1
            }
        }
        #expect(checked > 90)
    }

    @Test func ignoresFramesWithNoMappedFields() throws {
        var decoder = TelemetryDecoder()
        #expect(decoder.apply(try singleFrame(Fixtures.statusFrame), at: Date()) == .ignored)
        #expect(decoder.apply(try singleFrame(Fixtures.flagsFrame), at: Date()) == .ignored)
        #expect(decoder.telemetry == Telemetry())
    }

    @Test func rejectsAShortBatteryFrame() {
        var decoder = TelemetryDecoder()
        let outcome = decoder.apply(Frame(type: FrameType.battery, payload: [0x61, 0x64]), at: Date())
        #expect(outcome == .malformed("battery frame has 2 bytes, expected 53"))
        #expect(decoder.telemetry.batteryPercent == nil)
    }

    @Test func rejectsABatteryPercentOver100() throws {
        var payload = try singleFrame(Fixtures.batteryFrame).payload
        payload[0] = 101
        var decoder = TelemetryDecoder()
        #expect(decoder.apply(Frame(type: FrameType.battery, payload: payload), at: Date()) != .decoded)
        #expect(decoder.telemetry.batteryPercent == nil)
    }

    @Test func rejectsAPowerFrameWithoutAnOutputBlock() {
        var decoder = TelemetryDecoder()
        let payload: [UInt8] = [0xAB, 0x02, 0x00, 0x00]
        #expect(decoder.apply(Frame(type: FrameType.power, payload: payload), at: Date()) != .decoded)
    }

    @Test func batteryPowerIsVoltageTimesCurrent() throws {
        var decoder = TelemetryDecoder()
        _ = decoder.apply(try singleFrame(Fixtures.batteryFrame), at: Date())
        let watts = try #require(decoder.telemetry.batteryPowerW)
        #expect(abs(watts - (-115.99)) < 0.01)
    }

    @Test func replaysTheSteadyRecording() throws {
        let result = replay(try Fixtures.load("steady-93w"))
        #expect(result.frames == 463)
        #expect(result.rejected == 0)
        let decoded = result.states.map(\.1).filter { $0.outputTotalW != nil && $0.batteryPercent != nil }
        #expect(decoded.allSatisfy { (90...96).contains($0.outputTotalW!) })
        // Discharging: 97 % until t ≈ 101 s, then 96 %, never rising.
        let percents = decoded.compactMap(\.batteryPercent)
        #expect(percents.first == 97)
        #expect(percents.last == 96)
        #expect(zip(percents, percents.dropFirst()).allSatisfy { $0 >= $1 })
    }

    /// The MacBook charger was plugged into AC at 11:01:12 and unplugged at 11:01:27 (t ≈ 31–46 s).
    @Test func replaysTheMacBookChargerStep() throws {
        let result = replay(try Fixtures.load("macbook-charger-step"))
        #expect(result.frames == 349)
        #expect(result.rejected == 0)
        let outputs = result.states.compactMap { time, telemetry in telemetry.outputTotalW.map { (time, $0) } }
        let duringCharge = outputs.filter { (30.0...47.0).contains($0.0) }.map(\.1)
        let outside = outputs.filter { $0.0 < 29 || $0.0 > 48 }.map(\.1)
        #expect(duringCharge.max() == 165)
        #expect(outside.allSatisfy { (90...96).contains($0) })
    }
}
