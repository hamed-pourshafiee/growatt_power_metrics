using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using PowerMeter.App.Services;
using PowerMeter.Core;
using Wpf.Ui.Controls;

namespace PowerMeter.App.Views;

/// <summary>
/// The full window. Closing it only hides it (see <see cref="AppCommands"/>); the tray keeps the app
/// running, so the window is created once and shown and hidden from then on.
/// </summary>
public partial class MainWindow : FluentWindow
{
    private readonly TelemetryStore store;
    private readonly FrameRecorder recorder;
    private readonly AppCommands commands;
    private readonly DispatcherTimer tick;

    public MainWindow(TelemetryStore store, FrameRecorder recorder, AppCommands commands)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(commands);
        InitializeComponent();
        this.store = store;
        this.recorder = recorder;
        this.commands = commands;
        DataContext = store;
        HistoryHost.Store = store;

        store.PropertyChanged += OnStoreChanged;
        commands.Changed += OnCommandsChanged;

        // The footer ticks every second, but only while the window is on screen.
        tick = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            tick.IsEnabled = IsVisible;
            Refresh();
        };
        Closed += (_, _) =>
        {
            tick.Stop();
            store.PropertyChanged -= OnStoreChanged;
            commands.Changed -= OnCommandsChanged;
        };

        Refresh();
    }

    private void OnStoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TelemetryStore.Connection) or nameof(TelemetryStore.IsReleased))
        {
            Refresh();
        }
    }

    private void OnCommandsChanged(object? sender, EventArgs e) => Refresh();

    /// <summary>Buttons as well as the footer, since the tray can start or stop a recording too.</summary>
    private void Refresh()
    {
        ReleaseButton.Content = store.IsReleased ? "Reconnect" : "Release for Android App";
        RecordButton.Content = recorder.IsRecording ? "Stop Recording" : "Record Raw Frames";

        string updated = Format.Updated(store.Telemetry.UpdatedAt, DateTimeOffset.UtcNow);
        string recording = recorder.IsRecording ? $"  ·  Recording to {recorder.CurrentFileName}" : string.Empty;
        string problem = recorder.LastError is { } error ? $"  ·  {error}" : string.Empty;
        UpdatedText.Text = updated + recording + problem;
    }

    private void OnReleaseClick(object sender, RoutedEventArgs e) => commands.ToggleRelease();

    private void OnRecordClick(object sender, RoutedEventArgs e) => commands.ToggleRecording();

    private void OnSettingsClick(object sender, RoutedEventArgs e) => commands.OpenSettings();
}
