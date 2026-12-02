using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PowerMeter.Core;

/// <summary>
/// Minimal change notification, so the core keeps no UI-framework dependency at all — the same
/// reason PowerMeterCore on macOS has no SwiftUI in it.
/// </summary>
public abstract class ObservableBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(propertyName);
        return true;
    }

    protected void Raise(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
