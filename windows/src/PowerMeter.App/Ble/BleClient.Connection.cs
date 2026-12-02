using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PowerMeter.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

namespace PowerMeter.App.Ble;

/// <summary>Connecting, subscribing and tearing down. Split from the discovery half to keep both short.</summary>
public sealed partial class BleClient
{
    private const int DiscoveryAttempts = 4;

    private static readonly TimeSpan DiscoveryRetryDelay = TimeSpan.FromSeconds(2);

    private async Task<bool> ConnectAsync(ulong address, BluetoothAddressType addressType)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            SetConnection(ConnectionState.Connecting);

            // The address type matters: asking for a public address when the station advertises a
            // random one yields a device object whose GATT calls all fail.
            device = await BluetoothLEDevice.FromBluetoothAddressAsync(address, addressType);
            if (device is null)
            {
                logger.LogWarning("No BLE device at {Address:X12} ({Type})", address, addressType);
                return false;
            }

            // The advertised name and the address disagree (…29D0 vs …29D2), so the title comes
            // from the remembered name, never from the address.
            if (settings.DeviceName is { Length: > 0 } remembered)
            {
                DeviceNameChanged?.Invoke(this, remembered);
            }

            logger.LogInformation(
                "Device {Name}: status {Status}, paired {Paired}, can pair {CanPair}",
                device.Name,
                device.ConnectionStatus,
                device.DeviceInformation.Pairing.IsPaired,
                device.DeviceInformation.Pairing.CanPair);

            device.ConnectionStatusChanged += OnConnectionStatusChanged;

