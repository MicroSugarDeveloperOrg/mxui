using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>A small independent editor for protocol demonstrations, not a replacement
/// for the rich TextBox. Reuses read-only text shaping, never wraps a DrawingTextBox.
/// Selection/menu/IME use the same generic host services as the built-in editor.</summary>
public partial class RenderSampleTextEditor : DrawingTextBlock, IDrawingTextEditorPart, ITextCaretSource, ITextEditMenuSource
{
    protected override bool SupportsTextSelection => false;
    public static readonly BindableProperty<RenderSampleTextEditor, bool> IsReadOnlyProperty =
        BindableProperty<RenderSampleTextEditor, bool>.Create(nameof(IsReadOnly), false,
            propertyChanged: static (editor, _, value) => { if (value) editor.CancelComposition(); });
    public static readonly BindableProperty<RenderSampleTextEditor, bool> AcceptsReturnProperty =
        BindableProperty<RenderSampleTextEditor, bool>.Create(nameof(AcceptsReturn), false);
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public bool AcceptsReturn { get => GetValue(AcceptsReturnProperty); set => SetValue(AcceptsReturnProperty, value); }
    public new string Text { get => base.Text ?? ""; set => base.Text = value ?? throw new ArgumentNullException(nameof(value)); }
    public event EventHandler? TextChanged;
    private readonly TextEditBuffer _buffer = new();
    private readonly DrawingTextEditorKeyReservations _keys = new();
    private string _preview = "";
    private TextSelection _source;
    private int _previewAnchor, _previewCaret;
    private bool _publishing;
    private long _version;
    private Point? _pendingPointer;
    private Rect? _caret;
    public Rect? CaretBounds => IsFocused ? _caret : null;
    public override TextSelection Selection
    {
        get => _buffer.Selection;
        set { CancelComposition(); _buffer.Select(value.Start, value.End); ChangedGeometry(); }
    }
    protected override string DisplayText => _preview.Length == 0 ? Text :
        Text.Remove(_source.Start, _source.Length).Insert(_source.Start, _preview);
    public TextEditingState? EditingState => !IsFocused || !IsInputEnabled || IsDisposed ? null :
        _preview.Length == 0 ? new(Text, Selection, _buffer.Caret, editorToken: this, acceptsReturn: AcceptsReturn) :
        new(DisplayText, new(Math.Min(_previewAnchor, _previewCaret), Math.Abs(_previewAnchor - _previewCaret)),
            _previewCaret, new(_source.Start, _preview.Length), this, AcceptsReturn);

