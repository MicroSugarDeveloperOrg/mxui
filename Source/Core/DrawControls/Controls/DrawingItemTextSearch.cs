using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard TextSearch.Text: the text an item element is searched and committed by (instead of its content).
/// Data items use the control's TextSelector.</summary>
public static class DrawingItemTextSearch
{
    public static readonly BindableProperty<DrawingElement, string?> TextProperty =
        BindableProperty<DrawingElement, string?>.CreateAttached(typeof(DrawingItemTextSearch), "TextSearchText", null);
    public static string? GetText(DrawingElement element) => element.GetValue(TextProperty);
    public static void SetText(DrawingElement element, string? value) => element.SetValue(TextProperty, value);
    internal static string? For(object? item) => item is DrawingElement element ? element.GetValue(TextProperty) : null;
}
