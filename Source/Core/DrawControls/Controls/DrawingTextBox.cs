using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Self-drawn single-line or multiline editor. Platform text services supply committed and preedit text;
/// physical keys are used only for navigation and deletion. Text shaping remains backend-owned.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_TextPresenter", typeof(IDrawingTextBoxPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ScrollViewer", typeof(DrawingScrollViewer), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("empty", "touch-mode")]
public partial class DrawingTextBox : DrawingTemplatedControl, IDrawingTextBox, IDrawingTextEditOptions, IDrawingProtectedTextTarget, ITextCaretSource,
    IDrawingSemanticTextEditingGeometryElement, IDrawingSemanticTextEditingRangeEditor, ITextEditMenuSource, IDrawingPointerInputOwner
{
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (Text.Length == 0) yield return "empty"; if (_touchSelection) yield return "touch-mode"; } // TextBox :empty, :touch-mode (current interaction is touch)
    protected override bool IsPseudoClassSource(MicroSugar.Mxui.Data.BindableProperty property) => property == TextProperty || base.IsPseudoClassSource(property);
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingTextBox);
    public bool OwnsPointerInput => true;
    private const int MaxRetainedGeometryTextLength = 4096;
    static DrawingTextBox()
    {
        EditingBindings.Register<DrawingTextBox>(true, static (box, input, operation) => box.HandleKey(input, operation),
            static box => box.IsFocused && box.IsInputEnabled && box._composition.Length == 0,
            static (box, op) => box.IsInputEnabled && box._composition.Length == 0 && op.Key switch
            {
                Key.A => box.Text.Length != 0,
                Key.X => box.CanCut && EffectiveClipboard(box.FindScene())?.IsTextSupported == true,
                Key.C => box.CanCopy && EffectiveClipboard(box.FindScene())?.IsTextSupported == true,
                Key.V => box.CanPaste && EffectiveClipboard(box.FindScene())?.IsTextSupported == true,
                Key.Z => box.CanUndo,
                Key.Y => box.CanRedo,
                _ => false
            });
        HorizontalContentAlignmentProperty.OverrideMetadata<DrawingTextBox, HorizontalAlignment>(HorizontalAlignment.Left);
        VerticalContentAlignmentProperty.OverrideMetadata<DrawingTextBox, VerticalAlignment>(VerticalAlignment.Center);
        CursorProperty.OverrideMetadata<DrawingTextBox, CursorShape?>(CursorShape.IBeam);
        PaddingProperty.OverrideMetadata<DrawingTextBox, Thickness>(new Thickness(6, 0));
    }
    private static bool ValidInset(double value) => value >= 0 && !double.IsNaN(value) && !double.IsInfinity(value);
    private Thickness ContentInset => HostedContentInset() ?? new(Padding.Left + BorderThickness.Left + TextViewportInsets.Left, Padding.Top + BorderThickness.Top + TextViewportInsets.Top,
        Padding.Right + BorderThickness.Right + TextViewportInsets.Right, Padding.Bottom + BorderThickness.Bottom + TextViewportInsets.Bottom);
    private static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(value, max));
    private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(value, max));
    private double ContentWidth => Math.Max(0, LayoutRect.Width - ContentInset.Horizontal);
    private TextLayoutDirection EffectiveDirection =>
        Direction != TextLayoutDirection.Auto ? Direction :
        FlowDirection == DrawingFlowDirection.RightToLeft ? TextLayoutDirection.RightToLeft :
        TextLayoutDirection.Auto;
    private TextLayoutAlignment EffectiveTextAlignment =>
        GetValueSource(TextAlignmentProperty) != ValueSource.Default ? TextAlignment :
        GetValueSource(HorizontalContentAlignmentProperty) != ValueSource.Default ? HorizontalContentAlignment switch
        {
            HorizontalAlignment.Center => TextLayoutAlignment.Center,
            HorizontalAlignment.Right => TextLayoutAlignment.End,
            _ => TextLayoutAlignment.Start
        } : TextAlignment;
    private string? _cachedAutoRtlText;
    private bool _cachedAutoRtlResult;
    private bool ResolveRightToLeft(string? text)
    {
        var direction = EffectiveDirection;
        if (direction == TextLayoutDirection.RightToLeft) return true;
        if (direction == TextLayoutDirection.LeftToRight) return false;
        if (string.IsNullOrEmpty(text)) return false;
        if (ReferenceEquals(text, _cachedAutoRtlText)) return _cachedAutoRtlResult;
        if (text!.Length > RichTextDocument.MaximumTextLength || !MayContainRtl(text)) return false;
        var rtl = new TextBidiParagraph(text, TextLayoutDirection.Auto).Direction == TextLayoutDirection.RightToLeft;
        _cachedAutoRtlText = text;
        _cachedAutoRtlResult = rtl;
        return rtl;
    }
    private static bool MayContainRtl(string text)
    {
        var mayBeRtl = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is '\r' or '\n') return false;
            if (c < '\u0590') continue;
            // Exclude CJK, Hangul and fullwidth blocks where no RTL scripts exist.
            if (c >= '\u2E80' && c <= '\uD7FF') continue;
            if (c >= '\uF900' && c <= '\uFAFF') continue;
            if (c >= '\uFF00') continue;
            mayBeRtl = true;
        }
        return mayBeRtl;
    }
    private double SingleLineVisualWidth(TextLayout? layout) =>
        layout is null ? 0 :
        !IsMultiline && layout.Metrics.Lines.Count == 1
            ? Math.Max(layout.Metrics.Size.Width, layout.Metrics.Lines[0].WidthIncludingTrailingWhitespace)
            : layout.Metrics.Size.Width;
    private double AlignTextX(double available, double textWidth, string? text)
    {
        var extra = Math.Max(0, available - textWidth);
        var alignment = EffectiveTextAlignment;
        if (alignment == TextLayoutAlignment.Center) return ContentInset.Left + extra / 2;
        var rightToLeft = ResolveRightToLeft(text);
        var offset = alignment == TextLayoutAlignment.End ? (rightToLeft ? 0 : extra) : (rightToLeft ? extra : 0);
        return ContentInset.Left + offset;
    }
    private double ClampCaretX(double caretX, double available, double visualWidth)
    {
        if (available < 1) return caretX;
        var rightEdge = ContentInset.Left + available - 1;
        if (!IsMultiline && visualWidth <= available)
            return Clamp(caretX, ContentInset.Left, rightEdge);
        if (caretX > rightEdge && caretX <= ContentInset.Left + available + 0.5)
            return rightEdge;
        return caretX;
    }
    private Point _geometryOrigin;
    private FontDescriptor? _geometryFont;
    public static readonly BindableProperty<DrawingTextBox, string> TextProperty =
        BindableProperty<DrawingTextBox, string>.Create(nameof(Text), string.Empty,
            validateValue: static (box, value) => box.ValidateText(value),
            coerceValue: static (box, value) => box._edit.Mask is { } mask && value is not null ? mask.Format(value) : value!,
            propertyChanged: static (box, _, value) => box.TextChangedCore(value),
            options: BindablePropertyOptions.AffectsRender, defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingTextBox, bool> AcceptsReturnProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(AcceptsReturn), false,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, TextLayoutWrapping> WrappingProperty =
        BindableProperty<DrawingTextBox, TextLayoutWrapping>.Create(nameof(Wrapping), TextLayoutWrapping.NoWrap,
            validateValue: static (_, value) => value is TextLayoutWrapping.NoWrap or TextLayoutWrapping.Wrap,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, TextLayoutDirection> DirectionProperty =
        BindableProperty<DrawingTextBox, TextLayoutDirection>.Create(nameof(Direction), TextLayoutDirection.Auto,
            validateValue: static (_, value) => value is TextLayoutDirection.Auto or TextLayoutDirection.LeftToRight or TextLayoutDirection.RightToLeft,
            propertyChanged: static (box, _, _) => box._ensureCaretVisible = true,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, TextLayoutAlignment> TextAlignmentProperty =
        BindableProperty<DrawingTextBox, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Start,
            validateValue: static (_, value) => value is TextLayoutAlignment.Start or TextLayoutAlignment.Center or TextLayoutAlignment.End,
            propertyChanged: static (box, _, _) => box._ensureCaretVisible = true,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, double?> LineHeightProperty =
        BindableProperty<DrawingTextBox, double?>.Create(nameof(LineHeight), null,
            validateValue: static (_, value) => value is null || ValidInset(value.Value) && value.Value > 0,
            options: BindablePropertyOptions.AffectsMeasure);
    public bool AcceptsReturn { get => GetValue(AcceptsReturnProperty); set => SetValue(AcceptsReturnProperty, value); }
    public TextLayoutWrapping Wrapping { get => GetValue(WrappingProperty); set => SetValue(WrappingProperty, value); }
    public TextLayoutDirection Direction { get => GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }
    public double? LineHeight { get => GetValue(LineHeightProperty); set => SetValue(LineHeightProperty, value); }
    private bool IsMultiline => AcceptsReturn || Wrapping == TextLayoutWrapping.Wrap || Text.IndexOfAny(new[] { '\r', '\n' }) >= 0;
    private double AlignTextY(double visualHeight)
    {
        var alignment = IsMultiline && GetValueSource(VerticalContentAlignmentProperty) == ValueSource.Default
            ? VerticalAlignment.Top : VerticalContentAlignment;
        var extraHeight = IsMultiline ? Math.Max(0, ContentHeight - visualHeight) : ContentHeight - visualHeight;
        return ContentInset.Top + (alignment == VerticalAlignment.Bottom ? extraHeight : alignment == VerticalAlignment.Center ? extraHeight / 2 : 0);
    }
    private double EstimatedSingleLineHeight =>
        _visualTextHeight > 0 ? _visualTextHeight :
        _sampleLayout?.Metrics.Size.Height ?? Math.Max(1, LineHeight ?? TextStyle.FontSize * 1.2);

    /// <summary>
    /// Text paint, caret and ink clip rectangle. Single-line editors whose padded content area is shorter than one
    /// line relax vertical clipping up to the inner border edge (matching HTML inputs) without changing horizontal
    /// padding or touching borders, while tall single-line and multiline editors keep the exact content inset.
    /// </summary>
    internal Rect TextClipBounds(double? visualHeight = null)
    {
        var inset = ContentInset;
        var contentHeight = ContentHeight;
        var lineHeight = visualHeight ?? EstimatedSingleLineHeight;
        if (IsMultiline || contentHeight >= lineHeight)
            return new Rect(inset.Left, inset.Top, ContentWidth, contentHeight);
        double innerTop = BorderThickness.Top + TextViewportInsets.Top;
        double innerBottom = Math.Max(innerTop, LayoutRect.Height - BorderThickness.Bottom - TextViewportInsets.Bottom);
        if (HostedScrollHostVerticalBounds() is { } host)
        {
            innerTop = Math.Max(innerTop, host.Top);
            innerBottom = Math.Min(innerBottom, host.Bottom);
        }
        var top = Clamp(Math.Min(inset.Top, innerTop), 0, LayoutRect.Height);
        var bottom = Clamp(Math.Max(inset.Top + contentHeight, innerBottom), top, LayoutRect.Height);
        return new Rect(inset.Left, top, ContentWidth, Math.Max(0, bottom - top));
    }

    private Rect ClipCaretToContent(Rect caret, Rect clip)
    {
        if (IsMultiline || clip.Height <= 0) return caret;
        var top = Clamp(caret.Y, clip.Top, clip.Bottom);
        var bottom = Clamp(caret.Bottom, clip.Top, clip.Bottom);
        return new Rect(caret.X, top, caret.Width, Math.Max(1, bottom - top));
    }
    private double ContentHeight => Math.Max(0, LayoutRect.Height - ContentInset.Vertical);
    private string InputText(string value) => FilterLines(IsPassword ? value : TextCasing.Convert(value, CharacterCasing));
    private string FilterLines(string value) => AcceptsReturn ? value : value.Replace("\r", string.Empty).Replace("\n", string.Empty);

    public static readonly BindableProperty<DrawingTextBox, bool> IsReadOnlyProperty =
        BindableProperty<DrawingTextBox, bool>.Create(nameof(IsReadOnly), false,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, string?> PlaceholderProperty =
        BindableProperty<DrawingTextBox, string?>.Create(nameof(Placeholder), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, string?> AutomationNameProperty =
        BindableProperty<DrawingTextBox, string?>.Create(nameof(AutomationName), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, FontDescriptor> TextStyleProperty =
        BindableProperty<DrawingTextBox, FontDescriptor>.Create(nameof(TextStyle), new FontDescriptor(),
            validateValue: static (_, value) => value is not null,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTextBox, Brush?> CaretBrushProperty =
        BindableProperty<DrawingTextBox, Brush?>.Create(nameof(CaretBrush), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, Brush?> SelectionBrushProperty =
        BindableProperty<DrawingTextBox, Brush?>.Create(nameof(SelectionBrush), null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTextBox, Brush?> PlaceholderBrushProperty =
        BindableProperty<DrawingTextBox, Brush?>.Create(nameof(PlaceholderBrush), null,
            options: BindablePropertyOptions.AffectsRender);

    private readonly TextEditBuffer _edit = new();
    private readonly TextEditHistory _history = new();
    private string _composition = string.Empty;
    private TextSelection _compositionSource;
    private bool _remarked;
    private int _compositionAnchor, _compositionCaret;
    private bool _internalEdit;
    private long _editingVersion;
    private double _scroll, _scrollY;
    private bool _ensureCaretVisible = true;
    private TextCaretAffinity _caretAffinity;
    private double? _preferredCaretX;
    private readonly Queue<(Key Key, bool Extend)> _navigation = new();
    private TextVisualNavigation? _visualNavigation;
    private TextLayoutMetrics? _navigationMetrics;
    private double _navigationWidth;
    private bool _usesLogicalNavigation;
    private TextCaretPosition? _selectionAnchorPosition;
    private Point? _pendingPointerAnchor;
    private Point? _pendingPointer;
    private Point? _dragPointer;
    private double _visualTextWidth, _visualTextHeight;
    private IDrawingFrameClock? _autoScrollClock;
    private IDisposable? _autoScrollFrames;
    private int? _pointerSelectionId;
    private int? _pointerSelectionAnchor;
    private Rect? _caretBounds;
    private DrawingSemanticTextGeometry? _semanticGeometry;
    private DrawingSemanticTextGeometry? _editingGeometry;
    private long _geometryVersion;
    private TextLayoutMetrics? _geometryMetrics;
    private double _geometryScroll;
    private int? _semanticScrollTarget;
    private long _semanticScrollEditingVersion;
    public string Text
    {
        get => GetValue(TextProperty);
        set => SetTextValue(value, null);
    }
    internal bool IsPublishingEdit => _internalEdit;
    private void SetTextValue(string value, DrawingTemplateTextEditProvider? provider)
    {
        if (!_internalEdit) ResolvePendingInput();
        _textSetDepth++;
        try
        {
            if (provider is null) SetValue(TextProperty, value);
            else SetValueFromProvider(TextProperty, value, BindableValuePriority.Template, provider);
        }
        finally { _textSetDepth--; }
        if (_textSetDepth == 0) ApplyPendingTextReplacement();
    }
    private int _textSetDepth;
    private (string Text, TextSelection Selection)? _pendingTextReplacement;
    /// <summary>Replaces text and selection now, or - when called from this box's own text-change notifications, where a
    /// nested Text write would be ignored - right after the current change completes (inline completion).</summary>
    internal void ReplaceText(string text, TextSelection selection)
    {
        if (_textSetDepth > 0) { _pendingTextReplacement = (text, selection); return; }
        Text = text; Selection = selection;
    }
    private void ApplyPendingTextReplacement()
    {
        if (_pendingTextReplacement is not { } pending || IsDisposed) return;
        _pendingTextReplacement = null;
        Text = pending.Text;
        if (Text == pending.Text) Selection = pending.Selection;
    }
    public TextCaretPosition CaretPosition => new(_edit.Caret, _caretAffinity);
    public TextSelection Selection
    {
        get => _edit.Selection;
        set
        {
            ResolvePendingInput();
            _history.BreakGroup();
            CancelPointerSelection();
            _edit.Select(value.Start, value.End);
            _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; _navigation.Clear(); _selectionAnchorPosition = null;
            _composition = string.Empty;
            _editingVersion++; _ensureCaretVisible = true;
            InvalidateVisual();
        }
    }
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public string? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public FontDescriptor TextStyle
    {
        get => GetValueSource(TextStyleProperty) == ValueSource.Default ? EffectiveFont : ScaleTextStyle(GetValue(TextStyleProperty));
        set => SetValue(TextStyleProperty, value);
    }
    public Brush? CaretBrush { get => GetValue(CaretBrushProperty); set => SetValue(CaretBrushProperty, value); }
    public Brush? SelectionBrush { get => GetValue(SelectionBrushProperty); set => SetValue(SelectionBrushProperty, value); }
    public Brush? PlaceholderBrush { get => GetValue(PlaceholderBrushProperty); set => SetValue(PlaceholderBrushProperty, value); }
    public string CompositionText => _composition;
    /// <summary>Whether a system input method is composing text. The preedit of a drawn soft keyboard does not count:
    /// hosts may cancel that one with <see cref="CancelSoftKeyboardComposition"/>, but must not edit under a system composition.</summary>
    public bool HasSystemComposition => _composition.Length != 0 && !TextCompositionKeys.IsActive(this);
    /// <summary>Drops the uncommitted preedit of a drawn soft keyboard, for example before undoing.
    /// Does nothing without one; a system input method is not affected.</summary>
    public void CancelSoftKeyboardComposition() => TextCompositionKeys.CancelExternal(this);
    /// <summary>The backend-resolved anchor of the active pointer selection. Ancestor
    /// document hosts can preserve it when transferring capture out of this input.</summary>
    public bool TryGetPointerSelectionAnchor(out int offset)
    {
        if (_pointerSelectionId is not null && _pendingPointerAnchor is null && _pointerSelectionAnchor is { } anchor)
        { offset = anchor; return true; }
        offset = 0; return false;
    }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.TextBox;
    public string? SemanticName => HasValidationErrors ? (AutomationName ?? Placeholder ?? "") + ": " + ValidationMessage : AutomationName ?? Placeholder;
    public bool IsSemanticEnabled => !IsDisposed && IsInputEnabled;
    public bool InvokeSemantic() => false;
    public DrawingSemanticTextState SemanticTextState => new DrawingSemanticTextState(IsPassword ? MaskText(_edit.Text) : _edit.Text, Selection, _edit.Caret, IsReadOnly) { AcceptsReturn = AcceptsReturn, IsPassword = IsPassword };
    public bool TryGetSemanticTextGeometry(out DrawingSemanticTextGeometry geometry)
    {
        if (!IsPassword && !IsDisposed && IsVisible && _composition.Length == 0 &&
            _semanticGeometry is { } current && current.Text == Text)
        { geometry = current; return true; }
        geometry = null!;
        return false;
    }
    public bool TryGetSemanticTextEditingGeometry(out DrawingSemanticTextGeometry geometry)
    {
        var visible = EditingState?.Text;
        var current = _composition.Length == 0 ? _semanticGeometry : _editingGeometry;
        if (!IsPassword && !IsDisposed && IsVisible && visible is not null &&
            current is not null && current.Text == visible)
        { geometry = current; return true; }
        geometry = null!;
        return false;
    }
    public bool ScrollSemanticTextRangeIntoView(int start, int end)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || _composition.Length != 0 ||
            start < 0 || end < start || end > Text.Length) return false;
        _semanticScrollTarget = start;
        _semanticScrollEditingVersion = _editingVersion;
        InvalidateVisual();
        return true;
    }
    public override void InvalidateVisual()
    {
        RefreshActionCommands(); RefreshInputAffordances();
        _semanticGeometry = null; _editingGeometry = null; _magnifierFrame = null;
        if (_selectionHandleDrag && (!IsSelectionHandlesEnabled || SelectionHandleBrush is null)) CancelPointerSelection();
        if (!CanTouchSelect || !IsFocused) EndTouchSelection();
        else if (_touchToolbar is { IsOpen: true }) _showTouchToolbar = true;
        if (!CanMagnify) EndMagnifierContact();
        // The lens lives outside the editor's visual damage bounds.
        if (_touchMagnifier is { IsOpen: true } lens) lens.InvalidateVisual();
        base.InvalidateVisual();
    }
    public bool SetSemanticText(string text) => SetSemanticText(text, null);

    internal bool SetSemanticText(string text, int? caret)
    {
        ResolvePendingInput();
        if (text is null || (!AcceptsReturn && text.IndexOfAny(['\r', '\n']) >= 0) || IsDisposed ||
            !IsVisible || !IsInputEnabled || IsReadOnly || _composition.Length != 0) return false;
        if (caret is int offset && (offset < 0 || offset > text.Length)) return false;
        if (text == Text) return caret is not int position || SetSemanticSelection(position, position);
        var before = CaptureEditSnapshot();
        _edit.Select(0, _edit.Text.Length);
        var changed = _edit.ReplaceSelection(text);
        if (caret is int browserCaret)
        {
            // MaxLength may truncate the incoming edit. Select also snaps to a text-element boundary.
            var positionAfterEdit = Math.Min(browserCaret, _edit.Text.Length);
            _edit.Select(positionAfterEdit, positionAfterEdit);
        }
        CommitEdit(changed, before);
        return true;
    }
    public bool ReplaceSemanticTextRange(int start, int length, string replacement)
    {
        ResolvePendingInput();
        if (replacement is null || (!AcceptsReturn && replacement.IndexOfAny(['\r', '\n']) >= 0) ||
            IsDisposed || !IsVisible || !IsInputEnabled || IsReadOnly || _composition.Length != 0 ||
            start < 0 || length < 0 || start > Text.Length - length) return false;
        var boundaries = System.Globalization.StringInfo.ParseCombiningCharacters(Text);
        if ((start != Text.Length && Array.BinarySearch(boundaries, start) < 0) ||
            (start + length != Text.Length && Array.BinarySearch(boundaries, start + length) < 0))
            return false;
        if (length == replacement.Length &&
            string.CompareOrdinal(Text, start, replacement, 0, length) == 0) return true;
        var before = CaptureEditSnapshot();
        CancelPointerSelection();
        _edit.Select(start, start + length);
        CommitEdit(_edit.ReplaceSelection(replacement), before, replacedRange: new TextSelection(start, length));
        return true;
    }
    public bool ReplaceSemanticEditingRange(int start, int length, string replacement)
    {
        ResolvePendingInput();
        if (_composition.Length == 0) return ReplaceSemanticTextRange(start, length, replacement);
        if (replacement is null || (!AcceptsReturn && replacement.IndexOfAny(['\r', '\n']) >= 0) ||
            IsDisposed || !IsVisible || !IsInputEnabled || !IsFocused || IsReadOnly) return false;
        var source = _compositionSource;
        var visual = Text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
        if (start < 0 || length < 0 || start > visual.Length - length) return false;
        var boundaries = StringInfo.ParseCombiningCharacters(visual);
        if ((start != visual.Length && Array.BinarySearch(boundaries, start) < 0) ||
            (start + length != visual.Length && Array.BinarySearch(boundaries, start + length) < 0))
            return false;
        var before = CaptureEditSnapshot();
        var buffer = new TextEditBuffer { Text = visual };
        buffer.Select(start, start + length);
        buffer.ReplaceSelection(replacement);
        CancelPointerSelection();
        _composition = string.Empty;
        _edit.Text = buffer.Text;
        var selection = buffer.Selection;
        _edit.Select(buffer.Caret == selection.Start ? selection.End : selection.Start, buffer.Caret);
        CommitEdit(true, before);
        return true;
    }
    public bool SetSemanticSelection(int anchor, int caret)
    {
        ResolvePendingInput();
        if (IsDisposed || !IsVisible || !IsInputEnabled || _composition.Length != 0 ||
            anchor < 0 || caret < 0 || anchor > Text.Length || caret > Text.Length) return false;
        var selection = _edit.Selection;
        var currentAnchor = _edit.Caret == selection.Start ? selection.End : selection.Start;
        if (anchor == currentAnchor && caret == _edit.Caret) return true;
        CancelPointerSelection();
        _edit.Select(anchor, caret);
        _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; _navigation.Clear(); _selectionAnchorPosition = null;
        _editingVersion++; _ensureCaretVisible = true;
        InvalidateVisual();
        return true;
    }
    public bool CanUndo => !IsDisposed && !IsReadOnly && (_composition.Length == 0 || IsInputEnabled && TextCompositionKeys.IsActive(this)) && _history.CanUndo;
    public bool CanRedo => !IsDisposed && !IsReadOnly && (_composition.Length == 0 || IsInputEnabled && TextCompositionKeys.IsActive(this)) && _history.CanRedo;
    public Rect? CaretBounds => IsFocused && IsVisible && IsInputEnabled ? _caretBounds : null;
    /// <summary>Where native text input starts before the first focused paint measured the caret. Without it the platform's
    /// editor gets the focus one frame late and the keys pressed until then are lost.</summary>
    internal Rect? InitialCaretBounds
    {
        get
        {
            if (!IsFocused || !IsVisible || !IsInputEnabled || IsDisposed) return null;
            var clip = TextClipBounds();
            var lineHeight = Math.Max(1, LineHeight ?? TextStyle.FontSize * 1.2);
            return new Rect(ClampCaretX(AlignTextX(ContentWidth, 0, Text), ContentWidth, 0),
                clip.Top, 1, Math.Max(1, Math.Min(clip.Height, lineHeight)));
        }
    }
    public TextEditingState? EditingState
    {
        get
        {
            if (!IsFocused || !IsVisible || !IsInputEnabled || IsDisposed) return null;
            // RichText publication may synchronously invalidate the host before Text
            // is published. Text, selection and caret must come from the same buffer.
            var text = _edit.Text;
            var selection = Selection;
            if (_composition.Length == 0)
                return new TextEditingState(text, selection, _edit.Caret, editorToken: this, acceptsReturn: AcceptsReturn) { IsPassword = IsPassword, ReturnKey = EffectiveReturnKey, ContentType = ContentType, UseSystemSoftKeyboard = UseSystemSoftKeyboard, IsInputMethodEnabled = GetValue(DrawingInputMethod.IsInputMethodEnabledProperty) };
            var source = _compositionSource;
            var visual = text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
            var composition = new TextSelection(source.Start, _composition.Length);
            var selected = new TextSelection(Math.Min(_compositionAnchor, _compositionCaret),
                Math.Abs(_compositionAnchor - _compositionCaret));
            return new TextEditingState(visual, selected, _compositionCaret, composition, this, AcceptsReturn) { IsPassword = IsPassword, ReturnKey = EffectiveReturnKey, ContentType = ContentType, UseSystemSoftKeyboard = UseSystemSoftKeyboard, IsInputMethodEnabled = GetValue(DrawingInputMethod.IsInputMethodEnabledProperty) };
        }
    }
    public event EventHandler? TextChanged;
    /// <summary>Allows a bounded document host to handle a text-service edit against
    /// its full model before the local text buffer consumes it.</summary>
    public event EventHandler<TextInputEventArgs>? PreviewTextInput;

    public DrawingTextBox()
    {
        Focusable = true;
        PointerPressed += (_, e) =>
        {
            _history.BreakGroup();
            if (e.X is not double x || e.Y is not double y || e.Button is not (MouseButton.Left or MouseButton.None)) return;
            ResolvePendingInput();
            var handleAnchor = SelectionHandleAnchor(e, new Point(x, y));
            EndTouchSelection();
            _touchPointerMoved = false;
            _selectionHandleDrag = handleAnchor is not null;
            _magnifierHandleDrag = handleAnchor is not null;
            _handleDragOffset = handleAnchor is null ? Point.Zero : new Point(x - _handleCaret.X, y - _handleCaret.Y);
            _touchSelection = e.Device == PointerDeviceType.Touch;
            Focus(); _composition = string.Empty;
            _pointerSelectionId = e.PointerId ?? 0;
            var shift = (e.Modifiers & ModifierKeys.Shift) != 0;
            var selection = Selection;
            _pointerSelectionAnchor = handleAnchor ?? (shift ? _edit.Caret == selection.Start ? selection.End : selection.Start : null);
            if (handleAnchor is not null) _selectionAnchorPosition = _handleAnchorPosition;
            _pendingPointerAnchor = shift || handleAnchor is not null ? null : new Point(x, y);
            _dragPointer = new Point(x, y); _pendingPointer = HandleDragPoint(_dragPointer.Value);
            _preferredCaretX = null;
            _editingVersion++; _ensureCaretVisible = true; InvalidateVisual();
        };
        PointerMoved += (_, e) =>
        {
            if (_pointerSelectionId != (e.PointerId ?? 0) || e.X is not double x || e.Y is not double y) return;
            _touchPointerMoved = true;
            _dragPointer = new Point(x, y); _pendingPointer = HandleDragPoint(_dragPointer.Value);
            _editingVersion++; _ensureCaretVisible = true;
            UpdatePointerAutoScroll(); InvalidateVisual();
        };
        PointerReleased += (_, e) => FinishPointerSelection(e);
        PointerCancelled += (_, e) => { if (_pointerSelectionId == (e.PointerId ?? 0)) { CancelPointerSelection(); EndTouchSelection(); InvalidateVisual(); } };
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerWheelChanged, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled || !IsMultiline || IsScrollHosted) return; // a hosting PART_ScrollViewer owns the wheel
            var deltaY = args.Pointer.DeltaY ?? 0;
            var deltaX = args.Pointer.DeltaX ?? 0;
            if (double.IsNaN(deltaX) || double.IsInfinity(deltaX) || double.IsNaN(deltaY) || double.IsInfinity(deltaY)) return;
            if ((args.Pointer.Modifiers & ModifierKeys.Shift) != 0) { deltaX += deltaY; deltaY = 0; }
            var oldX = _scroll; var oldY = _scrollY;
            _scroll = Clamp(_scroll - deltaX, 0, Math.Max(0, _visualTextWidth - ContentWidth + 2));
            _scrollY = IsMultiline ? Clamp(_scrollY - deltaY, 0, Math.Max(0, _visualTextHeight - ContentHeight)) : 0;
            if (oldX == _scroll && oldY == _scrollY) return;
            _ensureCaretVisible = false; args.Handled = true; InvalidateVisual();
        });
        GotFocus += (_, _) => { RestartBlink(); if (HidePromptOnLeave) RefreshPromptDisplay(); };
        LostFocus += (_, _) =>
        {
            _history.BreakGroup();
            if (HidePromptOnLeave) RefreshPromptDisplay();
            if (!HasOpenEditorMenu && ClearSelectionOnLostFocus && _edit.Selection.Length != 0) _edit.Select(_edit.Caret, _edit.Caret);
            RestartBlink();
            if (IsPasswordRevealed) IsPasswordRevealed = false;
            _composition = string.Empty;
            _caretBounds = null;
            _navigation.Clear(); _selectionAnchorPosition = null;
            CancelPointerSelection();
            _editingVersion++; _ensureCaretVisible = true;
            InvalidateVisual();
        };
        KeyDown += (_, e) =>
        {
            if (!IsFocused || IsDisposed || e.Handled || e.IsComposing || _composition.Length != 0 || IsDefaultKeyYielded(e)) return;
            EndTouchSelection();
            if (e.Key is not (Key.Back or Key.Delete)) _history.BreakGroup();
        };
    }
    private void CancelPointerSelection()
    {
        _touchWordPoint = null; HideTouchToolbar();
        _touchPointerMoved = false;
        _selectionHandleDrag = false;
        EndMagnifierContact(); _handleDragOffset = Point.Zero;
        StopPointerAutoScroll();
        _pointerSelectionId = null;
        _pointerSelectionAnchor = null;
        _pendingPointerAnchor = _pendingPointer = null;
        _dragPointer = null;
    }
    private void FinishPointerSelection(PointerEventArgs e)
    {
        if (e.IsSecondaryMouseButton || _pointerSelectionId != (e.PointerId ?? 0)) return;
        StopPointerAutoScroll();
        _selectionHandleDrag = false;
        _pointerSelectionId = null;
        _dragPointer = null;
        if (e.X is double x && e.Y is double y) _pendingPointer = HandleDragPoint(new Point(x, y));
        EndMagnifierContact(); _handleDragOffset = Point.Zero;
        _editingVersion++; _ensureCaretVisible = true;
        _showTouchToolbar = _touchSelection && CanTouchSelect && (Selection.Length > 0 || _touchPointerMoved);
        InvalidateVisual();
    }
    private IDrawingScene? FindScene()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is IDrawingScene scene) return scene;
        return null;
    }
    public bool TryGetTextEditMenu(Point point, out TextEditMenu? menu)
    {
        menu = null;
        if (IsDisposed || !IsVisible || !IsInputEnabled || !DrawingRangeBase.Finite(point.X) ||
            !DrawingRangeBase.Finite(point.Y) || FindScene() is not { } scene || !Focus()) return false;
        menu = CreateTextEditMenu(scene);
        return menu is not null;
    }
    private TextEditMenu? CreateTextEditMenu(IDrawingScene scene)
    {
        TextCompositionKeys.CancelExternal(this);
        if (!ReferenceEquals(FindScene(), scene) || !IsFocused || !IsVisible || !IsInputEnabled ||
            IsDisposed || _composition.Length != 0) return null;
        var actions = new List<TextEditMenuAction>();
        var selection = Selection;
        if (Text.Length > 0 && selection.Length != Text.Length) actions.Add(TextEditMenuAction.SelectAll);
        if (EffectiveClipboard(scene)?.IsTextSupported == true)
        {
            if (selection.Length > 0 && !IsPassword)
            {
                actions.Add(TextEditMenuAction.Copy);
                if (!IsReadOnly) actions.Add(TextEditMenuAction.Cut);
            }
            if (!IsReadOnly) actions.Add(TextEditMenuAction.Paste);
        }
        if (CanUndo) actions.Add(TextEditMenuAction.Undo);
        if (CanRedo) actions.Add(TextEditMenuAction.Redo);
        if (actions.Count == 0) return null;
        var version = _editingVersion;
        return new TextEditMenu(actions.ToArray(), async action =>
        {
            if (version != _editingVersion || !ReferenceEquals(FindScene(), scene) ||
                !ReferenceEquals(scene.FocusedElement, this) || !IsFocused || !IsVisible ||
                !IsInputEnabled || IsDisposed || _composition.Length != 0) return false;
            switch (action)
            {
                case TextEditMenuAction.SelectAll:
                    Selection = new TextSelection(0, Text.Length);
                    return true;
                case TextEditMenuAction.Copy: return await CopyAsync();
                case TextEditMenuAction.Cut: return await CutAsync();
                case TextEditMenuAction.Paste: return await PasteAsync();
                case TextEditMenuAction.Undo: return Undo();
                case TextEditMenuAction.Redo: return Redo();
                default: return false;
            }
        });
    }
    private void StopPointerAutoScroll()
    {
        var frames = _autoScrollFrames; _autoScrollFrames = null; _autoScrollClock = null;
        frames?.Dispose();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { CancelPointerSelection(); EndTouchSelection(); base.OnVisualRootChanged(e); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { var cleanup = new DrawingNotificationBatch(); cleanup.Run(CancelPointerSelection); cleanup.Run(EndTouchSelection); cleanup.Run(DetachScrollHost); cleanup.Run(RetirePaintSessions); cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny(); }
    private IDrawingFrameClock? FindFrameClock()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is IDrawingFrameClock clock) return clock;
        return null;
    }
    private bool CanAutoScroll(Point point)
        => point.X < ContentInset.Left && _scroll > 0 || point.X > ContentInset.Left + ContentWidth && _scroll < Math.Max(0, _visualTextWidth - ContentWidth + 2) ||
            IsMultiline && (point.Y < ContentInset.Top && _scrollY > 0 || point.Y > ContentInset.Top + ContentHeight && _scrollY < Math.Max(0, _visualTextHeight - ContentHeight));
    private void UpdatePointerAutoScroll()
    {
        var clock = _pointerSelectionId is not null && _dragPointer is { } point && CanAutoScroll(point) &&
            IsFocused && !IsDisposed && IsVisible && IsInputEnabled ? FindFrameClock() : null;
        if (ReferenceEquals(clock, _autoScrollClock)) return;
        StopPointerAutoScroll(); _autoScrollClock = clock;
        IDisposable? frames;
        try { frames = clock?.SubscribeFrames(this, AdvancePointerAutoScroll, StopPointerAutoScroll,
            DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden); }
        catch { StopPointerAutoScroll(); throw; }
        if (!ReferenceEquals(_autoScrollClock, clock)) { frames?.Dispose(); return; }
        _autoScrollFrames = frames;
        if (_autoScrollFrames is null) StopPointerAutoScroll();
    }
    internal bool AdvancePointerAutoScroll(TimeSpan delta)
    {
        if (_pointerSelectionId is null || _dragPointer is not { } point || !CanAutoScroll(point) ||
            !IsFocused || IsDisposed || !IsVisible || !IsInputEnabled || _autoScrollClock is null || !ReferenceEquals(FindFrameClock(), _autoScrollClock))
        { StopPointerAutoScroll(); return false; }
        var seconds = Clamp(delta.TotalSeconds, 0, 0.05);
        double Step(double coordinate, double start, double size)
        {
            var outside = coordinate < start ? coordinate - start : Math.Max(0, coordinate - start - size);
            return outside == 0 ? 0 : Math.Sign(outside) * Math.Min(700, 90 + Math.Abs(outside) * 4) * seconds;
        }
        _scroll = Clamp(_scroll + Step(point.X, ContentInset.Left, ContentWidth), 0, Math.Max(0, _visualTextWidth - ContentWidth + 2));
        _scrollY = IsMultiline ? Clamp(_scrollY + Step(point.Y, ContentInset.Top, ContentHeight), 0, Math.Max(0, _visualTextHeight - ContentHeight)) : 0;
        _pendingPointer = HandleDragPoint(point); _editingVersion++; _ensureCaretVisible = true; InvalidateVisual();
        UpdatePointerAutoScroll(); return _autoScrollFrames is not null;
    }
    private void TextChangedCore(string value)
    {
        EndTouchSelection();
        CancelPointerSelection();
        if (!_internalEdit && RichText is { } document) SetRichSnapshot(UpdateRichText(document, value));
        _edit.Text = value;
        _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; _navigation.Clear(); _selectionAnchorPosition = null;
        _ensureCaretVisible = true;
        // Assigned text keeps the caret where it is, cut to the new length: a new box shows the start of its text,
        // and a binding that writes back a corrected value does not move the caret of the person typing.
        if (!_internalEdit)
        {
            _composition = string.Empty;
            _history.Clear();
            TextCompositionKeys.CancelExternal(this);
        }
        _editingVersion++; _ensureCaretVisible = true;
        RaiseTextChanging();
        TextChanged?.Invoke(this, EventArgs.Empty);
    }
    private void CommitEdit(bool changed, TextEditSnapshot before, TextEditKind kind = TextEditKind.Transaction,
        TextSelection? replacedRange = null)
    {
        if (!changed) { InvalidateVisual(); return; }
        // One editor commit can update many bound view-model properties. Settle
        // their menu/style/presentation notifications together before publishing.
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        _editingVersion++; _ensureCaretVisible = true;
        if (!IsPassword && (before.RichText is not null || TypingStyle is not null))
        {
            try
            {
                var document = before.RichText ?? RichTextDocument.FromText(before.Text);
                // Repeated replacement characters can represent different objects.
                // Use the actual edit range rather than matching identical text.
                if (replacedRange is { } range && _edit.Mask is null && document.Runs.Any(run => run.InlineObject is not null))
                {
                    var insertedLength = _edit.Text.Length - before.Text.Length + range.Length;
                    SetRichSnapshot(document.Replace(range.Start, range.Length,
                        _edit.Text.Substring(range.Start, insertedLength), TypingStyle));
                }
                else SetRichSnapshot(UpdateRichText(document, _edit.Text));
            }
            catch { _edit.RestoreSnapshot(before); throw; }
        }
        if (!IsPassword) _history.Record(before, CaptureEditSnapshot(), kind, UndoGroupingInterval);
        _internalEdit = true;
        try { SetTextValue(_edit.Text, GetValueProviderWithoutAnimation(TextProperty) as DrawingTemplateTextEditProvider); }
        finally { _internalEdit = false; }
        InvalidateVisual();
    }
    private void ApplyEdit(Func<bool> edit, TextEditKind kind = TextEditKind.Transaction)
    {
        var before = CaptureEditSnapshot();
        CommitEdit(edit(), before, kind);
    }
    private void ReplaceSelectionText(string text)
    {
        var before = CaptureEditSnapshot();
        var range = Selection;
        CommitEdit(_edit.ReplaceSelection(text), before, replacedRange: range);
    }
    public bool Undo()
    {
        ResolvePendingInput();
        if (!IsDisposed && !IsReadOnly && IsInputEnabled) TextCompositionKeys.CancelExternal(this);
        if (!CanUndo || !_history.TryUndo(out var snapshot))
            return false;
        RestoreHistory(snapshot);
        return true;
    }
    public bool Redo()
    {
        ResolvePendingInput();
        if (!IsDisposed && !IsReadOnly && IsInputEnabled) TextCompositionKeys.CancelExternal(this);
        if (!CanRedo || !_history.TryRedo(out var snapshot))
            return false;
        RestoreHistory(snapshot);
        return true;
    }
    private void RestoreHistory(TextEditSnapshot snapshot)
    {
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        CancelPointerSelection();
        _edit.RestoreSnapshot(snapshot);
        SetRichSnapshot(snapshot.RichText);
        _editingVersion++;
        _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; _navigation.Clear(); _selectionAnchorPosition = null;
        _ensureCaretVisible = true;
        _internalEdit = true;
        try { SetTextValue(_edit.Text, GetValueProviderWithoutAnimation(TextProperty) as DrawingTemplateTextEditProvider); }
        finally { _internalEdit = false; }
        InvalidateVisual();
    }
    public void OnTextInput(TextInputEventArgs e)
    {
        ResolvePendingInput();
        if (!IsFocused || !IsInputEnabled || IsDisposed || IsReadOnly) return;
        PreviewTextInput?.Invoke(this, e); if (e.Handled) return;
        if (TextCompositionKeys.TextInput(this, e)) return;
        EndTouchSelection();
        var before = CaptureEditSnapshot();
        _editingVersion++; _ensureCaretVisible = true;
        if (e.Action is TextInputAction.DeleteBackward or TextInputAction.DeleteForward)
        {
            if (_composition.Length != 0)
                ApplyVisibleEdit(buffer => e.Action == TextInputAction.DeleteBackward
                    ? buffer.DeleteBackward() : buffer.DeleteForward(), before);
            else CommitEdit(e.Action == TextInputAction.DeleteBackward
                ? _edit.DeleteBackward() : _edit.DeleteForward(), before, Group(e.Action == TextInputAction.DeleteBackward ? TextEditKind.Backspace : TextEditKind.Delete));
            e.Handled = true;
            return;
        }
        if (e.Action == TextInputAction.DeleteSurrounding)
        {
            if (_composition.Length != 0)
                DeleteSurroundingComposition(e, before);
            else CommitEdit(_edit.DeleteSurrounding(e.BeforeLength, e.AfterLength, e.LengthsAreCodePoints), before);
            e.Handled = true;
            return;
        }
        if (e.Action == TextInputAction.DeleteSelection)
        {
            if (_composition.Length != 0) _edit.Select(_compositionSource.Start, _compositionSource.End);
            _composition = string.Empty;
            CommitEdit(_edit.ReplaceSelection(string.Empty), before);
            e.Handled = true;
            return;
        }
        var text = _composition.Length != 0 && _remarked && !IsPassword
            ? FilterLines(TextCasing.ConvertComposition(
                Text.Substring(_compositionSource.Start, _compositionSource.Length), e.Text, e.Text.Length, CharacterCasing))
            : InputText(e.Text);
        if (text.Length == 0) return;
        var composing = _composition.Length != 0;
        if (_composition.Length != 0) _edit.Select(_compositionSource.Start, _compositionSource.End);
        _composition = string.Empty;
        CommitEdit(_edit.ReplaceSelection(text), before, !composing && StringInfo.ParseCombiningCharacters(text).Length == 1 ? Group(TextEditKind.Insert) : TextEditKind.Transaction);
        e.Handled = true;
    }
    private void ApplyVisibleEdit(Func<TextEditBuffer, bool> edit, TextEditSnapshot before)
    {
        var source = _compositionSource;
        var visible = Text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
        var buffer = new TextEditBuffer { Text = visible };
        buffer.Select(_compositionAnchor, _compositionCaret);
        if (!edit(buffer)) return;
        _composition = string.Empty;
        _edit.Text = buffer.Text;
        var selection = buffer.Selection;
        _edit.Select(buffer.Caret == selection.Start ? selection.End : selection.Start, buffer.Caret);
        CommitEdit(true, before);
    }
    private void DeleteSurroundingComposition(TextInputEventArgs e, TextEditSnapshot snapshotBefore)
    {
        var source = _compositionSource;
        var visible = Text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
        var buffer = new TextEditBuffer { Text = visible };
        buffer.Select(_compositionAnchor, _compositionCaret);
        if (!buffer.DeleteSurrounding(e.BeforeLength, e.AfterLength, e.LengthsAreCodePoints,
            out var before, out var after)) return;

        var compositionStart = source.Start;
        var compositionEnd = source.Start + _composition.Length;
        var newStart = ShiftAfterDeletion(compositionStart, before, after);
        var newEnd = ShiftAfterDeletion(compositionEnd, before, after);
        var visualSelection = buffer.Selection;
        var visualAnchor = buffer.Caret == visualSelection.Start ? visualSelection.End : visualSelection.Start;
        if (newStart == newEnd)
        {
            // All composing characters were deleted; the old replacement source must not reappear.
            _composition = string.Empty;
            _edit.Text = buffer.Text;
            _edit.Select(visualAnchor, buffer.Caret);
            CommitEdit(true, snapshotBefore);
            return;
        }

        // Visible text is [base prefix][composition preview][base suffix]. Only deleted
        // prefix/suffix characters are committed; deletions inside the preview stay uncommitted.
        var baseDeletions = new List<TextSelection>();
        AddBaseDeletion(before, compositionStart, compositionEnd,
            source.Length - _composition.Length, baseDeletions);
        AddBaseDeletion(after, compositionStart, compositionEnd,
            source.Length - _composition.Length, baseDeletions);
        var oldSelection = _edit.Selection;
        var oldCaret = _edit.Caret;
        var oldAnchor = oldCaret == oldSelection.Start ? oldSelection.End : oldSelection.Start;
        var sourceStart = ShiftAfterDeletion(source.Start, baseDeletions);
        var baseText = Text;
        baseDeletions.Sort((left, right) => right.Start.CompareTo(left.Start));
        foreach (var deletion in baseDeletions)
            baseText = baseText.Remove(deletion.Start, deletion.Length);
        _edit.Text = baseText;
        _edit.Select(ShiftAfterDeletion(oldAnchor, baseDeletions),
            ShiftAfterDeletion(oldCaret, baseDeletions));
        _compositionSource = new TextSelection(sourceStart, source.Length);
        _composition = buffer.Text.Substring(newStart, newEnd - newStart);
        _compositionAnchor = visualAnchor;
        _compositionCaret = buffer.Caret;
        if (baseText != Text) CommitEdit(true, snapshotBefore);
        else InvalidateVisual();
    }
    private static void AddBaseDeletion(TextSelection deletion, int compositionStart,
        int compositionEnd, int sourceDelta, List<TextSelection> result)
    {
        if (deletion.Start < compositionStart)
        {
            var end = Math.Min(deletion.End, compositionStart);
            if (end > deletion.Start) result.Add(new TextSelection(deletion.Start, end - deletion.Start));
        }
        if (deletion.End > compositionEnd)
        {
            var start = Math.Max(deletion.Start, compositionEnd);
            if (deletion.End > start)
                result.Add(new TextSelection(start + sourceDelta, deletion.End - start));
        }
    }
    private static int ShiftAfterDeletion(int position, TextSelection first, TextSelection second)
        => position - DeletedBefore(position, first) - DeletedBefore(position, second);
    private static int ShiftAfterDeletion(int position, List<TextSelection> deletions)
    {
        var shifted = position;
        foreach (var deletion in deletions) shifted -= DeletedBefore(position, deletion);
        return shifted;
    }
    private static int DeletedBefore(int position, TextSelection deletion)
        => position <= deletion.Start ? 0 : Math.Min(position - deletion.Start, deletion.Length);
    public void OnTextComposition(TextCompositionEventArgs e)
    {
        ResolvePendingInput();
        _history.BreakGroup();
        if (IsDisposed || (!IsFocused || IsReadOnly) && e.Text.Length != 0) return;
        if (e.Text.Length == 0 && TextCompositionKeys.IsActive(this) && !TextCompositionKeys.IsOutput(this)) return;
        if (e.Text.Length != 0) TextCompositionKeys.CancelExternal(this);
        // GTK text services may report an empty preedit whenever caret placement is updated.
        // Repainting an already-empty preedit would re-enter caret placement indefinitely.
        if (_composition.Length == 0 && e.Text.Length == 0) return;
        // A previous click may still await backend hit testing. Composition now owns
        // the visible document; those preview offsets cannot be selected in _edit.
        if (e.Text.Length != 0) { CancelPointerSelection(); _navigation.Clear(); }
        _editingVersion++; _ensureCaretVisible = true;
        if (_composition.Length == 0 && e.Text.Length != 0)
        {
            _compositionSource = Selection;
            _remarked = false;
        }
        _composition = FilterLines(e.Text);
        if (_composition.Length != 0)
        {
            var source = _compositionSource;
            var visual = Text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
            var rawCaret = (long)source.Start + (e.CaretOffset ?? _composition.Length);
            var caret = (int)Math.Max(0, Math.Min(visual.Length, rawCaret));
            _compositionAnchor = _compositionCaret = SnapVisualBoundary(visual, caret);
        }
        InvalidateVisual();
    }
    public bool SetCompositionRegion(int start, int end)
    {
        ResolvePendingInput();
        TextCompositionKeys.CancelExternal(this);
        if (!IsFocused || !IsInputEnabled || IsDisposed || IsReadOnly || _composition.Length != 0)
            return false;
        var low = Math.Max(0, Math.Min(Text.Length, Math.Min(start, end)));
        var high = Math.Max(0, Math.Min(Text.Length, Math.Max(start, end)));
        low = SnapVisualBoundary(Text, low);
        high = SnapVisualBoundaryForward(Text, high);
        if (low == high) return true;
        _remarked = true;
        _compositionSource = new TextSelection(low, high - low);
        _composition = Text.Substring(low, high - low);
        _editingVersion++; _ensureCaretVisible = true;
        var selection = Selection;
        _compositionAnchor = _edit.Caret == selection.Start ? selection.End : selection.Start;
        _compositionCaret = _edit.Caret;
        InvalidateVisual();
        return true;
    }
    public void SelectText(int start, int end)
    {
        ResolvePendingInput();
        if (!IsFocused || !IsInputEnabled || IsDisposed) return;
        if (_composition.Length != 0)
        {
            var source = _compositionSource;
            var visual = Text.Remove(source.Start, source.Length).Insert(source.Start, _composition);
            if (start < 0 || end < 0 || start > visual.Length || end > visual.Length) return;
            _compositionAnchor = SnapVisualBoundary(visual, start);
            _compositionCaret = SnapVisualBoundary(visual, end);
            _editingVersion++; _ensureCaretVisible = true;
            InvalidateVisual();
            return;
        }
        if (start < 0 || end < 0 || start > Text.Length || end > Text.Length) return;
        _edit.Select(start, end);
        _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; _navigation.Clear(); _selectionAnchorPosition = null;
        _editingVersion++; _ensureCaretVisible = true;
        InvalidateVisual();
    }
    /// <summary>Copy the current committed-text selection. Clipboard access begins on the UI thread.</summary>
    public async Task<bool> CopyAsync()
    {
        ResolvePendingInput();
        if (IsPassword) return false;
        if (!RaiseClipboard(CopyingToClipboard)) return false;
        if (!IsDisposed && IsFocused && IsInputEnabled) TextCompositionKeys.CancelExternal(this);
        var clipboard = EffectiveClipboard(FindScene());
        var selection = Selection;
        if (!IsFocused || !IsInputEnabled || IsDisposed || _composition.Length != 0 ||
            selection.Length == 0 || clipboard?.IsTextSupported != true) return false;
        try { return await clipboard.SetDataAsync(CreateTransferData(clipboard)).ConfigureAwait(false); }
        catch { return false; }
    }
    /// <summary>Delete the selection only after the clipboard accepts it. A stale async
    /// completion never edits a newer selection or a different focused editor.</summary>
    public async Task<bool> CutAsync()
    {
        ResolvePendingInput();
        if (IsPassword) return false;
        if (!RaiseClipboard(CuttingToClipboard)) return false;
        if (!IsDisposed && IsFocused && IsInputEnabled && !IsReadOnly) TextCompositionKeys.CancelExternal(this);
        var scene = FindScene();
        var clipboard = EffectiveClipboard(scene);
        var selection = Selection;
        if (!IsFocused || !IsInputEnabled || IsDisposed || IsReadOnly || _composition.Length != 0 ||
            selection.Length == 0 || clipboard?.IsTextSupported != true) return false;
        var version = _editingVersion;
        var dispatcher = ClipboardDispatcher(scene);
        try
        {
            var operation = clipboard.SetDataAsync(CreateTransferData(clipboard));
            var completedSynchronously = operation.IsCompleted;
            if (!await operation.ConfigureAwait(false)) return false;
            return await ApplyClipboardEditAsync(dispatcher, completedSynchronously, () =>
            {
                if (!CanApplyClipboardEdit(scene!, clipboard, version)) return false;
                ReplaceSelectionText(string.Empty);
                return true;
            }).ConfigureAwait(false);
        }
        catch { return false; }
    }
    /// <summary>Paste supported rich representations in rich mode, otherwise plain text.
    /// AcceptsReturn, document budgets, focus and async edit-version protections still apply.</summary>
    public async Task<bool> PasteAsync()
    {
        ResolvePendingInput();
        if (!RaiseClipboard(PastingFromClipboard)) return false;
        var scene = FindScene();
        var clipboard = EffectiveClipboard(scene);
        if (!IsFocused || !IsInputEnabled || IsDisposed || IsReadOnly || _composition.Length != 0 && !TextCompositionKeys.IsActive(this) ||
            clipboard?.IsTextSupported != true) return false;
        var version = _editingVersion;
        var dispatcher = ClipboardDispatcher(scene);
        try
        {
            var operation = clipboard.GetDataAsync(RichText is not null ? RichTextTransfer.Formats : new[] { DataTransferPackage.Text });
            var completedSynchronously = operation.IsCompleted;
            var incoming = await operation.ConfigureAwait(false);
            if (incoming is null) return false;
            return await ApplyClipboardEditAsync(dispatcher, completedSynchronously, () =>
            {
                if (!CanApplyClipboardEdit(scene!, clipboard, version)) return false;
                return InsertTransferData(incoming);
            }).ConfigureAwait(false);
        }
        catch { return false; }
    }
    /// <summary>生效剪贴板：场景显式设值优先；未设值时回退应用级 <c>app.Clipboard</c> ——
    /// 与 <see cref="ApplyClipboardEditAsync"/> 里 Dispatcher 的回退同一姿势。
    /// 应用未初始化（单测直接 new 控件）时为 <c>null</c>，调用点的 IsTextSupported 判空兜住。</summary>
    private static ITextClipboard? EffectiveClipboard(IDrawingScene? scene)
        => scene?.TextClipboard ??
            (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Clipboard : null);

    private bool CanApplyClipboardEdit(IDrawingScene scene, ITextClipboard clipboard, long version)
        => !IsDisposed && IsFocused && IsInputEnabled && !IsReadOnly &&
            (_composition.Length == 0 || TextCompositionKeys.IsActive(this)) && version == _editingVersion &&
            ReferenceEquals(FindScene(), scene) && ReferenceEquals(EffectiveClipboard(scene), clipboard);
    private static IMxuiDispatcher? ClipboardDispatcher(IDrawingScene? scene) => scene?.TextClipboardDispatcher ??
        (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
    private static async Task<bool> ApplyClipboardEditAsync(IMxuiDispatcher? dispatcher,
        bool completedSynchronously, Func<bool> apply)
    {
        if (dispatcher is null) return completedSynchronously && apply();
        return await dispatcher.InvokeAsync(apply).ConfigureAwait(false);
    }
    public static readonly RoutedCommand InsertLineBreakCommand = EditingBindings.LineBreak;
    public static readonly RoutedCommand InsertTabCommand = EditingBindings.Tab;

    private void HandleKey(KeyEventArgs e, EditingBindings.Operation operation)
    {
        ResolvePendingInput();
        if (!IsFocused || IsDisposed || e.Handled || e.IsComposing || _composition.Length != 0) return;
        if (operation.Key == Key.Return && e.Modifiers == ModifierKeys.None && EffectiveReturnKey is not (TextInputReturnKey.Default or TextInputReturnKey.Return))
        { e.Handled = true; if (!e.IsRepeat) PerformTextInputAction(EffectiveReturnKey); return; }
        EndTouchSelection();
        if (operation.Key is not (Key.Back or Key.Delete)) _history.BreakGroup();
        var shortcut = operation.Shortcut;
        var shift = operation.Extend;
        if (operation.Word)
        {
            int caret = _edit.Caret;
            var target = operation.Key is Key.Left or Key.Back
                ? TextNavigation.PreviousWord(Text, caret)
                : TextNavigation.NextWord(Text, caret, KeyboardConventions.Current);
            if (operation.Key is Key.Back or Key.Delete)
            {
                if (IsReadOnly) return;
                ApplyEdit(() =>
                {
                    if (_edit.Selection.Length == 0) _edit.Select(caret, target);
                    return _edit.ReplaceSelection(string.Empty);
                });
            }
            else
            {
                var anchor = caret == Selection.Start ? Selection.End : Selection.Start;
                _edit.Select(shift ? anchor : target, target);
                _selectionAnchorPosition = null;
                _preferredCaretX = null;
                _editingVersion++;
                _ensureCaretVisible = true;
                InvalidateVisual();
            }
            e.Handled = true;
            return;
        }
        if (shortcut && operation.Key == Key.A) { Selection = new TextSelection(0, Text.Length); e.Handled = true; return; }
        if (shortcut && !IsReadOnly)
        {
            if (operation.Key == Key.Z) { e.Handled = true; if (shift) Redo(); else Undo(); return; }
            if (operation.Key == Key.Y) { e.Handled = true; Redo(); return; }
        }
        if (shortcut && EffectiveClipboard(FindScene())?.IsTextSupported == true)
        {
            if (operation.Key is Key.C or Key.Insert) { e.Handled = true; _ = CopyAsync(); return; }
            if (operation.Key == Key.X) { e.Handled = true; _ = CutAsync(); return; }
            if (operation.Key == Key.V) { e.Handled = true; _ = PasteAsync(); return; }
        }
        if (operation.Key is Key.Home or Key.End && (shortcut || !IsMultiline))
        {
            var selected = Selection;
            var anchor = _edit.Caret == selected.Start ? selected.End : selected.Start;
            if (shift && _selectionAnchorPosition is null)
                _selectionAnchorPosition = selected.Length == 0 ? CaretPosition :
                    new TextCaretPosition(anchor, anchor == selected.Start ? TextCaretAffinity.Downstream : TextCaretAffinity.Upstream);
            if (!shift) _selectionAnchorPosition = null;
        }
        switch (operation.Key)
        {
            case Key.Left:
            case Key.Right:
                _preferredCaretX = null;
                if (_navigation.Count == 0 && HasCurrentVisualNavigation())
                    MoveHorizontally(operation.Key == Key.Right, shift);
                else if (_navigation.Count == 0 && _usesLogicalNavigation)
                {
                    if (operation.Key == Key.Left) _edit.MoveLeft(shift); else _edit.MoveRight(shift);
                    _caretAffinity = operation.Key == Key.Left ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream;
                    _selectionAnchorPosition = null;
                }
                else _navigation.Enqueue((operation.Key, shift));
                break;
            case Key.Home when shortcut: _edit.MoveHome(shift); _caretAffinity = TextCaretAffinity.Downstream; _preferredCaretX = null; break;
            case Key.End when shortcut: _edit.MoveEnd(shift); _caretAffinity = TextCaretAffinity.Upstream; _preferredCaretX = null; break;
            case Key.Home when !IsMultiline: _edit.MoveHome(shift); _caretAffinity = TextCaretAffinity.Downstream; break;
            case Key.End when !IsMultiline: _edit.MoveEnd(shift); _caretAffinity = TextCaretAffinity.Upstream; break;
            case Key.Home: case Key.End: case Key.Up: case Key.Down: case Key.PageUp: case Key.PageDown:
                if (!IsMultiline) return;
                _navigation.Enqueue((operation.Key, shift)); break;
            case Key.Return when AcceptsReturn && !IsReadOnly:
                ApplyEdit(() => _edit.ReplaceSelection(NewLine)); e.Handled = true; return;
            case Key.Tab when AcceptsTab && !IsReadOnly && e.Modifiers == ModifierKeys.None:
                ApplyEdit(() => _edit.ReplaceSelection("\t")); e.Handled = true; return;
            case Key.Back when !IsReadOnly: ApplyEdit(_edit.DeleteBackward, Group(TextEditKind.Backspace)); e.Handled = true; return;
            case Key.Delete when !IsReadOnly: ApplyEdit(_edit.DeleteForward, Group(TextEditKind.Delete)); e.Handled = true; return;
            default: return;
        }
        _editingVersion++; _ensureCaretVisible = true;
        e.Handled = true; InvalidateVisual();
    }
    private bool _resolvingInput;

    // The layout provider is borrowed for this input only. LayoutEditor retains the same
    // layouts as paint, but never opens a drawing session or submits a frame here.
    private bool _contextHit;

    internal void PrepareContextMenu(Point? location)
    {
        Focus();
        if (IsDisposed) return;
        ResolvePendingInput();
        CancelSoftKeyboardComposition();
        if (_composition.Length != 0) OnTextComposition(new TextCompositionEventArgs(string.Empty));
        if (location is not { } point) return;
        _contextHit = true;
        _pendingPointer = point;
        try { ResolvePendingInput(); }
        finally { _contextHit = false; }
    }

    // A menu temporarily borrows focus. Observe the final destination instead
    // of committing when the menu opens, or losing the blur on deactivation.
    internal void AfterMenuFocus(EventHandler lost)
    {
        if (DrawingTree.GetVisualRoot(this) is not DrawingScene scene) return;
        GotFocus += Detach;
        Unloaded += Detach;
        scene.LostFocus += Departed;
        scene.InputFocusChanged += Changed;
        void Detach(object? sender, EventArgs args)
        {
            GotFocus -= Detach;
            Unloaded -= Detach;
            scene.LostFocus -= Departed;
            scene.InputFocusChanged -= Changed;
        }
        void Departed(object? sender, EventArgs args)
        {
            Detach(sender, args);
            if (!IsDisposed && !IsFocused) lost(this, args);
        }
        void Changed(object? sender, EventArgs args)
        {
            if (!HasOpenEditorMenu && scene.FocusedElement is { } next && !ReferenceEquals(next, this))
                Departed(sender, args);
        }
    }

    private bool KeepContextSelection(int hit)
        => _contextHit && _edit.Selection is { Length: > 0 } selection && hit >= selection.Start && hit <= selection.End;

    private void ResolvePendingInput()
    {
        if ((_navigation.Count == 0 && _pendingPointer is null) || IsDisposed || _resolvingInput) return;
        _resolvingInput = true;
        try
        {
            ITextLayoutProvider? provider = null;
            if (FindScene() is DrawingScene scene) scene.TryGetTextLayoutProvider(out provider);
            if (ContentWidth <= 0 || (provider is null && _visualLayout is not { IsCurrent: true }))
            {
                ResolveLogicalInput();
                return;
            }
            try { LayoutEditor(new InputLayoutContext(provider), null, null); }
            catch (LayoutUnavailableException) { ResolveLogicalInput(); }
        }
        finally { _resolvingInput = false; }
    }

    private sealed class LayoutUnavailableException : Exception { }

    private sealed class InputLayoutContext(ITextLayoutProvider? provider) : IMultilineTextGeometryContext
    {
        public TextLayout CreateTextLayout(TextLayoutRequest request)
        {
            if (provider is null) throw new LayoutUnavailableException();
            try { return provider.CreateTextLayout(request); }
            catch (NotSupportedException) { throw new LayoutUnavailableException(); }
        }

        private static ITextGeometry Geometry(TextLayout layout) =>
            layout.TryGetGeometry(out var geometry) && geometry is not null ? geometry : throw new LayoutUnavailableException();
        public Rect GetCaretBounds(TextLayout layout, int index) => GetCaretBounds(layout, new TextCaretPosition(index));
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => Geometry(layout).HitTestTextPosition(position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => Geometry(layout).HitTestPoint(point);
        public int HitTestTextPosition(TextLayout layout, Point point) => HitTestText(layout, point).Position.TextPosition;
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) =>
            Geometry(layout).HitTestTextRange(start, length);

        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => throw new NotSupportedException();
        public IDrawingState Save() => throw new NotSupportedException();
        public void ConcatTransform(DrawingTransform transform) => throw new NotSupportedException();
        public void ClipRectangle(Rect bounds) => throw new NotSupportedException();
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule) => throw new NotSupportedException();
        public void StrokePath(IDrawingPath path, Color color, double width) => throw new NotSupportedException();
        public void FillRectangle(Rect bounds, Color color) => throw new NotSupportedException();
        public void FillEllipse(Rect bounds, Color color) => throw new NotSupportedException();
        public void DrawLine(Point start, Point end, Color color, double width) => throw new NotSupportedException();
    }

    // Before the first surface is available there are no soft wraps or measured glyph edges.
    private void ResolveLogicalInput()
    {
        var value = Text;
        var lines = new List<(int Start, int End)>();
        var start = 0;
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] is not ('\r' or '\n')) continue;
            lines.Add((start, i));
            if (value[i] == '\r' && i + 1 < value.Length && value[i + 1] == '\n') i++;
            start = i + 1;
        }
        lines.Add((start, value.Length));
        var rowHeight = Math.Max(1, LineHeight ?? TextStyle.FontSize * 1.2);
        int Offset(int row, int column)
        {
            var line = lines[Clamp(row, 0, lines.Count - 1)];
            return SnapVisualBoundary(value, Math.Min(line.End, line.Start + Math.Max(0, column)));
        }
        int Hit(Point point) => Offset((int)Math.Floor((point.Y - ContentInset.Top + _scrollY) / rowHeight),
            (int)Math.Round((point.X - ContentInset.Left + _scroll) / Math.Max(1, TextStyle.FontSize * .5)));

        if (_pendingPointer is { } pointer)
        {
            if (_pendingPointerAnchor is { } first) _pointerSelectionAnchor = Hit(first);
            var target = Hit(pointer);
            if (!KeepContextSelection(target)) _edit.Select(_pointerSelectionAnchor ?? target, target);
            _pendingPointerAnchor = _pendingPointer = null;
            if (_pointerSelectionId is null) _pointerSelectionAnchor = null;
        }
        while (_navigation.Count > 0)
        {
            var (key, extend) = _navigation.Dequeue();
            if (key == Key.Left) { _edit.MoveLeft(extend); continue; }
            if (key == Key.Right) { _edit.MoveRight(extend); continue; }
            var row = lines.FindLastIndex(line => line.Start <= _edit.Caret);
            var step = key is Key.PageDown or Key.PageUp ? Math.Max(1, (int)Math.Round(ContentHeight / rowHeight)) : 1;
            var target = key switch
            {
                Key.Home => lines[row].Start,
                Key.End => lines[row].End,
                _ => Offset(row + (key is Key.Up or Key.PageUp ? -step : step), _edit.Caret - lines[row].Start)
            };
            var anchor = _edit.Caret == Selection.Start ? Selection.End : Selection.Start;
            _edit.Select(extend ? anchor : target, target);
            _caretAffinity = key == Key.End ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream;
        }
        _editingVersion++;
        _ensureCaretVisible = true;
    }


    private bool HasCurrentVisualNavigation()
    {
        var request = _visualLayout?.Request;
        var expectedAlignment = IsMultiline ? EffectiveTextAlignment : TextLayoutAlignment.Start;
        return _visualNavigation is not null && _visualLayout?.IsDisposed == false &&
            request is not null && request.Text == DisplayText(Text) && Equals(request.Style, TextStyle) &&
            request.Wrapping == Wrapping && request.Alignment == expectedAlignment &&
            request.Direction == EffectiveDirection && request.LineHeight == LineHeight && _navigationWidth == ContentWidth &&
            _pendingPointer is null;
    }

    private void MoveHorizontally(bool right, bool extend)
    {
        var current = CaretPosition;
        var selected = Selection;
        var anchor = _edit.Caret == selected.Start ? selected.End : selected.Start;
        var anchorPosition = _selectionAnchorPosition is { } retained && retained.TextPosition == anchor ? retained : (selected.Length == 0 ? current :
            new TextCaretPosition(anchor, anchor == selected.Start ? TextCaretAffinity.Downstream : TextCaretAffinity.Upstream));
        var target = !extend && selected.Length != 0 ? _visualNavigation!.Collapse(anchorPosition, current, right) :
            _visualNavigation!.Move(current, right);
        _selectionAnchorPosition = extend ? anchorPosition : null;
        _edit.Select(extend ? anchor : target.TextPosition, target.TextPosition);
        _caretAffinity = target.Affinity; _preferredCaretX = null;
        _ensureCaretVisible = true;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        // Hidden first instances can become visible with no root yet. The base
        // measurement owns template application and its appearance contributions.
        if (TemplateRoot is not null || Template is not null) _ = base.MeasureOverride(constraint);
        return new(Math.Min(160, constraint.Width), Math.Min(ApplyLineLimits(Math.Max(IsMultiline ? 80 : 24, TextStyle.FontSize * 1.6 + 8)), constraint.Height));
    }

    protected override bool DrawOwnBackground => false;
    internal void DrawTemplateContent(IDrawingContext context) => DrawTemplateContent(context, frame => DrawingTextBoxPainting.Paint(context, frame));
    private void DrawTemplateContent(IDrawingContext context, Action<IDrawingTextBoxPresentationFrame> paint, Func<bool>? isPresenterActive = null)
    {
        if (context is not ITextLayoutContext text)
            throw new NotSupportedException("DrawingTextBox requires measured text layout support.");
        LayoutEditor(text, paint, isPresenterActive, context);
    }

    private void LayoutEditor(ITextLayoutContext text, Action<IDrawingTextBoxPresentationFrame>? paint, Func<bool>? isPresenterActive, IDrawingContext? clipContext = null)
    {
        var selection = Selection;
        var visual = _composition.Length == 0 ? Text :
            Text.Remove(_compositionSource.Start, _compositionSource.Length)
                .Insert(_compositionSource.Start, _composition);
        var caretIndex = _composition.Length == 0 ? _edit.Caret : _compositionCaret;
        var rich = VisualRichText(visual);
        visual = DisplayText(visual);
        var available = ContentWidth;
        var height = Math.Max(0, LayoutRect.Height);
        var live = SnapshotTextLayouts.For(text) is null;
        var sample = RetainLayout(text, new TextLayoutRequest("Mg", TextStyle, lineHeight: LineHeight), ref _sampleLayout);
        var lineHeight = sample.Metrics.Size.Height;

        if (IsMultiline && text is not IMultilineTextGeometryContext)
            throw new NotSupportedException("Multiline DrawingTextBox requires native multiline text geometry.");
        var effectiveDirection = EffectiveDirection;
        var effectiveAlignment = EffectiveTextAlignment;
        var layoutWidth = Wrapping == TextLayoutWrapping.Wrap ? Math.Max(0.001, available) : double.PositiveInfinity;
        if (IsMultiline && Wrapping == TextLayoutWrapping.NoWrap && visual.Length != 0)
        {
            var intrinsic = RetainLayout(text, new TextLayoutRequest(visual, TextStyle,
                direction: effectiveDirection, lineHeight: LineHeight, language: Language, richText: rich, paragraphOptions: ParagraphOptions), ref _intrinsicLayout);
            layoutWidth = Math.Max(Math.Max(0.001, available), intrinsic.Metrics.Size.Width);
        }
        else if (live) { _intrinsicLayout?.Dispose(); _intrinsicLayout = null; }
        var visualLayout = visual.Length == 0 ? null : RetainLayout(text,
            new TextLayoutRequest(visual, TextStyle,
                new Size(layoutWidth, double.PositiveInfinity),
                Wrapping, IsMultiline ? effectiveAlignment : TextLayoutAlignment.Start,
                direction: effectiveDirection, lineHeight: LineHeight, language: Language, richText: rich, paragraphOptions: ParagraphOptions), ref _visualLayout);
        if (live && visual.Length == 0) { _visualLayout?.Dispose(); _visualLayout = null; }
        if (paint is null && visualLayout is not null && !visualLayout.TryGetGeometry(out _))
        {
            ResolveLogicalInput();
            return;
        }
        if (live)
        {
            _usesLogicalNavigation = text is not IMultilineTextGeometryContext;
            if (visualLayout is not null && text is IMultilineTextGeometryContext navigationGeometry &&
                IsFocused && _composition.Length == 0)
            {
                if (!ReferenceEquals(_navigationMetrics, visualLayout.Metrics))
                {
                    _visualNavigation = new TextVisualNavigation(navigationGeometry, visualLayout);
                    _navigationMetrics = visualLayout.Metrics;
                }
                _navigationWidth = ContentWidth;
            }
            else { _visualNavigation = null; _navigationMetrics = null; }
        }
        var visualWidth = SingleLineVisualWidth(visualLayout);
        var visualHeight = visualLayout?.Metrics.Size.Height ?? lineHeight;
        var y = AlignTextY(visualHeight);
        var x = IsMultiline ? ContentInset.Left : AlignTextX(available, visualWidth, visual);
        if (live)
        {
            _visualTextWidth = visualWidth;
            _visualTextHeight = visualHeight;
            UpdatePointerAutoScroll();

            // A pointer position is resolved against the same backend metrics used to paint this frame.
            if (PrepareTouchWord(text, visualLayout, x, y)) { selection = Selection; caretIndex = _edit.Caret; }
            if (_pendingPointer is { } pointer)
            {
                _pendingPointer = null;
                TextCaretPosition Hit(Point point) => HitTestPosition(text, visualLayout,
                    new Point(point.X - x + _scroll, point.Y - y + _scrollY));
                if (_pendingPointerAnchor is { } anchor)
                {
                    var anchorPosition = Hit(anchor);
                    _pointerSelectionAnchor = anchorPosition.TextPosition;
                    _selectionAnchorPosition = anchorPosition; _pendingPointerAnchor = null;
                }
                var position = Hit(pointer);
                var previousSelection = _edit.Selection;
                if (!KeepContextSelection(position.TextPosition))
                {
                    _edit.Select(_pointerSelectionAnchor ?? position.TextPosition, position.TextPosition);
                    _caretAffinity = position.Affinity;
                }
                if (_edit.Selection != previousSelection) _editingVersion++;
                if (_pointerSelectionId is null) _pointerSelectionAnchor = null;
                selection = Selection; caretIndex = _edit.Caret; _ensureCaretVisible = true;
            }
            if (visualLayout is not null && text is IMultilineTextGeometryContext geometry)
                while (_navigation.Count > 0)
                {
                    var navigation = _navigation.Dequeue();
                    if (navigation.Key is Key.Left or Key.Right)
                    {
                        MoveHorizontally(navigation.Key == Key.Right, navigation.Extend);
                        caretIndex = _edit.Caret; selection = Selection;
                        continue;
                    }
                    var current = geometry.GetCaretBounds(visualLayout, new TextCaretPosition(_edit.Caret, _caretAffinity));
                    var lineIndex = Enumerable.Range(0, visualLayout.Metrics.LineCount)
                        .First(index => Math.Abs(visualLayout.Metrics.Lines[index].Top - current.Y) < 0.001);
                    TextCaretPosition position;
                    if (navigation.Key is Key.Home or Key.End)
                    {
                        var line = visualLayout.Metrics.Lines[lineIndex];
                        position = navigation.Key == Key.Home ? new TextCaretPosition(line.TextStart) :
                            new TextCaretPosition(line.TextStart + line.TextLength, TextCaretAffinity.Upstream);
                        _preferredCaretX = null;
                    }
                    else
                    {
                        _preferredCaretX ??= current.X;
                        var step = navigation.Key is Key.Up or Key.PageUp ? -1 : 1;
                        var targetY = navigation.Key is Key.PageUp or Key.PageDown ? current.Y + current.Height / 2 + step * ContentHeight :
                            visualLayout.Metrics.Lines[Clamp(lineIndex + step, 0, visualLayout.Metrics.LineCount - 1)].Top + current.Height / 2;
                        position = geometry.HitTestText(visualLayout, new Point(_preferredCaretX.Value, targetY)).Position;
                    }
                    var selected = Selection;
                    var anchor = _edit.Caret == selected.Start ? selected.End : selected.Start;
                    if (navigation.Extend && _selectionAnchorPosition is null)
                        _selectionAnchorPosition = selected.Length == 0 ? CaretPosition :
                            new TextCaretPosition(anchor, anchor == selected.Start ? TextCaretAffinity.Downstream : TextCaretAffinity.Upstream);
                    if (!navigation.Extend) _selectionAnchorPosition = null;
                    _edit.Select(navigation.Extend ? anchor : position.TextPosition, position.TextPosition);
                    _caretAffinity = position.Affinity; caretIndex = _edit.Caret; selection = Selection;
                    _editingVersion++; _ensureCaretVisible = true;
                }
            // Legacy single-line contexts have no two-sided geometry. Preserve their
            // logical navigation; multiline contexts always use the visual snapshot.
            if (visualLayout is null || text is not IMultilineTextGeometryContext)
                while (_navigation.Count > 0)
                {
                    var navigation = _navigation.Dequeue();
                    if (navigation.Key == Key.Left) _edit.MoveLeft(navigation.Extend);
                    else if (navigation.Key == Key.Right) _edit.MoveRight(navigation.Extend);
                    _caretAffinity = navigation.Key == Key.Left ? TextCaretAffinity.Upstream : TextCaretAffinity.Downstream;
                    caretIndex = _edit.Caret; selection = Selection;
                }
        }
        var caret = CaretRect(text, visualLayout, visual, caretIndex, _caretAffinity, lineHeight);
        if (live)
        {
            var maxX = Math.Max(0, _visualTextWidth - available + 2);
            var maxY = IsMultiline ? Math.Max(0, _visualTextHeight - ContentHeight) : 0;
            void Reveal(Rect bounds)
            {
                var relativeX = x - ContentInset.Left + bounds.X;
                if (relativeX < _scroll) _scroll = relativeX;
                else if (relativeX + 2 > _scroll + available) _scroll = relativeX + 2 - available;
                if (IsMultiline)
                {
                    var relativeY = y - ContentInset.Top + bounds.Y;
                    if (relativeY < _scrollY) _scrollY = relativeY;
                    else if (relativeY + bounds.Height > _scrollY + ContentHeight) _scrollY = relativeY + bounds.Height - ContentHeight;
                }
            }
            if (_ensureCaretVisible) Reveal(caret);
            if (_semanticScrollTarget is { } target && _semanticScrollEditingVersion == _editingVersion)
                Reveal(CaretRect(text, visualLayout, visual, target, TextCaretAffinity.Downstream, lineHeight));
            _semanticScrollTarget = null;
            _scroll = Clamp(_scroll, 0, maxX); _scrollY = Clamp(_scrollY, 0, maxY);
            _ensureCaretVisible = false;
            if (paint is not null) SynchronizeScrollHostAfterDraw();
        }
        if (paint is null) return;
        x -= _scroll; y -= _scrollY;

        var visualSelection = _composition.Length == 0 ? selection :
            new TextSelection(Math.Min(_compositionAnchor, _compositionCaret),
                Math.Abs(_compositionAnchor - _compositionCaret));
        IReadOnlyList<Rect> selectedBounds = Array.Empty<Rect>();
        if (visualSelection.Length != 0 && (IsFocused || HasOpenEditorMenu || IsInactiveSelectionHighlightEnabled) && (SelectionBrush is not null || _touchSelection))
        {
            if (text is ITextRangeGeometryContext ranges && visualLayout is not null)
                selectedBounds = Array.AsReadOnly(ranges.GetTextRangeBounds(visualLayout, visualSelection.Start, visualSelection.Length)
                    .Select(bounds => bounds.Offset(x, y)).ToArray());
            else
            {
                var left = CaretX(text, visualLayout, visual, visualSelection.Start, TextStyle);
                var right = CaretX(text, visualLayout, visual, visualSelection.End, TextStyle);
                selectedBounds = Array.AsReadOnly(new[] { new Rect(x + Math.Min(left, right), y, Math.Abs(right - left), lineHeight) });
            }
        }
        TextLayout? placeholderLayout = null;
        var placeholderOrigin = new Point(x, y);
        if (visualLayout is null && !IsFocused && !string.IsNullOrEmpty(Placeholder) && PlaceholderBrush is not null)
        {
            var placeholderText = Placeholder!;
            var placeholderWidth = IsMultiline ? Math.Max(0.001, available) : double.PositiveInfinity;
            placeholderLayout = RetainLayout(text, new TextLayoutRequest(placeholderText, TextStyle,
                new Size(placeholderWidth, double.PositiveInfinity),
                IsMultiline ? Wrapping : TextLayoutWrapping.NoWrap,
                IsMultiline ? effectiveAlignment : TextLayoutAlignment.Start,
                direction: effectiveDirection, lineHeight: LineHeight), ref _placeholderLayout);
            placeholderOrigin = IsMultiline
                ? new Point(ContentInset.Left, y)
                : new Point(AlignTextX(available, SingleLineVisualWidth(placeholderLayout), placeholderText), y);
        }
        var clip = TextClipBounds(visualHeight);
        // The blinking caret keeps its place while it is not painted: native text input follows it.
        Rect? caretBounds = IsFocused ? ClipCaretToContent(new Rect(ClampCaretX(x + caret.X, available, visualWidth), y + caret.Y, 1, caret.Height), clip) : null;
        IReadOnlyList<Rect> compositionBounds = Array.Empty<Rect>();
        if (IsFocused && _composition.Length != 0 && Foreground is not null &&
            visualLayout is not null && text is ITextRangeGeometryContext compositionGeometry)
            compositionBounds = Array.AsReadOnly(compositionGeometry.GetTextRangeBounds(visualLayout, _compositionSource.Start, _composition.Length)
                .Select(segment => new Rect(x + segment.X, y + segment.Bottom - 1, segment.Width, 1)).ToArray());
        if (live && _caretBounds != caretBounds) { _caretBounds = caretBounds; if (IsFocused) InvalidateVisual(); }
        var version = _editingVersion;
        using var clipState = clipContext?.Save();
        clipContext?.ClipRectangle(clip);
        using (var frame = new TextPresentationFrame(text, visualLayout, placeholderLayout, visual,
            clip, new Point(x, y),
            placeholderOrigin, lineHeight, selectedBounds, compositionBounds, _caretHidden ? null : caretBounds, ResolveBrushPresentation(SelectionBrush), ResolveBrushPresentation(Foreground),
            ResolveBrushPresentation(CaretBrush), ResolveBrushPresentation(PlaceholderBrush), () => !IsDisposed && (isPresenterActive?.Invoke() ?? true) && _editingVersion == version &&
                (!live || ReferenceEquals(visualLayout, _visualLayout))) { SelectionForeground = ResolveBrushPresentation(SelectionForegroundBrush) })
            paint(frame);
        if (!live || IsDisposed || isPresenterActive?.Invoke() == false || _editingVersion != version || !ReferenceEquals(visualLayout, _visualLayout)) return;
        CaptureSemanticGeometry(text, visualLayout, visual, x, y, clip, height);
        DrawSelectionHandles(text, text, visualLayout, visual, x, y, lineHeight);
        UpdateTouchMagnifier(text, visualLayout, new Point(x, y), caretBounds, selectedBounds);
        PrepareTouchToolbar(selectedBounds, caretBounds);
    }
    private void CaptureSemanticGeometry(ITextLayoutContext text, TextLayout? layout, string visual,
        double x, double y, Rect clip, double height)
    {
        var composing = _composition.Length != 0;
        if ((composing ? _editingGeometry : _semanticGeometry) is { } current &&
            ReferenceEquals(_geometryMetrics, layout?.Metrics ?? _sampleLayout?.Metrics) && current.Text == visual && _geometryScroll == _scroll && Equals(_geometryFont, TextStyle) && _geometryOrigin.Equals(new Point(x, y)) &&
            current.ClipBounds.Equals(clip)) return;
        // Per-element native geometry queries are costly for unbounded pasted text. Value and
        // selection semantics stay available even when the retained geometry is intentionally absent.
        if (visual.Length > MaxRetainedGeometryTextLength ||
            visual.Length != 0 && (layout is null || text is not ITextRangeGeometryContext))
        { _semanticGeometry = _editingGeometry = null; return; }
        try
        {
            var starts = StringInfo.ParseCombiningCharacters(visual);
            var boundaries = new int[starts.Length + 1];
            Array.Copy(starts, boundaries, starts.Length);
            boundaries[^1] = visual.Length;
            var carets = new Rect[boundaries.Length];
            var elements = new IReadOnlyList<Rect>[starts.Length];
            for (var i = 0; i < boundaries.Length; i++)
            {
                var caret = layout is null ? new Rect(0, 0, 1, height) :
                    ((ITextRangeGeometryContext)text).GetCaretBounds(layout, boundaries[i]);
                carets[i] = caret.Offset(x, y);
                if (i < starts.Length)
                    elements[i] = ((ITextRangeGeometryContext)text)
                        .GetTextRangeBounds(layout!, boundaries[i], boundaries[i + 1] - boundaries[i])
                        .Select(rect => rect.Offset(x, y)).ToArray();
            }
            var captured = new DrawingSemanticTextGeometry(++_geometryVersion, visual,
                clip, boundaries, carets, elements);
            if (composing) { _editingGeometry = captured; _semanticGeometry = null; }
            else { _semanticGeometry = captured; _editingGeometry = null; }
            _geometryScroll = _scroll;
            _geometryOrigin = new Point(x, y);
            _geometryFont = TextStyle;
            _geometryMetrics = layout?.Metrics ?? _sampleLayout?.Metrics;
        }
        catch (NotSupportedException) { _semanticGeometry = _editingGeometry = null; }
    }
    private double CaretX(ITextLayoutContext context, TextLayout? layout,
        string visual, int position, FontDescriptor style)
        => layout is not null && context is ITextHitTestContext hitTest
            ? hitTest.GetCaretBounds(layout, SnapVisualBoundary(visual, position)).X
            : PrefixWidth(context, visual, position, style);
    private Rect CaretRect(ITextLayoutContext context, TextLayout? layout, string visual, int position, TextCaretAffinity affinity, double emptyHeight)
        => layout is not null && context is IMultilineTextGeometryContext multiline ? multiline.GetCaretBounds(layout, new TextCaretPosition(SnapVisualBoundary(visual, position), affinity)) :
            layout is not null && context is ITextHitTestContext hit ? hit.GetCaretBounds(layout, SnapVisualBoundary(visual, position)) :
            new Rect(PrefixWidth(context, visual, position, TextStyle), 0, 1, emptyHeight);
    private TextCaretPosition HitTestPosition(ITextLayoutContext context, TextLayout? layout, Point point)
    {
        if (layout is not null && context is IMultilineTextGeometryContext multiline) return multiline.HitTestText(layout, point).Position;
        if (layout is not null && context is ITextHitTestContext hitTest)
            return new TextCaretPosition(hitTest.HitTestTextPosition(layout, new Point(point.X, 0)));
        var boundaries = StringInfo.ParseCombiningCharacters(Text);
        var offsets = new int[boundaries.Length + 1];
        Array.Copy(boundaries, offsets, boundaries.Length);
        offsets[^1] = Text.Length;
        var low = 0; var high = offsets.Length - 1;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (PrefixWidth(context, Text, offsets[mid], TextStyle) < point.X) low = mid + 1;
            else high = mid;
        }
        if (low > 0 && Math.Abs(PrefixWidth(context, Text, offsets[low - 1], TextStyle) - point.X) <
            Math.Abs(PrefixWidth(context, Text, offsets[low], TextStyle) - point.X)) low--;
        return new TextCaretPosition(offsets[low]);
    }
    private static int SnapVisualBoundary(string text, int position)
    {
        if (position <= 0 || position >= text.Length) return position;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, position);
        return index >= 0 ? position : starts[Math.Max(0, ~index - 1)];
    }
    private static int SnapVisualBoundaryForward(string text, int position)
    {
        if (position <= 0 || position >= text.Length) return position;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, position);
        return index >= 0 ? position : ~index < starts.Length ? starts[~index] : text.Length;
    }
    private TextLayout? _sampleLayout, _visualLayout, _placeholderLayout, _intrinsicLayout;
    private string? _prefixText;
    private FontDescriptor? _prefixFont;
    private readonly Dictionary<int, double> _prefixWidths = new();
    private static TextLayout RetainLayout(ITextLayoutContext context, TextLayoutRequest request, ref TextLayout? slot)
    {
        if (SnapshotTextLayouts.For(context) is { } snapshot) return snapshot.Get(request);
        if (slot is { IsCurrent: true } && slot.Request.Equals(request)) return slot;
        var next = context.CreateTextLayout(request);
        var old = slot; slot = next;
        old?.Dispose();
        return next;
    }
    private double PrefixWidth(ITextLayoutContext context, string text, int length, FontDescriptor style)
    {
        if (length <= 0) return 0;
        if (_prefixText != text || !Equals(_prefixFont, style))
        { _prefixText = text; _prefixFont = style; _prefixWidths.Clear(); }
        if (_prefixWidths.TryGetValue(length, out var width)) return width;
        using var layout = context.CreateTextLayout(new TextLayoutRequest(text.Substring(0, length), style));
        width = layout.Metrics.Size.Width;
        if (_prefixWidths.Count >= 512) _prefixWidths.Clear();
        _prefixWidths[length] = width;
        return width;
    }
    protected override void OnReleaseDrawingResources()
    {
        EndTouchSelection();
        CancelPointerSelection(); _caretBounds = null; _semanticGeometry = _editingGeometry = null;
        _visualNavigation = null; _navigationMetrics = null; _selectionAnchorPosition = null;
        _usesLogicalNavigation = false;
        _geometryMetrics = null; _semanticScrollTarget = null; _scroll = _scrollY = 0; _navigation.Clear();
        var sample = _sampleLayout; var visual = _visualLayout; var placeholder = _placeholderLayout; var intrinsic = _intrinsicLayout;
        _sampleLayout = _visualLayout = _placeholderLayout = _intrinsicLayout = null;
        _prefixText = null; _prefixFont = null; _prefixWidths.Clear();
        var batch = new DrawingNotificationBatch();
        batch.Run(() => sample?.Dispose()); batch.Run(() => visual?.Dispose()); batch.Run(() => placeholder?.Dispose()); batch.Run(() => intrinsic?.Dispose());
        batch.ThrowIfAny();
    }
}
