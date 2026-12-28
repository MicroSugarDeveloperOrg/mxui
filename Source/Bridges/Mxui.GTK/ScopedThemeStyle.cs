using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

// Lower priority than the explicit foreground and background providers (600).
internal sealed class ScopedThemeStyle
{
    private Native.CssProvider? _provider;
    private ThemeVariant? _variant;

    internal void Apply(Widget? widget, ThemeVariant? variant)
    {
        if (Equals(_variant, variant)) return;
        _provider?.Dispose();
        _provider = null;
        _variant = null;
        if (widget is null || widget.LiveHandle == IntPtr.Zero) return;
        var style = Native.StyleContext.Get(widget.Handle);
        if (variant is null)
        {
            style.RemoveClass("mxui-scoped");
            return;
        }

        var dark = variant.Equals(ThemeVariant.Dark);
        var foreground = dark ? "#f5f5f5" : "#202020";
        var background = dark ? "#303030" : "#ffffff";
        var hint = dark ? "#bbbbbb" : "#666666";
        var hover = dark ? "#464646" : "#e8e8e8";
        var active = dark ? "#202020" : "#cccccc";
        var disabled = dark ? "#383838" : "#eeeeee";
        var provider = new Native.CssProvider();
        provider.LoadFromData($".mxui-scoped {{ color: {foreground}; }}" +
            $"button.mxui-scoped, entry.mxui-scoped {{ background-color: {background}; background-image: none; }}" +
            $"button.mxui-scoped:hover {{ background-color: {hover}; }}" +
            $"button.mxui-scoped:active {{ background-color: {active}; }}" +
            $"button.mxui-scoped:disabled, entry.mxui-scoped:disabled {{ color: {hint}; background-color: {disabled}; }}" +
            $"entry.mxui-scoped placeholder {{ color: {hint}; }}");
        style.AddClass("mxui-scoped");
        style.AddProvider(provider, StyleProviderPriority.Application - 1);
        _provider = provider;
        _variant = variant;
    }
}
