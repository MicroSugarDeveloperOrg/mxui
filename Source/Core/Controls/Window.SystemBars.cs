using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

public partial class Window : IWindowSystemBars
{
    public static readonly BindableProperty<Window, Color?> SystemBarColorProperty =
        BindableProperty<Window, Color?>.Create(nameof(SystemBarColor), null);
    /// <inheritdoc cref="IWindowSystemBars.SystemBarColor"/>
    public Color? SystemBarColor { get => GetValue(SystemBarColorProperty); set => SetValue(SystemBarColorProperty, value); }
    public static readonly BindableProperty<Window, bool> AutoSafeAreaPaddingProperty =
        BindableProperty<Window, bool>.Create(nameof(AutoSafeAreaPadding), true);
    /// <inheritdoc cref="IWindowSystemBars.AutoSafeAreaPadding"/>
    public bool AutoSafeAreaPadding { get => GetValue(AutoSafeAreaPaddingProperty); set => SetValue(AutoSafeAreaPaddingProperty, value); }
}
