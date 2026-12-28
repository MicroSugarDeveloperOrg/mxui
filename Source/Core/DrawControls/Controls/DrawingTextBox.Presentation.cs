using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox
{
    private readonly List<DrawingPresenterAttachment> _paintSessions = new();
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    {
        base.OnApplyTemplate(args);
        var seen = new HashSet<IDrawingElement>();
        void Visit(IDrawingElement element)
        {
            if (!seen.Add(element) || element.IsDisposed || !ReferenceEquals(DrawingTree.GetTemplateOwner(element), this)) return;
            if (element is IDrawingTextBoxPresenter presenter)
            {
                var context = new TextPresentationContext(this);
                var session = DrawingPresenterAttachment.Attach(this, presenter, context.Dispose, () => presenter.Attach(context));
                if (context.IsActive) _paintSessions.Add(session); else session.Dispose();
            }
            // Nested independent controls own their own presentation and editing sessions.
            if (element is IDrawingTemplatedControl) return;
            if (element is IDrawingContainer container) foreach (var child in container.Children.ToArray()) Visit(child);
        }
        Visit(args.Root);
        AttachScrollHost(args);
    }
    private void RetirePaintSessions()
    {
        var old = _paintSessions.ToArray(); _paintSessions.Clear();
        var cleanup = new DrawingNotificationBatch(); foreach (var session in old) cleanup.Dispose(session); cleanup.ThrowIfAny();
    }
    private sealed class TextPresentationContext(DrawingTextBox owner) : IDrawingTextBoxPresentationContext, IDrawingPresentationInkBounds, IDisposable
    {
        private DrawingTextBox? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        private bool TryPartTransform(IDrawingElement part, out DrawingTransform transform)
        {
            transform = DrawingTransform.Identity;
            if (!IsActive || part.IsDisposed || !ReferenceEquals(DrawingTree.GetTemplateOwner(part), _owner)) return false;
            IDrawingElement? node = part;
            for (; node is not null && !ReferenceEquals(node, _owner); node = node.VisualParent)
                transform = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(node)).Concat(transform);
            return node is not null;
        }
        public Rect? GetLocalInkBounds(IDrawingElement part)
        {
            if (!TryPartTransform(part, out var transform)) return null;
            var inset = _owner!.ContentInset;
            var clip = new Rect(inset.Left, inset.Top, _owner.ContentWidth, _owner.ContentHeight);
            return DrawingEffectBounds.Transform(transform.Inverse(), clip);
        }
        public void Present(IDrawingElement part, IDrawingContext drawing, Action<IDrawingTextBoxPresentationFrame> paint)
        {
            if (!TryPartTransform(part, out var transform)) return;
            using var state = drawing.Save();
            if (!transform.IsIdentity) drawing.ConcatTransform(transform.Inverse());
            _owner!.DrawTemplateContent(drawing, frame => { if (IsActive) paint(frame); }, () => IsActive);
        }
        public void Dispose() => _owner = null;
    }
    private sealed class TextPresentationFrame : IDrawingTextBoxPresentationFrame, IDrawingTextBoxSelectionForegroundFrame, IDisposable
    {
        private ITextLayoutContext? _text;
        private TextLayout? _layout, _placeholder;
        private Func<bool>? _valid;
        public string Text { get; }
        public Rect Clip { get; }
        public Point Origin { get; }
        private readonly Point _placeholderOrigin;
        private readonly double _lineHeight;
        public IReadOnlyList<Rect> SelectionBounds { get; }
        public IReadOnlyList<Rect> CompositionBounds { get; }
        public Rect? CaretBounds { get; }
        public Brush? SelectionBrush { get; }
        public Brush? Foreground { get; }
        public Brush? CaretBrush { get; }
        private readonly Brush? _placeholderBrush;
        internal TextPresentationFrame(ITextLayoutContext text, TextLayout? layout, TextLayout? placeholder,
            string visual, Rect clip, Point origin, Point placeholderOrigin, double lineHeight, IReadOnlyList<Rect> selected,
            IReadOnlyList<Rect> composition, Rect? caret, Brush? selectionBrush, Brush? foreground,
            Brush? caretBrush, Brush? placeholderBrush, Func<bool> valid)
        {
            _text = text; _layout = layout; _placeholder = placeholder; Text = visual; Clip = clip; Origin = origin;
            _placeholderOrigin = placeholderOrigin; _lineHeight = lineHeight; SelectionBounds = selected; CompositionBounds = composition;
            CaretBounds = caret; SelectionBrush = selectionBrush; Foreground = foreground; CaretBrush = caretBrush;
            _placeholderBrush = placeholderBrush; _valid = valid;
        }
        private ITextLayoutContext Check()
        {
            if (_text is null || _valid?.Invoke() != true) throw new ObjectDisposedException(nameof(TextPresentationFrame));
            return _text;
        }
        public void DrawText()
        { var text = Check(); if (_layout is { } layout && Foreground is { } brush) DrawingTextBrush.Draw(text, layout, Origin, brush); }
        /// <summary>Selected text redrawn in the selection foreground, clipped to the selection rectangles.</summary>
        public Brush? SelectionForeground { get; init; }
        public void DrawSelectedText(IDrawingContext drawing)
        {
            var text = Check();
            if (SelectionForeground is not { } brush || _layout is not { } layout) return;
            foreach (var bounds in SelectionBounds)
            {
                using var state = drawing.Save();
                drawing.ClipRectangle(bounds);
                DrawingTextBrush.Draw(text, layout, Origin, brush);
            }
        }
        public void DrawPlaceholder()
        { var text = Check(); if (_placeholder is { } layout && _placeholderBrush is { } brush) DrawingTextBrush.Draw(text, layout, _placeholderOrigin, brush); }
        public Rect GetCaretBounds(int textPosition)
        {
            var text = Check();
            if (textPosition < 0 || textPosition > Text.Length) throw new ArgumentOutOfRangeException(nameof(textPosition));
            if (_layout is null && textPosition == 0) return new Rect(Origin.X, Origin.Y, 1, _lineHeight);
            return text is ITextHitTestContext geometry && _layout is { } layout
                ? geometry.GetCaretBounds(layout, textPosition).Offset(Origin.X, Origin.Y)
                : throw new NotSupportedException("The text backend does not provide caret geometry.");
        }
        public IReadOnlyList<Rect> GetRangeBounds(int start, int length)
        {
            var text = Check();
            if (start < 0 || length < 0 || start > Text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
            if (length == 0) return Array.Empty<Rect>();
            return text is ITextRangeGeometryContext geometry && _layout is { } layout
                ? Array.AsReadOnly(geometry.GetTextRangeBounds(layout, start, length).Select(rect => rect.Offset(Origin.X, Origin.Y)).ToArray())
                : throw new NotSupportedException("The text backend does not provide range geometry.");
        }
        public int HitTest(Point position)
        {
            var text = Check();
            if (!DrawingRangeBase.Finite(position.X) || !DrawingRangeBase.Finite(position.Y)) throw new ArgumentOutOfRangeException(nameof(position));
            if (_layout is null) return 0;
            return text is ITextHitTestContext geometry
                ? geometry.HitTestTextPosition(_layout, new Point(position.X - Origin.X, position.Y - Origin.Y))
                : throw new NotSupportedException("The text backend does not provide hit testing.");
        }
        public void Dispose() { _valid = null; _text = null; _layout = _placeholder = null; }
    }
}

/// <summary>Optional frame capability: redraws the selected text in the selection foreground (SelectionForegroundBrush).</summary>
public interface IDrawingTextBoxSelectionForegroundFrame
{
    void DrawSelectedText(IDrawingContext drawing);
}

/// <summary>Optional default painter; extension painters may replace individual visual layers.</summary>
public static class DrawingTextBoxPainting
{
    public static void Paint(IDrawingContext drawing, IDrawingTextBoxPresentationFrame frame)
    {
        if (frame.SelectionBrush is { } selection) foreach (var bounds in frame.SelectionBounds) DrawingBrushPainter.FillRectangle(drawing, bounds, selection);
        frame.DrawText();
        if (frame is IDrawingTextBoxSelectionForegroundFrame selected) selected.DrawSelectedText(drawing);
        frame.DrawPlaceholder();
        if (frame.CaretBounds is { } caret && frame.CaretBrush is { } caretBrush) DrawingBrushPainter.FillRectangle(drawing, caret, caretBrush);
        if (frame.Foreground is { } foreground) foreach (var bounds in frame.CompositionBounds) DrawingBrushPainter.FillRectangle(drawing, bounds, foreground);
    }
}
