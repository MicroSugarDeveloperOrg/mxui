using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingControl
{
    public static readonly BindableProperty<DrawingControl, object?> TagProperty =
        BindableProperty<DrawingControl, object?>.Create(nameof(Tag), null);
    /// <summary>Arbitrary user data (standard XAML Control.Tag). The framework never reads it.</summary>
    public object? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }
}
