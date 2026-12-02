using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.Extensions.Logging;
using PowerMeter.App.Services;
using PowerMeter.Core;

namespace PowerMeter.App.Tray;

/// <summary>
/// The notification-area icon: a live battery glyph, the "95% · 94 W · On Battery" tooltip, the
/// summary flyout on left-click, the main window on double-click and the menu on right-click. It
/// outlives the window, which is what lets the app keep watching for an outage in the background.
/// </summary>
public sealed class TrayController : IDisposable
{
    private readonly AppCommands commands;
    private readonly ILogger logger;
    private readonly TaskbarIcon icon;
    private readonly MenuItem releaseItem;
    private readonly MenuItem recordItem;
    private System.Drawing.Icon? shown;
    private TrayGlyph? drawn;

    public TrayController(AppCommands commands, ILogger<TrayController> logger)
    {
        ArgumentNullException.ThrowIfNull(commands);
        this.commands = commands;
        this.logger = logger;
        releaseItem = Item("Release for Android App", commands.ToggleRelease);
        recordItem = Item("Record Raw Frames", commands.ToggleRecording);

        TrayFlyout flyout = new(commands);
        icon = new TaskbarIcon
        {
            Id = IconId(),
            DataContext = commands.Store,

            // The first tooltip becomes part of the icon's name in Windows, so register as the app,
            // not as a transient "— · Starting", then switch to the live summary straight away.
            ToolTipText = "Power Meter",
            TrayPopup = flyout,
            PopupActivation = PopupActivationMode.LeftClick,
            MenuActivation = PopupActivationMode.RightClick,
            NoLeftClickDelay = true,
            ContextMenu = BuildMenu(),
        };
        flyout.CloseRequested += (_, _) => icon.CloseTrayPopup();
        icon.TrayMouseDoubleClick += (_, _) =>
        {
            icon.CloseTrayPopup();
            commands.ShowMainWindow();
        };

        Redraw();

        // Efficiency Mode (EcoQoS) would throttle the app while it sits in the tray — exactly when
        // it must notice an outage — so it stays off.
        icon.ForceCreate(enablesEfficiencyMode: false);
        icon.ToolTipText = commands.Store.TrayTooltip;
        commands.Store.PropertyChanged += OnStoreChanged;
        logger.LogInformation("Tray icon created");
    }

    public void Dispose()
    {
        commands.Store.PropertyChanged -= OnStoreChanged;
        icon.Dispose();
        shown?.Dispose();
    }

    private void OnStoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TelemetryStore.TrayTooltip):
                icon.ToolTipText = commands.Store.TrayTooltip;
                break;
            case nameof(TelemetryStore.Telemetry) or nameof(TelemetryStore.Connection)
                or nameof(TelemetryStore.PowerSource):
                Redraw();
                break;
        }
    }

    /// <summary>Rebuilds the icon only when what it shows has changed, not on every frame.</summary>
    private void Redraw()
    {
        TrayGlyph glyph = TrayIconRenderer.Describe(commands.Store);
        if (glyph == drawn)
        {
            return;
        }

        try
        {
            System.Drawing.Icon next = TrayIconRenderer.Render(glyph);
            icon.Icon = next;
            shown?.Dispose();
            shown = next;
            drawn = glyph;
        }
        catch (Exception error) when (error is ExternalException or ArgumentException or InvalidOperationException)
        {
            logger.LogError(error, "Could not draw the tray icon for {Glyph}; keeping the previous one", glyph);
        }
    }

    /// <summary>
    /// Windows keeps a tray icon's settings (on the taskbar or hidden) under this GUID and ties the
    /// GUID to the exe's path, refusing it from any other path. Deriving it from the path keeps it
    /// stable for one install while a dev build and the installed app never collide.
    /// </summary>
    private static Guid IconId()
    {
        string path = (Environment.ProcessPath ?? "PowerMeter.exe").ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes("GrowattPowerMeter.Tray|" + path));
        return new Guid(hash.AsSpan(0, 16));
    }

    private ContextMenu BuildMenu()
    {
        MenuItem open = Item("Open Power Meter", commands.ShowMainWindow);
        open.FontWeight = FontWeights.SemiBold;

        ContextMenu menu = new();
        menu.Items.Add(open);
        menu.Items.Add(new Separator());
        menu.Items.Add(releaseItem);
        menu.Items.Add(recordItem);
        menu.Items.Add(Item("Settings…", commands.OpenSettings));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quit", commands.Quit));
        menu.Opened += (_, _) =>
        {
            releaseItem.Header = commands.Store.IsReleased ? "Reconnect" : "Release for Android App";
            recordItem.Header = commands.Recorder.IsRecording ? "Stop Recording" : "Record Raw Frames";
        };
        return menu;
    }

    private static MenuItem Item(string header, Action action)
    {
        MenuItem item = new() { Header = header };
        item.Click += (_, _) => action();
        return item;
    }
}
