using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard TopLevel.SystemBarColor / AutoSafeAreaPadding written on drawn content (DrawingWindow attached properties,
// inherited): the scene forwards the values its root content resolves to the window that hosts it. Only values set
// somewhere are forwarded, so code that sets the window's properties directly is not overridden by defaults;
// withdrawing a forwarded value (cleared, or the page replaced) restores the window's default.
public sealed partial class DrawingScene
{
    private IDrawingElement? _systemBarSource;

    private void ObserveSystemBars()
    {
        var source = Content ?? (IDrawingElement)this;
        if (!ReferenceEquals(source, _systemBarSource))
        {
            if (_systemBarSource is INotifyPropertyChanged old) old.PropertyChanged -= SystemBarSourceChanged;
            _systemBarSource = IsDisposed ? null : source;
            if (_systemBarSource is INotifyPropertyChanged next) next.PropertyChanged += SystemBarSourceChanged;
        }
        SyncSystemBars();
    }
    private void SystemBarSourceChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is "SystemBarColor" or "AutoSafeAreaPadding" or "SizeToContent") SyncSystemBars(); }
    // Whether the current window's settings came from content, so withdrawing them restores the defaults.
    private bool _forwardedBarColor, _forwardedSafeAreaPadding, _forwardedSizeToContent;
    private void SyncSystemBars()
    {
        var source = _systemBarSource as DrawingElement;
        // Standard Window.SizeToContent declared on the page (DrawingWindow.SizeToContent).
        if (!IsDisposed && _window is IWindowSizeToContent sized)
        {
            if (source is not null && source.GetValueSource(DrawingWindow.SizeToContentProperty) != ValueSource.Default)
            { sized.SizeToContent = source.GetValue(DrawingWindow.SizeToContentProperty); _forwardedSizeToContent = true; }
            else if (_forwardedSizeToContent) { sized.SizeToContent = SizeToContent.Manual; _forwardedSizeToContent = false; }
        }
        else _forwardedSizeToContent = false;
        if (IsDisposed || _window is not IWindowSystemBars bars) { _forwardedBarColor = _forwardedSafeAreaPadding = false; return; }
        if (source is not null && source.GetValueSource(DrawingWindow.SystemBarColorProperty) != ValueSource.Default)
        { bars.SystemBarColor = (source.GetValue(DrawingWindow.SystemBarColorProperty) as SolidColorBrush)?.Color; _forwardedBarColor = true; }
        else if (_forwardedBarColor) { bars.SystemBarColor = null; _forwardedBarColor = false; }
        if (source?.GetValue(DrawingWindow.AutoSafeAreaPaddingProperty) is { } padding) { bars.AutoSafeAreaPadding = padding; _forwardedSafeAreaPadding = true; }
        else if (_forwardedSafeAreaPadding) { bars.AutoSafeAreaPadding = true; _forwardedSafeAreaPadding = false; }
    }
}

public static partial class DrawingWindow
{
    /// <summary>Standard Window.SizeToContent declared on drawn content (a converted Window page); forwarded to the hosting window.</summary>
    public static readonly BindableProperty<DrawingElement, SizeToContent> SizeToContentProperty =
        BindableProperty<DrawingElement, SizeToContent>.CreateAttached(typeof(DrawingWindow), "SizeToContent", SizeToContent.Manual,
            validateValue: static (_, value) => value is >= SizeToContent.Manual and <= SizeToContent.WidthAndHeight);
    public static SizeToContent GetSizeToContent(DrawingElement element) => element.GetValue(SizeToContentProperty);
    public static void SetSizeToContent(DrawingElement element, SizeToContent value) => element.SetValue(SizeToContentProperty, value);
    /// <summary>Standard TopLevel.SystemBarColor on drawn content (inherited); a solid colour brush, forwarded to the hosting window.</summary>
    public static readonly BindableProperty<DrawingElement, Brush?> SystemBarColorProperty =
        BindableProperty<DrawingElement, Brush?>.CreateAttached(typeof(DrawingWindow), "SystemBarColor", null, inherits: true);
    public static Brush? GetSystemBarColor(DrawingElement element) => element.GetValue(SystemBarColorProperty);
    public static void SetSystemBarColor(DrawingElement element, Brush? value) => element.SetValue(SystemBarColorProperty, value);
    /// <summary>Standard TopLevel.AutoSafeAreaPadding on drawn content (inherited); null keeps the window's setting.</summary>
    public static readonly BindableProperty<DrawingElement, bool?> AutoSafeAreaPaddingProperty =
        BindableProperty<DrawingElement, bool?>.CreateAttached(typeof(DrawingWindow), "AutoSafeAreaPadding", null, inherits: true);
    public static bool? GetAutoSafeAreaPadding(DrawingElement element) => element.GetValue(AutoSafeAreaPaddingProperty);
    public static void SetAutoSafeAreaPadding(DrawingElement element, bool? value) => element.SetValue(AutoSafeAreaPaddingProperty, value);
}
