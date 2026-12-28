using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ScrollViewer.IsExpanded: true while either scroll bar's auto-hiding presenter shows the full bar.
public partial class DrawingScrollViewer
{
    private static readonly BindablePropertyKey<DrawingScrollViewer, bool> IsExpandedKey =
        BindableProperty<DrawingScrollViewer, bool>.CreateReadOnly(nameof(IsExpanded), false);
    public static readonly BindableProperty<DrawingScrollViewer, bool> IsExpandedProperty = IsExpandedKey.BindableProperty;
    /// <summary>Either scroll bar is expanded (see <see cref="DrawingScrollBar.IsExpanded"/>).</summary>
    public bool IsExpanded => GetValue(IsExpandedProperty);

    private void ScrollBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(DrawingScrollBar.IsExpanded)) RefreshExpanded(); }
    private void RefreshExpanded()
    {
        if (IsDisposed) return;
        var expanded = _vertical is { IsDisposed: false, IsExpanded: true } || _horizontal is { IsDisposed: false, IsExpanded: true };
        if (expanded != IsExpanded) SetValue(IsExpandedKey, expanded);
    }
}
