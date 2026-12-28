using Gtk;

namespace MicroSugar.Mxui.GTK4;

internal sealed class ScopedThemeStyle
{
    private ThemeVariant? _variant;
    private CssProvider? _provider;

    internal void Apply(Widget? widget, ThemeVariant? variant)
    {
        if (Equals(_variant, variant) || widget is null) return;
        var style = widget.GetStyleContext();
        if (_provider is not null)
        {
            style.RemoveProvider(_provider);
            _provider.Dispose();
            _provider = null;
        }
        _variant = variant;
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
        var provider = CssProvider.New();
        provider.LoadFromString($".mxui-scoped {{ color: {foreground}; }}" +
            $"button.mxui-scoped, entry.mxui-scoped {{ background-color: {background}; background-image: none; }}" +
            $"button.mxui-scoped:hover {{ background-color: {hover}; }}" +
            $"button.mxui-scoped:active {{ background-color: {active}; }}" +
            $"button.mxui-scoped:disabled, entry.mxui-scoped:disabled {{ color: {hint}; background-color: {disabled}; }}" +
            $"entry.mxui-scoped placeholder {{ color: {hint}; }}");
        style.AddClass("mxui-scoped");
        // Leave explicit colors at application priority in charge.
        style.AddProvider(provider, (uint)Constants.STYLE_PROVIDER_PRIORITY_APPLICATION - 1);
        _provider = provider;
    }
}
