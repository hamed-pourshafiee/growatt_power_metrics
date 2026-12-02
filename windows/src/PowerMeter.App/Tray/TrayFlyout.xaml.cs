using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PowerMeter.App.Services;
using PowerMeter.Core;

namespace PowerMeter.App.Tray;

/// <summary>
/// The tray's left-click panel, laid out like the macOS menu-bar panel: name and connection, the
/// big percentage with its status, the charge bar, Input / Output / Battery, and the actions.
/// </summary>
public partial class TrayFlyout : UserControl
{
    private readonly AppCommands commands;
    private readonly DispatcherTimer tick;

    public TrayFlyout(AppCommands commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        InitializeComponent();
        this.commands = commands;
        DataContext = commands.Store;

        // "Updated N s ago" only needs to tick while someone can see it.
        tick = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            tick.IsEnabled = IsVisible;
            Refresh();
        };
        commands.Changed += (_, _) => Refresh();
        commands.Store.PropertyChanged += OnStoreChanged;
        Refresh();
    }

    /// <summary>Asks the tray to close the popup before an action moves focus elsewhere.</summary>
    public event EventHandler? CloseRequested;

    private void OnStoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsVisible && e.PropertyName is nameof(TelemetryStore.Connection) or nameof(TelemetryStore.IsReleased))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        TelemetryStore store = commands.Store;
        FrameRecorder recorder = commands.Recorder;
        ReleaseButton.Content = store.IsReleased ? "Reconnect" : "Release for Android App";
        RecordButton.Content = recorder.IsRecording ? "Stop Recording" : "Record Raw Frames";
        UpdatedText.Text = Format.Updated(store.Telemetry.UpdatedAt, DateTimeOffset.UtcNow);

        // Orange while recording, red for a recorder error: the macOS panel's colours.
        string? note = recorder.IsRecording ? $"Recording to {recorder.CurrentFileName}" : recorder.LastError;
        RecordingText.Text = note ?? string.Empty;
        RecordingText.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;
        RecordingText.Foreground = (Brush)FindResource(recorder.IsRecording ? "AmberBrush" : "RedBrush");
    }

    private void OnReleaseClick(object sender, RoutedEventArgs e) => commands.ToggleRelease();

    private void OnRecordClick(object sender, RoutedEventArgs e) => commands.ToggleRecording();

    private void OnOpenClick(object sender, RoutedEventArgs e) => CloseThen(commands.ShowMainWindow);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => CloseThen(commands.OpenSettings);

    private void OnQuitClick(object sender, RoutedEventArgs e) => CloseThen(commands.Quit);

    private void CloseThen(Action action)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
        action();
    }
}
