using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using ITextBoxHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="ITextBox"/> handler backed by an ArkUI TextInput node.
/// Guards native text callbacks with a value-equality check (first line of loop prevention;
/// Core's gate is the second line). Also implements <see cref="IKeyboardCompositionSource"/>
/// and <see cref="ISoftKeyboardController"/> for HarmonyOS IME (libohinputmethod.so).
/// </summary>
public class TextBoxHandler : ViewHandler<ITextBox, PlatformView<OhosArkUINode>>,
    ITextBoxHandler, IBackgroundSetter, IForegroundSetter, IKeyboardCompositionSource, ISoftKeyboardController, IFocusSetter, IClipBoundsSetter, NativeTextTheme.ITarget, INativeThemeScope
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);
    void IClipBoundsSetter.SetClipToBounds(bool clip) => PlatformView.View?.SetClipToBounds(clip);

    private CharacterCasing _casing;
    private (int Start, int Length) _replacement;
    private string? _beforeComposition;
    private string? _lastReportedText;
    private (bool Password, TextInputContentType Type, TextInputReturnKey Key, bool Keyboard)? _options;
    private bool _isComposing;
    private bool? _requestedSoftKeyboardVisible;
    private Color? _explicitForeground;
    private NativeTextTheme? _theme;
    private ThemeVariant? _scope;
    private Color? _placeholderColor;
    private Color? _explicitBackground;
    // The system draws the background for the variant of the application. Once an area had another one, it is written.
    private bool _ownsBackground;

    public TextBoxHandler() : base(TextBoxMapper, TextBoxCommandMapper) { }

    public bool IsComposing => _isComposing;
    private OhosArkUINode? ConnectedNode => ((ViewHandler)this).PlatformView?.View as OhosArkUINode;
    public SoftKeyboardCapabilities SoftKeyboardCapabilities =>
        ConnectedNode?.NativeBackend != null ? SoftKeyboardCapabilities.Show | SoftKeyboardCapabilities.HideKeepingFocus
            : SoftKeyboardCapabilities.None;

    public SoftKeyboardResult SetSoftKeyboardVisible(bool visible)
    {
        if (ConnectedNode is not { } node) return SoftKeyboardResult.NoFocusedEditor;
        if (node.NativeBackend is not { } backend) return SoftKeyboardResult.Unsupported;
        if (!node.IsFocused) return SoftKeyboardResult.NoFocusedEditor;
        if (node.IsReadOnly || !backend.SetEditing(node.NativeHandle, visible)) return SoftKeyboardResult.Rejected;
        _requestedSoftKeyboardVisible = visible;
        return SoftKeyboardResult.Submitted;
    }

    public void ResetSoftKeyboardPolicy() => _requestedSoftKeyboardVisible = null;
    internal bool? RequestedSoftKeyboardVisible => _requestedSoftKeyboardVisible;

    public void SetBackground(Brush? brush)
    {
        _explicitBackground = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        ApplyTheme();
    }

    public void SetForeground(Color? color)
    {
        _explicitForeground = color;
        ApplyTheme();
    }

    void NativeTextTheme.ITarget.ApplyTheme() => ApplyTheme();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
    {
        _scope = variant;
        _ownsBackground |= variant is not null;
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        if (ConnectedNode is not { } node) return;
        var colors = NativeTextTheme.Colors(_scope);
        node.SetForegroundColor(_explicitForeground ?? colors.Text);
        node.SetBackgroundColor(_explicitBackground ?? (_ownsBackground ? colors.Input : null));
        if (_placeholderColor == colors.Placeholder) return;
        _placeholderColor = colors.Placeholder;
        node.NativeBackend?.SetPlaceholderColor(node.NativeHandle, colors.Placeholder);
    }

    public static IPropertyMapper<ITextBox, ITextBoxHandler> TextBoxMapper =
        new PropertyMapper<ITextBox, ITextBoxHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITextInputCasing.CharacterCasing)] = static (handler, view) =>
            {
                if (handler is TextBoxHandler owner)
                    owner._casing = (view as ITextInputCasing)?.CharacterCasing ?? CharacterCasing.Normal;
            },
            [nameof(ITextBox.Text)] = MapText,
            [nameof(ITextBox.Placeholder)] = MapPlaceholder,
            [nameof(ITextBox.IsReadOnly)] = MapInputOptions,
            [nameof(ITextBox.IsPassword)] = MapInputOptions,
            [nameof(ITextInputKeyboardOptions.ReturnKey)] = MapInputOptions,
            [nameof(ITextInputReturnCommandSource.ReturnCommand)] = MapInputOptions,
            [nameof(ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapInputOptions,
            [nameof(ITextInputContentOptions.ContentType)] = MapInputOptions,
            [nameof(ITextInputMethodOptions.IsInputMethodEnabled)] = MapInputOptions,
            [nameof(ITextBox.MaxLength)] = MapMaxLength,
            [nameof(ITextBox.TextAlignment)] = MapTextAlignment,
            [nameof(ITextBox.TextStyle)] = MapTextStyle,
            [nameof(ITextBox.Foreground)] = ForegroundMapping.Map,
        };

    public static ICommandMapper<ITextBox, ITextBoxHandler> TextBoxCommandMapper =
        new CommandMapper<ITextBox, ITextBoxHandler>(MxuiPlatformCommands.Default)
        {
            [SoftwareTextInputRequest.Command] = MapSoftwareInput,
        };

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.TextInput);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _lastReportedText = virtualView.Text ?? string.Empty;
        var node = platformView.View!;
        node.NativeTextChanged += RaiseNativeTextChanged;
        node.NativeSelectionChanged += OnSelectionChanged;
        node.NativeSubmitted += OnSubmitted;
        node.NativeCompositionChanged += SetCompositionState;
        node.NativeFocusChanged += OnFocusChanged;
        _explicitForeground = virtualView.Foreground;
        ApplyTheme();
        _theme = NativeTextTheme.Follow(this);
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<OhosArkUINode> platformView)
    {
        var node = platformView.View!;
        node.NativeTextChanged -= RaiseNativeTextChanged;
        node.NativeSelectionChanged -= OnSelectionChanged;
        node.NativeSubmitted -= OnSubmitted;
        node.NativeCompositionChanged -= SetCompositionState;
        node.NativeFocusChanged -= OnFocusChanged;
        _theme?.Dispose();
        _theme = null;
        _scope = null;
        _placeholderColor = null;
        _explicitBackground = null;
        _ownsBackground = false;
        _isComposing = false;
        _requestedSoftKeyboardVisible = null;
        _lastReportedText = null;
        _beforeComposition = null;
        _replacement = default;
        _options = null;
    }

    private void OnSelectionChanged()
    {
        if (!_isComposing && ConnectedNode is { NativeBackend: { } backend } node)
        {
            var range = backend.GetSelection(node.NativeHandle, node.Text?.Length ?? 0);
            _replacement = (Math.Min(range.Start, range.End), Math.Abs(range.End - range.Start));
        }
        VirtualView.OnSelectionChanged();
    }
    private void OnSubmitted()
    {
        if (!_isComposing && VirtualView is ITextInputActionTarget target)
            target.PerformTextInputAction(TextInputReturnKey.Default);
    }

    private void OnFocusChanged(bool focused)
    {
        if (focused)
        {
            if (ConnectedNode is { IsReadOnly: true } node) node.NativeBackend?.SetEditing(node.NativeHandle, false);
            return;
        }
        _isComposing = false;
        ResetSoftKeyboardPolicy();
    }

    /// <summary>Updates IME composition state from the ArkUI/libohinputmethod bridge.</summary>
    public void SetCompositionState(bool isComposing) => _isComposing = isComposing;

    /// <summary>
    /// Forwards a native text change event to <see cref="ITextBox.OnTextChanged"/>.
    /// Suppresses echo notifications when the text matches the last programmatically applied value.
    /// </summary>
    public void RaiseNativeTextChanged(string? newText)
    {
        if (ConnectedNode is not { } node || ((ViewHandler)this).VirtualView is not ITextBox view) return;
        newText ??= string.Empty;
        if (_beforeComposition is null && string.Equals(_lastReportedText, newText, StringComparison.Ordinal)) return;

        // Native edits already changed the editor. Echoing SetText here would
        // move its caret and cancel the input method's selection.
        node.AcceptText(newText);
        if (view.IsReadOnly || (view.MaxLength > 0 && newText.Length > view.MaxLength &&
            !IsDeletion(view.Text ?? string.Empty, newText)))
        {
            node.SetText(view.Text);
            return;
        }
        var previous = _beforeComposition ?? _lastReportedText ?? string.Empty;
        var original = newText;
        var selected = _replacement;
        if (_isComposing) _beforeComposition ??= previous;
        else { _beforeComposition = null; _replacement = default; }
        if (!view.IsPassword && _casing != CharacterCasing.Normal)
        {
            var backend = node.NativeBackend;
            var selection = backend?.GetSelection(node.NativeHandle, newText.Length);
            if (TextCasing.ConvertedEdit(previous, newText, selected, selection?.Start ?? newText.Length, _casing) is { } edit)
                newText = newText.Remove(edit.Start, edit.Value.Length).Insert(edit.Start, edit.Value);
            if (!_isComposing && original != newText)
            {
                _lastReportedText = newText;
                node.SetText(newText);
                if (selection is { } range) backend!.SetSelection(node.NativeHandle, range.Start, range.End);
            }
        }
        _lastReportedText = newText;
        if (view.Text == newText) return;
        view.OnTextChanged(new TextChangedEventArgs(newText));
    }

    // A programmatically supplied value may already exceed a newly reduced
    // limit. Permit removal of a contiguous span so the user can edit it down.
    private static bool IsDeletion(string previous, string next)
    {
        if (previous.Length <= next.Length) return false;
        int prefix = 0;
        while (prefix < next.Length && previous[prefix] == next[prefix]) prefix++;
        return previous.AsSpan(prefix + previous.Length - next.Length).SequenceEqual(next.AsSpan(prefix));
    }

    private static void MapText(ITextBoxHandler handler, ITextBox virtualView)
    {
        if (handler is TextBoxHandler tb)
        {
            if (tb._isComposing && tb._lastReportedText == virtualView.Text) return;
            tb._beforeComposition = null;
            tb._replacement = default;
            tb._lastReportedText = virtualView.Text ?? string.Empty;
        }
        handler.PlatformView?.View?.SetText(virtualView.Text);
    }

    private static void MapPlaceholder(ITextBoxHandler handler, ITextBox virtualView)
        => handler.PlatformView?.View?.SetPlaceholder(virtualView.Placeholder);

    private static void MapInputOptions(ITextBoxHandler handler, ITextBox view)
    {
        if (handler.PlatformView?.View is not { } node) return;
        var options = view as ITextInputKeyboardOptions;
        node.SetReadOnly(view.IsReadOnly);
        node.SetPassword(view.IsPassword);
        var type = TextInputMethod.DirectInputFor(view);
        var key = options?.ReturnKey ?? TextInputReturnKey.Default;
        var keyboard = !view.IsReadOnly && options?.UseSystemSoftKeyboard != false;
        if (handler is TextBoxHandler editor)
        {
            var next = (view.IsPassword, type, key, keyboard);
            if (editor._options == next) return;
            editor._options = next;
        }
        node.NativeBackend?.ConfigureInput(node.NativeHandle, view.IsPassword, type, key, keyboard);
    }

    private static void MapSoftwareInput(ITextBoxHandler handler, ITextBox view, object? args)
    {
        if (args is not SoftwareTextInputRequest request || handler.PlatformView?.View is not { } node ||
            node.NativeBackend is not { } backend) return;
        var text = view.Text ?? string.Empty;
        var range = backend.GetSelection(node.NativeHandle, text.Length);
        request.Apply(view, text, range.Start, range.End, (value, start, end) =>
        {
            node.SetText(value);
            backend.SetSelection(node.NativeHandle, start, end);
        });
    }

    private static void MapMaxLength(ITextBoxHandler handler, ITextBox virtualView)
        => handler.PlatformView?.View?.SetMaxLength(virtualView.MaxLength);

    private static void MapTextAlignment(ITextBoxHandler handler, ITextBox virtualView)
        => handler.PlatformView?.View?.SetTextAlignment(virtualView.TextAlignment);

    private static void MapTextStyle(ITextBoxHandler handler, ITextBox virtualView)
        => handler.PlatformView?.View?.SetTextStyle(virtualView.TextStyle);
}
