import Foundation

/// Battery capacity in watt-hours, used for the runtime estimate. "INFINITY 1000" suggests 1000 Wh;
/// it stays a setting until it is checked against recorded data (plan §8).
public enum CapacitySetting {
    public static let defaultWh = 1000.0
    public static let allowedRange = 100.0...10_000.0

    public enum ValidationError: Error, Equatable {
        case notANumber
        case outOfRange

        public var message: String {
            switch self {
            case .notANumber: "Enter the capacity as a number of watt-hours."
            case .outOfRange: "Capacity must be between 100 and 10,000 Wh."
            }
        }
    }

    public static func validate(_ text: String) -> Result<Double, ValidationError> {
        let trimmed = text.trimmingCharacters(in: .whitespaces)
        guard let value = Double(trimmed), value.isFinite else { return .failure(.notANumber) }
        guard allowedRange.contains(value) else { return .failure(.outOfRange) }
        return .success(value)
    }
}

/// Display strings, kept here so they are tested.
public enum Format {
    public static let missing = "—"

    public static func watts(_ value: Int?) -> String {
        value.map { "\($0) W" } ?? missing
    }

    public static func percent(_ value: Int?) -> String {
        value.map { "\($0)%" } ?? missing
    }

    public static func decimal(_ value: Double?, digits: Int, unit: String) -> String {
        guard let value else { return missing }
        return String(format: "%.\(digits)f \(unit)", value)
    }

    /// "9 h 30 m", or "45 m" under an hour.
    public static func duration(hours: Double) -> String {
        let minutes = max(0, Int((hours * 60).rounded()))
        let (wholeHours, rest) = minutes.quotientAndRemainder(dividingBy: 60)
        return wholeHours == 0 ? "\(rest) m" : "\(wholeHours) h \(rest) m"
    }
}
