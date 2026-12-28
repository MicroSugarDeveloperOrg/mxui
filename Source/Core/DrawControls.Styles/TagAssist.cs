using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

public enum TagTone { Default, Success, Processing, Error, Warning, Magenta, Red, Volcano, Orange, Gold, Lime, Green, Cyan, Blue, GeekBlue, Purple }
public enum TagVariant { Filled, Outlined, Solid }
public static class TagAssist
{
    public static readonly BindableProperty<DrawingTag, TagTone> ToneProperty = BindableProperty<DrawingTag, TagTone>.CreateAttached("TagTone", TagTone.Default);
    public static TagTone GetTone(DrawingTag tag) => tag.GetValue(ToneProperty);
    public static void SetTone(DrawingTag tag, TagTone value) => tag.SetValue(ToneProperty, value);
    public static readonly BindableProperty<DrawingTag, TagVariant> VariantProperty = BindableProperty<DrawingTag, TagVariant>.CreateAttached("TagVariant", TagVariant.Filled);
    public static TagVariant GetVariant(DrawingTag tag) => tag.GetValue(VariantProperty);
    public static void SetVariant(DrawingTag tag, TagVariant value) => tag.SetValue(VariantProperty, value);
    public static readonly BindableProperty<DrawingTag, Brush?> AccentProperty = BindableProperty<DrawingTag, Brush?>.CreateAttached("TagAccent", null);
    public static Brush? GetAccent(DrawingTag tag) => tag.GetValue(AccentProperty);
    public static void SetAccent(DrawingTag tag, Brush? value) => tag.SetValue(AccentProperty, value);
    public static readonly BindableProperty<DrawingTag, object?> IconProperty = BindableProperty<DrawingTag, object?>.CreateAttached("TagIcon", null);
    public static object? GetIcon(DrawingTag tag) => tag.GetValue(IconProperty);
    public static void SetIcon(DrawingTag tag, object? value) => tag.SetValue(IconProperty, value);
}
