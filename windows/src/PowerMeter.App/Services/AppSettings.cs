using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using PowerMeter.Core;

namespace PowerMeter.App.Services;

public enum AppTheme
{
    System,
    Dark,
    Light,
}

/// <summary>What the app remembers between runs, as JSON in %APPDATA%\PowerMeter\settings.json.</summary>
public sealed class AppSettings
{
    public double CapacityWh { get; set; } = CapacitySetting.DefaultWh;

    public bool NotifyOutage { get; set; } = true;

    public bool NotifyLowBattery { get; set; } = true;

    public bool LaunchAtLogin { get; set; }

    public bool StartMinimised { get; set; }

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>
    /// The station's BLE address. Kept with the advertised name because they disagree: the name
    /// ends 29D0 while the address is 98A3164B29D2, so the title can't be derived from the address.
    /// </summary>
    public ulong? DeviceAddress { get; set; }

    public string? DeviceName { get; set; }

    /// <summary>Windows.Devices.Bluetooth.BluetoothAddressType: 0 public, 1 random, 2 unspecified.</summary>
    public int DeviceAddressType { get; set; }

    [JsonIgnore]
    public static string Directory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PowerMeter");

    [JsonIgnore]
    public static string FilePath => Path.Combine(Directory, "settings.json");

    public static AppSettings Load(ILogger? logger = null)
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            // A corrupt or unreadable file must not stop the app monitoring an outage.
            logger?.LogError(error, "Could not read {Path}; falling back to defaults", FilePath);
            return new AppSettings();
        }
    }

    public void Save(ILogger? logger = null)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, SerializerOptions));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            logger?.LogError(error, "Could not write {Path}", FilePath);
        }
    }

    private static JsonSerializerOptions SerializerOptions { get; } = new() { WriteIndented = true };
}
