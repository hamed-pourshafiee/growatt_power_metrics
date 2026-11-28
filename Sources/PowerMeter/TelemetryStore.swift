import Foundation
import Observation
import os
import PowerMeterCore

enum SettingsKey {
    static let capacityWh = "capacityWh"
    static let notifyOutage = "notifyOutage"
    static let notifyLowBattery = "notifyLowBattery"
}

/// The app's single source of truth: owns the BLE client and turns its bytes into telemetry,
/// power state, a runtime estimate and notifications.
@MainActor
@Observable
final class TelemetryStore {
    private static let log = Logger(subsystem: "local.powermeter", category: "decode")
    private static let problemReportInterval: TimeInterval = 60

    private(set) var telemetry = Telemetry()
    private(set) var connection: ConnectionState = .starting
    private(set) var powerSource: PowerSource = .unknown
    private(set) var hoursRemaining: Double?
    private(set) var deviceName = "INFINITY 1000"
    private(set) var recordingURL: URL?
    private(set) var recordingError: String?
    private(set) var notificationAccess: NotificationAccess?
    private(set) var testAlertResult: String?

    @ObservationIgnored private let client = BLEClient()
    @ObservationIgnored private let notifier: Notifier
    @ObservationIgnored private let recorder = FrameRecorder()
    @ObservationIgnored private var stream = FrameStream()
    @ObservationIgnored private var decoder = TelemetryDecoder()
    @ObservationIgnored private var powerState = PowerStateMachine()
    @ObservationIgnored private var alertPolicy = AlertPolicy()
    @ObservationIgnored private var runtime = RuntimeEstimator()
    @ObservationIgnored private var malformedFrames = 0
    @ObservationIgnored private var reportedProblems = 0
    @ObservationIgnored private var lastProblemReport = Date()
    @ObservationIgnored private var activity: NSObjectProtocol?

    init(notifier: Notifier) {
        self.notifier = notifier
        UserDefaults.standard.register(defaults: [
            SettingsKey.capacityWh: CapacitySetting.defaultWh,
            SettingsKey.notifyOutage: true,
            SettingsKey.notifyLowBattery: true,
        ])
        client.onBytes = { [weak self] bytes in self?.handle(bytes) }
        client.onStateChange = { [weak self] state in self?.connectionChanged(state) }
        client.onDeviceName = { [weak self] name in self?.deviceName = Self.displayName(for: name) }
    }

    func start() {
        // Keep App Nap from throttling readings and alerts while the panel is closed.
        activity = ProcessInfo.processInfo.beginActivity(
            options: .userInitiatedAllowingIdleSystemSleep, reason: "Monitoring the power station")
        notifier.requestAuthorization()
        client.start()
    }

    var isReleased: Bool { connection == .released }
    var isRecording: Bool { recordingURL != nil }

    func toggleRelease() {
        isReleased ? client.reconnect() : client.release()
    }

    func toggleRecording() {
        if isRecording {
            recorder.stop()
            recordingURL = nil
            return
        }
        do {
            recordingURL = try recorder.start()
            recordingError = nil
        } catch {
            Self.log.error("Could not start recording: \(error.localizedDescription, privacy: .public)")
            recordingError = "Could not start recording: \(error.localizedDescription)"
        }
    }

    func refreshNotificationAccess() {
        notifier.checkAccess { [weak self] access in self?.notificationAccess = access }
    }

    func sendTestAlert() {
        testAlertResult = nil
        notifier.postTest { [weak self] error in
            self?.testAlertResult = error ?? "Test alert sent. If nothing appeared, check System Settings → Notifications."
            self?.refreshNotificationAccess()
        }
    }

    private func handle(_ bytes: [UInt8]) {
        let now = Date()
        record(bytes, at: now)
        for frame in stream.append(bytes) {
            switch decoder.apply(frame, at: now) {
            case .decoded where frame.type == FrameType.battery: batteryUpdated(at: now)
            case .decoded, .ignored: break
            case .malformed(let reason):
                malformedFrames += 1
                Self.log.debug("Malformed frame 0x\(String(frame.type, radix: 16), privacy: .public): \(reason, privacy: .public)")
            }
        }
        telemetry = decoder.telemetry
        reportProblemsIfDue(now)
    }

    private func batteryUpdated(at now: Date) {
        let current = decoder.telemetry
        guard let amps = current.batteryCurrentA else { return }
        powerSource = powerState.update(currentA: amps, inputACW: current.inputACW, at: now)
        if let watts = current.batteryPowerW { runtime.add(batteryPowerW: watts, at: now) }
        let capacity = UserDefaults.standard.double(forKey: SettingsKey.capacityWh)
        hoursRemaining = powerSource == .battery
            ? current.batteryPercent.flatMap { runtime.hoursRemaining(batteryPercent: $0, capacityWh: capacity) }
            : nil
        for alert in alertPolicy.evaluate(source: powerSource, batteryPercent: current.batteryPercent) {
            notifier.post(alert, hoursRemaining: hoursRemaining)
        }
    }

    private func connectionChanged(_ state: ConnectionState) {
        connection = state
        guard state != .connected else { return }
        // Readings stop: forget partial frames and the debounce, but keep the last telemetry on screen.
        stream = FrameStream()
        powerState.reset()
        runtime.reset()
        powerSource = .unknown
        hoursRemaining = nil
    }

    private func record(_ bytes: [UInt8], at date: Date) {
        guard isRecording else { return }
        do {
            try recorder.write(bytes, at: date)
        } catch {
            Self.log.error("Recording stopped: \(error.localizedDescription, privacy: .public)")
            recordingError = "Recording stopped: \(error.localizedDescription)"
            recorder.stop()
            recordingURL = nil
        }
    }

    /// Logs bad frames at most once a minute, so a firmware mismatch doesn't flood the log.
    private func reportProblemsIfDue(_ now: Date) {
        guard now.timeIntervalSince(lastProblemReport) >= Self.problemReportInterval else { return }
        lastProblemReport = now
        let total = stream.rejectedFrames + malformedFrames
        guard total > reportedProblems else { return }
        Self.log.warning(
            "Bad frames so far: \(self.stream.rejectedFrames) failed checksum, \(self.malformedFrames) malformed, \(self.stream.skippedBytes) bytes skipped")
        reportedProblems = total
    }

    /// "YIchu:98A3164B29D0" → "INFINITY 1000 29D0", the name the Android app shows.
    static func displayName(for advertisedName: String) -> String {
        guard advertisedName.hasPrefix(BLEClient.namePrefix) else { return advertisedName }
        return "INFINITY 1000 \(advertisedName.suffix(4))"
    }
}
