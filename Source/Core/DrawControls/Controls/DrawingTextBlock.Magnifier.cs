using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock : IDrawingTextMagnifierSource
{
    public static readonly BindableProperty<DrawingTextBlock, bool> IsSelectionMagnifierEnabledProperty =
        BindableProperty<DrawingTextBlock, bool>.Create(nameof(IsSelectionMagnifierEnabled), false,
            propertyChanged: static (block, _, enabled) => { if (!enabled) block.EndMagnifierContact(); },
            options: BindablePropertyOptions.AffectsRender);
    public bool IsSelectionMagnifierEnabled { get => GetValue(IsSelectionMagnifierEnabledProperty); set => SetValue(IsSelectionMagnifierEnabledProperty, value); }
    private DrawingTextMagnifier? _touchMagnifier;
    private IDrawingElement? _magnifierContactRoot;
    private Point? _magnifierRootPoint;
    public override void InvalidateVisual()
    {
        if (IsTouchSelectionDragging && (!IsSelectionHandlesEnabled || SelectionHandleBrush is null)) CancelSelectionPointer();
        if (_touchMagnifier is { IsOpen: true } lens) lens.InvalidateVisual();
        base.InvalidateVisual();
    }
    private void TrackMagnifierContact(Point local)
    {
        if (!IsSelectionMagnifierEnabled || !IsTouchSelectionDragging || !SelectionToRoot(this, out var root, out var matrix)) return;
        _magnifierContactRoot = root; _magnifierRootPoint = matrix.TransformPoint(local);
    }
    private void UpdateTouchMagnifier(ITextLayoutContext context, TextLayout layout)
    {
        if (!IsSelectionMagnifierEnabled || !IsTouchSelectionDragging || !CanSelect || !IsFocused ||
            _magnifierRootPoint is not { } contact || context is not IMultilineTextGeometryContext geometry ||
            !SelectionToRoot(this, out var root, out var matrix) || !ReferenceEquals(root, _magnifierContactRoot))
        { HideTouchMagnifier(); return; }
        try
        {
            var caret = geometry.GetCaretBounds(layout, _selectionCaret);
            var sample = new Point(caret.X, caret.Y + caret.Height / 2);
            if (_touchMagnifier is null)
            {
                _touchMagnifier = new DrawingTextMagnifier();
                LogicalOnlyChildren.Add(_touchMagnifier);
            }
            _touchMagnifier.Show(this, sample, matrix.Inverse().TransformPoint(contact));
        }
        catch (NotSupportedException) { HideTouchMagnifier(); }
    }
    private void HideTouchMagnifier() => _touchMagnifier?.CloseImmediately();
    private void EndMagnifierContact()
    { _magnifierRootPoint = null; _magnifierContactRoot = null; HideTouchMagnifier(); }
    private void DisposeTouchMagnifier()
    {
        _magnifierRootPoint = null; _magnifierContactRoot = null;
        var magnifier = _touchMagnifier; _touchMagnifier = null;
        if (magnifier is not null)
        { magnifier.CloseImmediately(); LogicalOnlyChildren.Remove(magnifier); magnifier.Dispose(); }
    }
    public bool TryDrawMagnifiedText(IDrawingContext context, IDrawingElement presenter,
        Rect viewport, Point samplePoint, double zoomFactor, out Rect caretBounds)
    {
        caretBounds = Rect.Zero;
        if (!CanSelect || !IsFocused || EffectiveForeground is not { } foreground || _layout is not { IsDisposed: false } layout ||
            layout.Request.Text != DisplayText || !layout.Request.Equals(Request(_requested?.Constraint.Width ?? LayoutRect.Width, cache: !SnapshotTextLayouts.IsActive)) ||
            viewport.Width <= 0 || viewport.Height <= 0 || context is not IMultilineTextGeometryContext geometry ||
            !SelectionToRoot(this, out var sourceRoot, out var sourceMatrix) ||
            !SelectionToRoot(presenter, out var presenterRoot, out var presenterMatrix) || !ReferenceEquals(sourceRoot, presenterRoot)) return false;
        if (!DrawingRangeBase.Positive(zoomFactor) || !Finite(samplePoint.X, samplePoint.Y)) throw new ArgumentOutOfRangeException(nameof(zoomFactor));
        try
        {
            var selected = ReferenceEquals(layout, _selectionLayout);
            layout = SnapshotTextLayouts.For(geometry)?.Get(layout.Request) ?? layout;
            var caret = geometry.GetCaretBounds(layout, _selectionCaret);
            var relative = presenterMatrix.Inverse().Concat(sourceMatrix);
            // Preserve the source's actual visual scale/orientation in the lens.
            var linear = new DrawingTransform(relative.M11, relative.M12, relative.M21, relative.M22, 0, 0);
            var transform = DrawingTransform.Translation(viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2)
                .Concat(DrawingTransform.Scaling(zoomFactor, zoomFactor)).Concat(linear)
                .Concat(DrawingTransform.Translation(-samplePoint.X, -samplePoint.Y));
            using var state = context.Save();
            context.ClipRectangle(viewport); context.ConcatTransform(transform);
            if (selected) DrawSelection(context, _selectionBounds);
            DrawTextWithSelection(context, geometry, layout, foreground, selected ? _selectionBounds : Array.Empty<Rect>());
            DrawTextDecoration(context, layout, foreground);
            if (!CanSelect || layout.IsDisposed || presenter.IsDisposed) return false;
            caretBounds = SelectionMapBounds(transform, caret);
            return true;
        }
        catch (NotSupportedException) { return false; }
    }
}
