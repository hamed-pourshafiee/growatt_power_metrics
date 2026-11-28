import ServiceManagement
import SwiftUI

struct PowerMeterApp: App {
    // Plain constants, not @State: in this SDK @State expands through the SwiftUIMacros plugin,
    // which ships only with Xcode, not the Command Line Tools (see PanelState). The App value is
    // created once, and views observe these @Observable objects directly either way.
    private let store: TelemetryStore
    private let panelState = PanelState()

    init() {
        // Start at launch, not when the panel first opens, so alerts work with the panel closed.
        store = TelemetryStore(notifier: Notifier())
        store.start()
    }

    var body: some Scene {
        MenuBarExtra {
            PanelView(store: store, state: panelState)
        } label: {
            MenuBarLabel(store: store)
        }
        .menuBarExtraStyle(.window)
    }
}

@MainActor
enum LaunchAtLogin {
    static var isEnabled: Bool { SMAppService.mainApp.status == .enabled }

    static func set(_ enabled: Bool) throws {
        if enabled {
            try SMAppService.mainApp.register()
        } else {
            try SMAppService.mainApp.unregister()
        }
    }
}
