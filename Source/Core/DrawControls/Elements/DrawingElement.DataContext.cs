using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    /// <summary>
    /// Data inherited through the logical tree, falling back to the templated parent when no
    /// logical parent exists. A local value, including <see langword="null"/>, stops inheritance.
    /// </summary>
    public static readonly BindableProperty<DrawingElement, object?> DataContextProperty =
        BindableProperty<DrawingElement, object?>.Create(
            nameof(DataContext), defaultValue: null, inherits: true);

    public object? DataContext
    {
        get => GetValue(DataContextProperty);
        set => SetValue(DataContextProperty, value);
    }
}
