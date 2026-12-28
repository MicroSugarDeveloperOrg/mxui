using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : ITextTouchSelectionSource
{
    private Point? _touchWordPoint;
    private bool _showTouchToolbar, _hidingTouchToolbar, _touchPointerMoved, _selectionHandleDrag;
    private DrawingTextSelectionToolbar? _touchToolbar;
    private bool CanTouchSelect => !IsDisposed && IsVisible && IsInputEnabled && !IsPassword && _composition is { Length: 0 };
    public bool IsTouchSelectionDragging => _touchSelection && _selectionHandleDrag && _pointerSelectionId is not null;
    public bool TryBeginTouchSelection(Point point)
    {
        if (!CanTouchSelect || Text.Length == 0 || !DrawingRangeBase.Finite(point.X) || !DrawingRangeBase.Finite(point.Y) || FindScene() is null || !Focus()) return false;
        if (IsTouchSelectionDragging) return true;
        _history.BreakGroup(); CancelPointerSelection(); _navigation.Clear(); _preferredCaretX = null;
        _touchSelection = true; _touchWordPoint = point; _showTouchToolbar = true;
        _editingVersion++; InvalidateVisual(); return true;
    }
    private bool PrepareTouchWord(ITextLayoutContext context, TextLayout? layout, double x, double y)
    {
        if (_touchWordPoint is not { } contact) return false;
        _touchWordPoint = null;
        if (!CanTouchSelect || !IsFocused || layout is null || context is not IMultilineTextGeometryContext geometry) return false;
        try
        {
            var point = new Point(contact.X - x + _scroll, contact.Y - y + _scrollY);
            var hit = geometry.HitTestText(layout, point);
            var offset = DrawingTextSelectionGeometry.TouchTextOffset(geometry, layout, point, hit.Position);
            var word = DrawingTextSelectionGeometry.WordAt(Text, offset);
            _edit.Select(word.Start, word.End); _caretAffinity = TextCaretAffinity.Upstream;
            _selectionAnchorPosition = new TextCaretPosition(word.Start);
            _editingVersion++; _ensureCaretVisible = true; return true;
        }
        catch (NotSupportedException) { return false; }
    }
    private void PrepareTouchToolbar(IReadOnlyList<Rect> bounds, Rect? caret)
    {
        if (_touchToolbar is null && !_showTouchToolbar) return;
        var anchor = bounds.Count > 0 ? bounds.Select(rect => new Rect(rect.X, rect.Y, rect.Width,
            rect.Height + (IsSelectionHandlesEnabled && SelectionHandleBrush is not null ? SelectionHandleSize : 0))).ToArray()
            : caret is { } rectangle ? new[] { rectangle } : Array.Empty<Rect>();
        _touchToolbar?.UpdateSelectionBounds(anchor, SelectionHandleViewport);
        if (!_showTouchToolbar) return;
        _showTouchToolbar = false;
        if (!_touchSelection || !CanTouchSelect || !IsFocused || !TryGetTextEditMenu(Point.Zero, out var menu) || menu is null) return;
        if (_touchToolbar is null)
        {
            _touchToolbar = new DrawingTextSelectionToolbar();
            _touchToolbar.Closed += TouchToolbarClosed; LogicalOnlyChildren.Add(_touchToolbar);
        }
        _touchToolbar.UpdateSelectionBounds(anchor, SelectionHandleViewport);
        _touchToolbar.Show(this, menu, () =>
        {
            if (!CanTouchSelect || !IsFocused) return;
            _touchSelection = true; _showTouchToolbar = true; InvalidateVisual();
        });
    }
    private void TouchToolbarClosed(object? sender, EventArgs args)
    {
        if (_hidingTouchToolbar) return;
        _touchSelection = false; _showTouchToolbar = false; _startHandle = _endHandle = null;
        EndMagnifierContact(); InvalidateVisual();
    }
    private void HideTouchToolbar()
    {
        _showTouchToolbar = false; _hidingTouchToolbar = true;
        try { _touchToolbar?.CloseImmediately(); }
        finally { _hidingTouchToolbar = false; }
    }
    private void EndTouchSelection()
    {
        // Clear the state before invalidating: InvalidateVisual ends touch selection again while unfocused.
        var wasTouch = _touchSelection;
        _touchSelection = false; _selectionHandleDrag = false; _touchWordPoint = null; _startHandle = _endHandle = null;
        EndMagnifierContact(); HideTouchToolbar();
        if (wasTouch && !IsDisposed) InvalidateVisual(); // refreshes :touch-mode
    }
    private void DisposeTouchSelection()
    {
        EndTouchSelection(); DisposeTouchMagnifier();
        var toolbar = _touchToolbar; _touchToolbar = null;
        if (toolbar is not null) { toolbar.Closed -= TouchToolbarClosed; LogicalOnlyChildren.Remove(toolbar); toolbar.Dispose(); }
    }
}
