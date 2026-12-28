using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;

public enum SpinSize { Small, Medium, Large }

public static class SpinAssist
{
    public static readonly BindableProperty<DrawingSpin, SpinSize> SizeProperty = BindableProperty<DrawingSpin, SpinSize>.CreateAttached("SpinSize", SpinSize.Medium,
        validateValue: static (_, v) => v >= SpinSize.Small && v <= SpinSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public static SpinSize GetSize(DrawingSpin element) => element.GetValue(SizeProperty);
    public static void SetSize(DrawingSpin element, SpinSize value) => element.SetValue(SizeProperty, value);
}
