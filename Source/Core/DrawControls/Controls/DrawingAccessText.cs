using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Displays _Key mnemonic text; __ escapes an underscore. Hints reuse shaped range geometry.</summary>
public class DrawingAccessText : DrawingTextBlock, IDrawingAccessText
{
    public static readonly MicroSugar.Mxui.Data.BindableProperty<DrawingElement, bool> ShowAccessKeyProperty =
        DrawingAccessKeyHandler.ShowAccessKeyProperty;
    private string? _parsedText;
    private AccessKeyText? _parsed;
    private AccessKeyText Parsed
    {
        get
        {
            if (_parsed is null || _parsedText != Text) { _parsedText = Text; _parsed = AccessKeyText.Parse(Text); }
            return _parsed;
        }
    }
    public string? AccessKey => Parsed.AccessKey;
    public bool ShowAccessKey { get => GetValue(ShowAccessKeyProperty); set => SetValue(ShowAccessKeyProperty, value); }
    protected override string DisplayText => Parsed.Text;
    protected override void DrawTextDecoration(IDrawingContext context, TextLayout layout, Brush foreground)
    {
        if (!ShowAccessKey || Parsed.AccessKeyIndex < 0 || context is not ITextRangeGeometryContext ranges) return;
        IReadOnlyList<Rect> bounds;
        try { bounds = ranges.GetTextRangeBounds(layout, Parsed.AccessKeyIndex, Parsed.AccessKeyLength); }
        catch (NotSupportedException) { return; }
        foreach (var rect in bounds)
            if (rect.Width > 0 && rect.Height > 0)
                DrawingBrushPainter.FillRectangle(context,
                    new Rect(rect.Left, Math.Max(rect.Top, rect.Bottom - 1), rect.Width, 1), foreground);
    }
}
