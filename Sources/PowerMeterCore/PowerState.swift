import Foundation

public enum PowerSource: String, Equatable, Sendable {
    case unknown
    case grid
    case battery
    case charging
}

/// Works out whether the station runs on grid or battery. AC input, when known, decides grid vs no
/// grid: a heavy load can make the battery discharge with the grid present, and that is not an
/// outage. Without AC input the battery current alone decides. A source must hold for `debounce`
/// seconds before it is accepted, and the ambiguous cases keep the current source, so a short load
/// spike can't flap the state.
public struct PowerStateMachine: Sendable {
    public static let onBatteryAtOrBelowA = -0.30
    public static let onGridAtOrAboveA = -0.10
    public static let chargingAtOrAboveA = 0.30
    public static let gridInputAtLeastW = 5
    public static let debounce: TimeInterval = 15

    private struct Pending: Sendable {
        let source: PowerSource
        let since: Date
    }

    public private(set) var source: PowerSource = .unknown
    private var pending: Pending?

    public init() {}

    @discardableResult
    public mutating func update(currentA: Double, inputACW: Int? = nil, at date: Date) -> PowerSource {
        guard let candidate = Self.classify(currentA: currentA, inputACW: inputACW), candidate != source else {
            pending = nil
            return source
        }
        if let pending, pending.source == candidate {
            if date.timeIntervalSince(pending.since) >= Self.debounce {
                source = candidate
                self.pending = nil
            }
        } else {
            pending = Pending(source: candidate, since: date)
        }
        return source
    }

    /// Forget the state, e.g. after the connection drops.
    public mutating func reset() {
        source = .unknown
        pending = nil
    }

    /// Nil when the reading is ambiguous, where the current source is kept.
    static func classify(currentA: Double, inputACW: Int?) -> PowerSource? {
        if let inputACW {
            if inputACW >= gridInputAtLeastW { return currentA >= chargingAtOrAboveA ? .charging : .grid }
            // No AC input and discharging: an outage. No AC input and not discharging is ambiguous:
            // full and idle on grid reads 0 W too.
            return currentA <= onBatteryAtOrBelowA ? .battery : nil
        }
        if currentA <= onBatteryAtOrBelowA { return .battery }
        if currentA >= chargingAtOrAboveA { return .charging }
        if currentA >= onGridAtOrAboveA { return .grid }
        return nil
    }
}
