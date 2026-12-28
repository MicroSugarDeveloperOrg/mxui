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
    private void CompositionStarted(TextBox sender, TextCompositionStartedEventArgs e)
    { IsComposing = true; (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit(); }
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
        if (textBox.Text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;
        textBoxView.OnTextChanged(new TextChangedEventArgs(textBox.Text, sender, e));
    }
    private void NativePaste(object sender, TextControlPasteEventArgs args) => (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit();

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

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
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
