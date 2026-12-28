namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Compatibility factory. Default appearance is now supplied by type-keyed ControlTheme resources.</summary>
public static class AntDesignAppearance
{
    public static DrawingStyleSheet Create() => new(Array.Empty<DrawingStyleRule>());
}
