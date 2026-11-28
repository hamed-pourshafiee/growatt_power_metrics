import Foundation
import Testing
@testable import PowerMeterCore

private let start = Date(timeIntervalSince1970: 1_000_000)

/// Feeds one reading per second for `seconds` seconds starting at `from`.
private func feed(
    _ machine: inout PowerStateMachine, amps: Double, inputW: Int? = nil, seconds: Int, from: Int
) -> PowerSource {
    var source = machine.source
    for second in from..<(from + seconds) {
        source = machine.update(currentA: amps, inputACW: inputW, at: start.addingTimeInterval(TimeInterval(second)))
    }
    return source
}

/// Runs a capture through decoder + state machine the way the app does (AC input included).
private func finalSource(of fixture: String) throws -> (source: PowerSource, firstChange: Double?) {
    var stream = FrameStream()
    var decoder = TelemetryDecoder()
    var machine = PowerStateMachine()
    var firstChange: Double?
    for chunk in try Fixtures.load(fixture) {
        for frame in stream.append(chunk.bytes) where decoder.apply(frame, at: Date()) == .decoded {
            guard frame.type == FrameType.battery, let amps = decoder.telemetry.batteryCurrentA else { continue }
            let before = machine.source
            machine.update(currentA: amps, inputACW: decoder.telemetry.inputACW, at: Date(timeIntervalSince1970: chunk.time))
            if before == .unknown, machine.source != .unknown { firstChange = chunk.time }
        }
    }
    return (machine.source, firstChange)
}

@Suite("PowerStateMachine")
struct PowerStateTests {
    @Test func goesOnBatteryAfterFifteenSecondsOfDischarge() {
        var machine = PowerStateMachine()
        #expect(feed(&machine, amps: -3.0, seconds: 10, from: 0) == .unknown)
        #expect(feed(&machine, amps: -3.0, seconds: 6, from: 10) == .battery)
    }

    @Test func aFiveSecondSpikeDoesNotLeaveGrid() {
        var machine = PowerStateMachine()
        #expect(feed(&machine, amps: 0, seconds: 16, from: 0) == .grid)
        #expect(feed(&machine, amps: -3.0, seconds: 5, from: 16) == .grid)
        #expect(feed(&machine, amps: 0, seconds: 30, from: 21) == .grid)
    }

    @Test func returnsToGridWhenDischargeStops() {
        var machine = PowerStateMachine()
        _ = feed(&machine, amps: -3.0, seconds: 16, from: 0)
        #expect(feed(&machine, amps: -0.05, seconds: 16, from: 16) == .grid)
    }

    @Test func detectsCharging() {
        var machine = PowerStateMachine()
        #expect(feed(&machine, amps: 2.5, seconds: 16, from: 0) == .charging)
    }

    @Test func theHysteresisBandKeepsTheCurrentSource() {
        var machine = PowerStateMachine()
        _ = feed(&machine, amps: -3.0, seconds: 16, from: 0)
        #expect(feed(&machine, amps: -0.20, seconds: 60, from: 16) == .battery)
    }

    @Test func resetForgetsTheSource() {
        var machine = PowerStateMachine()
        _ = feed(&machine, amps: -3.0, seconds: 16, from: 0)
        machine.reset()
        #expect(machine.source == .unknown)
    }

    @Test func withACInputAHeavyLoadOnGridIsNotAnOutage() {
        var machine = PowerStateMachine()
        #expect(feed(&machine, amps: -2.0, inputW: 441, seconds: 30, from: 0) == .grid)
    }

    @Test func withACInputChargingIsDetected() {
        var machine = PowerStateMachine()
        #expect(feed(&machine, amps: 9.07, inputW: 441, seconds: 16, from: 0) == .charging)
    }

    @Test func noACInputWhileDischargingIsAnOutage() {
        var machine = PowerStateMachine()
        _ = feed(&machine, amps: 9.07, inputW: 441, seconds: 16, from: 0)
        #expect(feed(&machine, amps: -3.0, inputW: 0, seconds: 16, from: 16) == .battery)
    }

