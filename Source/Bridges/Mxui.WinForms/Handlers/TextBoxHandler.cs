using CharacterCasingMode = MicroSugar.Mxui.CharacterCasing;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Windows.Forms.TextBox>>;
// 与 ButtonHandler/TextBlockHandler 同一套别名约定：裸名 Size/Point 被 Core 抢走、
// Media 的 Brush/Color 与 System.Drawing 构成 CS0104 二义 —— 平台侧同名类型一律写全名。
using WinFormsSize = System.Drawing.Size;
using WinFormsPoint = System.Drawing.Point;

using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="ITextBox"/> 的 WinForms 落地：宿主 <see cref="System.Windows.Forms.TextBox"/>（单行默认）。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Text/ReadOnly/密码/MaxLength/对齐/字体/颜色都有原生表达；
/// <b>Placeholder 降级</b> —— WinForms 没有原生占位符（后续可走 <c>EM_SETCUEBANNER</c> 补），
/// 显示与测量都不消费它（Core 侧仍持有该值，换平台即生效）。
/// </para>
///
/// <para>
/// <b>TextChanged 的双层防回环</b>（契约见 <see cref="ITextBox"/>）：
/// <list type="number">
/// <item><b>桥侧值比较</b>（本文件）：程序化写 Text 也会触发 <c>TextChanged</c>，
/// 上报前比较 <c>tb.Text == virtualView.Text</c> —— 值没变就不上报，
/// 订阅方不会白响一次；</item>
/// <item><b>Core 侧闸门</b>（<c>TextBox.OnTextChanged</c>）：回灌赋值不再下发回平台 ——
/// 就算桥忘了比较也不会死循环。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>MaxLength 语义同源</b>：WinForms 的 <c>MaxLength = 0</c> 就是"不限"，
/// 与 Core 的 0 = 不限逐位一致，直接透传。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<TextBox>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope, Input.IKeyboardCompositionSource, Input.ISoftKeyboardController
{
    private nint KeyboardWindow => PlatformView?.View is { IsDisposed: false, IsHandleCreated: true } editor && editor.FindForm() is { IsHandleCreated: true } form ? form.Handle : 0;
    public Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => Platform.WindowsInputPane.Capabilities(KeyboardWindow);
    public Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible) => PlatformView?.View is { Focused: true } ? Platform.WindowsInputPane.Request(KeyboardWindow, visible) : Input.SoftKeyboardResult.NoFocusedEditor;
    public void ResetSoftKeyboardPolicy() { }
    public bool IsComposing => PlatformView?.View is CompositionTextBox { IsComposing: true };
    internal sealed class CompositionTextBox : TextBox
    {
        internal Func<string> ReadClipboardText = Clipboard.GetText;
        internal CharacterCasingMode Casing;
        internal Action? ExternalEdit;
        internal Action? SelectionMayHaveChanged;
        internal bool IsComposing { get; private set; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x010D) { IsComposing = true; ExternalEdit?.Invoke(); } // WM_IME_STARTCOMPOSITION
            else if (m.Msg is 0x010E or 0x0008) IsComposing = false; // END / KILLFOCUS
            // The native ES_UPPERCASE / ES_LOWERCASE styles would also rewrite WM_SETTEXT.
            // Leave preedit, programmatic EM_REPLACESEL and native undo alone.
            if (Casing != CharacterCasingMode.Normal && !ReadOnly && !UseSystemPasswordChar)
            {
                if ((m.Msg == 0x0102 && !IsComposing || m.Msg == 0x0286) && m.WParam >= 32)
                    m.WParam = Input.TextCasing.Convert(((char)m.WParam).ToString(), Casing)[0];
                else if (m.Msg == 0x0302 && !IsComposing)
                {
                    // A busy clipboard must not cancel preedit or fall through to a second read.
                    string text;
                    try { text = ReadClipboardText(); }
                    catch (System.Runtime.InteropServices.ExternalException) { return; }
                    if (text.Length != 0)
                    {
                        ExternalEdit?.Invoke();
                        ReplaceSelection(this, Input.TextCasing.Convert(text, Casing));
                        SelectionMayHaveChanged?.Invoke();
                        return;
                    }
                }
            }
            if (m.Msg == 0x0302) ExternalEdit?.Invoke(); // Native/context-menu paste.
            base.WndProc(ref m);
            // the edit control has no selection-change notification; check after the messages that can move it.
            if (m.Msg is 0x0007 or 0x000C or 0x0100 or 0x0101 or 0x0102 or 0x0201 or 0x0202 or 0x0203 or 0x0300 or 0x0302 or 0x0303 or 0x0304
                or 0x00B1 or 0x00C2 or 0x00C7 or 0x010F || m.Msg == 0x0200 && Capture) SelectionMayHaveChanged?.Invoke();
        }
    }
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    // "我干预过"的记账（与 ButtonHandler/TextBlockHandler 同一模式）。
    bool _hasLocalBackColor;
    bool _hasLocalForeColor;
    NativeThemeColors? _scopeColors;
    bool _hasLocalFont;

    // 平台原生默认底色 —— 所有"带 alpha 的填充"预合成到它上面。
    // 必须在第一次写 BackColor 之前抓（见 CreatePlatformElement），
    // 否则会在上一轮结果上再混一次，颜色越跑越偏（WindowHandler 同一条注释）。
    System.Drawing.Color _defaultBackColor = System.Drawing.SystemColors.Window;

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputCasing.CharacterCasing)] = MapCharacterCasing,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapContentType,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapContentType,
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
        var textBox = new CompositionTextBox();

        // 抓在任何人写 BackColor 之前 —— 它是"带 alpha 填充"的预合成基色。
        _defaultBackColor = textBox.BackColor;

        return new PlatformView<TextBox>(textBox, textBox.Handle, textBox.Dispose);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<TextBox> platformView)
    {
        // 文本变化上报：原生事件 → VirtualView.OnTextChanged()
        //（平台 → 虚拟的既定上报模式）。上报前先做桥侧值比较（见类型注释）。
        if (platformView.View is { } textBox)
        {
            textBox.TextChanged += TextBox_TextChanged;
            if (textBox is CompositionTextBox composition) { composition.ExternalEdit = () => (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit(); composition.SelectionMayHaveChanged = ReportSelection; }
            _reportedSelection = (textBox.SelectionStart, textBox.SelectionLength);
        }
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<TextBox> platformView)
    {
        if (platformView.View is { } textBox)
        {
            textBox.TextChanged -= TextBox_TextChanged;
            if (textBox is CompositionTextBox composition) { composition.ExternalEdit = null; composition.SelectionMayHaveChanged = null; }
        }

        // 平台视图会被 Dispose、下一次绑定重建一个新的，记账归零（TextBlockHandler 同一条注释）。
        _hasLocalBackColor = false;
        _hasLocalForeColor = false;
        _hasLocalFont = false;
        _scopeColors = null;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 WinForms 落地 —— 与 TextBlockHandler 同构
    ///（纯色写 <c>BackColor</c>，其余形态撤下交还主题）。
    ///
    /// <para>
    /// <b>alpha 规则（与 WindowHandler.ApplyClientAreaFill 同一条，2026-09 修）</b>：
    /// TextBox 是 EDIT 控件，<b>没有</b> SupportsTransparentBackColor 样式位 ——
    /// BackColor 收到 alpha &lt; 255 的值<b>必抛</b> ArgumentException，半透明填充会
    /// 异常穿透映射链。按框架既定规则降级：
    /// A == 0 → 不填充（ResetBackColor）；0 &lt; A &lt; 255 → 预合成到默认底色
    /// （out = src*a + base*(1-a)），与"容器上真混合"的观感差异是本平台能力上限。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(MicroSugar.Mxui.Media.Brush? brush)
    {
        if (PlatformView?.View is not { } textBox) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasLocalBackColor) return;
            _hasLocalBackColor = false;
            if (_scopeColors is { } scope) textBox.BackColor = scope.Input; else textBox.ResetBackColor();
            return;
        }

        // A == 0：顶层容器没有父级可借景，"表面透明"只能降级为不填充。
        // TextBox 是不透明控件（EDIT 没有 transparent 背景样式位），同 WindowHandler 的分支。
        if (c.A == 0)
        {
            if (!_hasLocalBackColor) return;
            _hasLocalBackColor = false;
            if (_scopeColors is { } scope) textBox.BackColor = scope.Input; else textBox.ResetBackColor();
            return;
        }

        var color = Flatten(c, _defaultBackColor);
        if (textBox.BackColor == color) return;

        _hasLocalBackColor = true;
        textBox.BackColor = color;
    }

    /// <summary>
    /// src-over 预合成：<c>out = src * a + base * (1 - a)</c>，定点整数运算四舍五入
    /// （与 WindowHandler.Flatten 逐行同源 —— 收成两份是因为两个 handler 没有公共基类，
    /// 而窗口与控件的"默认基色"来源不同，不值得为十几行抽公共类型）。
    /// </summary>
    static System.Drawing.Color Flatten(MicroSugar.Mxui.Media.Color color, System.Drawing.Color baseColor)
    {
        if (color.A == 255) return System.Drawing.Color.FromArgb(255, color.R, color.G, color.B);

        int inv = 255 - color.A;
        int r = (color.R * color.A + baseColor.R * inv + 127) / 255;
        int g = (color.G * color.A + baseColor.G * inv + 127) / 255;
        int b = (color.B * color.A + baseColor.B * inv + 127) / 255;
        return System.Drawing.Color.FromArgb(255, r, g, b);
    }

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
    {
        _scopeColors = NativeThemeColors.For(variant);
        if (PlatformView?.View is not { } textBox) return;
        if (!_hasLocalForeColor) { if (_scopeColors is { } scope) textBox.ForeColor = scope.Text; else textBox.ResetForeColor(); }
        if (!_hasLocalBackColor) { if (_scopeColors is { } scope) textBox.BackColor = scope.Input; else textBox.ResetBackColor(); }
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 WinForms 落地 —— 与 TextBlockHandler 逐行同构：
    /// 一切 <see cref="MicroSugar.Mxui.Media.Color"/> 值写 <c>ForeColor</c>，"不干预"是 <c>ResetForeColor</c>。
    /// </summary>
    void IForegroundSetter.SetForeground(MicroSugar.Mxui.Media.Color? color)
    {
        if (PlatformView?.View is not { } textBox) return;

        if (color is not { } c)
        {
            if (!_hasLocalForeColor) return;
            _hasLocalForeColor = false;
            if (_scopeColors is { } scope) textBox.ForeColor = scope.Text; else textBox.ResetForeColor();
            return;
        }

        var foreColor = System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (_hasLocalForeColor && textBox.ForeColor == foreColor) return;

        _hasLocalForeColor = true;
        textBox.ForeColor = foreColor;
    }

    // 文本变化上报：值没变就不上报 —— 程序化写入（MapText）在 WinForms 上也会触发
    // TextChanged，不上报才不让订阅方白响一次（Core 侧闸门是第二道兜底，见类型注释）。
    void TextBox_TextChanged(object? sender, EventArgs e)
    {
        if (PlatformView?.View is not { } textBox) return;
        if (VirtualView is not ITextBox textBoxView) return;
        if (textBox.Text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(textBox.Text, sender, e));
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
        // 本平台没有原生占位符 —— 静默降级（能力矩阵如记录）。
        // Core 侧仍持有该值，换平台即生效；将来补 EM_SETCUEBANNER 时落点就是这里。
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        if (textBox.ReadOnly != virtualView.IsReadOnly) textBox.ReadOnly = virtualView.IsReadOnly;
    }

    // Standard TextInputContentType: the touch keyboard layout through the window's input scope.
    static void MapContentType(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } textBox) return;
        WinFormsInputScope.Apply(textBox, Input.TextInputMethod.DirectInputFor(virtualView));
        // Standard InputMethod.IsInputMethodEnabled: IMM off as well (the input scope covers TSF).
        textBox.ImeMode = Input.TextInputMethod.IsEnabled(virtualView) ? System.Windows.Forms.ImeMode.NoControl : System.Windows.Forms.ImeMode.Disable;
    }

    static void MapCharacterCasing(ITextBoxHander handler, ITextBox view)
    {
        if (GetTextBox(handler) is CompositionTextBox editor)
            editor.Casing = view is Input.ITextInputCasing options ? options.CharacterCasing : CharacterCasing.Normal;
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        // UseSystemPasswordChar：用系统回显符（●），而不是自己钉一个字符。
        if (textBox.UseSystemPasswordChar != virtualView.IsPassword)
            textBox.UseSystemPasswordChar = virtualView.IsPassword;
    }

    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        // 0 = 不限，WinForms 与 Core 同语义，直接透传。
        if (textBox.MaxLength != virtualView.MaxLength) textBox.MaxLength = virtualView.MaxLength;
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        // WinForms 的 HorizontalAlignment 是物理口径；RTL + Start 的差异记入能力矩阵。
        // ⚠️ 全限定：Core 的 MicroSugar.Mxui.HorizontalAlignment 抢走了裸名（命名空间嵌套）。
        var align = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => System.Windows.Forms.HorizontalAlignment.Center,
            TextLayoutAlignment.End => System.Windows.Forms.HorizontalAlignment.Right,
            _ => System.Windows.Forms.HorizontalAlignment.Left,
        };
        if (textBox.TextAlign != align) textBox.TextAlign = align;
    }

    /// <summary>
    /// 字体落地（复用 <see cref="GdiFonts"/>，与 <see cref="TextMeasurer"/> 量与画同源）。
    /// 默认实例不写 <c>Font</c> —— "平台默认字体"就是主题字体的观感。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        var handler = (TextBoxHandler)viewHandler;
        var font = GdiFonts.FromDescriptor(virtualView.TextStyle);
        if (font is null)
        {
            if (!handler._hasLocalFont) return;
            handler._hasLocalFont = false;
            textBox.ResetFont();
            return;
        }

        if (handler._hasLocalFont && ReferenceEquals(textBox.Font, font)) return;

        handler._hasLocalFont = true;
        textBox.Font = font;
    }

    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        int w = Dpi.ToDevice(textBox, virtualView.Width);
        if (textBox.Width != w) textBox.Width = w;
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;
        int h = Dpi.ToDevice(textBox, virtualView.Height);
        if (textBox.Height != h) textBox.Height = h;
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var textBox = GetTextBox(viewHandler);
        if (textBox is null) return;

        int x = Dpi.ToDevice(textBox, rect.X);
        int y = Dpi.ToDevice(textBox, rect.Y);
        int w = Dpi.ToDevice(textBox, rect.Width);
        int h = Dpi.ToDevice(textBox, rect.Height);
        if (textBox.Location != new WinFormsPoint(x, y)) textBox.Location = new WinFormsPoint(x, y);
        if (textBox.Size != new WinFormsSize(w, h)) textBox.Size = new WinFormsSize(w, h);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static TextBox? GetTextBox(ITextBoxHander? handler)
        => handler?.PlatformView?.View as TextBox;
}
