import AppKit
import PowerMeterCore
import SwiftUI

struct SettingsView: View {
    private static let notificationSettingsURL = URL(
        string: "x-apple.systempreferences:com.apple.Notifications-Settings.extension")

    let state: PanelState
    let store: TelemetryStore

    @AppStorage(SettingsKey.notifyOutage) private var notifyOutage = true
    @AppStorage(SettingsKey.notifyLowBattery) private var notifyLowBattery = true

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Button { state.showingSettings = false } label: { Label("Back", systemImage: "chevron.left") }
                    .buttonStyle(.borderless)
                Spacer()
                Text("Settings").font(.headline)
                Spacer()
            }
            capacityField
            notificationsSection
            Toggle("Launch at Login", isOn: Binding(get: { state.launchAtLogin }, set: { state.setLaunchAtLogin($0) }))
            if let error = state.launchError {
                Text(error).font(.caption).foregroundStyle(.red)
            }
        }
        .onAppear { store.refreshNotificationAccess() }
    }

    private var capacityField: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text("Battery Capacity (Wh)").font(.caption.weight(.semibold))
            HStack {
                TextField("1000", text: state.binding(\.capacityText))
                    .textFieldStyle(.roundedBorder)
                    .onSubmit { state.saveCapacity() }
                Button("Save") { state.saveCapacity() }
            }
            if let error = state.capacityError {
                Text(error).font(.caption).foregroundStyle(.red)
            }
            Text("Used for the time-left estimate.").font(.caption).foregroundStyle(.secondary)
        }
    }

    private var notificationsSection: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("Notifications").font(.caption.weight(.semibold))
            Toggle("Outage Alerts", isOn: $notifyOutage)
            Toggle("Low Battery Alerts", isOn: $notifyLowBattery)
            if let access = store.notificationAccess {
                Text(access.label)
                    .font(.caption)
                    .foregroundStyle(access == .allowed ? Color.secondary : Color.red)
            }
            HStack {
                Button("Send Test Alert") { store.sendTestAlert() }
                if store.notificationAccess == .denied, let url = Self.notificationSettingsURL {
                    Button("Open Notification Settings") { NSWorkspace.shared.open(url) }
                }
            }
            .controlSize(.small)
            if let result = store.testAlertResult {
                Text(result).font(.caption).foregroundStyle(.secondary)
            }
        }
    }
}
