using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock : ITextTouchSelectionSource, IDrawingTextSelectionHandleStyle, IDrawingDragCaptureElement, ITextSelectionTarget
{
    public static readonly BindableProperty<DrawingTextBlock, bool> IsSelectionHandlesEnabledProperty =
        BindableProperty<DrawingTextBlock, bool>.Create(nameof(IsSelectionHandlesEnabled), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBlock, Brush?> SelectionHandleBrushProperty =
        BindableProperty<DrawingTextBlock, Brush?>.Create(nameof(SelectionHandleBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBlock, double> SelectionHandleSizeProperty =
        BindableProperty<DrawingTextBlock, double>.Create(nameof(SelectionHandleSize), 10d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsRender);
    public bool IsSelectionHandlesEnabled { get => GetValue(IsSelectionHandlesEnabledProperty); set => SetValue(IsSelectionHandlesEnabledProperty, value); }
    public Brush? SelectionHandleBrush { get => GetValue(SelectionHandleBrushProperty); set => SetValue(SelectionHandleBrushProperty, value); }
    public double SelectionHandleSize { get => GetValue(SelectionHandleSizeProperty); set => SetValue(SelectionHandleSizeProperty, value); }
    public static readonly BindableProperty<DrawingTextBlock, Thickness> SelectionHandleHitTestPaddingProperty =
        BindableProperty<DrawingTextBlock, Thickness>.Create(nameof(SelectionHandleHitTestPadding), new Thickness(14),
            validateValue: static (_, value) => DrawingTextSelectionGeometry.ValidHitPadding(value), options: BindablePropertyOptions.AffectsRender);
    public Thickness SelectionHandleHitTestPadding { get => GetValue(SelectionHandleHitTestPaddingProperty); set => SetValue(SelectionHandleHitTestPaddingProperty, value); }
    private bool _touchHandleGeometryCurrent;
    private long _touchHandleGeometryVersion;
    private Size _touchHandleViewport;
    private bool _touchSelection, _showTouchToolbar, _hidingTouchToolbar;
    private Point? _touchWordPoint;
    private Rect? _touchStartHandle, _touchEndHandle;
    private Rect _touchStartCaret, _touchEndCaret;
    private Point _touchDragOffset;
    private DrawingTextSelectionToolbar? _touchToolbar;
    private IDisposable[]? _touchRouting;
    private void ConnectTouchRouting()
    {
        void Handled(object? sender, DrawingRoutedPointerEventArgs args) { args.Handled |= args.Pointer.Handled; }
        _touchRouting = new[] {
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, Handled),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, Handled),
            DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, Handled) };
    }
    private void DisconnectTouchRouting()
    { if (_touchRouting is { } handlers) { _touchRouting = null; foreach (var handler in handlers) handler.Dispose(); } }
    public bool AreSelectionHandlesVisible
    {
        get
        {
            if (!CanSelect || !IsFocused || !_touchSelection || !IsSelectionHandlesEnabled) return false;
            SynchronizeSelectionText();
            return _touchSelection && _touchHandleGeometryCurrent && _touchHandleGeometryVersion == _selectionVersion &&
                _touchHandleViewport.Equals(new Size(LayoutRect.Width, LayoutRect.Height)) && SelectionHandleBrush is not null && _touchStartHandle is not null &&
                _touchEndHandle is not null && SelectionBuffer.Selection.Length > 0;
        }
    }
    public bool IsPointerDragging => _selectionPointer is not null;
    public bool IsTouchSelectionDragging => _touchSelection && _selectionPointer is not null;

    public bool TryBeginTouchSelection(Point point)
    {
        if (!CanSelect || !Finite(point.X, point.Y) || SelectionScene is null || !Focus()) return false;
        if (IsTouchSelectionDragging) return true;
        SynchronizeSelectionText();
        if (DisplayText.Length == 0) return false;
        CancelSelectionPointer(); _selectionKeys.Clear(); HideTouchToolbar();
        _touchSelection = true; _touchWordPoint = point; _showTouchToolbar = true;
        InvalidateVisual(); return true;
    }
    private bool PressTouchHandle(PointerEventArgs args, Point point)
    {
        if (args.Device != PointerDeviceType.Touch || !AreSelectionHandlesVisible) return false;
        bool Hit(Rect? value) => DrawingTextSelectionGeometry.HitHandle(value, SelectionHandleHitTestPadding, new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), point);
        var start = Hit(_touchStartHandle); var end = Hit(_touchEndHandle);
        if (!start && !end) return false;
        // Small selections can have overlapping touch targets: choose the nearest endpoint.
        if (start && end)
        {
            double Distance(Rect rect) => Math.Pow(point.X - rect.X - rect.Width / 2, 2) + Math.Pow(point.Y - rect.Y - rect.Height / 2, 2);
            start = Distance(_touchStartHandle!.Value) <= Distance(_touchEndHandle!.Value);
        }
        HideTouchToolbar();
        _selectionAnchor = start ? EndPosition : StartPosition;
        var caret = start ? _touchStartCaret : _touchEndCaret;
        _touchDragOffset = new Point(point.X - caret.X, point.Y - caret.Y - caret.Height / 2);
        _selectionPointer = args.PointerId ?? 0;
        _selectionAnchorPoint = null; _selectionPoint = null; _selectionColumn = null;
        TrackMagnifierContact(point);
        args.Handled = true; InvalidateVisual(); return true;
    }
    private TextCaretPosition StartPosition => _selectionCaret.TextPosition == SelectionBuffer.Selection.Start ? _selectionCaret : _selectionAnchor;
    private TextCaretPosition EndPosition => _selectionCaret.TextPosition == SelectionBuffer.Selection.End ? _selectionCaret : _selectionAnchor;
    private void PrepareTouchSelection(ITextLayoutContext context, TextLayout layout)
    {
        if (_touchWordPoint is { } point)
        {
            _touchWordPoint = null;
            try
            {
                if (context is not IMultilineTextGeometryContext geometry) { ShowTouchToolbarWithoutGeometry(); return; }
                var hit = geometry.HitTestText(layout, point);
                var offset = TouchTextOffset(geometry, layout, point, hit.Position);
                var word = WordAt(SelectionBuffer.Text, offset);
                _selectionAnchor = new TextCaretPosition(word.Start);
                SetSelection(word.Start, new TextCaretPosition(word.End, TextCaretAffinity.Upstream));
            }
            catch (NotSupportedException) { ShowTouchToolbarWithoutGeometry(); return; }
        }
        if (!CanSelect || layout.IsDisposed || !IsFocused || !_touchSelection || SelectionBuffer.Text != layout.Request.Text) return;
        _touchStartHandle = _touchEndHandle = null;
        if (IsSelectionHandlesEnabled && SelectionBuffer.Selection.Length > 0 && context is IMultilineTextGeometryContext ranges)
            try
            {
                Rect? Handle(Rect caret) => DrawingTextSelectionGeometry.HandleBounds(caret, new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), SelectionHandleSize);
                _touchStartCaret = ranges.GetCaretBounds(layout, StartPosition);
                _touchEndCaret = ranges.GetCaretBounds(layout, EndPosition);
                _touchStartHandle = Handle(_touchStartCaret); _touchEndHandle = Handle(_touchEndCaret);
                _touchHandleGeometryCurrent = true;
                _touchHandleGeometryVersion = _selectionVersion; _touchHandleViewport = new Size(LayoutRect.Width, LayoutRect.Height);
            }
            catch (NotSupportedException) { }
        UpdateTouchMagnifier(context, layout);
    }
    private void DrawTouchHandles(IDrawingContext context)
    {
        if (!AreSelectionHandlesVisible || SelectionHandleBrush is not { } brush) return;
        using var state = context.Save();
        context.ClipRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
        var presenter = SelectionHandlePresenter; var version = _selectionVersion;
        bool Valid() => AreSelectionHandlesVisible && version == _selectionVersion && ReferenceEquals(presenter, SelectionHandlePresenter) && ReferenceEquals(brush, SelectionHandleBrush);
        Point Anchor(Rect caret) => new(caret.X, caret.Y + caret.Height / 2);
        DrawingTextSelectionHandlePainting.Draw(context, presenter, _touchStartHandle!.Value, Anchor(_touchStartCaret), brush, true, Valid);
        if (Valid()) DrawingTextSelectionHandlePainting.Draw(context, presenter, _touchEndHandle!.Value, Anchor(_touchEndCaret), brush, false, Valid);
    }
    private void ShowTouchToolbarWithoutGeometry()
    {
        _touchStartHandle = _touchEndHandle = null; _showTouchToolbar = false;
        // Truncated/legacy layouts can still offer Select All and copy the full text.
        ShowTouchToolbar();
    }
    private void ShowTouchToolbar()
    {
        if (!_touchSelection || !CanSelect || !IsFocused || !TryGetTextEditMenu(Point.Zero, out var menu) || menu is null) return;
        if (_touchToolbar is null)
        {
            _touchToolbar = new DrawingTextSelectionToolbar();
            _touchToolbar.Closed += TouchToolbarClosed;
            LogicalOnlyChildren.Add(_touchToolbar);
        }
        UpdateTouchToolbarBounds();
        _touchToolbar.Show(this, menu, () =>
        {
            if (!CanSelect || !IsFocused) return;
            _touchSelection = true; _showTouchToolbar = true; InvalidateVisual();
        });
    }
    private void UpdateTouchToolbarBounds()
    {
        if (_touchToolbar is null) return;
        var bounds = _selectionBounds.Select(rect => new Rect(rect.X, rect.Y, rect.Width,
            rect.Height + (IsSelectionHandlesEnabled && SelectionHandleBrush is not null ? SelectionHandleSize : 0))).ToArray();
        _touchToolbar?.UpdateSelectionBounds(bounds, new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
    }
    private void PrepareTouchToolbarPlacement()
    {
        UpdateTouchToolbarBounds();
        if (_showTouchToolbar) { _showTouchToolbar = false; ShowTouchToolbar(); }
    }
    private void TouchToolbarClosed(object? sender, EventArgs args)
    { if (!_hidingTouchToolbar) { _touchSelection = false; _showTouchToolbar = false; InvalidateVisual(); } }
    private void HideTouchToolbar()
    {
        _showTouchToolbar = false;
        _hidingTouchToolbar = true;
        try { _touchToolbar?.CloseImmediately(); }
        finally { _hidingTouchToolbar = false; }
    }
    private void EndTouchSelection()
    {
        EndMagnifierContact();
        _touchSelection = false; _touchWordPoint = null; _touchStartHandle = _touchEndHandle = null;
        HideTouchToolbar();
    }
    private void DisposeTouchSelection()
    {
        DisposeTouchMagnifier();
        EndTouchSelection();
        var toolbar = _touchToolbar; _touchToolbar = null;
        if (toolbar is not null) { toolbar.Closed -= TouchToolbarClosed; LogicalOnlyChildren.Remove(toolbar); toolbar.Dispose(); }
    }
    private static int TouchTextOffset(IMultilineTextGeometryContext geometry, TextLayout layout, Point point, TextCaretPosition hit)
        => DrawingTextSelectionGeometry.TouchTextOffset(geometry, layout, point, hit);
    private static TextSelection WordAt(string text, int position)
        => DrawingTextSelectionGeometry.WordAt(text, position);
}
