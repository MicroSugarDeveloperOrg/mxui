using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingTextBox : IDrawingDataTransferTarget, IDrawingDataTransferSource, IDrawingDataExportPolicy
{
    public bool IsDataExportAllowed => !IsDisposed && IsInputEnabled && !IsPassword;
    public bool CanAcceptData(DataTransferPackage data) => !IsReadOnly && !IsPassword && IsInputEnabled && !IsDisposed &&
        (data.Contains(DataTransferPackage.Text) || RichText is not null && RichTextTransfer.Formats.Any(data.Contains));
    public bool DropData(DataTransferPackage data, Point position)
    {
        if (!CanAcceptData(data) || !Focus()) return false;
        if (TryGetSemanticTextGeometry(out var geometry))
            Selection = new TextSelection(geometry.HitTest(position), 0);
        return InsertTransferData(data);
    }
    /// <summary>Immutable copy/drag snapshot; password content is never exported.</summary>
    public DataTransferPackage CreateTransferData() => CreateTransferData(null);

    private DataTransferPackage CreateTransferData(ITextClipboard? clipboard)
    {
        if (IsPassword || Selection.Length == 0) return DataTransferPackage.Empty;
        if (RichText is not { } document)
            return DataTransferPackage.Empty.WithText(Text.Substring(Selection.Start, Selection.Length));
        var fragment = document.GetFragment(Selection.Start, Selection.Length);
        return clipboard is null ? RichTextTransfer.Export(fragment) : RichTextTransfer.ExportClipboard(fragment, clipboard);
    }
    private RichTextDocument? PrepareRichClipboardSelection(bool cut)
    {
        if (IsPassword || !RaiseClipboard(cut ? CuttingToClipboard : CopyingToClipboard) ||
            !IsFocused || !IsInputEnabled || IsDisposed || (cut && IsReadOnly)) return null;
        TextCompositionKeys.CancelExternal(this);
        return _composition.Length == 0 && Selection.Length > 0 ? RichText : null;
    }

    internal bool AuthorizeNativeRichClipboard(bool cut)
    {
        var version = _editingVersion;
        return PrepareRichClipboardSelection(cut) is not null && version == _editingVersion;
    }

    // Browser ClipboardEvent data must be used before its synchronous handler returns.
    internal bool TryPublishRichClipboardSelection(bool cut, Func<string, string, bool> publish)
    {
        if (PrepareRichClipboardSelection(cut) is not { } rich) return false;
        var version = _editingVersion;
        var fragment = rich.GetFragment(Selection.Start, Selection.Length);
        if (!publish(fragment.Text, RichTextTransfer.ToClipboardHtml(fragment))) return false;
        if (cut && _editingVersion == version && IsFocused && IsInputEnabled && !IsDisposed && !IsReadOnly)
            ReplaceSelectionText(string.Empty);
        return true;
    }
    internal bool TryPasteRichClipboard(DataTransferPackage data)
        => RaiseClipboard(PastingFromClipboard) && IsFocused && CanAcceptData(data) && InsertTransferData(data);

    /// <summary>Paste/drop into the current selection as one undoable edit.</summary>
    public bool InsertTransferData(DataTransferPackage data)
    {
        ResolvePendingInput();
        try { return InsertTransferCore(data); }
        catch (ArgumentException) { return false; }
        catch (FormatException) { return false; }
    }
    private bool InsertTransferCore(DataTransferPackage data)
    {
        if (IsDisposed || !IsInputEnabled || IsReadOnly) return false;
        var fragment = !IsPassword && RichText is not null ? RichTextTransfer.Import(data, includePlainText: false) : null;
        var incoming = fragment?.Text ?? data.GetText();
        if (incoming is null || incoming.Length == 0) return false;
        var text = InputText(incoming);
        if (text.Length == 0) return false;
        TextCompositionKeys.CancelExternal(this);
        if (_composition.Length != 0) return false;
        if (RichText is null || fragment is null) { ReplaceSelectionText(text); return true; }
        if (text != incoming) fragment = new RichTextDocument(fragment.Runs.Select(run =>
            run.InlineObject is null ? new RichTextRun(InputText(run.Text), run.Style) : run));
        var before = CaptureEditSnapshot();
        var selection = Selection;
        _edit.ReplaceSelection(text);
        RichTextDocument next;
        try
        {
            var inserted = _edit.Text.Length - (before.Text.Length - selection.Length);
            if (inserted < 0 || inserted > fragment.Text.Length) { _edit.RestoreSnapshot(before); return false; }
            next = RichText.Replace(selection.Start, selection.Length, fragment.GetFragment(0, inserted));
            if (_edit.Text != next.Text) { _edit.RestoreSnapshot(before); return false; }
        }
        catch { _edit.RestoreSnapshot(before); throw; }
        SetRichSnapshot(next); _editingVersion++; _ensureCaretVisible = true;
        _history.Record(before, CaptureEditSnapshot());
        _internalEdit = true; try { Text = _edit.Text; } finally { _internalEdit = false; }
        InvalidateVisual(); return true;
    }
    public static readonly BindableProperty<DrawingTextBox, RichTextDocument?> RichTextProperty =
        BindableProperty<DrawingTextBox, RichTextDocument?>.Create(nameof(RichText), null,
            validateValue: static (box, value) => value is null || !box.IsPassword,
            propertyChanged: static (box, _, value) => box.RichTextChanged(value), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, TextRunStyle?> TypingStyleProperty =
        BindableProperty<DrawingTextBox, TextRunStyle?>.Create(nameof(TypingStyle), null,
            propertyChanged: static (box, _, _) => box._history.BreakGroup());
    public static readonly BindableProperty<DrawingTextBox, TextParagraphOptions?> ParagraphOptionsProperty =
        BindableProperty<DrawingTextBox, TextParagraphOptions?>.Create(nameof(ParagraphOptions), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, string?> LanguageProperty =
        BindableProperty<DrawingTextBox, string?>.Create(nameof(Language), null,
            validateValue: static (_, value) => value is null || !string.IsNullOrWhiteSpace(value), options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Null uses plain editing. Setting a document also publishes its plain Text.
    /// External document replacement clears undo and composition like external Text replacement.</summary>
    public RichTextDocument? RichText { get => GetValue(RichTextProperty); set => SetValue(RichTextProperty, value); }
    public TextRunStyle? TypingStyle { get => GetValue(TypingStyleProperty); set => SetValue(TypingStyleProperty, value); }
    public TextParagraphOptions? ParagraphOptions { get => GetValue(ParagraphOptionsProperty); set => SetValue(ParagraphOptionsProperty, value); }
    public string? Language { get => GetValue(LanguageProperty); set => SetValue(LanguageProperty, value); }
    private bool _syncRich;
    private readonly RichTextScaleCache _richScale = new();
    private RichTextDocument? _previewSource, _previewDocument;
    private TextRunStyle? _previewStyle;
    private string? _previewText;

    private bool ValidateText(string value)
    {
        if (value is null) return false;
        if (RichText is not { } document) return true;
        if (_internalEdit) return document.Text == value;
        // Validate before the bindable value is published. Failure cannot leave
        // Text and the immutable document describing different strings.
        try { UpdateRichText(document, value); return true; }
        catch (ArgumentException) { return false; }
    }
    private TextEditSnapshot CaptureEditSnapshot() => _edit.CaptureSnapshot() with { RichText = RichText };
    private void SetRichSnapshot(RichTextDocument? document)
    {
        _syncRich = true;
        try { RichText = document; }
        finally { _syncRich = false; }
    }
    private void RichTextChanged(RichTextDocument? document)
    {
        _previewSource = _previewDocument = null; _previewText = null; _previewStyle = null; _richScale.Clear();
        if (_syncRich) return;
        EndTouchSelection();
        _composition = string.Empty; _history.Clear(); _editingVersion++;
        CancelPointerSelection();
        if (document is not null)
        {
            _internalEdit = true;
            try { Text = document.Text; _edit.Text = document.Text; }
            finally { _internalEdit = false; }
        }
        TextCompositionKeys.CancelExternal(this);
        _ensureCaretVisible = true; InvalidateMeasure(); InvalidateVisual();
    }
    private RichTextDocument UpdateRichText(RichTextDocument document, string text)
    {
        if (document.Text == text) return document;
        var old = document.Text; var prefix = 0;
        while (prefix < Math.Min(old.Length, text.Length) && old[prefix] == text[prefix]) prefix++;
        var unchangedPrefix = prefix;
        prefix = SnapVisualBoundary(old, prefix);
        var suffix = 0;
        while (suffix < old.Length - unchangedPrefix && suffix < text.Length - unchangedPrefix && old[old.Length - suffix - 1] == text[text.Length - suffix - 1]) suffix++;
        var oldEnd = SnapVisualBoundaryForward(old, old.Length - suffix);
        var newEnd = text.Length - (old.Length - oldEnd);
        // Replace accepts old grapheme boundaries; the document normalizes new
        // joins, so adding a combining mark keeps the base character's formatting.
        var style = prefix < unchangedPrefix ? document.StyleAt(prefix) : TypingStyle ?? document.StyleAt(prefix, upstream: true);
        return document.Replace(prefix, oldEnd - prefix, text.Substring(prefix, newEnd - prefix), style);
    }
    /// <summary>Formats the selected graphemes as one undoable transaction. At an
    /// empty selection the style applies to subsequently inserted text.</summary>
    public bool ApplySelectionStyle(TextRunStyle style)
    {
        ResolvePendingInput();
        if (style is null) throw new ArgumentNullException(nameof(style));
        if (IsDisposed || IsReadOnly || IsPassword || _composition.Length != 0) return false;
        if (Selection.Length == 0) { SetRichSnapshot(RichText ?? RichTextDocument.FromText(Text)); TypingStyle = style; return true; }
        var before = CaptureEditSnapshot();
        var document = RichText ?? RichTextDocument.FromText(Text);
        var next = document.ApplyStyle(Selection.Start, Selection.Length, style);
        SetRichSnapshot(next); _history.Record(before, CaptureEditSnapshot());
        _editingVersion++; InvalidateMeasure(); InvalidateVisual(); return true;
    }
    private RichTextDocument? VisualRichText(string visual)
    {
        if (IsPassword || RichText is not { } source) return null;
        var document = source;
        if (visual != source.Text)
        {
            if (!ReferenceEquals(_previewSource, source) || _previewText != visual || !Equals(_previewStyle, TypingStyle))
            {
                _previewDocument = UpdateRichText(source, visual); _previewSource = source;
                _previewText = visual; _previewStyle = TypingStyle;
            }
            document = _previewDocument!;
        }
        return _richScale.Get(document, SystemTextScale);
    }
}
