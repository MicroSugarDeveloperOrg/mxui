using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui;

public abstract partial class View
{
    /// <summary>Resource lookup for commands/drawing declarations, not a native appearance style system.</summary>
    public bool TryFindResource(object key, out object? value)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        var theme = MxuiApplication.SharedApplication?.ActualThemeVariant ?? ThemeVariant.Light;
        var depth = 0;
        for (IVirtualView? node = this; node is not null && ++depth <= 1024; node = node.Parent)
            if (node is View view && !view.RequestedThemeVariant.Equals(ThemeVariant.Default))
            { theme = view.RequestedThemeVariant; break; }
        depth = 0;
        for (IVirtualView? node = this; node is not null && ++depth <= 1024; node = node.Parent)
            if (node is View view && !view.IsDisposed)
            {
                if (view.Resources.TryFindResource(key, theme.Key, out value)) return true;
                for (var index = view.Styles.Count - 1; index >= 0; index--)
                    if (view.Styles[index].Resources?.TryFindResource(key, theme.Key, out value) == true) return true;
            }
        if (MxuiApplication.SharedApplication is { } application)
        {
            if (application.Resources.TryFindResource(key, theme.Key, out value)) return true;
            for (var index = application.Styles.Count - 1; index >= 0; index--)
                if (application.Styles[index].Resources?.TryFindResource(key, theme.Key, out value) == true) return true;
        }
        value = null; return false;
    }
    public object? FindResource(object key) => TryFindResource(key, out var value) ? value :
        throw new KeyNotFoundException($"Resource '{key}' was not found in the native/drawing scope.");
}
