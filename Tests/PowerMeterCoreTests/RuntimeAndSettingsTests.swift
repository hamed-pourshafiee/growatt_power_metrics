import Foundation
import Testing
@testable import PowerMeterCore

@Suite("RuntimeEstimator")
struct RuntimeEstimatorTests {
    @Test func ninetyFivePercentOfAThousandWhAtOneHundredWattsIsNineAndAHalfHours() {
        #expect(RuntimeEstimator.hoursRemaining(batteryPercent: 95, capacityWh: 1000, dischargeW: 100) == 9.5)
    }

    @Test(arguments: [0.0, 0.5, -50.0])
    func givesNoEstimateWhenNotDischarging(dischargeW: Double) {
        #expect(RuntimeEstimator.hoursRemaining(batteryPercent: 95, capacityWh: 1000, dischargeW: dischargeW) == nil)
    }

    @Test func averagesTheLastMinute() {
        var estimator = RuntimeEstimator()
        let start = Date(timeIntervalSince1970: 0)
        estimator.add(batteryPowerW: -300, at: start)
        estimator.add(batteryPowerW: -100, at: start.addingTimeInterval(61))
        estimator.add(batteryPowerW: -100, at: start.addingTimeInterval(62))
        #expect(estimator.averageDischargeW == 100)
        #expect(estimator.hoursRemaining(batteryPercent: 50, capacityWh: 1000) == 5)
    }

    @Test func hasNoEstimateWithoutSamples() {
        #expect(RuntimeEstimator().hoursRemaining(batteryPercent: 50, capacityWh: 1000) == nil)
    }
}

@Suite("CapacitySetting")
struct CapacitySettingTests {
    @Test(arguments: ["100", "1000", " 2048 ", "10000"])
    func acceptsValuesInRange(text: String) {
        #expect((try? CapacitySetting.validate(text).get()) != nil)
    }

    @Test(arguments: ["99", "0", "-1000", "10001"])
    func rejectsValuesOutOfRange(text: String) {
        #expect(CapacitySetting.validate(text) == .failure(.outOfRange))
    }

    @Test(arguments: ["", "abc", "1000Wh", "inf", "nan"])
    func rejectsNonNumbers(text: String) {
        #expect(CapacitySetting.validate(text) == .failure(.notANumber))
    }
}

@Suite("Format")
struct FormatTests {
    @Test func formatsDurations() {
        #expect(Format.duration(hours: 9.5) == "9 h 30 m")
        #expect(Format.duration(hours: 0.75) == "45 m")
        #expect(Format.duration(hours: -1) == "0 m")
    }

    @Test func showsADashForUnknownValues() {
        #expect(Format.watts(nil) == "—")
        #expect(Format.percent(nil) == "—")
        #expect(Format.decimal(nil, digits: 1, unit: "°C") == "—")
    }

    @Test func formatsKnownValues() {
        #expect(Format.watts(94) == "94 W")
        #expect(Format.percent(95) == "95%")
        #expect(Format.decimal(31.26, digits: 1, unit: "°C") == "31.3 °C")
        #expect(Format.decimal(-3.034, digits: 2, unit: "A") == "-3.03 A")
    }
}
