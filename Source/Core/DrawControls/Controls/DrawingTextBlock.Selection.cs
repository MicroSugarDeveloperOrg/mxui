using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBlock : IDrawingSelectableTextBlock, ITextEditMenuSource, ITextEditMenuBoundary,
    IDrawingSemanticTextElement, IDrawingSemanticVisibility, IDrawingDataTransferSource, IDrawingDataExportPolicy
{
    static DrawingTextBlock() => EditingBindings.Register<DrawingTextBlock>(false,
        static (block, key, operation) => block.SelectionKeyDown(operation, key), static block => block.CanSelect && block.IsFocused,
        static (block, op) => block.CanSelect && (op.Key == Key.A ||
            op.Key == Key.C && block.Selection.Length != 0 && block.SelectionClipboard?.IsTextSupported == true));
    public bool IsDataExportAllowed => CanSelect;
    public static readonly BindableProperty<DrawingTextBlock, bool> IsSelectableProperty =
        BindableProperty<DrawingTextBlock, bool>.Create(nameof(IsSelectable), false,
            propertyChanged: static (block, _, _) => block.SelectionModeChanged(),
            options: BindablePropertyOptions.AffectsRender | BindablePropertyOptions.AffectsInputPolicy);
    public static readonly BindableProperty<DrawingTextBlock, Brush?> SelectionBrushProperty =
        BindableProperty<DrawingTextBlock, Brush?>.Create(nameof(SelectionBrush), null,
            options: BindablePropertyOptions.AffectsRender);
    public bool IsSelectable { get => GetValue(IsSelectableProperty); set => SetValue(IsSelectableProperty, value); }
    public Brush? SelectionBrush { get => GetValue(SelectionBrushProperty); set => SetValue(SelectionBrushProperty, value); }
    private readonly object _selectionDefaults = new();
    // Only the buffer's text/selection/navigation operations are used. Edits are never exposed.
    private TextEditBuffer? _selectionBuffer;
    private TextEditBuffer SelectionBuffer => _selectionBuffer ??= new();
    private long _selectionVersion;
    private int? _selectionPointer;
    private Point? _selectionAnchorPoint, _selectionPoint;
    private TextCaretPosition _selectionCaret, _selectionAnchor;
    private readonly Queue<(Key Key, bool Extend)> _selectionKeys = new();
    private TextLayout? _selectionLayout;
    private TextVisualNavigation? _selectionNavigation;
    private double? _selectionColumn;
    private IReadOnlyList<Rect> _selectionBounds = Array.Empty<Rect>();
    private long _selectionBoundsVersion = -1;
    public event EventHandler? SelectionChanged;

    public virtual TextSelection Selection
    {
        get { SynchronizeSelectionText(); return SelectionBuffer.Selection; }
        set => SelectText(value.Start, value.End);
    }
    public string SelectedText
    {
        get { var selection = Selection; return SelectionBuffer.Text.Substring(selection.Start, selection.Length); }
    }
    public void SelectAll() => SelectText(0, DisplayText.Length);
    public virtual void SelectText(int anchor, int caret)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingTextBlock));
        SynchronizeSelectionText(); CancelSelectionPointer(); _selectionKeys.Clear();
        _selectionColumn = null; _selectionAnchor = new TextCaretPosition(anchor);
        SetSelection(anchor, new TextCaretPosition(caret));
    }
    private bool _selectionEventsAttached;
    private void ConnectSelectionInput()
    {
        if (_selectionEventsAttached) return;
        _selectionEventsAttached = true;
        ConnectTouchRouting();
        PointerPressed += SelectionPressed; PointerMoved += SelectionMoved;
        PointerReleased += SelectionReleased; PointerCancelled += SelectionCancelled;
        LostFocus += SelectionLostFocus;
        Unloaded += SelectionUnloaded;

    }
    private void DisconnectSelectionInput()
    {
        if (!_selectionEventsAttached) return;
        _selectionEventsAttached = false;
        DisconnectTouchRouting();
        PointerPressed -= SelectionPressed; PointerMoved -= SelectionMoved;
        PointerReleased -= SelectionReleased; PointerCancelled -= SelectionCancelled;
        LostFocus -= SelectionLostFocus;
        Unloaded -= SelectionUnloaded;
    }
    private void SelectionCancelled(object? sender, PointerEventArgs args) => CancelSelectionPointer();
    private void SelectionLostFocus(object? sender, EventArgs args)
    { EndTouchSelection(); CancelSelectionPointer(); _selectionKeys.Clear(); InvalidateVisual(); }
    private void SelectionUnloaded(object? sender, EventArgs args)
    { EndTouchSelection(); CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry(); }
    /// <summary>Independent editors derived from this painter can keep their own selection protocol.</summary>
    protected virtual bool SupportsTextSelection => true;
    private bool CanSelect => SupportsTextSelection && IsSelectable && IsInputEnabled && IsVisible && !IsDisposed;
    /// <summary>Applies the selection mode for the current IsSelectable (a subclass whose default is true via metadata).</summary>
    private protected void ApplySelectionMode() => SelectionModeChanged();
    private void SelectionModeChanged()
    {
        if (IsSelectable)
        {
            ConnectSelectionInput();
            // Defaults are removable contributors: user/style overrides retain their priority.
            SetValueFromProvider(FocusableProperty, true, BindableValuePriority.Theme, _selectionDefaults);
            SetValueFromProvider(CursorProperty, CursorShape.IBeam, BindableValuePriority.Theme, _selectionDefaults);
        }
        else
        {
            EndTouchSelection();
            DisconnectSelectionInput();
            ClearValueFromProvider(FocusableProperty, _selectionDefaults);
            ClearValueFromProvider(CursorProperty, _selectionDefaults);
            CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry();
            if (_selectionBuffer is not null) { SynchronizeSelectionText(); SetSelection(0, new TextCaretPosition(0)); }
        }
    }
    private void SynchronizeSelectionText()
    {
        var value = DisplayText;
        if (SelectionBuffer.Text == value) return;
        EndTouchSelection();
        SelectionBuffer.Text = value; _selectionVersion++;
        _selectionCaret = new TextCaretPosition(SelectionBuffer.Caret);
        _selectionAnchor = new TextCaretPosition(SelectionBuffer.Caret == SelectionBuffer.Selection.Start
            ? SelectionBuffer.Selection.End : SelectionBuffer.Selection.Start);
        CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry();
    }
    private void SetSelection(int anchor, TextCaretPosition caret)
    {
        var before = SelectionBuffer.Selection;
        SelectionBuffer.Select(anchor, caret.TextPosition);
        _selectionCaret = new TextCaretPosition(SelectionBuffer.Caret, caret.Affinity);
        var snappedAnchor = SelectionBuffer.Caret == SelectionBuffer.Selection.Start
            ? SelectionBuffer.Selection.End : SelectionBuffer.Selection.Start;
        if (anchor == caret.TextPosition) _selectionAnchor = _selectionCaret;
        else if (_selectionAnchor.TextPosition != snappedAnchor) _selectionAnchor = new TextCaretPosition(snappedAnchor);
        _selectionVersion++; _selectionBounds = Array.Empty<Rect>();
        InvalidateVisual();
        if (before != SelectionBuffer.Selection) RaiseSelectionChanged();
    }
    private void SelectionPressed(object? sender, PointerEventArgs args)
    {
        if (!CanSelect || args.Button is not (MouseButton.Left or MouseButton.None) ||
            args.X is not double x || args.Y is not double y || !Finite(x, y) || !Focus()) return;
        SynchronizeSelectionText(); _selectionColumn = null;
        if (PressTouchHandle(args, new Point(x, y))) return;
        EndTouchSelection();
        // A normal touch remains available to a containing ScrollViewer. Native
        // or scene long-press recognition starts word selection after the hold.
        if (args.Device == PointerDeviceType.Touch) return;
        _selectionPointer = args.PointerId ?? 0;
        var shift = (args.Modifiers & ModifierKeys.Shift) != 0;
        _selectionAnchorPoint = shift ? null : new Point(x, y);
        _selectionPoint = new Point(x, y); _selectionKeys.Clear(); InvalidateVisual();
    }
    private void SelectionMoved(object? sender, PointerEventArgs args)
    {
        if (!CanSelect || _selectionPointer != (args.PointerId ?? 0) ||
            args.X is not double x || args.Y is not double y || !Finite(x, y)) return;
        _selectionPoint = _touchSelection ? new Point(x - _touchDragOffset.X, y - _touchDragOffset.Y) : new Point(x, y); InvalidateVisual();
        TrackMagnifierContact(new Point(x, y));
        TrackSelectionAutoScroll(new Point(x, y));
        if (_touchSelection) args.Handled = true;
    }
    private void SelectionReleased(object? sender, PointerEventArgs args)
    {
        if (args.IsSecondaryMouseButton || _selectionPointer != (args.PointerId ?? 0)) return;
        StopSelectionAutoScroll();
        EndMagnifierContact();
        _selectionPointer = null;
        if (CanSelect && args.X is double x && args.Y is double y && Finite(x, y))
            _selectionPoint = _touchSelection ? new Point(x - _touchDragOffset.X, y - _touchDragOffset.Y) : new Point(x, y);
        if (_touchSelection) { _showTouchToolbar = true; args.Handled = true; }
        InvalidateVisual();
    }
    private static bool Finite(double x, double y) => DrawingRangeBase.Finite(x) && DrawingRangeBase.Finite(y);
    private void CancelSelectionPointer() { EndMagnifierContact(); StopSelectionAutoScroll(); _selectionPointer = null; _selectionPoint = _selectionAnchorPoint = null; }
    private void SelectionKeyDown(EditingBindings.Operation operation, KeyEventArgs args)
    {
        if (!CanSelect || !IsFocused || args.Handled || args.IsComposing) return;
        EndTouchSelection();
        CancelSelectionPointer();
        SynchronizeSelectionText();
        var shortcut = operation.Shortcut;
        if (shortcut)
        {
            if (operation.Key == Key.A) { SelectAll(); args.Handled = true; return; }
            if (operation.Key == Key.C) { _ = CopyAsync(); args.Handled = true; return; }
            if (operation.Key is Key.X or Key.V) { args.Handled = true; return; }
        }
        var extend = operation.Extend;
        if (operation.Word)
        {
            int caret = _selectionCaret.TextPosition;
            int target = operation.Key == Key.Left ? TextNavigation.PreviousWord(DisplayText, caret)
                : TextNavigation.NextWord(DisplayText, caret, KeyboardConventions.Current);
            SetSelection(extend ? _selectionAnchor.TextPosition : target, new TextCaretPosition(target));
        }
        else if (shortcut && operation.Key is Key.Home or Key.End)
        {
            SetSelection(extend ? _selectionAnchor.TextPosition : operation.Key == Key.Home ? 0 : DisplayText.Length,
                new TextCaretPosition(operation.Key == Key.Home ? 0 : DisplayText.Length));
        }
        else if (operation.Key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)
        { _selectionKeys.Enqueue((operation.Key, extend)); InvalidateVisual(); }
        else return;
        args.Handled = true;
    }
    private void PrepareSelection(ITextLayoutContext context, TextLayout layout)
    {
        if (!CanSelect) { CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry(); return; }
        SynchronizeSelectionText();
        if (!ReferenceEquals(layout, _selectionLayout))
        { _selectionLayout = layout; _selectionNavigation = null; _selectionBoundsVersion = -1; }
        RefreshSelectionScrollPointer();
        if (_selectionPoint is { } pointer && context is ITextHitTestContext hit)
        {
            _selectionPoint = null;
            try
            {
                TextCaretPosition Hit(Point point) => context is IMultilineTextGeometryContext multiline
                    ? multiline.HitTestText(layout, point).Position : new(hit.HitTestTextPosition(layout, point));
                if (_selectionAnchorPoint is { } point) { _selectionAnchor = Hit(point); _selectionAnchorPoint = null; }
                SetSelection(_selectionAnchor.TextPosition, Hit(pointer));
                if (!CanSelect || layout.IsDisposed || SelectionBuffer.Text != layout.Request.Text) return;
            }
            catch (NotSupportedException) { CancelSelectionPointer(); }
        }
        while (_selectionKeys.Count != 0)
        {
            var (key, extend) = _selectionKeys.Dequeue();
            var before = SelectionBuffer.Selection;
            if (context is IMultilineTextGeometryContext geometry && layout.Metrics.LineCount > 0)
            {
                try
                {
                    _selectionNavigation ??= new TextVisualNavigation(geometry, layout);
                    TextCaretPosition caret;
                    if (key is Key.Left or Key.Right)
                    {
                        _selectionColumn = null;
                        caret = !extend && before.Length != 0
                            ? _selectionNavigation.Collapse(_selectionAnchor, _selectionCaret, key == Key.Right)
                            : _selectionNavigation.Move(_selectionCaret, key == Key.Right);
                    }
                    else if (key is Key.Home or Key.End)
                    { _selectionColumn = null; caret = _selectionNavigation.LineBoundary(_selectionCaret, key == Key.Home); }
                    else
                    {
                        var bounds = geometry.GetCaretBounds(layout, _selectionCaret);
                        _selectionColumn ??= bounds.X;
                        var line = Enumerable.Range(0, layout.Metrics.LineCount)
                            .OrderBy(index => Math.Abs(layout.Metrics.Lines[index].Top - bounds.Y)).First();
                        var target = Math.Max(0, Math.Min(layout.Metrics.LineCount - 1, line + (key == Key.Up ? -1 : 1)));
                        var targetLine = layout.Metrics.Lines[target];
                        caret = geometry.HitTestText(layout, new Point(_selectionColumn.Value, targetLine.Top + targetLine.Height / 2)).Position;
                    }
                    SetSelection(extend ? _selectionAnchor.TextPosition : caret.TextPosition, caret);
                    if (!CanSelect || layout.IsDisposed || SelectionBuffer.Text != layout.Request.Text) return;
                    continue;
                }
                catch (NotSupportedException) { _selectionNavigation = null; }
            }
            // A legacy or truncated layout can reject visual caret queries.
            // Keep grapheme-safe logical navigation; never estimate glyph widths.
            if (key == Key.Left) SelectionBuffer.MoveLeft(extend);
            else if (key == Key.Right) SelectionBuffer.MoveRight(extend);
            else if (key == Key.Home) SelectionBuffer.MoveHome(extend);
            else if (key == Key.End) SelectionBuffer.MoveEnd(extend);
            _selectionCaret = new TextCaretPosition(SelectionBuffer.Caret);
            _selectionAnchor = new TextCaretPosition(SelectionBuffer.Caret == SelectionBuffer.Selection.Start
                ? SelectionBuffer.Selection.End : SelectionBuffer.Selection.Start);
            _selectionVersion++;
            if (before != SelectionBuffer.Selection) RaiseSelectionChanged();
            if (!CanSelect || layout.IsDisposed || SelectionBuffer.Text != layout.Request.Text) return;
        }
        PrepareTouchSelection(context, layout);
        if (!CanSelect || layout.IsDisposed || SelectionBuffer.Text != layout.Request.Text) return;
        if (_selectionBoundsVersion == _selectionVersion && ShowSelection)
        {
            PrepareTouchToolbarPlacement();
            return;
        }
        _selectionBounds = Array.Empty<Rect>();
        _selectionBoundsVersion = ShowSelection ? _selectionVersion : -1;
        if (ShowSelection && SelectionBuffer.Selection is { Length: > 0 } selection && context is ITextRangeGeometryContext ranges)
            try { _selectionBounds = ranges.GetTextRangeBounds(layout, selection.Start, selection.Length).ToArray(); }
            catch (NotSupportedException) { }
        PrepareTouchToolbarPlacement();
    }
    private void DrawSelection(IDrawingContext context, IReadOnlyList<Rect> selection)
    {
        if (!ShowSelection || selection.Count == 0 || SelectionBrush is not { } brush) return;
        using var state = context.Save();
        context.ClipRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
        if (selection.Count == 1) { DrawingBrushPainter.FillRectangle(context, selection[0], brush); return; }
        // One coverage calculation for abutting fragments, including fractional glyph advances.
        // A nonzero path preserves visual gaps in bidi and discontiguous selections.
        var path = new DrawingPathBuilder();
        var left = double.PositiveInfinity; var top = double.PositiveInfinity;
        var right = double.NegativeInfinity; var bottom = double.NegativeInfinity;
        foreach (var bounds in selection)
        {
            if (bounds.IsEmpty) continue;
            path.AddRectangle(bounds);
            left = Math.Min(left, bounds.X); top = Math.Min(top, bounds.Y);
            right = Math.Max(right, bounds.Right); bottom = Math.Max(bottom, bounds.Bottom);
        }
        if (right > left && bottom > top)
            DrawingBrushPainter.FillPath(context, path.Build(), new Rect(left, top, right - left, bottom - top), brush);
    }
    private void ReleaseSelectionGeometry()
    { _selectionLayout = null; _selectionNavigation = null; _selectionBounds = Array.Empty<Rect>(); _selectionBoundsVersion = -1; _touchStartHandle = _touchEndHandle = null; }
    private IDrawingScene? SelectionScene
    {
        get
        {
            for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
                if (node is IDrawingScene scene) return scene;
            return null;
        }
    }
    private ITextClipboard? SelectionClipboard => SelectionScene?.TextClipboard ??
        (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Clipboard : null);
    public async Task<bool> CopyAsync()
    {
        if (!CanSelect || !IsFocused || Selection.Length == 0 || SelectionClipboard is not { IsTextSupported: true } clipboard) return false;
        if (!AllowCopy()) return false;
        try { return await clipboard.SetDataAsync(CreateTransferData(clipboard)).ConfigureAwait(false); }
        catch { return false; }
    }
    private bool AllowCopy()
    {
        if (!CanSelect || !IsFocused || Selection.Length == 0) return false;
        if (CopyingToClipboard is not { } copying) return true;
        var args = new TextBoxClipboardEventArgs();
        copying(this, args);
        return !args.Handled && CanSelect && IsFocused && Selection.Length > 0;
    }

    internal bool TryPublishRichClipboardSelection(Func<string, string, bool> publish)
    {
        if (!AllowCopy() || RichText is not { } document || document.Text != DisplayText) return false;
        var selection = Selection;
        var fragment = TransferFragment(document, selection);
        return publish(fragment.Text, RichTextTransfer.ToClipboardHtml(fragment));
    }

    public DataTransferPackage CreateTransferData() => CreateTransferData(null);

    private DataTransferPackage CreateTransferData(ITextClipboard? clipboard)
    {
        if (!CanSelect || Selection.Length == 0) return DataTransferPackage.Empty;
        if (RichText is not { } document || document.Text != DisplayText)
            return DataTransferPackage.Empty.WithText(SelectedText);
        var fragment = TransferFragment(document, Selection);
        return clipboard is null ? RichTextTransfer.Export(fragment) : RichTextTransfer.ExportClipboard(fragment, clipboard);
    }

    private static RichTextDocument TransferFragment(RichTextDocument document, TextSelection selection)
    {
        var fragment = document.GetFragment(selection.Start, selection.Length);
        // Interactive children belong to this visual tree. Copy their text
        // positions without retaining or reusing live elements through the clipboard.
        return fragment.Runs.Any(run => run.InlineObject is DrawingInlineUIContainer.Placeholder)
            ? new RichTextDocument(fragment.Runs.Select(run => run.InlineObject is DrawingInlineUIContainer.Placeholder
                ? new RichTextRun(run.Text, run.Style) : run))
            : fragment;
    }
    public virtual bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
    {
        menu = null;
        if (!CanSelect || !Finite(point.X, point.Y) || SelectionScene is not { } scene || !Focus()) return false;
        SynchronizeSelectionText();
        var actions = new List<TextEditMenuAction>();
        if (DisplayText.Length > 0 && Selection.Length != DisplayText.Length) actions.Add(TextEditMenuAction.SelectAll);
        if (Selection.Length > 0 && SelectionClipboard?.IsTextSupported == true) actions.Add(TextEditMenuAction.Copy);
        if (actions.Count == 0) return false;
        var version = _selectionVersion;
        menu = new TextEditMenu(actions.ToArray(), async action =>
        {
            if (!CanSelect || !IsFocused || !ReferenceEquals(SelectionScene, scene)) return false;
            SynchronizeSelectionText();
            if (!CanSelect || !IsFocused || version != _selectionVersion || !ReferenceEquals(SelectionScene, scene)) return false;
            if (action == TextEditMenuAction.SelectAll) { SelectAll(); return true; }
            return action == TextEditMenuAction.Copy && await CopyAsync();
        });
        return true;
    }
    public virtual bool OwnsTextEditMenu => IsSelectable;
    public virtual DrawingSemanticRole SemanticRole => DrawingSemanticRole.TextBox;
    public virtual string? SemanticName => DisplayText;
    public virtual bool IsSemanticVisible => IsSelectable;
    public virtual bool IsSemanticEnabled => CanSelect;
    public virtual bool InvokeSemantic() => false;
    public virtual DrawingSemanticTextState SemanticTextState => new(DisplayText, Selection, SelectionBuffer.Caret, true);
    public virtual bool SetSemanticText(string text) => false;
    public virtual bool SetSemanticSelection(int anchor, int caret)
    {
        if (!CanSelect || anchor < 0 || caret < 0 || anchor > DisplayText.Length || caret > DisplayText.Length) return false;
        SelectText(anchor, caret); return true;
    }
    protected override void OnEffectiveInputStateChanged()
    {
        if (!IsInputEnabled) { EndTouchSelection(); CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry(); }
        base.OnEffectiveInputStateChanged();
    }
    protected override void OnDispose()
    {
        DisposeTouchSelection(); DisposeInlineBindings();
        DisconnectSelectionInput(); CancelSelectionPointer(); _selectionKeys.Clear(); ReleaseSelectionGeometry();
        base.OnDispose();
    }
}

