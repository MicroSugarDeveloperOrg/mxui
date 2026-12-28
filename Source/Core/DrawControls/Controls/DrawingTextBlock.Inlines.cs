using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML TextBlock inlines: when <see cref="Inlines"/> has entries the text block presents them as its rich
/// text (rebuilt whenever an inline or the base text style changes); run decorations are drawn with the text.
/// Inline bindings use the text block's DataContext (<see cref="BindInline"/>).
/// As in WPF, <see cref="Text"/> then reads the inlines' plain text (runs concatenated, LineBreak as "\n", hosted
/// elements omitted) and notifies when they change; setting Text (locally, by binding or style) replaces the inlines.
/// </summary>
public partial class DrawingTextBlock
{
    private DrawingInlineCollection? _inlines;
    private readonly object _inlineText = new();
    private List<BindingBase>? _inlineBindings;
    private bool _publishingInlineText;

    /// <summary>Formatted text content (Run, Span, Bold, Italic, Underline, LineBreak). Empty: Text / RichText apply.</summary>
    public DrawingInlineCollection Inlines
    {
        get
        {
            if (_inlines is not null) return _inlines;
            _inlines = new DrawingInlineCollection();
            _inlines.Changed += (_, _) => RebuildInlineText();
            return _inlines;
        }
    }

