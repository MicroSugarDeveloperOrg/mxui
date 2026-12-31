using AppKit;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<AppKit.NSTextField>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="ITextBox"/> 的 macOS 落地：宿主 <see cref="AppKit.NSTextField"/>（编辑态）。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Text/Placeholder/ReadOnly（Editable=false，保持可选中复制 —— Core 契约逐字一致）/
/// 对齐/字体/颜色/背景全有原生表达。两处降级：
/// ① <b>MaxLength 走变更后裁剪</b> ⚠️（ControlTextDidChange 里<b>先裁剪、后上报</b>
/// 裁剪后的最终值 —— AppKit 没有 UITextField.ShouldChangeCharacters 那样的
/// "变更前拦截"入口；光标位置不理想但值语义正确，详见 OnFieldTextChanged 的注释）；
/// ② <b>IsPassword 走 cell 替换</b> ⚠️（NSTextField 没有 SecureTextEntry 属性，
/// 把 cell 换成 <c>NSSecureTextFieldCell</c>；绑定不可用时静默降级）。
/// </para>
///
/// <para>
/// <b>TextChanged 双层防回环</b>：ControlTextDidChange 对程序化写 StringValue 不触发
///（AppKit 程序化赋值不进 delegate 管道），值比较只是对称保险；Core 侧闸门是第二道兜底。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经真机验证</b>：与 TextBlockHandler 同一条注记 —— 只有编译期检查，
/// 观感请在有设备的环境复跑确认。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<NSTextField>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter
{
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    // 值记账（TextBlockHandler 同法：Media.Color 值相等，不碰 NSColor 的相等性）。
    bool _hasBackground;
    Color _appliedColor;
    bool _hasForeground;
    Color _appliedForegroundColor;

    // 前景留底（主题给的语义色跟随深浅色，"不干预"必须原样还回 —— TextBlockHandler 同理）。
    NSColor? _originalTextColor;
    bool _capturedTextColor;

    // delegate 自己持有（MxuiWindowDelegate 同一条理由：换成自定义类型后必须持有引用）。
    MxuiTextFieldDelegate? _delegate;

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapInputMethod,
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

    protected override PlatformView<NSTextField> CreatePlatformElement()
    {
        var field = new EditingTextField(new CGRect(0, 0, 100, 24));
        return new PlatformView<NSTextField>(field, field.Handle, field.Dispose);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<NSTextField> platformView)
    {
        if (platformView.View is not { } field) return;

        // 文本变化上报：ControlTextDidChange（编辑态每次变更都走）→ OnTextChanged。
        // delegate 对象由 handler 持有（见字段注释），Disconnect 时换回系统默认。
        _delegate = new MxuiTextFieldDelegate(new(this));
        field.Delegate = _delegate;
        if (field is EditingTextField input) input.Owner = new(this);
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<NSTextField> platformView)
    {
        // 绑定里 Delegate 属性是非空类型，无法置 null —— 平台视图随后由宿主 Dispose，
        // delegate 随之释放；这里只清 handler 侧的持有引用。
        if (platformView.View is EditingTextField input) input.Owner = null;
        StopObservingEditor();
        _delegate = null;

        // handler 会被复用，记账归零（TextBlockHandler 同一条注释）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
        _originalTextColor = null;
        _capturedTextColor = false;
    }

    void OnFieldTextChanged(NSTextField field)
    {
        if (VirtualView is not ITextBox textBoxView) return;
        var text = field.StringValue ?? string.Empty;

        if (field.CurrentEditor is NSTextView editor && _casing != CharacterCasing.Normal && !textBoxView.IsPassword)
        {
            if (editor.HasMarkedText)
            {
                var marked = editor.MarkedRange;
                text = ProjectMarkedText(editor.Value ?? text, (int)marked.Location, (int)marked.Length);
                if (textBoxView.MaxLength > 0) text = LimitInsertion(text, textBoxView.MaxLength);
                if (text != textBoxView.Text || textBoxView is Input.ITextInputPreeditTarget { HasOwnedPreedit: true })
                    textBoxView.OnTextChanged(new TextChangedEventArgs(text, field, EventArgs.Empty));
                return;
            }
            if (editor.TextStorage is { } storage &&
                ConvertedEdit(editor, textBoxView, text) is { } edit)
            {
                // Update the field editor's storage in place, without registering a second undo.
                var selection = editor.SelectedRange;
                storage.Replace(new NSRange(edit.Start, edit.Value.Length), edit.Value);
                editor.SelectedRange = selection;
                text = editor.Value ?? string.Empty;
            }
        }

        // MaxLength 的事后回切（见类型注释 ①）：AppKit 没有变更前拦截入口，
        // 只能在上报**之前**把平台裁回 —— 顺序不能反。若先上报后裁剪，
        // Core 会照单收下超长值（订阅方拿到违反约束的 Text），且虚拟值与平台
        // 永久发散：下一次任意属性变更触发 MapText 时超长值又被写回平台再度击穿。
        if (textBoxView.MaxLength > 0 && text.Length > textBoxView.MaxLength)
        {
            text = LimitInsertion(text, textBoxView.MaxLength);
            field.StringValue = text;
        }

        if (text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(text, field, EventArgs.Empty));
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 AppKit 落地 —— 与 TextBlockHandler 同构：
    /// 纯色 → <c>DrawsBackground = true</c> + <c>BackgroundColor</c>；
    /// 其余形态（含 null）→ <c>DrawsBackground = false</c>。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } field) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasBackground) return;
            _hasBackground = false;
            _appliedColor = default;
            field.DrawsBackground = false;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;
        _hasBackground = true;
        _appliedColor = c;

        field.DrawsBackground = true;
        field.BackgroundColor = c.ToNSColor();
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 AppKit 落地：写 <c>TextColor</c>；
    /// "不干预"是还回捕获的原生色（TextBlockHandler 同一条注释：语义色跟随深浅色）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } field) return;

        if (!_capturedTextColor)
        {
            _originalTextColor = field.TextColor;
            _capturedTextColor = true;
        }

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            if (_originalTextColor is not null) field.TextColor = _originalTextColor;
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        field.TextColor = c.ToNSColor();
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (field.StringValue != text) field.StringValue = text;
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (field.PlaceholderString != placeholder) field.PlaceholderString = placeholder;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;
        // Editable=false 保留选中/复制能力，与 Core "只读 ≠ 禁用"契约逐字一致。
        if (field.Editable == virtualView.IsReadOnly) field.Editable = !virtualView.IsReadOnly;
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        // NSTextField 没有密码属性（NSSecureTextField 是另一个类，不能动态换宿主）。
        // 用 cell 替换：回显逻辑主要在 cell 里（见类型注释 ② ⚠️ 未经实机验证）。
        try
        {
            if (virtualView.IsPassword && field.Cell is not NSSecureTextFieldCell)
                field.Cell = new NSSecureTextFieldCell();
            // 不支持"密码 → 明文"的逆操作（换回普通 cell 会丢编辑态）—— 切换场景降级。
        }
        catch
        {
            // 绑定缺失 / cell 拒换：静默降级为明文（能力矩阵已记）。
        }
    }

    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        // MaxLength 的拦截逻辑在 delegate 的 ControlTextDidChange 里（消费 handler 实例状态），
        // 这里只需保证 delegate 已装（ConnectHandler 负责）；无运行时动作。
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        // NSTextAlignment 是物理口径（Left/Right）；RTL + Start 与 WinForms 同一条记录。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => NSTextAlignment.Center,
            TextLayoutAlignment.End => NSTextAlignment.Right,
            _ => NSTextAlignment.Left,
        };
        if (field.Alignment != alignment) field.Alignment = alignment;
    }

    /// <summary>
    /// 字体落地（与 <see cref="TextBlockHandler"/> 共用同一份构造语义，量与画同源）。
    /// 默认实例重置为系统默认字体（13pt，NSTextField 的出厂默认）；
    /// 斜体对系统字体没有直接 API，降级（矩阵已记）。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var field = GetField(viewHandler);
        if (field is null) return;

        var style = virtualView.TextStyle;
        field.Font = FontFamilyResolver.UsesNativeDefault(style)
            ? NSFont.SystemFontOfSize(NSFont.SystemFontSize)!
            : AppleFonts.CreateAppKitFont(style);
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

    static NSTextField? GetField(ITextBoxHander? handler)
        => handler?.PlatformView?.View as NSTextField;

    /// <summary>
    /// NSTextField 的文本变化 delegate（基类是 NSControlTextEditingDelegate ——
    /// NSTextFieldDelegate 协议本身是空壳，ControlTextDidChange 在前者上）。
    /// Object 弱类型回传，cast 回 NSTextField 使用；
    /// MaxLength 的裁剪在上报前做（见 <see cref="TextBoxHandler.OnFieldTextChanged"/> 的注释）。
    /// </summary>
    // Standard InputMethod.IsInputMethodEnabled: the field editor's input context offers only Roman input sources while it is off.
    static void MapInputMethod(ITextBoxHander h, ITextBox v) { if (h.PlatformView?.View is { } field) ApplyInputSources(field, v); }
    static void ApplyInputSources(NSTextField field, ITextBox? v)
    {
        if (field.CurrentEditor is not NSTextView editor || editor.InputContext is not { } context) return;
        context.AllowedInputSourceLocales = Input.TextInputMethod.IsEnabled(v) ? null! : new[] { "NSAllRomanInputSourcesLocaleIdentifier" };
    }

    sealed class MxuiTextFieldDelegate(WeakReference<TextBoxHandler> target) : NSControlTextEditingDelegate, INSTextFieldDelegate
    {
        // The field editor exists only while editing: apply the input-method setting as editing begins.
        public override void ControlTextDidBeginEditing(NSNotification notification)
        {
            if (target.TryGetTarget(out var owner) && notification.Object is NSTextField field)
            {
                owner.ObserveEditor(field);
                ApplyInputSources(field, owner.VirtualView);
            }
        }
        public override void ControlTextDidEndEditing(NSNotification notification)
        {
            if (target.TryGetTarget(out var owner)) owner.StopObservingEditor();
        }

        public override void ControlTextDidChange(NSNotification notification)
        {
            if (!target.TryGetTarget(out var owner) || notification.Object is not NSTextField field) return;

            owner.OnFieldTextChanged(field);
        }
    }
}