    public RenderSampleTextEditor()
    {
        Focusable = true; ClipToBounds = true; Cursor = CursorShape.IBeam; MinHeight = 30;
        PointerPressed += (_, args) =>
        {
            if (!IsInputEnabled || args.Button is not (MouseButton.Left or MouseButton.None)) return;
            Focus(); CancelComposition();
            if (args.X is double x && args.Y is double y) _pendingPointer = new(x, y);
            ChangedGeometry();
        };
        LostFocus += (_, _) => { CancelComposition(); _pendingPointer = null; _caret = null; };
    }
    public virtual IDisposable RegisterKeyReservation(Func<KeyEventArgs, bool> reservation)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(RenderSampleTextEditor));
        return _keys.Register(reservation);
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        _geometry = null; _caret = null;
        if (property != TextProperty) return;
        if (!_publishing) { _buffer.Text = Text; _buffer.MoveEnd(); CancelComposition(); }
        _version++; _geometry = null; TextChanged?.Invoke(this, EventArgs.Empty);
    }
    protected override void OnBindablePropertyContributorsChanged(BindableProperty property)
    {
        _geometry = null; _caret = null;
        base.OnBindablePropertyContributorsChanged(property);
    }
    private string Normalize(string text) => AcceptsReturn ? text.Replace("\r\n", "\n").Replace('\r', '\n') : text.Replace("\r", "").Replace("\n", "");
    private void ChangedGeometry() { _version++; _caret = null; _geometry = null; InvalidateVisual(); }
    private void CancelComposition()
    {
        if (_preview.Length == 0) return;
        _preview = ""; InvalidateMeasure(); ChangedGeometry();
    }
    private void Publish()
    {
        _publishing = true;
        try { Text = _buffer.Text; } finally { _publishing = false; }
        ChangedGeometry();
    }
    public override void OnKeyDown(KeyEventArgs args)
    {
        if (!IsFocused || !IsInputEnabled || IsDisposed || args.Handled || args.IsComposing || _preview.Length != 0) return;
        if (_keys.IsReserved(args)) return;
        var extend = (args.Modifiers & ModifierKeys.Shift) != 0;
        if ((args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0 && args.Key == Key.A)
        { Selection = new(0, Text.Length); args.Handled = true; return; }
        if ((args.Modifiers & ~(ModifierKeys.Shift)) != 0) return;
        switch (args.Key)
        {
            case Key.Left: _buffer.MoveLeft(extend); break;
            case Key.Right: _buffer.MoveRight(extend); break;
            case Key.Home: _buffer.MoveHome(extend); break;
            case Key.End: _buffer.MoveEnd(extend); break;
            case Key.Back when !IsReadOnly: _buffer.DeleteBackward(); Publish(); break;
            case Key.Delete when !IsReadOnly: _buffer.DeleteForward(); Publish(); break;
            case Key.Return when !IsReadOnly && AcceptsReturn: _buffer.ReplaceSelection("\n"); Publish(); break;
            default: base.OnKeyDown(args); return;
        }
        ChangedGeometry(); args.Handled = true;
    }
    public void OnTextInput(TextInputEventArgs args)
    {
        if (!IsFocused || !IsInputEnabled || IsReadOnly || IsDisposed || args.Handled) return;
        if (_preview.Length != 0 && args.Action == TextInputAction.DeleteSurrounding)
        { DeleteAroundComposition(args); args.Handled = true; return; }
        if (_preview.Length != 0)
        {
            if (args.Action == TextInputAction.Insert || args.Action == TextInputAction.DeleteSelection)
                _buffer.Select(_source.Start, _source.End);
            else
            {
                // Physical deletion of visible preview commits the edited document, like TextBox.
                _buffer.Text = DisplayText; _buffer.Select(_previewAnchor, _previewCaret);
            }
            _preview = "";
        }
        switch (args.Action)
        {
            case TextInputAction.Insert: _buffer.ReplaceSelection(Normalize(args.Text)); break;
            case TextInputAction.DeleteBackward: _buffer.DeleteBackward(); break;
            case TextInputAction.DeleteForward: _buffer.DeleteForward(); break;
            case TextInputAction.DeleteSelection: _buffer.ReplaceSelection(""); break;
            case TextInputAction.DeleteSurrounding: _buffer.DeleteSurrounding(args.BeforeLength, args.AfterLength, args.LengthsAreCodePoints); break;
        }
        Publish(); args.Handled = true;
    }
    private void DeleteAroundComposition(TextInputEventArgs args)
    {
        var visual = new TextEditBuffer { Text = DisplayText };
        visual.Select(_previewAnchor, _previewCaret);
        if (!visual.DeleteSurrounding(args.BeforeLength, args.AfterLength, args.LengthsAreCodePoints,
            out var before, out var after)) return;
        var start = _source.Start; var end = start + _preview.Length;
        int Shift(int position) => position - DeletedBefore(position, before) - DeletedBefore(position, after);
        var newStart = Shift(start); var newEnd = Shift(end);
        if (newStart == newEnd)
        {
            _preview = ""; _buffer.Text = visual.Text;
            _buffer.Select(visual.Caret == visual.Selection.Start ? visual.Selection.End : visual.Selection.Start, visual.Caret);
            Publish(); return;
        }
        var deletions = new List<TextSelection>();
        foreach (var deletion in new[] { before, after })
        {
            var leftEnd = Math.Min(deletion.End, start);
            if (leftEnd > deletion.Start) deletions.Add(new(deletion.Start, leftEnd - deletion.Start));
            var rightStart = Math.Max(deletion.Start, end);
            if (deletion.End > rightStart) deletions.Add(new(rightStart + _source.Length - _preview.Length, deletion.End - rightStart));
        }
        var text = Text;
        var sourceStart = _source.Start - deletions.Sum(deletion => DeletedBefore(_source.Start, deletion));
        var selection = Selection;
        var anchor = _buffer.Caret == selection.Start ? selection.End : selection.Start;
        var caret = _buffer.Caret;
        foreach (var deletion in deletions.OrderByDescending(deletion => deletion.Start)) text = text.Remove(deletion.Start, deletion.Length);
        _buffer.Text = text;
        _buffer.Select(anchor - deletions.Sum(deletion => DeletedBefore(anchor, deletion)), caret - deletions.Sum(deletion => DeletedBefore(caret, deletion)));
        _source = new(sourceStart, _source.Length);
        _preview = visual.Text.Substring(newStart, newEnd - newStart);
        _previewCaret = visual.Caret;
        _previewAnchor = visual.Caret == visual.Selection.Start ? visual.Selection.End : visual.Selection.Start;
        Publish(); InvalidateMeasure();
    }
    private static int DeletedBefore(int position, TextSelection deletion) =>
        position <= deletion.Start ? 0 : Math.Min(position - deletion.Start, deletion.Length);
    public void OnTextComposition(TextCompositionEventArgs args)
    {
        if (!IsFocused || !IsInputEnabled || IsReadOnly || IsDisposed) return;
        var preview = Normalize(args.Text);
        if (preview.Length == 0) { CancelComposition(); return; }
        if (_preview.Length == 0) _source = Selection;
        _preview = preview;
        var visual = new TextEditBuffer { Text = DisplayText };
        var offset = (int)Math.Max(0, Math.Min(visual.Text.Length, (long)_source.Start + (args.CaretOffset ?? preview.Length)));
        visual.Select(offset, offset); _previewAnchor = _previewCaret = visual.Caret;
        InvalidateMeasure(); ChangedGeometry();
    }
    public override void SelectText(int start, int end)
    {
        if (!IsFocused || !IsInputEnabled || IsDisposed || start < 0 || end < 0 || start > DisplayText.Length || end > DisplayText.Length) return;
        if (_preview.Length == 0) _buffer.Select(start, end);
        else
        {
            var visual = new TextEditBuffer { Text = DisplayText }; visual.Select(start, end);
            _previewCaret = visual.Caret; _previewAnchor = visual.Caret == visual.Selection.Start ? visual.Selection.End : visual.Selection.Start;
        }
        ChangedGeometry();
    }
    public bool SetCompositionRegion(int start, int end)
    {
        if (!IsFocused || !IsInputEnabled || IsReadOnly || IsDisposed || _preview.Length != 0) return false;
        var visual = new TextEditBuffer { Text = Text };
        visual.Select(Math.Max(0, Math.Min(Text.Length, start)), Math.Max(0, Math.Min(Text.Length, end)));
        _source = visual.Selection;
        if (_source.Length == 0) return true;
        _preview = Text.Substring(_source.Start, _source.Length);
        _previewCaret = _buffer.Caret; _previewAnchor = _buffer.Caret == Selection.Start ? Selection.End : Selection.Start;
        ChangedGeometry(); return true;
    }
    public override bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
    {
        menu = null;
        if (!IsFocused || !IsInputEnabled || IsDisposed || _preview.Length != 0) return false;
        var version = _version;
        menu = new([TextEditMenuAction.SelectAll], action =>
        {
            if (_version != version || !IsFocused || !IsInputEnabled || IsDisposed || action != TextEditMenuAction.SelectAll) return Task.FromResult(false);
            Selection = new(0, Text.Length); return Task.FromResult(true);
        });
        return true;
    }
    public override bool OwnsTextEditMenu => true;
    protected override void DrawTextDecoration(IDrawingContext context, TextLayout layout, Brush foreground)
    {
        CaptureGeometry(context, layout);
        if (!IsFocused || !IsInputEnabled || IsDisposed || context is not ITextHitTestContext geometry) return;
        if (_pendingPointer is { } point)
        {
            _pendingPointer = null;
            var position = geometry.HitTestTextPosition(layout, point);
            _buffer.Select(position, position); ChangedGeometry();
        }
        var state = EditingState!;
        var bounds = geometry.GetCaretBounds(layout, state.Caret);
        if (_caret != bounds) { _caret = bounds; InvalidateVisual(); }
        var color = foreground is SolidColorBrush solid ? solid.Color : Colors.Black;
        context.FillRectangle(new(bounds.X, bounds.Y, 1, bounds.Height), color);
        if (context is ITextRangeGeometryContext ranges)
        {
            var selection = state.Composition ?? state.Selection;
            if (selection.Length > 0)
                foreach (var rect in ranges.GetTextRangeBounds(layout, selection.Start, selection.Length))
                    context.FillRectangle(new(rect.X, rect.Bottom - 1, rect.Width, 1), color);
        }
    }
    protected override void OnReleaseDrawingResources() { _caret = null; _geometry = null; base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { _keys.Dispose(); TextChanged = null; base.OnDispose(); }
}
