namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Compatibility entry point for callers that install only the default visual tree.</summary>
public static class AntDesignButtonTemplate
{
    public static DrawingControlTemplate Create() => (DrawingControlTemplate)AntDesignButtonTheme.Create().Template!;
}
