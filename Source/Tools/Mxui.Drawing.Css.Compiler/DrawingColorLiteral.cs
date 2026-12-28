namespace MicroSugar.Mxui.Drawing.Css.Compiler;

/// <summary>Design-time color channels using the compiler's actual literal grammar.</summary>
public readonly record struct DrawingColorLiteral(byte A, byte R, byte G, byte B)
{
    /// <summary>Names accepted by the compiler, in their canonical spelling.</summary>
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(DrawingCssValueCompiler.NamedColors);

    public static bool TryParse(string value, bool xaml, out DrawingColorLiteral color)
    {
        color = default;
        var text = value.Trim();
        if (xaml) text = DrawingXamlValueCompiler.CssColorValue(text, DrawingCssValueKind.Color);
        try
        {
            var channels = DrawingCssValueCompiler.ParseColor(text);
            color = new(channels.A, channels.R, channels.G, channels.B); return true;
        }
        catch (FormatException) { return false; }
    }
}
