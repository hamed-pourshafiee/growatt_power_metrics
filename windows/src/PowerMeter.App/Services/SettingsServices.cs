namespace PowerMeter.App.Services;

/// <summary>
/// What the Settings dialog drives besides settings.json. Each is null if it could not be set up;
/// the dialog then says so on that row rather than failing as a whole.
/// </summary>
public sealed record SettingsServices(Notifier? Notifier, LaunchAtLogin? Launch, ThemeService? Theme, Updater? Updater);
