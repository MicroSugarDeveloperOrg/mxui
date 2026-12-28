using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.AotSmoke;

internal static class SmokeAttachedProperties
{
    internal static readonly BindableProperty<DrawingElement, double> TagProperty =
        BindableProperty<DrawingElement, double>.CreateAttached("Tag", 0d);
}
