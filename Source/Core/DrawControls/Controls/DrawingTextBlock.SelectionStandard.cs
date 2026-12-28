using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// Standard SelectableTextBlock members on every selectable text block: SelectionStart / SelectionEnd (bindable through
// change notifications), CanCopy, SelectionForegroundBrush (selected text redrawn in this brush, clipped to the
// selection rectangles) and CopyingToClipboard (Handled skips the default copy).
public partial class DrawingTextBlock
{
    public static readonly BindableProperty<DrawingTextBlock, bool> IsInactiveSelectionHighlightEnabledProperty =
        BindableProperty<DrawingTextBlock, bool>.Create(nameof(IsInactiveSelectionHighlightEnabled), false, options: BindablePropertyOptions.AffectsRender);

    /// <summary>Keep the selection painted without keyboard focus. Editing and copying still require focus.</summary>
    public bool IsInactiveSelectionHighlightEnabled
    {
        get => GetValue(IsInactiveSelectionHighlightEnabledProperty);
        set => SetValue(IsInactiveSelectionHighlightEnabledProperty, value);
    }

    private bool ShowSelection => CanSelect && (IsFocused || IsInactiveSelectionHighlightEnabled);

    public static readonly BindableProperty<DrawingTextBlock, Brush?> SelectionForegroundBrushProperty =
        BindableProperty<DrawingTextBlock, Brush?>.Create(nameof(SelectionForegroundBrush), null, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Brush of the selected text; null keeps the text foreground.</summary>
    public Brush? SelectionForegroundBrush { get => GetValue(SelectionForegroundBrushProperty); set => SetValue(SelectionForegroundBrushProperty, value); }
    /// <summary>Start of the selection (UTF-16 index).</summary>
    public int SelectionStart { get => Selection.Start; set => SelectText(value, Math.Max(value, SelectionEnd)); }
    /// <summary>End of the selection (UTF-16 index).</summary>
    public int SelectionEnd { get => Selection.End; set => SelectText(Math.Min(SelectionStart, value), value); }
    /// <summary>Whether Copy would copy something now.</summary>
    public bool CanCopy => CanSelect && Selection.Length > 0;
    /// <summary>Raised before the selection is copied; Handled skips the default copy.</summary>
    public event EventHandler<TextBoxClipboardEventArgs>? CopyingToClipboard;

    private void RaiseSelectionChanged()
    {
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        RaisePropertyChanged(nameof(SelectionStart)); RaisePropertyChanged(nameof(SelectionEnd)); RaisePropertyChanged(nameof(CanCopy));
    }

    private void DrawTextWithSelection(IDrawingContext context, ITextLayoutContext text, TextLayout layout,
        Brush foreground, IReadOnlyList<Rect> selection)
    {
        if (selection.Count != 0 && ShowSelection && layout is AdvancedTextLayout rich &&
            text is IMultilineTextGeometryContext geometry && SelectionForegroundBrush is { } brush &&
            (ResolveBrushPresentation(brush) ?? brush) is SolidColorBrush selected &&
            (ResolveBrushPresentation(foreground) ?? foreground) is SolidColorBrush normal && normal.Color.A != 0)
        {
            rich.DrawWithSelection(geometry, normal.Color, SelectionBuffer.Selection, selected.Color);
            return;
        }
        DrawingTextBrush.Draw(text, layout, Point.Zero, foreground, this);
        DrawSelectedTextForeground(context, text, layout, selection);
    }

    private void DrawSelectedTextForeground(IDrawingContext context, ITextLayoutContext text, TextLayout layout, IReadOnlyList<Rect> selection)
    {
        if (!ShowSelection || selection.Count == 0 || SelectionForegroundBrush is not { } brush) return;
        brush = ResolveBrushPresentation(brush) ?? brush;
        using var overrideLayout = brush is not SolidColorBrush || layout is not AdvancedTextLayout
            ? WithoutRunColors(text, layout.Request) : null;
        foreach (var bounds in selection)
        {
            using var state = context.Save();
            context.ClipRectangle(bounds);
            if (brush is SolidColorBrush solid && layout is AdvancedTextLayout rich && text is IMultilineTextGeometryContext geometry)
                rich.DrawSelectionInk(geometry, Point.Zero, solid.Color);
            else DrawingTextBrush.Draw(text, overrideLayout ?? layout, Point.Zero, brush, this);
        }
    }

    private static TextLayout? WithoutRunColors(ITextLayoutContext context, TextLayoutRequest request)
    {
        if (request.RichText is not { } rich || !rich.Runs.Any(r => r.Style.Color.HasValue)) return null;
        var inherited = new RichTextDocument(rich.Runs.Select(run =>
            new RichTextRun(run.Text, run.Style with { Color = null }, run.InlineObject)));
        return context.CreateTextLayout(new TextLayoutRequest(request.Text, request.Style, request.Constraint,
            request.Wrapping, request.Alignment, request.Trimming, request.Direction, request.MaxLines,
            request.LineHeight, request.Language, inherited, request.ParagraphOptions) { LineSpacing = request.LineSpacing });
    }
}
