using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.TextBox>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="ITextBox"/> 的 WinUI 落地：宿主 <see cref="Microsoft.UI.Xaml.Controls.TextBox"/>（单行）。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Text/Placeholder/ReadOnly/MaxLength/对齐/字体/颜色/背景全有原生表达；
/// <b>IsPassword 降级</b> —— 投影面里 <c>IsPassword</c>/<c>PasswordChar</c> 都在
/// <c>PasswordBox</c> 上（那是另一个控件类型），无法按属性动态切换宿主；
/// Core 侧仍持有该值，换平台即生效。
/// </para>
///
/// <para>
/// <b>TextChanged 的双层防回环</b>（契约见 <see cref="ITextBox"/>）：
/// 桥侧值比较（本文件）+ Core 侧闸门（<c>TextBox.OnTextChanged</c>），
/// 与 WinForms 侧同一套姿势 —— 程序化写 Text 也会触发 <c>TextChanged</c>，
/// 上报前先比较。
/// </para>
///
/// <para>
/// <b>单位是 DIP</b>：Width/FontSize 等收逻辑像素，无换算（TextBlockHandler 同例）。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<TextBox>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.IKeyboardCompositionSource, Input.ISoftKeyboardController
{
    private nint KeyboardWindow => WinUISoftKeyboard.WindowFor(PlatformView?.View?.XamlRoot);
    public Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => Platform.WindowsInputPane.Capabilities(KeyboardWindow);
    public Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible) => PlatformView?.View is { FocusState: not FocusState.Unfocused } ? Platform.WindowsInputPane.Request(KeyboardWindow, visible) : Input.SoftKeyboardResult.NoFocusedEditor;
    public void ResetSoftKeyboardPolicy() { }
    public bool IsComposing { get; private set; }
    private (string Text, int Start, int Length, bool Paste)? _pendingEdit;
    private bool _replacingCommit;

    private void CompositionStarted(TextBox sender, TextCompositionStartedEventArgs e)
    {
        IsComposing = true;
        (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit();
        RememberEdit(sender, paste: false);
    }

    private void RememberEdit(TextBox editor, bool paste)
    {
        _pendingEdit = editor.CharacterCasing == Microsoft.UI.Xaml.Controls.CharacterCasing.Normal
            ? null : (editor.Text, editor.SelectionStart, editor.SelectionLength, paste);
    }

    // WinUI may already have cased a paste but left its caret at the insertion
    // start. Match the old prefix and suffix before moving the caret.
    internal static int? PasteEnd(string before, int start, int length, string after)
    {
        var tail = before.Length - start - length;
        var end = after.Length - tail;
        if (start < 0 || length < 0 || tail < 0 || end <= start ||
            string.CompareOrdinal(before, 0, after, 0, start) != 0 ||
            string.CompareOrdinal(before, start + length, after, end, tail) != 0)
            return null;
        return end;
    }

    private string ReportedText(TextBox editor)
    {
        var value = editor.Text;
        if (_pendingEdit is not { } edit) return value;
        if (!IsComposing) _pendingEdit = null;
        if (VirtualView is not Input.ITextInputCasing options || VirtualView.IsPassword ||
            options.CharacterCasing == CharacterCasing.Normal || value == edit.Text) return value;

        var pasteEnd = edit.Paste && !IsComposing ? PasteEnd(edit.Text, edit.Start, edit.Length, value) : null;
        if (Input.TextCasing.ConvertedEdit(edit.Text, value, (edit.Start, edit.Length),
                pasteEnd ?? editor.SelectionStart, options.CharacterCasing) is not { } change)
        {
            if (pasteEnd is int end && (editor.SelectionStart != end || editor.SelectionLength != 0))
                editor.Select(end, 0);
            return value;
        }
        var count = change.Value.Length;
        var previousLength = count + edit.Text.Length - value.Length;
        if (previousLength < 0 || change.Start + previousLength > edit.Text.Length) return value;
        // TextCompositionEnded can still expose the phonetic spelling. Only the following
        // TextChanged has the commit. Never write the projected value to an active IME.
        if (IsComposing) return value.Remove(change.Start, count).Insert(change.Start, change.Value);

        var start = editor.SelectionStart;
        var length = editor.SelectionLength;
        _replacingCommit = true;
        try
        {
            // Replace the native edit as one unit. Never consume an unrelated undo record.
            if (editor.CanUndo)
            {
                editor.Undo();
                if (editor.Text != edit.Text)
                {
                    editor.Redo();
                    editor.Select(start, length);
                    return editor.Text;
                }
            }
            editor.Select(change.Start, editor.Text == edit.Text ? previousLength : count);
            editor.SelectedText = change.Value;
            if (pasteEnd.HasValue) editor.Select(change.Start + change.Value.Length, 0);
            else editor.Select(start, length);
            return editor.Text;
        }
        finally { _replacingCommit = false; }
    }
    private void PreeditKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e) => PreeditKey(e, true);
    private void PreeditKeyUp(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e) => PreeditKey(e, false);
    private void PreeditKey(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e, bool down)
    {
        if (e.Handled || VirtualView is not Input.ITextInputPreeditTarget target || down && !target.HasOwnedPreedit) return;
        var args = new KeyEventArgs(WinUIKeyMap.ToKey(e.Key), WinUIKeyMap.CurrentModifiers(), down && e.KeyStatus.RepeatCount > 1);
        target.ProcessPreeditKey(args, down); if (args.Handled) e.Handled = true;
    }
    private void CompositionEnded(TextBox sender, TextCompositionEndedEventArgs e) => IsComposing = false;
    private void CompositionFocusLost(object sender, RoutedEventArgs e) => IsComposing = false;
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputCasing.CharacterCasing)] = MapCharacterCasing,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapReturnKey,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapReturnKey,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
        [nameof(ITextBox.MaxLength)] = MapMaxLength,
        [nameof(ITextBox.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBox.TextStyle)] = MapTextStyle,

        // 前景键注册在本桥自己的 TextBoxMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(ITextBox.Foreground)] = ForegroundMapping.Map,

        [nameof(ITextBox.Width)] = MapWidth,
        [nameof(ITextBox.Height)] = MapHeight,
    };

    public static ICommandMapper<ITextBox, ITextBoxHander> TextBoxCommandMapper = new CommandMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
        [Input.SoftwareTextInputRequest.Command] = MapSoftwareTextInput,
        [TextBoxEditRequest.Command] = MapTextBoxEdit,
    };

    protected override PlatformView<TextBox> CreatePlatformElement()
    {
        var textBox = new TextBox();
        // handle 传 Zero（TextBlockHandler 同例）：句柄扩展在本桥不可用，布局不依赖它。
        return new PlatformView<TextBox>(textBox, nint.Zero, default!);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<TextBox> platformView)
    {
        // 文本变化上报：原生事件 → VirtualView.OnTextChanged()，上报前先做桥侧值比较。
        if (platformView.View is { } textBox)
        {
            textBox.TextChanged += TextBox_TextChanged;
            textBox.SelectionChanged += TextBox_SelectionChanged;
            textBox.PreviewKeyDown += PreeditKeyDown; textBox.PreviewKeyUp += PreeditKeyUp;
            textBox.Paste += NativePaste;
            textBox.TextCompositionStarted += CompositionStarted;
            textBox.TextCompositionEnded += CompositionEnded;
            textBox.LostFocus += CompositionFocusLost;
        }
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<TextBox> platformView)
    {
        IsComposing = false;
        _pendingEdit = null;
        if (platformView.View is { } textBox)
        {
            textBox.TextChanged -= TextBox_TextChanged;
            textBox.SelectionChanged -= TextBox_SelectionChanged;
            textBox.PreviewKeyDown -= PreeditKeyDown; textBox.PreviewKeyUp -= PreeditKeyUp;
            textBox.Paste -= NativePaste;
            textBox.TextCompositionStarted -= CompositionStarted;
            textBox.TextCompositionEnded -= CompositionEnded;
            textBox.LostFocus -= CompositionFocusLost;
        }
    }

    // 文本变化上报：值没变就不上报（WinForms 侧同一注释 —— 程序化写入也会触发事件）。
    void TextBox_TextChanged(object sender, RoutedEventArgs e)
    {
        if (PlatformView?.View is not { } textBox) return;
        if (VirtualView is not ITextBox textBoxView) return;
        if (_replacingCommit) return;
        var value = ReportedText(textBox);
        if (value == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;
        textBoxView.OnTextChanged(new TextChangedEventArgs(value, sender, e));
    }
    private void NativePaste(object sender, TextControlPasteEventArgs args)
    {
        (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit();
        if (!args.Handled && !IsComposing && sender is TextBox { IsReadOnly: false } editor)
            RememberEdit(editor, paste: true);
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 WinUI 落地：纯色转
    /// <c>SolidColorBrush</c> 写 <c>TextBox.Background</c>（TextBlock 没有背景可写，
    /// 输入框有）；"不干预"是 <c>ClearValue</c>，让主题 <c>ThemeResource</c> 重新接管。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } textBox) return;

        if (!brush.TryGetSolid(out var c))
        {
            textBox.ClearValue(TextBox.BackgroundProperty);
            return;
        }

        var winColor = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (textBox.Background is Microsoft.UI.Xaml.Media.SolidColorBrush existing
            && existing.Color == winColor)
            return;

        textBox.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(winColor);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 WinUI 落地 —— 与 TextBlockHandler 逐行同构：
    /// 一切 <see cref="Color"/> 值转 <c>SolidColorBrush</c>，"不干预"是 <c>ClearValue</c>。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } textBox) return;

        if (color is not { } c)
        {
            textBox.ClearValue(TextBox.ForegroundProperty);
            return;
        }

        var winColor = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (textBox.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush existing
            && existing.Color == winColor)
            return;

        textBox.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(winColor);
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (viewHandler is TextBoxHandler handler)
        {
            if (handler.IsComposing && handler.ReportedText(textBox) == text) return;
            handler._pendingEdit = null;
        }
        if (textBox.Text != text) textBox.Text = text;
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (textBox.PlaceholderText != placeholder) textBox.PlaceholderText = placeholder;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        if (textBox.IsReadOnly != virtualView.IsReadOnly) textBox.IsReadOnly = virtualView.IsReadOnly;
    }

    static void MapCharacterCasing(ITextBoxHander handler, ITextBox view)
    {
        if (GetTextBox(handler) is not { } editor) return;
        var mode = !view.IsPassword && view is Input.ITextInputCasing opt ? opt.CharacterCasing : CharacterCasing.Normal;
        editor.CharacterCasing = mode switch
        {
            CharacterCasing.Upper => Microsoft.UI.Xaml.Controls.CharacterCasing.Upper,
            CharacterCasing.Lower => Microsoft.UI.Xaml.Controls.CharacterCasing.Lower,
            _ => Microsoft.UI.Xaml.Controls.CharacterCasing.Normal
        };
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        MapCharacterCasing(viewHandler, virtualView);
        // 本平台降级（能力矩阵已记）：投影面里 IsPassword / PasswordChar 都在
        // PasswordBox 上 —— 那是另一个控件类型（API 面是 Password 不是 Text），
        // 无法按属性动态切换宿主。Core 侧仍持有该值，换平台即生效。
    }

    // 0 = 不限，XAML 与 Core 同语义，直接透传（WinForms 侧同一条注释）。
    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        if (textBox.MaxLength != virtualView.MaxLength) textBox.MaxLength = virtualView.MaxLength;
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        // XAML 的枚举是物理口径（Left/Right）；RTL + Start 的差异与 TextBlock 同一条记录。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => TextAlignment.Center,
            TextLayoutAlignment.End => TextAlignment.Right,
            _ => TextAlignment.Left,
        };
        if (textBox.TextAlignment != alignment) textBox.TextAlignment = alignment;
    }

    /// <summary>
    /// 字体落地：与 <see cref="TextBlockHandler.MapTextStyle"/> 逐行同构
    ///（默认实例四项全 <c>ClearValue</c> 交还主题字体）。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            textBox.ClearValue(TextBox.FontFamilyProperty);
            textBox.ClearValue(TextBox.FontSizeProperty);
            textBox.ClearValue(TextBox.FontWeightProperty);
            textBox.ClearValue(TextBox.FontStyleProperty);
            return;
        }

        if (WinUIFonts.Resolve(style) is { } family)
            textBox.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(family);
        else
            textBox.ClearValue(TextBox.FontFamilyProperty);

        textBox.FontSize = style.FontSize;
        textBox.FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(999, Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight)) };
        textBox.FontStyle = style.Style == FontStyle.Italic
            ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;
    }

    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        double w = virtualView.Width;
        if (SizeDiffers(textBox.Width, w)) textBox.Width = w;
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        double h = virtualView.Height;
        if (SizeDiffers(textBox.Height, h)) textBox.Height = h;
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(textBox, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(textBox, rect.Y);
        if (SizeDiffers(textBox.Width, rect.Width)) textBox.Width = rect.Width;
        if (SizeDiffers(textBox.Height, rect.Height)) textBox.Height = rect.Height;
    }

    // WinUI 的 Width/Height 初值是 NaN（TextBlockHandler.SizeDiffers 同一条注释）。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;

    static TextBox? GetTextBox(ITextBoxHander? handler)
        => handler?.PlatformView?.View as TextBox;
}
