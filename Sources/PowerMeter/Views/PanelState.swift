import os
import PowerMeterCore
import SwiftUI

/// View state that SwiftUI code would normally keep in `@State`. In this SDK `@State` is a macro
/// whose plugin (SwiftUIMacros) ships only with Xcode, not the Command Line Tools, so the panel's
/// state lives here; `@Observable` expands through the ObservationMacros plugin, which is installed.
@MainActor
@Observable
final class PanelState {
    private static let log = Logger(subsystem: "local.powermeter", category: "settings")

    var showingSettings = false
    var capacityText = ""
    var capacityError: String?
    private(set) var launchAtLogin = LaunchAtLogin.isEnabled
    private(set) var launchError: String?

    func openSettings() {
        capacityText = String(format: "%g", UserDefaults.standard.double(forKey: SettingsKey.capacityWh))
        capacityError = nil
        launchAtLogin = LaunchAtLogin.isEnabled
        showingSettings = true
    }

    /// Validates on Save / Return and shows the error under the field (no silent clamping).
    func saveCapacity() {
        switch CapacitySetting.validate(capacityText) {
        case .success(let value):
            UserDefaults.standard.set(value, forKey: SettingsKey.capacityWh)
            capacityError = nil
        case .failure(let error):
            capacityError = error.message
        }
    }

    func setLaunchAtLogin(_ enabled: Bool) {
        guard enabled != LaunchAtLogin.isEnabled else { return }
        do {
            try LaunchAtLogin.set(enabled)
            launchError = nil
        } catch {
            Self.log.error("Launch at login change failed: \(error.localizedDescription, privacy: .public)")
            launchError = "Could not change launch at login: \(error.localizedDescription)"
        }
        launchAtLogin = LaunchAtLogin.isEnabled
    }

    /// A two-way binding without `@State` / `@Bindable`.
    func binding<Value>(_ keyPath: ReferenceWritableKeyPath<PanelState, Value>) -> Binding<Value> {
        Binding(get: { self[keyPath: keyPath] }, set: { self[keyPath: keyPath] = $0 })
    }
}
