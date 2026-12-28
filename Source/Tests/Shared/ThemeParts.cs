using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Tests;

/// <summary>The default theme or template of a control, as an application takes it from the control's resources.</summary>
internal static class ThemeParts
{
    internal static DrawingControlTheme Theme(DrawingResourceDictionary resources, Type control) => (DrawingControlTheme)resources[control]!;
    internal static DrawingControlTemplate Template(DrawingResourceDictionary resources, Type control)
        => ((DrawingControlTemplate)Theme(resources, control).Template!).WithResources(resources);
}
