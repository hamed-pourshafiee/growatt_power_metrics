public enum PowerAlert: Equatable, Sendable {
    case outageStarted(batteryPercent: Int?)
    case powerRestored
    case lowBattery(threshold: Int)
}

/// Decides which notifications to post. Each alert fires once per transition; a low-battery
/// threshold fires once going down and re-arms only after the battery is `rearmMargin` above it.
public struct AlertPolicy: Sendable {
    public static let lowBatteryThresholds = [20, 10]
    public static let rearmMargin = 5

    private var armed = Set(lowBatteryThresholds)
    /// The last source other than `.unknown`, so a dropped connection can't repeat an alert.
    private var lastKnownSource: PowerSource?

    public init() {}

    public mutating func evaluate(source: PowerSource, batteryPercent: Int?) -> [PowerAlert] {
        var alerts = sourceAlerts(source, batteryPercent: batteryPercent)
        if let batteryPercent {
            alerts += batteryAlerts(batteryPercent, onBattery: source == .battery)
        }
        return alerts
    }

    private mutating func sourceAlerts(_ source: PowerSource, batteryPercent: Int?) -> [PowerAlert] {
        guard source != .unknown else { return [] }
        defer { lastKnownSource = source }
        if source == .battery, lastKnownSource != .battery {
            return [.outageStarted(batteryPercent: batteryPercent)]
        }
        if source != .battery, lastKnownSource == .battery {
            return [.powerRestored]
        }
        return []
    }

    private mutating func batteryAlerts(_ percent: Int, onBattery: Bool) -> [PowerAlert] {
        for threshold in Self.lowBatteryThresholds
        where !armed.contains(threshold) && percent >= threshold + Self.rearmMargin {
            armed.insert(threshold)
        }
        guard onBattery else { return [] }
        let crossed = armed.filter { percent <= $0 }
        guard let lowest = crossed.min() else { return [] }
        armed.subtract(crossed)
        return [.lowBattery(threshold: lowest)]
    }
}
