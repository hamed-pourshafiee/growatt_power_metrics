import Foundation

/// The latest readings from the power station. A nil field is not (yet) known.
public struct Telemetry: Equatable, Sendable {
    public var batteryPercent: Int?
    public var batteryTemperatureC: Double?
    public var batteryVoltageV: Double?
    /// Negative while discharging.
    public var batteryCurrentA: Double?
    public var outputTotalW: Int?
    public var outputACW: Int?
    /// Output total − AC output, so it is right whichever USB port carries the load (plan §3).
    public var outputUSBW: Int?
    /// The two input values are equal without solar, so which is total and which is AC is taken by
    /// analogy with the output pair (total first); unconfirmed until solar is connected (plan §3).
    public var inputTotalW: Int?
    public var inputACW: Int?
    /// Input total − AC input.
    public var inputSolarW: Int?
    public var updatedAt: Date?

    public init() {}

    /// Battery power in watts, negative while discharging.
    public var batteryPowerW: Double? {
        guard let volts = batteryVoltageV, let amps = batteryCurrentA else { return nil }
        return volts * amps
    }
}

public enum DecodeOutcome: Equatable, Sendable {
    case decoded
    /// A frame type with no mapped fields (0x50, 0x52).
    case ignored
    case malformed(String)
}

/// Folds validated frames into `Telemetry`. Frame 0x53 carries the battery; frame 0x51's 0xAA block
/// carries input total/AC at v[0..3] and output total/AC at v[8..11] (USB also shows alone at v[20..21]).
public struct TelemetryDecoder: Sendable {
    enum PowerTag {
        static let power: UInt8 = 0xAA
    }

    static let batteryPayloadLength = 53

    public private(set) var telemetry = Telemetry()

    public init() {}

    public mutating func apply(_ frame: Frame, at date: Date) -> DecodeOutcome {
        let outcome: DecodeOutcome
        switch frame.type {
        case FrameType.battery: outcome = decodeBattery(frame.payload)
        case FrameType.power: outcome = decodePower(frame.payload)
        default: return .ignored
        }
        if outcome == .decoded { telemetry.updatedAt = date }
        return outcome
    }

    private mutating func decodeBattery(_ payload: [UInt8]) -> DecodeOutcome {
        guard payload.count >= Self.batteryPayloadLength,
              let current = payload.int32BE(at: 6),
              let temperature = payload.int16BE(at: 30),
              let voltage = payload.uint16BE(at: 51)
        else {
            return .malformed("battery frame has \(payload.count) bytes, expected \(Self.batteryPayloadLength)")
        }
        guard payload[0] <= 100 else { return .malformed("battery percent \(payload[0]) is out of range") }
        telemetry.batteryPercent = Int(payload[0])
        telemetry.batteryCurrentA = Double(current) / 100
        telemetry.batteryTemperatureC = Double(temperature) / 10
        telemetry.batteryVoltageV = Double(voltage) / 100
        return .decoded
    }

    private mutating func decodePower(_ payload: [UInt8]) -> DecodeOutcome {
        guard let blocks = TLV.parse(payload) else { return .malformed("power frame blocks overrun the payload") }
        guard let block = blocks[PowerTag.power],
              let inputTotal = block.uint16BE(at: 0),
              let inputAC = block.uint16BE(at: 2),
              let outputTotal = block.uint16BE(at: 8),
              let outputAC = block.uint16BE(at: 10)
        else {
            return .malformed("power frame has no complete 0xAA block")
        }
        telemetry.inputTotalW = Int(inputTotal)
        telemetry.inputACW = Int(inputAC)
        telemetry.inputSolarW = max(0, Int(inputTotal) - Int(inputAC))
        telemetry.outputTotalW = Int(outputTotal)
        telemetry.outputACW = Int(outputAC)
        telemetry.outputUSBW = max(0, Int(outputTotal) - Int(outputAC))
        return .decoded
    }
}
