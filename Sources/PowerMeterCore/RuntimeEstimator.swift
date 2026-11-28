import Foundation

/// Time left on battery: stored energy (battery % × capacity) ÷ discharge power averaged over a
/// short window, so one noisy reading doesn't swing the estimate.
public struct RuntimeEstimator: Sendable {
    public static let window: TimeInterval = 60
    /// Below this the station is effectively idle and any estimate would be meaningless.
    public static let minimumDischargeW = 1.0

    private struct Sample: Sendable {
        let date: Date
        let dischargeW: Double
    }

    private var samples: [Sample] = []

    public init() {}

    /// `batteryPowerW` is negative while discharging, as `Telemetry.batteryPowerW` reports it.
    public mutating func add(batteryPowerW: Double, at date: Date) {
        samples.append(Sample(date: date, dischargeW: -batteryPowerW))
        samples.removeAll { date.timeIntervalSince($0.date) > Self.window }
    }

    public mutating func reset() {
        samples.removeAll()
    }

    public var averageDischargeW: Double? {
        guard !samples.isEmpty else { return nil }
        return samples.map(\.dischargeW).reduce(0, +) / Double(samples.count)
    }

    public func hoursRemaining(batteryPercent: Int, capacityWh: Double) -> Double? {
        guard let averageDischargeW else { return nil }
        return Self.hoursRemaining(batteryPercent: batteryPercent, capacityWh: capacityWh, dischargeW: averageDischargeW)
    }

    public static func hoursRemaining(batteryPercent: Int, capacityWh: Double, dischargeW: Double) -> Double? {
        guard dischargeW >= minimumDischargeW, capacityWh > 0, (0...100).contains(batteryPercent) else { return nil }
        return Double(batteryPercent) / 100 * capacityWh / dischargeW
    }
}
