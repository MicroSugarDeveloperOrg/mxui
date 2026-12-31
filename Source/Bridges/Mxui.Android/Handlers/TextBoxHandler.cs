using Android.Text;
using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using AView = global::Android.Views.View;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Android.Widget.EditText>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="ITextBox"/> 的 Android 落地：宿主 <see cref="EditText"/>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Text/Hint（占位）/密码（InputType）/MaxLength（LengthFilter）/对齐（Gravity）/
/// 字体/颜色全有原生表达；<b>ReadOnly 走 <c>KeyListener = null</c></b> ⚠️ ——
/// 输入被拦截但控件仍可聚焦可选中复制，恰好是 Core "只读 ≠ 禁用"想要的语义
///（比 iOS 的 Enabled=false 干净）。
/// </para>
///
/// <para>
/// <b>三处"覆盖前留底"</b>（与 TextBlockHandler/ButtonHandler 同一模式）：
/// KeyListener / InputType / InputFilters 出生时是主题给的默认值，撤下干预时
/// 必须原样还回，不能猜。
/// </para>
///
/// <para>
/// <b>TextChanged 双层防回环</b>：TextWatcher 对程序化 setText 同样回调，
/// 上报前先做桥侧值比较（WinForms 侧同一注释）；Core 侧闸门是第二道兜底。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<EditText>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.IKeyboardCompositionSource, Input.ISoftKeyboardController, INativeThemeScope
{
    public Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => Input.SoftKeyboardCapabilities.Show | Input.SoftKeyboardCapabilities.HideKeepingFocus;
    public Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible) => PlatformView?.View is { } view ? AndroidSoftKeyboard.Request(view, visible) : Input.SoftKeyboardResult.NoFocusedEditor;
    public void ResetSoftKeyboardPolicy() { if (PlatformView?.View is { } view) AndroidSoftKeyboard.Reset(view); }
    private void SoftKeyboardFocusLost(object? sender, EventArgs args) => ResetSoftKeyboardPolicy();
    public bool IsComposing => PlatformView?.View?.EditableText is { } text &&
        global::Android.Views.InputMethods.BaseInputConnection.GetComposingSpanStart(text) >= 0;
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }
    IDisposable? _nativeTheme;
    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
        => (_nativeTheme as INativeThemeScope)?.SetThemeScope(variant);

    global::Android.Content.Res.ColorStateList? _originalBackgroundTint;

    // 字体/前景/背景留底（照抄 TextBlockHandler：主题给的是主题的一部分，"不干预"要原样还回）。
    global::Android.Graphics.Typeface? _originalTypeface;
    float _originalTextSize;
    bool _capturedFont;
    bool _hasFont;

    global::Android.Content.Res.ColorStateList? _originalTextColors;
    int _originalTextColor;
    bool _capturedTextColors;
    bool _hasForeground;
    Color _appliedForegroundColor;

    global::Android.Graphics.Drawables.Drawable? _originalBackground;
    bool _capturedOriginalBackground;
    bool _hasBackground;
    global::Android.Graphics.Color _appliedBackgroundColor;

    // 只读/密码/MaxLength 的"覆盖前留底"（本 handler 特有 —— TextView 是静态控件没有这三样）。
    global::Android.Text.Method.IKeyListener? _originalKeyListener;
    bool _capturedKeyListener;
    global::Android.Text.InputTypes _originalInputType;
    bool _capturedInputType;
    global::Android.Text.IInputFilter[]? _originalFilters;
    bool _capturedFilters;

    // TextWatcher 桥（自己持有，Disconnect 时摘除 —— Wasm 侧 On/Off 同一条注释）。
    TextWatcherBridge? _watcher;

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapIsPassword,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapIsPassword,
        [nameof(Input.ITextInputCasing.CharacterCasing)] = MapMaxLength,
        [nameof(ITextBox.MaxLength)] = MapMaxLength,
        [nameof(ITextBox.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBox.TextStyle)] = MapTextStyle,

        // 前景键在本桥自己的 TextBoxMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(ITextBox.Foreground)] = ForegroundMapping.Map,

        [nameof(ITextBox.Width)] = MapWidth,
        [nameof(ITextBox.Height)] = MapHeight,
    };

    // 上游是平台级 mapper（SetFrame 在里面，含安全区换算）—— TextBlockHandler 同款。
    public static ICommandMapper<ITextBox, ITextBoxHander> TextBoxCommandMapper = new CommandMapper<ITextBox, ITextBoxHander>(MxuiPlatformCommands.Default)
    {
        [TextBoxEditRequest.Command] = MapTextBoxEdit,
        [Input.SoftwareTextInputRequest.Command] = MapSoftwareTextInput,
    };

    protected override PlatformView<EditText> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var editText = new NativeEditor(context);
        // ITextBox is single-line. Android's default EditText is multiline and
        // reserves vertical theme padding that clips glyphs in a 32-DIP slot.
        editText.SetSingleLine(true);
        ResetVerticalPadding(editText);
        return new PlatformView<EditText>(editText, nint.Zero, editText.Dispose);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<EditText> platformView)
    {
        virtualView.LostFocus += SoftKeyboardFocusLost;
        if (platformView.View is not { } editText) return;
        if (editText is NativeEditor native) native.Owner = this;
        editText.EditorAction += KeyboardEditorAction;

        _watcher = new TextWatcherBridge(this);
        editText.AddTextChangedListener(_watcher);
        _nativeTheme = AndroidNativeAppearance.BindText(editText, defaults => {
            _originalBackground = defaults.Background; _originalBackgroundTint = defaults.BackgroundTint; _capturedOriginalBackground = true;
            _originalTextColors = defaults.Text; _originalTextColor = defaults.TextColor; _capturedTextColors = true;
            if (!_hasBackground)
            {
                AndroidNativeAppearance.ApplyBackground(editText, defaults.Background, defaults.BackgroundTint);
                ResetVerticalPadding(editText);
            }
            if (!_hasForeground) editText.SetTextColor(defaults.Text);
            if (defaults.Hint is { } hint) editText.SetHintTextColor(hint);
        });
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<EditText> platformView)
    {
        virtualView.LostFocus -= SoftKeyboardFocusLost; ResetSoftKeyboardPolicy();
        if (platformView.View is { } keyboardEditor)
        {
            if (keyboardEditor is NativeEditor native) native.Owner = null;
            keyboardEditor.EditorAction -= KeyboardEditorAction;
        }
        _nativeTheme?.Dispose(); _nativeTheme = null; _originalBackgroundTint = null;
        if (platformView.View is { } editText && _watcher is not null)
            editText.RemoveTextChangedListener(_watcher);
        _watcher = null;

        // handler 会被复用而平台视图会被 Dispose 重建，记账全部归零（TextBlockHandler 同一条注释）。
        _originalTypeface = null;
        _originalTextSize = default;
        _capturedFont = false;
        _hasFont = false;

        _originalBackground = null;
        _capturedOriginalBackground = false;
        _hasBackground = false;
        _appliedBackgroundColor = default;

        _originalTextColors = null;
        _originalTextColor = default;
        _capturedTextColors = false;
        _hasForeground = false;
        _appliedForegroundColor = default;

        _originalKeyListener = null;
        _capturedKeyListener = false;
        _originalInputType = default;
        _capturedInputType = false;
        _originalFilters = null;
        _capturedFilters = false;
    }

    // TextWatcher 的唯一消费点：AfterTextChanged 里做值比较后上报。
    // OnTextChanged 的值比较是防回环闸门（程序化 setText 也回调，见类型注释）。
    void OnEditTextChanged()
    {
        if (PlatformView?.View is not { } editText) return;
        if (VirtualView is not ITextBox textBoxView) return;
        var text = editText.Text ?? string.Empty;
        // Project only the IME span into the model. Mutating the Editable here
        // would end composition and register a second undo operation.
        if (editText is NativeEditor editor && !textBoxView.IsPassword &&
            (editor.Casing != CharacterCasing.Normal || editor.OriginalRegion.HasValue) &&
            editor.EditableText is { } buffer)
        {
            int start = global::Android.Views.InputMethods.BaseInputConnection.GetComposingSpanStart(buffer);
            int end = global::Android.Views.InputMethods.BaseInputConnection.GetComposingSpanEnd(buffer);
            if (start >= 0 && end > start && end <= text.Length)
                text = text[..start] + editor.ConvertInput(start, text[start..end]) + text[end..];
            else editor.OriginalRegion = null;
        }
        if (text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(text, editText, EventArgs.Empty));
    }

    sealed class TextWatcherBridge(TextBoxHandler owner) : Java.Lang.Object, ITextWatcher
    {
        // ⚠️ ICharSequence 必须全限定 Java.Lang（Android.Text 不导出这个名字）；
        // IEditable 反之是 Android.Text 的（顶上已 using），全限定反而不存在。
        public void BeforeTextChanged(Java.Lang.ICharSequence? s, int start, int count, int after) { }
        public void OnTextChanged(Java.Lang.ICharSequence? s, int start, int before, int count) { }
        public void AfterTextChanged(IEditable? s) => owner.OnEditTextChanged();
    }

    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } editText) return;

        // 第一次进来先留底：此刻的 Background 还是主题给的那一份（TextBlockHandler 同一条注释）。
        if (!_capturedOriginalBackground)
        {
            _originalBackground = editText.Background;
            _originalBackgroundTint = editText.BackgroundTintList;
            _capturedOriginalBackground = true;
        }

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasBackground) return;
            _hasBackground = false;
            AndroidNativeAppearance.ApplyBackground(editText, _originalBackground, _originalBackgroundTint);
            ResetVerticalPadding(editText);
            return;
        }

        var color = new global::Android.Graphics.Color(c.R, c.G, c.B, c.A);
        if (_hasBackground && _appliedBackgroundColor == color) return;

        _hasBackground = true;
        if (editText.BackgroundTintList is not null) editText.BackgroundTintList = null;
        _appliedBackgroundColor = color;
        editText.Background = new global::Android.Graphics.Drawables.ColorDrawable(color);
        ResetVerticalPadding(editText);
    }

    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } editText) return;

        if (!_capturedTextColors)
        {
            _originalTextColors = editText.TextColors;
            _originalTextColor = editText.CurrentTextColor;
            _capturedTextColors = true;
        }

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;

            if (_originalTextColors is not null) editText.SetTextColor(_originalTextColors);
            else editText.SetTextColor(new global::Android.Graphics.Color(_originalTextColor));
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        editText.SetTextColor(new global::Android.Graphics.Color(c.R, c.G, c.B, c.A));
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (editText.Text != text) editText.Text = text;
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;
        var hint = virtualView.Placeholder ?? string.Empty;
        if (editText.Hint != hint) editText.Hint = hint;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;

        var handler = (TextBoxHandler)viewHandler;
        if (!handler._capturedKeyListener)
        {
            handler._originalKeyListener = editText.KeyListener;
            handler._capturedKeyListener = true;
        }

        if (virtualView.IsReadOnly)
        {
            if (editText.KeyListener is not null) editText.KeyListener = null!;
        }
        else
        {
            if (editText.KeyListener is null && handler._originalKeyListener is { } listener)
                editText.KeyListener = listener;
        }
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;

        var handler = (TextBoxHandler)viewHandler;
        if (!handler._capturedInputType)
        {
            handler._originalInputType = editText.InputType;
            handler._capturedInputType = true;
        }

        // Standard TextInputContentType picks the keyboard; a plain Normal editor keeps the theme's own input type.
        var content = Input.TextInputMethod.DirectInputFor(virtualView);
        var inputType = content != Input.TextInputContentType.Normal
            ? AndroidTextInputContent.For(content, virtualView.IsPassword, (handler._originalInputType & InputTypes.TextFlagMultiLine) != 0)
            : virtualView.IsPassword
            ? InputTypes.ClassText | InputTypes.TextVariationPassword
            : handler._originalInputType;
        if (editText.InputType != inputType) editText.InputType = inputType;
        // Standard InputMethod.IsInputMethodEnabled: ask the keyboard for ASCII input.
        var forceAscii = (int)global::Android.Views.InputMethods.ImeFlags.ForceAscii;
        var imeOptions = (global::Android.Views.InputMethods.ImeAction)(Input.TextInputMethod.IsEnabled(virtualView) ? (int)editText.ImeOptions & ~forceAscii : (int)editText.ImeOptions | forceAscii);
        if (editText.ImeOptions != imeOptions) editText.ImeOptions = imeOptions;
    }

    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;

        var handler = (TextBoxHandler)viewHandler;
        if (!handler._capturedFilters)
        {
            // 绑定形态：getter 是 GetFilters() 方法（Java 的 getTextFilters 无对应属性位）。
            handler._originalFilters = editText.GetFilters();
            handler._capturedFilters = true;
        }

        var filters = new List<IInputFilter>();
        if (editText is NativeEditor native)
        {
            native.Casing = (virtualView as Input.ITextInputCasing)?.CharacterCasing ?? CharacterCasing.Normal;
            if (native.Casing != CharacterCasing.Normal)
                filters.Add(new CaseFilter(native));
        }
        if (virtualView.MaxLength > 0)
            filters.Add(new InputFilterLengthFilter(virtualView.MaxLength));
        else if (handler._originalFilters is { } original)
            filters.AddRange(original);
        editText.SetFilters(filters.ToArray());
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;

        // Gravity 的 Start/End 是逻辑口径（RTL 下 Start = 右），与 TextBlockHandler 同一条注释。
        var gravity = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => GravityFlags.CenterHorizontal,
            TextLayoutAlignment.End => GravityFlags.End,
            _ => GravityFlags.Start,
        };
        gravity |= GravityFlags.CenterVertical;
        if (editText.Gravity != gravity) editText.Gravity = gravity;
    }

    /// <summary>
    /// 字体落地：与 <see cref="TextBlockHandler.MapTextStyle"/> 逐行同构
    ///（族名 → Typeface.Create、字号 → ComplexUnitType.Px、默认实例还回主题字体）。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;

        var handler = (TextBoxHandler)viewHandler;
        if (!handler._capturedFont)
        {
            handler._originalTypeface = editText.Typeface;
            handler._originalTextSize = editText.TextSize;
            handler._capturedFont = true;
        }

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            if (!handler._hasFont) return;
            handler._hasFont = false;
            if (handler._originalTypeface is not null) editText.Typeface = handler._originalTypeface;
            editText.SetTextSize(global::Android.Util.ComplexUnitType.Px, handler._originalTextSize);
            return;
        }

        var typefaceStyle = (style.Weight == FontWeight.Bold, style.Style == FontStyle.Italic) switch
        {
            (true, true) => global::Android.Graphics.TypefaceStyle.BoldItalic,
            (true, false) => global::Android.Graphics.TypefaceStyle.Bold,
            (false, true) => global::Android.Graphics.TypefaceStyle.Italic,
            _ => global::Android.Graphics.TypefaceStyle.Normal,
        };
        editText.Typeface = AndroidFonts.Create(style);
        editText.SetTextSize(global::Android.Util.ComplexUnitType.Px, Dpi.ToPx(style.FontSize, editText));
        handler._hasFont = true;
    }

    // 注意：Width / Height 的"最终落点"是 SetFrame（见 MxuiPlatformCommands），
    // 这两个映射只在 SetFrame 尚未跑过时提供初值 —— 因此也必须做同样的密度换算，
    // 且必须新建 LayoutParameters 整体赋值（就地改字段不会触发 setLayoutParams）。
    // 逐条理由与 ButtonHandler.MapWidth/MapHeight 的注释一致，不在这里重复。
    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;
        ApplyWidth(editText, virtualView.Width);
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editText = GetEditText(viewHandler);
        if (editText is null) return;
        ApplyHeight(editText, virtualView.Height);
    }

    static void ApplyWidth(AView view, double logicalWidth)
    {
        int w = Dpi.ToPx(logicalWidth, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumWidth(w);
            return;
        }
        if (lp.Width == w) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Width = w },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Width = w },
            _ => new ViewGroup.LayoutParams(w, lp.Height),
        };
    }

    static void ApplyHeight(AView view, double logicalHeight)
    {
        int h = Dpi.ToPx(logicalHeight, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumHeight(h);
            return;
        }
        if (lp.Height == h) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Height = h },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Height = h },
            _ => new ViewGroup.LayoutParams(lp.Width, h),
        };
    }

    // Replacing a theme/background Drawable restores its native padding. Keep
    // the single-line content slot usable after theme and local brush changes.
    private static void ResetVerticalPadding(EditText view)
        => view.SetPadding(view.PaddingLeft, 0, view.PaddingRight, 0);

    static EditText? GetEditText(ITextBoxHander? handler)
        => handler?.PlatformView?.View as EditText;
}