    @Test func noACInputAndNoDischargeKeepsTheCurrentSource() {
        var onGrid = PowerStateMachine()
        _ = feed(&onGrid, amps: 0, inputW: 441, seconds: 16, from: 0)
        #expect(feed(&onGrid, amps: 0, inputW: 0, seconds: 60, from: 16) == .grid)
        var onBattery = PowerStateMachine()
        _ = feed(&onBattery, amps: -3.0, inputW: 0, seconds: 16, from: 0)
        #expect(feed(&onBattery, amps: 0, inputW: 0, seconds: 60, from: 16) == .battery)
    }

    @Test func theOutageRecordingIsOnBattery() throws {
        let result = try finalSource(of: "steady-93w")
        #expect(result.source == .battery)
        #expect((15.0...17.0).contains(try #require(result.firstChange)))
    }

    @Test func theGridRecordingIsCharging() throws {
        #expect(try finalSource(of: "grid-charging-usb-phone").source == .charging)
    }
}

@Suite("AlertPolicy")
struct AlertPolicyTests {
    @Test func announcesAnOutageOnceAndThenTheRestore() {
        var policy = AlertPolicy()
        #expect(policy.evaluate(source: .grid, batteryPercent: 95).isEmpty)
        #expect(policy.evaluate(source: .battery, batteryPercent: 95) == [.outageStarted(batteryPercent: 95)])
        #expect(policy.evaluate(source: .battery, batteryPercent: 94).isEmpty)
        #expect(policy.evaluate(source: .grid, batteryPercent: 94) == [.powerRestored])
        #expect(policy.evaluate(source: .grid, batteryPercent: 94).isEmpty)
    }

    @Test func announcesAnOutageAlreadyUnderwayAtLaunch() {
        var policy = AlertPolicy()
        #expect(policy.evaluate(source: .battery, batteryPercent: 92) == [.outageStarted(batteryPercent: 92)])
    }

    @Test func aDroppedConnectionDoesNotRepeatTheOutageAlert() {
        var policy = AlertPolicy()
        _ = policy.evaluate(source: .battery, batteryPercent: 90)
        #expect(policy.evaluate(source: .unknown, batteryPercent: nil).isEmpty)
        #expect(policy.evaluate(source: .battery, batteryPercent: 90).isEmpty)
    }

    @Test func eachLowBatteryThresholdFiresOnceGoingDown() {
        var policy = AlertPolicy()
        _ = policy.evaluate(source: .battery, batteryPercent: 30)
        #expect(policy.evaluate(source: .battery, batteryPercent: 21).isEmpty)
        #expect(policy.evaluate(source: .battery, batteryPercent: 20) == [.lowBattery(threshold: 20)])
        #expect(policy.evaluate(source: .battery, batteryPercent: 19).isEmpty)
        #expect(policy.evaluate(source: .battery, batteryPercent: 10) == [.lowBattery(threshold: 10)])
        #expect(policy.evaluate(source: .battery, batteryPercent: 9).isEmpty)
    }

    @Test func aBigDropFiresOnlyTheLowestThreshold() {
        var policy = AlertPolicy()
        _ = policy.evaluate(source: .battery, batteryPercent: 50)
        #expect(policy.evaluate(source: .battery, batteryPercent: 8) == [.lowBattery(threshold: 10)])
        #expect(policy.evaluate(source: .battery, batteryPercent: 7).isEmpty)
    }

    @Test func reArmsOnlyFiveAboveTheThreshold() {
        var policy = AlertPolicy()
        _ = policy.evaluate(source: .battery, batteryPercent: 30)
        _ = policy.evaluate(source: .battery, batteryPercent: 20)
        _ = policy.evaluate(source: .battery, batteryPercent: 24)
        #expect(policy.evaluate(source: .battery, batteryPercent: 20).isEmpty)
        _ = policy.evaluate(source: .battery, batteryPercent: 25)
        #expect(policy.evaluate(source: .battery, batteryPercent: 20) == [.lowBattery(threshold: 20)])
    }

    @Test func staysQuietAboutLowBatteryWhileOnGrid() {
        var policy = AlertPolicy()
        #expect(policy.evaluate(source: .charging, batteryPercent: 15).isEmpty)
    }
}