    /// <summary>Binds an inline's property to this text block's DataContext path (OneWay/OneTime).</summary>
    public void BindInline(DrawingInline inline, BindableProperty property, DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTextBlock));
        if (inline is null) throw new ArgumentNullException(nameof(inline));
        var expression = new DrawingInputBindingExpression(this, options, segments);
        try { inline.SetBinding(property, expression); }
        catch { expression.Dispose(); throw; }
        (_inlineBindings ??= new()).Add(expression);
    }

    private void RebuildInlineText()
    {
        if (IsDisposed) return;
        SyncInlineContainers();
        _publishingInlineText = true;
        try
        {
            if (_inlines is not { Count: > 0 } inlines)
            {
                ClearValueFromProvider(RichTextProperty, _inlineText);
                ClearValueFromProvider(TextProperty, _inlineText);
                return;
            }
            var runs = new List<RichTextRun>();
            var baseFont = TextStyle;
            foreach (var inline in inlines) inline.Flatten(runs, default, baseFont);
            if (runs.Count == 0) runs.Add(new RichTextRun(""));
            SetValueFromProvider(RichTextProperty, new RichTextDocument(runs), BindableValuePriority.ThemeTrigger, _inlineText);
            var text = new System.Text.StringBuilder();
            foreach (var run in runs) if (run.InlineObject is null) text.Append(run.Text);
            SetValueFromProvider(TextProperty, text.ToString(), BindableValuePriority.ThemeTrigger, _inlineText);
        }
        finally { _publishingInlineText = false; }
    }

    /// <summary>WPF: Text set while the block shows inlines replaces them (the text then renders on its own).</summary>
    private void TextChangedOverInlines()
    {
        if (_publishingInlineText || _inlines is not { Count: > 0 } inlines) return;
        inlines.Clear();
    }

    private void InlineBaseStyleChanged() { if (_inlines is { Count: > 0 }) RebuildInlineText(); }

    private void DisposeInlineBindings()
    {
        if (_inlineBindings is null) return;
        foreach (var binding in _inlineBindings) binding.Dispose();
        _inlineBindings = null;
    }

    /// <summary>Underline / strikethrough / overline for rich text runs, in the run color (or the text foreground). Lines are snapped to whole pixels so they stay crisp.</summary>
    /// <summary>Standard XAML TextBlock.TextDecorations: underline / strikethrough / overline for the whole text
    /// (combined with run decorations of rich text and inlines).</summary>
    public static readonly BindableProperty<DrawingTextBlock, TextDecorationKind> TextDecorationsProperty =
        BindableProperty<DrawingTextBlock, TextDecorationKind>.Create(nameof(TextDecorations), TextDecorationKind.None,
            validateValue: static (_, value) => ((int)value & ~15) == 0, options: BindablePropertyOptions.AffectsRender);
    public TextDecorationKind TextDecorations { get => GetValue(TextDecorationsProperty); set => SetValue(TextDecorationsProperty, value); }

    /// <summary>Standard TextBlock.TextDecorations as a TextDecorationCollection: styled lines (brush, thickness, offset and
    /// their units, dashes) drawn over the whole text in addition to <see cref="TextDecorations"/>.</summary>
    public static readonly BindableProperty<DrawingTextBlock, TextDecorationCollection?> TextDecorationStylesProperty =
        BindableProperty<DrawingTextBlock, TextDecorationCollection?>.Create(nameof(TextDecorationStyles), null,
            options: BindablePropertyOptions.AffectsRender,
            propertyChanged: static (block, old, value) =>
            {
                if (old is not null) old.Changed -= block.DecorationStylesInvalidator.Handler;
                if (value is not null) value.Changed += block.DecorationStylesInvalidator.Handler;
            });
    public TextDecorationCollection? TextDecorationStyles { get => GetValue(TextDecorationStylesProperty); set => SetValue(TextDecorationStylesProperty, value); }
    // The collection may be shared (a resource): it holds only a weak route back to this text block.
    private WeakInvalidator? _decorationStylesInvalidator;
    private WeakInvalidator DecorationStylesInvalidator => _decorationStylesInvalidator ??= new(this);
    private sealed class WeakInvalidator(DrawingTextBlock owner)
    {
        private readonly WeakReference<DrawingTextBlock> _owner = new(owner);
        internal void Handler(object? sender, EventArgs e)
        {
            if (_owner.TryGetTarget(out var block) && !block.IsDisposed) block.InvalidateVisual();
            else if (sender is TextDecorationCollection collection) collection.Changed -= Handler;
        }
    }

    /// <summary>Standard inline Background: each rich-text run with one is highlighted behind its glyphs (font box per line).</summary>
    private void DrawRunBackgrounds(IDrawingContext context, TextLayout layout)
    {
        if (RichText is not { } document || context is not ITextLayoutContext text || context is not ITextRangeGeometryContext) return;
        var offset = 0;
        foreach (var run in document.Runs)
        {
            var length = run.Text.Length; var start = offset; offset += length;
            if (run.Style.Background is not { } background || length == 0) continue;
            IReadOnlyList<(Rect Bounds, double Baseline)> bounds;
            try { bounds = TextDecorationGeometry.GetBoundsWithBaseline(text, layout, start, length); }
            catch (NotSupportedException) { return; }
            foreach (var (rect, _) in bounds) if (rect.Width > 0 && rect.Height > 0) DrawingBrushPainter.FillRectangle(context, rect, background);
        }
    }

    /// <summary>Underline / strikethrough / overline for rich text runs (in the run color) and for <see cref="TextDecorations"/>.
    /// Lines are snapped to whole pixels so they stay crisp.</summary>
    private void DrawRunDecorations(IDrawingContext context, TextLayout layout, Brush foreground)
    {
        if (context is not ITextLayoutContext text || context is not ITextRangeGeometryContext) return;
        if (TextDecorationStyles is { Count: > 0 } styles) DrawStyledDecorations(context, text, layout, foreground, styles);
        var whole = TextDecorations;
        if (RichText is not { } document)
        {
            if (whole != TextDecorationKind.None && DisplayText is { Length: > 0 } display)
                Decorate(context, text, layout, 0, display.Length, whole, foreground, TextStyle.FontSize);
            return;
        }
        var offset = 0;
        foreach (var run in document.Runs)
        {
            var length = run.Text.Length; var start = offset; offset += length;
            var decorations = run.Style.Decorations | whole;
            if (decorations == TextDecorationKind.None || length == 0) continue;
            var brush = run.Style.Color is { } color ? new SolidColorBrush(color) : foreground;
            if (!Decorate(context, text, layout, start, length, decorations, brush, run.Style.Font?.FontSize ?? TextStyle.FontSize)) return;
        }
    }

    private void DrawStyledDecorations(IDrawingContext context, ITextLayoutContext text, TextLayout layout, Brush foreground, TextDecorationCollection styles)
    {
        if (RichText is not { } document)
        {
            if (DisplayText is { Length: > 0 } display)
                foreach (var style in styles) if (!DecorateStyled(context, text, layout, 0, display.Length, style, foreground, TextStyle.FontSize)) return;
            return;
        }
        var offset = 0;
        foreach (var run in document.Runs)
        {
            var length = run.Text.Length; var start = offset; offset += length;
            if (length == 0) continue;
            var brush = run.Style.Color is { } color ? new SolidColorBrush(color) : foreground;
            foreach (var style in styles)
                if (!DecorateStyled(context, text, layout, start, length, style, brush, run.Style.Font?.FontSize ?? TextStyle.FontSize)) return;
        }
    }

    /// <summary>One styled decoration (standard TextDecoration) over a text range: thickness and offset resolved from their
    /// units, positive offsets move the line down, dashes are multiples of the thickness.</summary>
    private static bool DecorateStyled(IDrawingContext context, ITextLayoutContext text, TextLayout layout, int start, int length,
        TextDecoration style, Brush foreground, double fontSize)
    {
        IReadOnlyList<(Rect Bounds, double Baseline)> bounds;
        try { bounds = TextDecorationGeometry.GetBoundsWithBaseline(text, layout, start, length); }
        catch (NotSupportedException) { return false; }
        var thickness = TextDecoration.Resolve(style.StrokeThickness, style.StrokeThicknessUnit, fontSize);
        if (thickness <= 0) return true;
        var shift = TextDecoration.Resolve(style.StrokeOffset, style.StrokeOffsetUnit, fontSize);
        var brush = style.Stroke ?? foreground;
        var dashes = style.StrokeDashArray is { Count: > 0 } array && array.Sum() > 0 ? array : null;
        foreach (var (rect, baseline) in bounds)
        {
            if (rect.Width <= 0 || rect.Height <= 0) continue;
            var top = style.Location switch
            {
                TextDecorationKind.Strikethrough => rect.Top + rect.Height * .5 - thickness / 2,
                TextDecorationKind.Overline => rect.Top,
                TextDecorationKind.Baseline => baseline - thickness / 2,
                _ => Math.Min(rect.Bottom - thickness, rect.Top + rect.Height * .9)
            } + shift;
            top = Math.Round(top);
            if (dashes is null) { Segment(context, rect.Left, rect.Right, top, thickness, style.StrokeLineCap, brush); continue; }
            // Pen dash semantics: lengths in thickness units, alternating dash / gap, phase from StrokeDashOffset.
            var period = dashes.Sum() * thickness;
            var x = rect.Left - (style.StrokeDashOffset * thickness % period + period) % period;
            for (var index = 0; x < rect.Right; index = (index + 1) % dashes.Count)
            {
                var segment = dashes[index] * thickness;
                if (index % 2 == 0 && segment > 0)
                {
                    var left = Math.Max(x, rect.Left); var right = Math.Min(x + segment, rect.Right);
                    if (right > left) Segment(context, left, right, top, thickness, style.StrokeLineCap, brush);
                }
                x += segment;
            }
        }
        return true;
    }

    // One line or dash piece; Square and Round caps extend it by half the thickness at both ends (pen semantics).
    private static void Segment(IDrawingContext context, double left, double right, double top, double thickness, DrawingLineCap cap, Brush brush)
    {
        var extend = cap == DrawingLineCap.Flat ? 0 : thickness / 2;
        var bounds = new Rect(left - extend, top, right - left + extend * 2, thickness);
        if (cap == DrawingLineCap.Round) DrawingBrushPainter.FillRoundedRectangle(context, bounds, new CornerRadius(thickness / 2), brush);
        else DrawingBrushPainter.FillRectangle(context, bounds, brush);
    }

    private static bool Decorate(IDrawingContext context, ITextLayoutContext text, TextLayout layout, int start, int length,
        TextDecorationKind decorations, Brush brush, double fontSize)
    {
        IReadOnlyList<(Rect Bounds, double Baseline)> bounds;
        // Font boxes (ascent..descent), not the full-line selection boxes, so lines sit on the glyphs.
        try { bounds = TextDecorationGeometry.GetBoundsWithBaseline(text, layout, start, length); }
        catch (NotSupportedException) { return false; }
        var thickness = Math.Max(1, Math.Round(fontSize / 14));
        foreach (var (rect, baseline) in bounds)
        {
            if (rect.Width <= 0 || rect.Height <= 0) continue;
            if ((decorations & TextDecorationKind.Underline) != 0)
                DrawingBrushPainter.FillRectangle(context, new Rect(rect.Left, Math.Round(Math.Min(rect.Bottom - thickness, rect.Top + rect.Height * .9)), rect.Width, thickness), brush);
            if ((decorations & TextDecorationKind.Strikethrough) != 0)
                DrawingBrushPainter.FillRectangle(context, new Rect(rect.Left, Math.Round(rect.Top + rect.Height * .5 - thickness / 2), rect.Width, thickness), brush);
            if ((decorations & TextDecorationKind.Overline) != 0)
                DrawingBrushPainter.FillRectangle(context, new Rect(rect.Left, Math.Round(rect.Top), rect.Width, thickness), brush);
            // Standard TextDecorationLocation.Baseline: a line through the baseline the glyphs stand on.
            if ((decorations & TextDecorationKind.Baseline) != 0)
                DrawingBrushPainter.FillRectangle(context, new Rect(rect.Left, Math.Round(baseline - thickness / 2), rect.Width, thickness), brush);
        }
        return true;
    }
}
