import PowerMeterCore
import SwiftUI

/// Big battery %, its bar, and what the station is doing ("On Battery · 9 h 30 m left").
struct BatterySummaryView: View {
    let store: TelemetryStore

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .firstTextBaseline) {
                Text(Format.percent(store.telemetry.batteryPercent))
                    .font(.system(size: 34, weight: .bold, design: .rounded))
                    .monospacedDigit()
                Spacer()
                Text(status).font(.callout).foregroundStyle(statusColor)
            }
            ProgressView(value: Double(store.telemetry.batteryPercent ?? 0), total: 100)
                .tint(barColor)
        }
    }

    private var status: String {
        switch store.powerSource {
        case .battery:
            return store.hoursRemaining.map { "On Battery · \(Format.duration(hours: $0)) left" } ?? "On Battery"
        case .grid: return "On Grid"
        case .charging: return "Charging"
        case .unknown: return store.connection == .connected ? "Checking…" : store.connection.label
        }
    }

    private var statusColor: Color {
        store.powerSource == .battery ? .orange : .secondary
    }

    private var barColor: Color {
        let percent = store.telemetry.batteryPercent ?? 0
        return percent <= 10 ? .red : percent <= 20 ? .orange : .green
    }
}

/// Input (AC, solar) and output (AC, USB) side by side.
struct PowerFlowView: View {
    let telemetry: Telemetry

    var body: some View {
        HStack(alignment: .top, spacing: 10) {
            ReadingGroup(title: "Input", rows: [
                ("AC", Format.watts(telemetry.inputACW)),
                ("Solar", Format.watts(telemetry.inputSolarW)),
                ("Total", Format.watts(telemetry.inputTotalW)),
            ])
            ReadingGroup(title: "Output", rows: [
                ("AC", Format.watts(telemetry.outputACW)),
                ("USB", Format.watts(telemetry.outputUSBW)),
                ("Total", Format.watts(telemetry.outputTotalW)),
            ])
        }
    }
}

struct BatteryDetailsView: View {
    let telemetry: Telemetry

    var body: some View {
        ReadingGroup(title: "Battery", rows: [
            ("Voltage", Format.decimal(telemetry.batteryVoltageV, digits: 2, unit: "V")),
            ("Current", Format.decimal(telemetry.batteryCurrentA, digits: 2, unit: "A")),
            ("Power", Format.decimal(telemetry.batteryPowerW, digits: 0, unit: "W")),
            ("Temperature", Format.decimal(telemetry.batteryTemperatureC, digits: 1, unit: "°C")),
        ])
    }
}

/// A titled box of label/value rows.
struct ReadingGroup: View {
    let title: String
    let rows: [(String, String)]

    var body: some View {
        GroupBox {
            VStack(spacing: 4) {
                ForEach(rows, id: \.0) { label, value in
                    HStack {
                        Text(label).foregroundStyle(.secondary)
                        Spacer()
                        Text(value).monospacedDigit()
                    }
                    .font(.callout)
                }
            }
        } label: {
            Text(title).font(.subheadline.weight(.semibold))
        }
    }
}
