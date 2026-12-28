using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : IDrawingTextSelectionHandleStyle, IDrawingDragCaptureElement
{
    public static readonly BindableProperty<DrawingTextBox, bool> IsSelectionHandlesEnabledProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsSelectionHandlesEnabled), true, options: BindablePropertyOptions.AffectsRender);
    public bool IsSelectionHandlesEnabled { get => GetValue(IsSelectionHandlesEnabledProperty); set => SetValue(IsSelectionHandlesEnabledProperty, value); }
    public static readonly BindableProperty<DrawingTextBox, Brush?> SelectionHandleBrushProperty =
        BindableProperty<DrawingTextBox, Brush?>.Create(nameof(SelectionHandleBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, double> SelectionHandleSizeProperty =
        BindableProperty<DrawingTextBox, double>.Create(nameof(SelectionHandleSize), 10d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, Thickness> SelectionHandleHitTestPaddingProperty =
        BindableProperty<DrawingTextBox, Thickness>.Create(nameof(SelectionHandleHitTestPadding), new Thickness(14),
            validateValue: static (_, value) => DrawingTextSelectionGeometry.ValidHitPadding(value), options: BindablePropertyOptions.AffectsRender);
    public Brush? SelectionHandleBrush { get => GetValue(SelectionHandleBrushProperty); set => SetValue(SelectionHandleBrushProperty, value); }
    public double SelectionHandleSize { get => GetValue(SelectionHandleSizeProperty); set => SetValue(SelectionHandleSizeProperty, value); }
    public Thickness SelectionHandleHitTestPadding { get => GetValue(SelectionHandleHitTestPaddingProperty); set => SetValue(SelectionHandleHitTestPaddingProperty, value); }
    private bool _touchSelection;
    private bool _selectionHandleGeometryCurrent;
    private long _selectionHandleGeometryVersion;
    private Rect _selectionHandleViewport;
    private Point _selectionHandleScroll;
    private FontDescriptor? _selectionHandleFont;
    private Rect SelectionHandleViewport => new(ContentInset.Left, ContentInset.Top, ContentWidth, ContentHeight);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if ((property.Options & (BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange)) != 0 ||
            property == SelectionHandleSizeProperty || property == SelectionHandleHitTestPaddingProperty) _selectionHandleGeometryCurrent = false;
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
    }
    private Rect? _startHandle, _endHandle;
    private Point _startHandleCaret, _endHandleCaret, _handleCaret;
    private TextCaretPosition _handleAnchorPosition;
    private TextCaretPosition HandlePosition(int index) => index == _edit.Caret ? CaretPosition :
        _selectionAnchorPosition is { } anchor && anchor.TextPosition == index ? anchor :
        new TextCaretPosition(index, index == Selection.End ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream);
    public bool AreSelectionHandlesVisible => !IsDisposed && IsVisible && IsInputEnabled && IsSelectionHandlesEnabled && SelectionHandleBrush is not null &&
        _selectionHandleGeometryCurrent && _selectionHandleGeometryVersion == _editingVersion && _selectionHandleViewport.Equals(SelectionHandleViewport) &&
        _selectionHandleScroll.Equals(new Point(_scroll, _scrollY)) && Equals(_selectionHandleFont, TextStyle) &&
        IsFocused && _touchSelection && !IsPassword && _composition.Length == 0 && Selection.Length > 0 && _startHandle is not null && _endHandle is not null;
    public bool IsPointerDragging => _pointerSelectionId is not null;
    private int? SelectionHandleAnchor(PointerEventArgs e, Point point)
    {
        if (!AreSelectionHandlesVisible || e.Device != PointerDeviceType.Touch) return null;
        bool Hit(Rect? handle) => DrawingTextSelectionGeometry.HitHandle(handle, SelectionHandleHitTestPadding, new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), point);
        var start = Hit(_startHandle); var end = Hit(_endHandle);
        if (start && end)
        {
            double Distance(Rect rect) => Math.Pow(point.X - rect.X - rect.Width / 2, 2) + Math.Pow(point.Y - rect.Y - rect.Height / 2, 2);
            start = Distance(_startHandle!.Value) <= Distance(_endHandle!.Value);
        }
        if (start) { _handleCaret = _startHandleCaret; _handleAnchorPosition = HandlePosition(Selection.End); return Selection.End; }
        if (end) { _handleCaret = _endHandleCaret; _handleAnchorPosition = HandlePosition(Selection.Start); return Selection.Start; }
        return null;
    }
    private void DrawSelectionHandles(IDrawingContext context, ITextLayoutContext text, TextLayout? layout, string visual, double x, double y, double lineHeight)
    {
        _startHandle = _endHandle = null;
        _selectionHandleGeometryCurrent = false;
        if (!IsSelectionHandlesEnabled || !IsFocused || !_touchSelection || IsPassword || _composition.Length != 0 || Selection.Length == 0 || SelectionHandleBrush is not { } brush) return;
        var viewport = SelectionHandleViewport;
        Rect? Handle(int index, out Point contact)
        {
            var position = HandlePosition(index);
            var caret = CaretRect(text, layout, visual, index, position.Affinity, lineHeight);
            contact = new Point(x + caret.X, y + caret.Y + caret.Height / 2);
            return DrawingTextSelectionGeometry.HandleBounds(caret.Offset(x, y), viewport, SelectionHandleSize);
        }
        _startHandle = Handle(Selection.Start, out _startHandleCaret); _endHandle = Handle(Selection.End, out _endHandleCaret);
        _selectionHandleGeometryCurrent = true;
        _selectionHandleGeometryVersion = _editingVersion; _selectionHandleViewport = viewport;
        _selectionHandleScroll = new Point(_scroll, _scrollY); _selectionHandleFont = TextStyle;
        var presenter = SelectionHandlePresenter;
        var version = _editingVersion;
        bool Valid() => AreSelectionHandlesVisible && version == _editingVersion && ReferenceEquals(presenter, SelectionHandlePresenter) && ReferenceEquals(brush, SelectionHandleBrush);
        if (_startHandle is { } start) DrawingTextSelectionHandlePainting.Draw(context, presenter, start, _startHandleCaret, brush, true, Valid);
        if (_endHandle is { } end && Valid()) DrawingTextSelectionHandlePainting.Draw(context, presenter, end, _endHandleCaret, brush, false, Valid);
    }
}
