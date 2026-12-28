using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.GallerySample.ViewModels;

/// <summary>
/// Gallery 所有 ViewModel 的基类。只负责属性通知，不依赖任何 UI 类型，
/// 因此可以在任意平台（含 AOT / Wasm）下工作。
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
