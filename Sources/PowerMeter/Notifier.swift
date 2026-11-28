import Foundation
import os
import PowerMeterCore
import UserNotifications

enum NotificationAccess: Sendable {
    case allowed, denied, notAsked, unavailable

    var label: String {
        switch self {
        case .allowed: "Allowed."
        case .denied: "Blocked by macOS. Turn on Power Meter in System Settings → Notifications."
        case .notAsked: "Not set up yet."
        case .unavailable: "Only available when running PowerMeter.app."
        }
    }
}

/// Posts outage and low-battery notifications. Disabled when running outside the .app bundle
/// (`swift run`), where UNUserNotificationCenter has no bundle to attach to and would crash.
@MainActor
final class Notifier {
    /// `nonisolated`: Logger is Sendable and is used from UserNotifications' completion handlers.
    private nonisolated static let log = Logger(subsystem: "local.powermeter", category: "alerts")

    private var center: UNUserNotificationCenter? {
        Bundle.main.bundleIdentifier == nil ? nil : .current()
    }

    func requestAuthorization() {
        guard let center else {
            Self.log.notice("No bundle identifier (not running as PowerMeter.app): notifications are off")
            return
        }
        center.requestAuthorization(options: [.alert, .sound]) { granted, error in
            if let error {
                Self.log.error("Notification permission request failed: \(error.localizedDescription, privacy: .public)")
            } else if !granted {
                Self.log.notice("Notifications were not allowed")
            }
        }
    }

    func post(_ alert: PowerAlert, hoursRemaining: Double?) {
        Self.log.info("Alert: \(String(describing: alert), privacy: .public)")
        guard isEnabled(alert), let center else { return }
        let content = UNMutableNotificationContent()
        (content.title, content.body) = Self.text(for: alert, hoursRemaining: hoursRemaining)
        content.sound = .default
        let request = UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil)
        center.add(request) { error in
            if let error {
                Self.log.error("Posting a notification failed: \(error.localizedDescription, privacy: .public)")
            }
        }
    }

    /// What macOS currently allows, read fresh each time (the user can change it in System Settings).
    func checkAccess(_ completion: @escaping @MainActor (NotificationAccess) -> Void) {
        guard let center else {
            completion(.unavailable)
            return
        }
        center.getNotificationSettings { settings in
            let access: NotificationAccess = switch settings.authorizationStatus {
            case .denied: .denied
            case .notDetermined: .notAsked
            default: .allowed
            }
            Task { @MainActor in completion(access) }
        }
    }

    /// Posts a sample alert regardless of the alert toggles; `completion` gets an error message or nil.
    func postTest(_ completion: @escaping @MainActor (String?) -> Void) {
        guard let center else {
            completion(NotificationAccess.unavailable.label)
            return
        }
        let content = UNMutableNotificationContent()
        content.title = "Test Alert"
        content.body = "Power Meter notifications are working."
        content.sound = .default
        let request = UNNotificationRequest(identifier: UUID().uuidString, content: content, trigger: nil)
        center.add(request) { error in
            if let error {
                Self.log.error("Test notification failed: \(error.localizedDescription, privacy: .public)")
            }
            let message = error.map { "Test failed: \($0.localizedDescription)" }
            Task { @MainActor in completion(message) }
        }
    }

    private func isEnabled(_ alert: PowerAlert) -> Bool {
        let key = if case .lowBattery = alert { SettingsKey.notifyLowBattery } else { SettingsKey.notifyOutage }
        return UserDefaults.standard.bool(forKey: key)
    }

    static func text(for alert: PowerAlert, hoursRemaining: Double?) -> (String, String) {
        let left = hoursRemaining.map { ", about \(Format.duration(hours: $0)) left" } ?? ""
        switch alert {
        case .outageStarted(let percent):
            return ("Power Outage", "Running on battery at \(Format.percent(percent))\(left).")
        case .powerRestored:
            return ("Power Restored", "The power station is back on grid power.")
        case .lowBattery(let threshold):
            return ("Battery at \(threshold)%", "Reduce the load or plug the power station in\(left).")
        }
    }
}
