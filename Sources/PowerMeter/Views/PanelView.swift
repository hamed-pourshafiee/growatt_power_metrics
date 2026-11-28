import PowerMeterCore
import SwiftUI

/// The window that opens from the menu-bar item.
struct PanelView: View {
    let store: TelemetryStore
    let state: PanelState

    var body: some View {
        Group {
            if state.showingSettings {
                SettingsView(state: state, store: store)
            } else {
                readings
            }
        }
        .padding(14)
        .frame(width: 320)
    }

    private var readings: some View {
        VStack(alignment: .leading, spacing: 12) {
            header
            BatterySummaryView(store: store)
            PowerFlowView(telemetry: store.telemetry)
            BatteryDetailsView(telemetry: store.telemetry)
            Divider()
            footer
        }
    }

    private var header: some View {
        HStack {
            Text(store.deviceName).font(.headline)
            Spacer()
            Circle().fill(connectionColor).frame(width: 8, height: 8)
            Text(store.connection.label).font(.caption).foregroundStyle(.secondary)
        }
    }

    private var connectionColor: Color {
        switch store.connection {
        case .connected: .green
        case .connecting, .scanning, .starting: .orange
        case .released: .gray
        case .bluetoothOff, .unauthorized: .red
        }
    }

    private var footer: some View {
        VStack(alignment: .leading, spacing: 8) {
            TimelineView(.periodic(from: .now, by: 1)) { context in
                Text(updatedText(now: context.date)).font(.caption).foregroundStyle(.secondary)
            }
            if let url = store.recordingURL {
                Text("Recording to \(url.lastPathComponent)").font(.caption).foregroundStyle(.orange)
            }
            if let error = store.recordingError {
                Text(error).font(.caption).foregroundStyle(.red)
            }
            HStack {
                Button(store.isReleased ? "Reconnect" : "Release for Android App") { store.toggleRelease() }
                Button(store.isRecording ? "Stop Recording" : "Record Raw Frames") { store.toggleRecording() }
            }
            HStack {
                Button("Settings…") { state.openSettings() }
                Spacer()
                Button("Quit") { NSApplication.shared.terminate(nil) }
            }
        }
        .controlSize(.small)
    }

    private func updatedText(now: Date) -> String {
        guard let updated = store.telemetry.updatedAt else { return "No readings yet" }
        let seconds = max(0, Int(now.timeIntervalSince(updated)))
        if seconds < 60 { return "Updated \(seconds) s ago" }
        return "Updated \(Format.duration(hours: Double(seconds) / 3600)) ago"
    }
}
