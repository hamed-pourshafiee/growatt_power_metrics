using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace PowerMeter.App.Services;

/// <summary>
/// Applies the Theme setting (System / Dark / Light) to every window, follows Windows when it is
/// System, and keeps Growatt green as the accent in both. Status text gets its own shade per theme:
/// the handoff's amber is unreadable as text on a light background.
/// </summary>
public sealed class ThemeService
{
    private static readonly Color GrowattGreen = Color.FromRgb(0x7E, 0xC1, 0x37);

    // Primary, secondary, tertiary accent per theme, set rather than derived: WPF-UI's derivation
    // washes the green out to a pastel on both themes. Dark steps lighter from the brand green,
    // light steps darker, so a switch's thumb always stands out from its fill.
    private static readonly Color[] DarkAccents =
        [GrowattGreen, Color.FromRgb(0x8F, 0xCC, 0x52), Color.FromRgb(0xA0, 0xD6, 0x6A)];

    private static readonly Color[] LightAccents =
        [Color.FromRgb(0x6B, 0xAA, 0x2C), Color.FromRgb(0x5A, 0x94, 0x24), Color.FromRgb(0x4A, 0x7E, 0x1C)];

    // Key, colour on dark, colour on light. The dark shades are the handoff palette.
    private static readonly (string Key, Color Dark, Color Light)[] TextShades =
    [
        ("AmberTextBrush", Color.FromRgb(0xFF, 0xC5, 0x42), Color.FromRgb(0x9A, 0x67, 0x00)),
        ("RedTextBrush", Color.FromRgb(0xE5, 0x48, 0x4D), Color.FromRgb(0xC4, 0x31, 0x4B)),
    ];

    private readonly ILogger logger;
    private AppTheme choice;

    public ThemeService(ILogger<ThemeService> logger)
    {
        this.logger = logger;

        // Windows' own light/dark switch arrives as a General preference change, on a system thread.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>Raised on the UI thread after a theme is applied; true when it is dark.</summary>
    public event EventHandler<bool>? Applied;

    public bool IsDark { get; private set; } = true;

    public void Apply(AppTheme theme)
    {
        choice = theme;
        bool dark = theme switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => !WindowsAppsUseLightTheme(),
        };

        ApplicationTheme applied = dark ? ApplicationTheme.Dark : ApplicationTheme.Light;

        // The accent goes in before the theme as well as after: the theme's own brushes (the switches'
        // fill among them) copy the accent when its dictionary loads, so switching with a window open
        // otherwise keeps the old theme's shade of green.
        ApplyAccent(applied);
        ApplicationThemeManager.Apply(applied, WindowBackdropType.Mica, updateAccent: false);
        ApplyAccent(applied);
        foreach ((string key, Color onDark, Color onLight) in TextShades)
        {
            SolidColorBrush brush = new(dark ? onDark : onLight);
            brush.Freeze();
            Application.Current.Resources[key] = brush;
        }

        // Mica is drawn per window, so each open one has to be told.
        foreach (Window window in Application.Current.Windows)
        {
            if (window is FluentWindow)
            {
                WindowBackgroundManager.UpdateBackground(window, applied, WindowBackdropType.Mica);
            }
        }

        IsDark = dark;
        logger.LogInformation("Theme {Choice} applied as {Applied}", theme, applied);
        Applied?.Invoke(this, dark);
    }

    private static void ApplyAccent(ApplicationTheme theme)
    {
        Color[] accents = theme == ApplicationTheme.Dark ? DarkAccents : LightAccents;
        ApplicationAccentColorManager.Apply(GrowattGreen, accents[0], accents[1], accents[2]);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General || choice != AppTheme.System)
        {
            return;
        }

        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            bool dark = !WindowsAppsUseLightTheme();
            if (choice == AppTheme.System && dark != IsDark)
            {
                Apply(AppTheme.System);
            }
        });
    }

    /// <summary>Settings → Personalisation → Colours → "Choose your default app mode".</summary>
    private bool WindowsAppsUseLightTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 1;
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "Could not read Windows' app theme; using dark");
            return false;
        }
    }
}
