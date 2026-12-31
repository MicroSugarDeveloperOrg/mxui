using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<UIKit.UITextField>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="ITextBox"/> 的 iOS 落地：宿主 <see cref="UIKit.UITextField"/>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Text/Placeholder/密码（SecureTextEntry）/MaxLength（ShouldChangeCharacters）/
/// 对齐/字体/颜色全有原生表达；ReadOnly 在文本修改入口拒绝写入，保留聚焦、选择和复制。
/// </para>
///
/// <para>
/// <b>TextChanged 双层防回环</b>：EditingChanged 对程序化写 Text 不触发
///（UIKit 的程序化赋值不进事件管道），值比较只是对称保险；Core 侧闸门是第二道兜底。
/// </para>
///
/// <para>
/// <b>单位是点（pt）</b>：Frame/字号收逻辑像素，无换算（TextBlockHandler 同例）。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经真机验证</b>：与 TextBlockHandler 同一条注记 —— 只有编译期检查，
/// 观感请在有设备的环境复跑确认。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<UITextField>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.IKeyboardCompositionSource, Input.ISoftKeyboardController
{
    public Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => Input.SoftKeyboardCapabilities.Show | Input.SoftKeyboardCapabilities.HideKeepingFocus;
    public Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible) => visible && VirtualView is ITextBox { IsReadOnly: true } ? Input.SoftKeyboardResult.Rejected : PlatformView?.View is { } field ? IOSSoftKeyboard.Request(field, visible) : Input.SoftKeyboardResult.NoFocusedEditor;
    public void ResetSoftKeyboardPolicy() { if (PlatformView?.View is { } field) IOSSoftKeyboard.Reset(field); }
    private void SoftKeyboardFocusLost(object? sender, EventArgs args) => ResetSoftKeyboardPolicy();
    public bool IsComposing => PlatformView?.View?.MarkedTextRange is not null;
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    // "值没变就别写原生属性"用 Media.Color 的值相等记账（TextBlockHandler 同法）。
    bool _hasBackground;
    Color _appliedColor;
    bool _hasForeground;
    Color _appliedForegroundColor;

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapContentType,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapContentType,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
        [nameof(Input.ITextInputCasing.CharacterCasing)] = MapCasing,
        [nameof(ITextBox.MaxLength)] = MapMaxLength,
        [nameof(ITextBox.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBox.TextStyle)] = MapTextStyle,

        // 前景键在本桥自己的 TextBoxMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(ITextBox.Foreground)] = ForegroundMapping.Map,

        [nameof(ITextBox.Width)] = MapWidth,
        [nameof(ITextBox.Height)] = MapHeight,
    };

    public static ICommandMapper<ITextBox, ITextBoxHander> TextBoxCommandMapper = new CommandMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
        [TextBoxEditRequest.Command] = MapTextBoxEdit,
        [Input.SoftwareTextInputRequest.Command] = MapSoftwareTextInput,
    };

    protected override PlatformView<UITextField> CreatePlatformElement()
    {
        var field = new PreeditTextField();
        field.ShouldChangeCharacters = static (editor, range, replacement) => editor is PreeditTextField text &&
            !text.IsReadOnly && (replacement.Length == 0 || text.MaximumLength <= 0 || (editor.Text ?? string.Empty).Length - (long)range.Length + replacement.Length <= text.MaximumLength);
        return new PlatformView<UITextField>(field, field.Handle.Handle, field.Dispose);
    }

    private EventHandler? _onEditingChanged;
    private EventHandler? _onDidChangeSelection;
    protected override void ConnectHandler(ITextBox virtualView, PlatformView<UITextField> platformView)
    {
        virtualView.LostFocus += SoftKeyboardFocusLost;
        ConnectKeyboardReturn(platformView.View);
        if (platformView.View is PreeditTextField bridge && virtualView is Input.ITextInputPreeditTarget target) bridge.Target = new(target);
        // 文本变化上报：EditingChanged（每次按键都会走）→ VirtualView.OnTextChanged()。
        if (platformView.View is { } field)
        {
            field.EditingChanged += _onEditingChanged = WeakViewNotification.Handler(this,
                static (handler, sender, args) => handler.Field_EditingChanged(sender, args),
                static (sender, callback) => ((UITextField)sender).EditingChanged -= callback);
            field.DidChangeSelection += _onDidChangeSelection = WeakViewNotification.Handler(this,
                static (handler, sender, args) => handler.SelectionDidChange(sender, args),
                static (sender, callback) => ((UITextField)sender).DidChangeSelection -= callback);
        }
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<UITextField> platformView)
    {
        _replacement = default;
        virtualView.LostFocus -= SoftKeyboardFocusLost; ResetSoftKeyboardPolicy();
        DisconnectKeyboardReturn(platformView.View);
        if (platformView.View is PreeditTextField bridge) bridge.Target = null;
        if (platformView.View is { } field)
        {
            field.EditingChanged -= _onEditingChanged;
            field.DidChangeSelection -= _onDidChangeSelection;
        }
        _reportedSelection = default;

        // handler 会被复用，记账归零（TextBlockHandler 同一条注释）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
    }

    void Field_EditingChanged(object? sender, EventArgs e)
    {
        if (PlatformView?.View is not { } field) return;
        if (VirtualView is not ITextBox textBoxView) return;
        if (textBoxView.IsReadOnly)
        { if (field.Text != textBoxView.Text) field.Text = textBoxView.Text ?? string.Empty; return; }
        var text = field.Text ?? string.Empty;
        if (_casing != CharacterCasing.Normal && !textBoxView.IsPassword)
        {
            if (field.MarkedTextRange is { } marked)
            {
                int start = (int)field.GetOffsetFromPosition(field.BeginningOfDocument, marked.Start);
                int length = (int)field.GetOffsetFromPosition(marked.Start, marked.End);
                text = ProjectMarkedText(text, start, length);
            }
            else if (ConvertedEdit(field, textBoxView, text) is { } edit)
            {
                var selection = ReadSelection(field);
                field.Text = text = text.Remove(edit.Start, edit.Value.Length).Insert(edit.Start, edit.Value);
                if (selection is { } range)
                    Select(field, new TextBoxEditRequest(TextBoxEditOperation.Select, range.Start, range.Length));
            }
        }
        if (text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(text, sender, e));
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 UIKit 落地 —— 与 TextBlockHandler 同构：
    /// 纯色写 <c>BackgroundColor</c>，其余形态（含 null）撤下置 null。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } field) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasBackground) return;
            _hasBackground = false;
            _appliedColor = default;
            field.BackgroundColor = null;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;

        _hasBackground = true;
        _appliedColor = c;
        field.BackgroundColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 UIKit 落地：写 <c>TextColor</c>；
    /// "不干预"是清回系统默认（与 TextBlockHandler 同构）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } field) return;

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            field.TextColor = UIColor.Label;
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        field.TextColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A);
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (field.Text != text) field.Text = text;
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (field.Placeholder != placeholder) field.Placeholder = placeholder;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        if (field is PreeditTextField editor) editor.IsReadOnly = virtualView.IsReadOnly;
        if (virtualView.IsReadOnly && field.MarkedTextRange is not null)
        {
            var committed = virtualView.Text ?? string.Empty;
            field.UnmarkText();
            field.Text = committed;
        }
        MapUseSystemSoftKeyboard(viewHandler, virtualView);
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        // SecureTextEntry 原生支持（圆点回显 + 安全键盘），Text 里始终是原文 —— 契约一致。
        if (field.SecureTextEntry != virtualView.IsPassword) field.SecureTextEntry = virtualView.IsPassword;
    }

    /// <summary>
    /// MaxLength 走 <c>ShouldChangeCharacters</c>（平台输入管道内的过滤，
    /// 与 Core "过滤发生在平台输入管道里"的注释一致）：允许删除（空 replacement）、
    /// 拒绝会超长的插入。
    /// </summary>
    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        if (field is PreeditTextField editor) editor.MaximumLength = virtualView.MaxLength;
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        // UITextAlignment 是物理口径（Left/Right）；RTL + Start 由 UIKit 的布局镜像负责
        //（TextBlockHandler 同一条注释）。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => UITextAlignment.Center,
            TextLayoutAlignment.End => UITextAlignment.Right,
            _ => UITextAlignment.Left,
        };
        if (field.TextAlignment != alignment) field.TextAlignment = alignment;
    }

    /// <summary>
    /// 字体落地（与 <see cref="TextBlockHandler"/> 共用同一份构造语义，量与画同源）。
    /// 默认实例重置为系统默认字体（17pt）—— ⚠️ 这会覆盖 Dynamic Type 的
    /// preferred font；代价记录在能力矩阵，"不写 Font 保留 preferred font"
    /// 是备选做法，换它要连测量侧一起对齐。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            field.Font = AppleFonts.SystemFont(UIFont.SystemFontSize); // 恢复系统默认字体
            return;
        }

        field.Font = AppleFonts.CreateUIKitFont(style);
    }

    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = field.Frame;
        if (frame.Width != w)
            field.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = field.Frame;
        if (frame.Height != h)
            field.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (field.Frame != frame) field.Frame = frame;
    }

    static UITextField? GetField(ITextBoxHander? handler)
        => handler?.PlatformView?.View as UITextField;
}
