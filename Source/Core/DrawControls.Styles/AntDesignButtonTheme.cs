namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Compatibility factory; the complete appearance lives in the button resource dictionary.</summary>
public static class AntDesignButtonTheme
{
    public static DrawingControlTheme Create() =>
        (DrawingControlTheme)DrawingButtonResources.Create()[typeof(DrawingButton)]!;
}
