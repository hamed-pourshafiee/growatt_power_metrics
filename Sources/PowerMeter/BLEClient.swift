@preconcurrency import CoreBluetooth
import Foundation
import os

enum ConnectionState: String, Sendable {
    case starting, bluetoothOff, unauthorized, scanning, connecting, connected, released

    var label: String {
        switch self {
        case .starting: "Starting"
        case .bluetoothOff: "Bluetooth is off"
        case .unauthorized: "Bluetooth not allowed"
        case .scanning: "Searching"
        case .connecting: "Waiting for device"
        case .connected: "Connected"
        case .released: "Released for Android app"
        }
    }
}

/// CoreBluetooth central for the power station: finds it, connects, subscribes to 0xABF1 and hands
/// every notification's bytes to `onBytes`. Read-only: it never writes to the device.
/// A connect request to a known peripheral never times out, so the client reconnects by itself as
/// soon as the device is free again (e.g. after the Android app disconnects).
@MainActor
final class BLEClient: NSObject {
    static let serviceUUID = CBUUID(string: "ABF0")
    static let characteristicUUID = CBUUID(string: "ABF1")
    static let namePrefix = "YIchu"
    private static let identifierKey = "peripheralIdentifier"
    private static let log = Logger(subsystem: "local.powermeter", category: "ble")

    var onStateChange: (@MainActor (ConnectionState) -> Void)?
    var onBytes: (@MainActor ([UInt8]) -> Void)?
    var onDeviceName: (@MainActor (String) -> Void)?

    private(set) var state: ConnectionState = .starting {
        didSet {
            guard state != oldValue else { return }
            Self.log.info("Connection: \(oldValue.label, privacy: .public) → \(self.state.label, privacy: .public)")
            onStateChange?(state)
        }
    }
    private var central: CBCentralManager?
    private var peripheral: CBPeripheral?
    private var released = false

    func start() {
        guard central == nil else { return }
        central = CBCentralManager(delegate: self, queue: nil)
    }

    /// Disconnects and stops reconnecting, so the Android app can connect.
    func release() {
        released = true
        central?.stopScan()
        if let peripheral { central?.cancelPeripheralConnection(peripheral) }
        state = .released
    }

    func reconnect() {
        released = false
        connectOrScan()
    }

    private var storedIdentifier: UUID? {
        get { UserDefaults.standard.string(forKey: Self.identifierKey).flatMap(UUID.init(uuidString:)) }
        set { UserDefaults.standard.set(newValue?.uuidString, forKey: Self.identifierKey) }
    }

    private func connectOrScan() {
        guard !released, let central, central.state == .poweredOn else { return }
        if let id = storedIdentifier, let known = central.retrievePeripherals(withIdentifiers: [id]).first {
            connect(known)
        } else {
            Self.log.info("Scanning for a device named \(Self.namePrefix, privacy: .public)*")
            state = .scanning
            // The device advertises 0x1811, not 0xABF0, so scan without a service filter.
            central.scanForPeripherals(withServices: nil)
        }
    }

    private func connect(_ target: CBPeripheral) {
        Self.log.info("Connecting to \(target.identifier, privacy: .public); completes when the device is free and advertising")
        peripheral = target
        target.delegate = self
        if let name = target.name { onDeviceName?(name) }
        state = .connecting
        central?.connect(target)
    }
}

extension BLEClient: @preconcurrency CBCentralManagerDelegate {
    func centralManagerDidUpdateState(_ central: CBCentralManager) {
        switch central.state {
        case .poweredOn:
            connectOrScan()
        case .unauthorized:
            Self.log.error("Bluetooth permission denied for PowerMeter")
            state = .unauthorized
        default:
            Self.log.notice("Bluetooth state changed to \(central.state.rawValue)")
            state = .bluetoothOff
        }
    }

    func centralManager(
        _ central: CBCentralManager, didDiscover peripheral: CBPeripheral,
        advertisementData: [String: Any], rssi RSSI: NSNumber
    ) {
        let name = advertisementData[CBAdvertisementDataLocalNameKey] as? String ?? peripheral.name ?? ""
        guard name.hasPrefix(Self.namePrefix) else { return }
        Self.log.info("Found \(name, privacy: .public) at \(RSSI.intValue) dBm")
        central.stopScan()
        storedIdentifier = peripheral.identifier
        onDeviceName?(name)
        connect(peripheral)
    }

    func centralManager(_ central: CBCentralManager, didConnect peripheral: CBPeripheral) {
        Self.log.info("Connected; discovering service ABF0")
        peripheral.discoverServices([Self.serviceUUID])
    }

    func centralManager(_ central: CBCentralManager, didFailToConnect peripheral: CBPeripheral, error: Error?) {
        Self.log.error("Connect failed: \(error?.localizedDescription ?? "no error given", privacy: .public); retrying")
        if !released { central.connect(peripheral) }
    }

    func centralManager(_ central: CBCentralManager, didDisconnectPeripheral peripheral: CBPeripheral, error: Error?) {
        if released {
            Self.log.info("Disconnected on request (released for Android app)")
            state = .released
            return
        }
        Self.log.notice("Disconnected: \(error?.localizedDescription ?? "no error given", privacy: .public); reconnecting")
        state = .connecting
        central.connect(peripheral)
    }
}

extension BLEClient: @preconcurrency CBPeripheralDelegate {
    func peripheral(_ peripheral: CBPeripheral, didDiscoverServices error: Error?) {
        if let error {
            Self.log.error("Service discovery failed: \(error.localizedDescription, privacy: .public)")
            return
        }
        guard let service = peripheral.services?.first(where: { $0.uuid == Self.serviceUUID }) else {
            Self.log.error("Device has no ABF0 service; services: \(String(describing: peripheral.services), privacy: .public)")
            return
        }
        peripheral.discoverCharacteristics([Self.characteristicUUID], for: service)
    }

    func peripheral(_ peripheral: CBPeripheral, didDiscoverCharacteristicsFor service: CBService, error: Error?) {
        if let error {
            Self.log.error("Characteristic discovery failed: \(error.localizedDescription, privacy: .public)")
            return
        }
        guard let characteristic = service.characteristics?.first(where: { $0.uuid == Self.characteristicUUID }) else {
            Self.log.error("Service ABF0 has no ABF1 characteristic")
            return
        }
        peripheral.setNotifyValue(true, for: characteristic)
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateNotificationStateFor characteristic: CBCharacteristic, error: Error?) {
        if let error {
            Self.log.error("Subscribing to ABF1 failed: \(error.localizedDescription, privacy: .public)")
            return
        }
        Self.log.info("Subscribed to ABF1")
        state = .connected
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateValueFor characteristic: CBCharacteristic, error: Error?) {
        if let error {
            Self.log.error("Notification error: \(error.localizedDescription, privacy: .public)")
            return
        }
        guard let data = characteristic.value else { return }
        onBytes?([UInt8](data))
    }
}
