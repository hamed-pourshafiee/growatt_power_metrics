import PowerMeterCore
import SwiftUI

/// The menu-bar item: an icon for the power source plus "95% · 94 W".
struct MenuBarLabel: View {
    let store: TelemetryStore

    var body: some View {
        HStack(spacing: 3) {
            Image(systemName: Self.symbol(connection: store.connection, source: store.powerSource,
                                          percent: store.telemetry.batteryPercent))
            Text(Self.title(connection: store.connection, telemetry: store.telemetry))
                .monospacedDigit()
        }
    }

    static func symbol(connection: ConnectionState, source: PowerSource, percent: Int?) -> String {
        guard connection == .connected else { return "bolt.slash" }
        switch source {
        case .charging: return "battery.100percent.bolt"
        case .grid: return "powerplug"
        case .battery, .unknown:
            let level = percent ?? 0
            let bucket = level >= 88 ? 100 : level >= 63 ? 75 : level >= 38 ? 50 : level >= 13 ? 25 : 0
            return "battery.\(bucket)percent"
        }
    }

    static func title(connection: ConnectionState, telemetry: Telemetry) -> String {
        guard connection == .connected, let percent = telemetry.batteryPercent else { return Format.missing }
        guard let watts = telemetry.outputTotalW else { return Format.percent(percent) }
        return "\(Format.percent(percent)) · \(Format.watts(watts))"
    }
}
