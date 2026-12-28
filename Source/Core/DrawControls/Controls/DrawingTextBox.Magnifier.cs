using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : IDrawingTextMagnifierSource
{
    public static readonly BindableProperty<DrawingTextBox, bool> IsSelectionMagnifierEnabledProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsSelectionMagnifierEnabled), false,
            propertyChanged: static (box, _, enabled) => { if (!enabled) box.EndMagnifierContact(); },
            options: BindablePropertyOptions.AffectsRender);
    public bool IsSelectionMagnifierEnabled { get => GetValue(IsSelectionMagnifierEnabledProperty); set => SetValue(IsSelectionMagnifierEnabledProperty, value); }
    private DrawingTextMagnifier? _touchMagnifier;
    private bool _magnifierHandleDrag;
    private Point _handleDragOffset;
    // Borrow immutable geometry and the owner's layout, never a drawing context or
    // temporary TextPresentationFrame. The editor retains layout ownership.
    private MagnifierFrame? _magnifierFrame;
    private sealed record MagnifierFrame(TextLayout Layout, Point Origin, Rect Caret, IReadOnlyList<Rect> Selection, long Version);
    private bool CanMagnify => IsSelectionMagnifierEnabled && IsFocused && !IsDisposed && IsVisible && IsInputEnabled &&
        IsSelectionHandlesEnabled && SelectionHandleBrush is not null && !IsPassword && _composition.Length == 0;
    private Point HandleDragPoint(Point point) => new(point.X - _handleDragOffset.X, point.Y - _handleDragOffset.Y);
    private void UpdateTouchMagnifier(ITextLayoutContext context, TextLayout? layout, Point origin, Rect? caret, IReadOnlyList<Rect> selected)
    {
        if (!CanMagnify || !_magnifierHandleDrag || _pointerSelectionId is null || _dragPointer is not { } contact ||
            caret is not { } bounds || layout is not { IsDisposed: false } || context is not IMultilineTextGeometryContext)
        { _magnifierFrame = null; _touchMagnifier?.CloseImmediately(); return; }
        _magnifierFrame = new MagnifierFrame(layout, origin, bounds, selected, _editingVersion);
        if (_touchMagnifier is null)
        { _touchMagnifier = new DrawingTextMagnifier(); LogicalOnlyChildren.Add(_touchMagnifier); }
        _touchMagnifier.Show(this, new Point(bounds.X, bounds.Y + bounds.Height / 2), contact);
    }
    private void EndMagnifierContact()
    { _magnifierHandleDrag = false; _magnifierFrame = null; _touchMagnifier?.CloseImmediately(); }
    private void DisposeTouchMagnifier()
    {
        EndMagnifierContact(); var lens = _touchMagnifier; _touchMagnifier = null;
        if (lens is not null) { LogicalOnlyChildren.Remove(lens); lens.Dispose(); }
    }
    public bool TryDrawMagnifiedText(IDrawingContext context, IDrawingElement presenter,
        Rect viewport, Point samplePoint, double zoomFactor, out Rect caretBounds)
    {
        caretBounds = Rect.Zero;
        if (!CanMagnify || _magnifierFrame is not { } frame || frame.Layout.IsDisposed || frame.Version != _editingVersion ||
            !ReferenceEquals(frame.Layout, _visualLayout) || frame.Layout.Request.Text != Text || Foreground is not { } foreground ||
            viewport.Width <= 0 || viewport.Height <= 0 || context is not IMultilineTextGeometryContext geometry ||
            !DrawingTextSelectionGeometry.ToRoot(this, out var sourceRoot, out var sourceMatrix) ||
            !DrawingTextSelectionGeometry.ToRoot(presenter, out var presenterRoot, out var presenterMatrix) || !ReferenceEquals(sourceRoot, presenterRoot)) return false;
        if (!DrawingRangeBase.Positive(zoomFactor) || !DrawingRangeBase.Finite(samplePoint.X) || !DrawingRangeBase.Finite(samplePoint.Y))
            throw new ArgumentOutOfRangeException(nameof(zoomFactor));
        try
        {
            var relative = presenterMatrix.Inverse().Concat(sourceMatrix);
            var linear = new DrawingTransform(relative.M11, relative.M12, relative.M21, relative.M22, 0, 0);
            var transform = DrawingTransform.Translation(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2)
                .Concat(DrawingTransform.Scaling(zoomFactor, zoomFactor)).Concat(linear)
                .Concat(DrawingTransform.Translation(-samplePoint.X, -samplePoint.Y));
            using var state = context.Save();
            context.ClipRectangle(viewport); context.ConcatTransform(transform);
            if (SelectionBrush is { } selection)
                foreach (var bounds in frame.Selection) DrawingBrushPainter.FillRectangle(context, bounds, selection);
            if (!CanMagnify || !ReferenceEquals(frame, _magnifierFrame) || frame.Layout.IsDisposed || presenter.IsDisposed) return false;
            var current = SnapshotTextLayouts.For(geometry)?.Get(frame.Layout.Request) ?? frame.Layout;
            DrawingTextBrush.Draw(geometry, current, frame.Origin, foreground,this);
            if (!CanMagnify || !ReferenceEquals(frame, _magnifierFrame) || frame.Layout.IsDisposed || presenter.IsDisposed) return false;
            caretBounds = DrawingTextSelectionGeometry.MapBounds(transform, frame.Caret);
            return true;
        }
        catch (NotSupportedException) { return false; }
    }
}
