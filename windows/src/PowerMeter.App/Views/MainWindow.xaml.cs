using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using PowerMeter.App.Services;
using PowerMeter.Core;
using Wpf.Ui.Controls;

namespace PowerMeter.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly TelemetryStore store;
    private readonly FrameRecorder recorder;
    private readonly AppSettings settings;
    private readonly DispatcherTimer tick;

    public MainWindow(TelemetryStore store, FrameRecorder recorder, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(store);
        InitializeComponent();
        this.store = store;
        this.recorder = recorder;
        this.settings = settings;
        DataContext = store;
        HistoryHost.Store = store;

        store.PropertyChanged += OnStoreChanged;
        tick = new DispatcherTimer(
            TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => RefreshFooter(), Dispatcher);
        Closed += (_, _) =>
        {
            tick.Stop();
            store.PropertyChanged -= OnStoreChanged;
        };

        RefreshButtons();
        RefreshFooter();
    }

    private void OnStoreChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TelemetryStore.Connection) or nameof(TelemetryStore.IsReleased))
        {
            RefreshButtons();
        }
    }

    private void RefreshButtons()
    {
        ReleaseButton.Content = store.IsReleased ? "Reconnect" : "Release for Android App";
        RecordButton.Content = recorder.IsRecording ? "Stop Recording" : "Record Raw Frames";
    }

    private void RefreshFooter()
    {
        string updated = store.Telemetry.UpdatedAt is { } at
            ? $"Updated {Math.Max(0, (int)(DateTimeOffset.UtcNow - at).TotalSeconds)} s ago"
            : "No readings yet";

        string recording = recorder.IsRecording ? $"  ·  Recording to {recorder.CurrentFileName}" : string.Empty;
        string problem = recorder.LastError is { } error ? $"  ·  {error}" : string.Empty;
        UpdatedText.Text = updated + recording + problem;
    }

    private void OnReleaseClick(object sender, RoutedEventArgs e)
    {
        store.ToggleRelease();
        RefreshButtons();
    }

    private void OnRecordClick(object sender, RoutedEventArgs e)
    {
        if (recorder.IsRecording)
        {
            recorder.Stop();
        }
        else
        {
            recorder.Start();
        }

        RefreshButtons();
        RefreshFooter();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        SettingsDialog dialog = new(settings) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            store.CapacityWh = settings.CapacityWh;
        }
    }
}