            session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId);
            session.MaintainConnection = true;
            await WaitForLinkAsync().ConfigureAwait(false);

            if (await SubscribeAsync().ConfigureAwait(false))
            {
                return true;
            }

            // Leaving a half-open session behind makes the next attempt fail too.
            await TearDownLinkAsync().ConfigureAwait(false);
            return false;
        }
        catch (Exception error) when (error is COMException or ObjectDisposedException)
        {
            logger.LogError(error, "Connecting to {Address:X12} failed", address);
            await TearDownLinkAsync().ConfigureAwait(false);
            return false;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Waits briefly for MaintainConnection to actually bring the link up.</summary>
    private async Task WaitForLinkAsync()
    {
        for (int waited = 0; waited < 20; waited++)
        {
            if (device!.ConnectionStatus == BluetoothConnectionStatus.Connected)
            {
                logger.LogInformation("Link up after {Ms} ms", waited * 500);
                return;
            }

            await Task.Delay(500).ConfigureAwait(false);
        }

        logger.LogWarning("Link still {Status} after 10 s; trying discovery anyway", device!.ConnectionStatus);
    }

    /// <summary>
    /// Finds ABF0/ABF1 and turns notifications on. Discovery is retried: MaintainConnection brings
    /// the link up asynchronously, so the first attempt often lands before the station is ready and
    /// comes back as ERROR_BAD_COMMAND (0x80070016).
    /// </summary>
    private async Task<bool> SubscribeAsync()
    {
        GattDeviceService? found = null;
        for (int attempt = 1; attempt <= DiscoveryAttempts && found is null; attempt++)
        {
            found = await FindServiceAsync(attempt).ConfigureAwait(false);
            if (found is null && attempt < DiscoveryAttempts)
            {
                await Task.Delay(DiscoveryRetryDelay).ConfigureAwait(false);
            }
        }

        if (found is null)
        {
            return false;
        }

        service = found;

        GattCharacteristicsResult characteristics =
            await service.GetCharacteristicsForUuidAsync(CharacteristicUuid, BluetoothCacheMode.Uncached);
        if (characteristics.Status != GattCommunicationStatus.Success || characteristics.Characteristics.Count == 0)
        {
            logger.LogWarning("Characteristic ABF1 not available: {Status}", characteristics.Status);
            return false;
        }

        characteristic = characteristics.Characteristics[0];

        // Writing the CCCD descriptor is how a central subscribes; it is not a write to 0xABF1.
        GattCommunicationStatus status = await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
            GattClientCharacteristicConfigurationDescriptorValue.Notify);
        if (status != GattCommunicationStatus.Success)
        {
            logger.LogWarning("Subscribing to ABF1 failed: {Status}", status);
            return false;
        }

        characteristic.ValueChanged += OnCharacteristicValueChanged;
        backoff = FirstBackoff;
        logger.LogInformation("Subscribed to ABF1; the station pushes about four frames a second");
        SetConnection(ConnectionState.Connected);
        return true;
    }

    private async Task<GattDeviceService?> FindServiceAsync(int attempt)
    {
        try
        {
            GattDeviceServicesResult byUuid =
                await device!.GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode.Uncached);
            if (byUuid.Status == GattCommunicationStatus.Success && byUuid.Services.Count > 0)
            {
                return byUuid.Services[0];
            }

            // "Unreachable" here almost always means another central already holds the station.
            logger.LogWarning(
                "Attempt {Attempt}/{Total}: service ABF0 not available: {Status} (link {Link})",
                attempt,
                DiscoveryAttempts,
                byUuid.Status,
                device.ConnectionStatus);
        }
        catch (COMException error)
        {
            logger.LogWarning(
                "Attempt {Attempt}/{Total}: service discovery threw 0x{Code:X8} (link {Link})",
                attempt,
                DiscoveryAttempts,
                (uint)error.HResult,
                device!.ConnectionStatus);
        }

        return await ListAllServicesAsync(attempt).ConfigureAwait(false);
    }

    /// <summary>
    /// Falls back to a full service enumeration, which some stacks answer when the by-UUID query
    /// will not, and logs everything the station exposes so a firmware change is obvious.
    /// </summary>
    private async Task<GattDeviceService?> ListAllServicesAsync(int attempt)
    {
        try
        {
            GattDeviceServicesResult all = await device!.GetGattServicesAsync(BluetoothCacheMode.Uncached);
            if (all.Status != GattCommunicationStatus.Success)
            {
                logger.LogWarning("Attempt {Attempt}: full service list unavailable: {Status}", attempt, all.Status);
                return null;
            }

            logger.LogInformation(
                "Attempt {Attempt}: station exposes {Count} services: {Uuids}",
                attempt,
                all.Services.Count,
                string.Join(", ", all.Services.Select(entry => entry.Uuid)));
            return all.Services.FirstOrDefault(entry => entry.Uuid == ServiceUuid);
        }
        catch (COMException error)
        {
            logger.LogWarning("Attempt {Attempt}: full service list threw 0x{Code:X8}", attempt, (uint)error.HResult);
            return null;
        }
    }

    private void OnCharacteristicValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        byte[] bytes = new byte[args.CharacteristicValue.Length];
        using (DataReader reader = DataReader.FromBuffer(args.CharacteristicValue))
        {
            reader.ReadBytes(bytes);
        }

        BytesReceived?.Invoke(this, new TelemetryBytes(bytes, DateTimeOffset.UtcNow));
    }

    private async void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Connected || released || disposed)
        {
            return;
        }

        logger.LogWarning("Disconnected; waiting for the station to advertise again");
        await TearDownLinkAsync().ConfigureAwait(false);
        SetConnection(ConnectionState.Connecting);
        await RetryLaterAsync().ConfigureAwait(false);
    }

    private async Task TearDownAsync(ConnectionState state)
    {
        StopWatching();
        await TearDownLinkAsync().ConfigureAwait(false);
        SetConnection(state);
    }

    /// <summary>
    /// Drops every WinRT reference. Windows keeps the link alive while any of them survives, so a
    /// half-hearted teardown would stop the Android app connecting after "Release".
    /// </summary>
    private async Task TearDownLinkAsync()
    {
        if (characteristic is not null)
        {
            characteristic.ValueChanged -= OnCharacteristicValueChanged;
            try
            {
                await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None);
            }
            catch (Exception error) when (error is COMException or ObjectDisposedException)
            {
                // Expected when the station has already gone; the references still have to go.
                logger.LogDebug(error, "Unsubscribing from ABF1 failed");
            }

            characteristic = null;
        }

        service?.Dispose();
        service = null;

        session?.Dispose();
        session = null;

        if (device is not null)
        {
            device.ConnectionStatusChanged -= OnConnectionStatusChanged;
            device.Dispose();
            device = null;
        }
    }
}
