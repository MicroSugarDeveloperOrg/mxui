using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="ITextBox"/> 的 Wasm 落地：宿主 <c>&lt;input type="text"&gt;</c>。
///
/// <para>
/// <b>全部属性都有原生表达</b>：
/// value/placeholder/readonly/maxlength/type=password/text-align/字体/颜色。
/// </para>
///
/// <para>
/// <b>两个 DOM 封送陷阱（实现注释的核心）</b>：
/// ① <c>readOnly</c>/<c>checked</c> 这类布尔 IDL 属性<b>不能用 SetProperty 写</b> ——
/// JSImport 只能封送字符串，<c>el.readOnly = "false"</c> 里 "false" 是非空字符串、
/// 按真值处理，永远撤不掉。布尔开关一律走 attribute（<c>readonly</c> 的存在/移除），
/// 这是 HTML attribute 的原生语义，天然对齐。
/// ② 文本不走 <c>SetText/GetText</c>（那是 textContent，对 input 无效）——
/// 输入框的值是 <c>value</c> <b>property</b> 而不是 attribute：用户输入只改 property，
/// 用 attribute 读回会拿到初始值。
/// </para>
///
/// <para>
/// <b>input 事件上报</b>：与 WindowHandler 的 viewport resize 同一套 On/Off 句柄模式
///（C# 委托必须自己持有，否则被回收后回调悬空）。上报前先做桥侧值比较 ——
/// 程序化写 <c>value</c> 不触发 <c>input</c>，比较只是对称保险。
/// </para>
///
/// <para>
/// <b>测量同源</b>：本 handler 与 TextMeasurer 是同一个浏览器排版引擎，量与画同源。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<JSObject>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.ISoftKeyboardController
{
    private readonly ViewListeners _listeners = new();

    public Input.SoftKeyboardCapabilities SoftKeyboardCapabilities => (Input.SoftKeyboardCapabilities)DomApiInterop.SoftKeyboardCapabilities();
    public Input.SoftKeyboardResult SetSoftKeyboardVisible(bool visible) => PlatformView?.View is { } element ? (Input.SoftKeyboardResult)DomApiInterop.SetSoftKeyboardVisible(element, visible) : Input.SoftKeyboardResult.NoFocusedEditor;
    public void ResetSoftKeyboardPolicy() { }
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(Input.ITextInputCasing.CharacterCasing)] = static (handler, view) =>
        {
            if (handler is TextBoxHandler owner)
                owner._casing = (view as Input.ITextInputCasing)?.CharacterCasing ?? CharacterCasing.Normal;
        },
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapUseSystemSoftKeyboard,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(ITextBox.IsPassword)] = MapIsPassword,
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

    // input 事件句柄 + 委托（成对保存，Disconnect 时摘除 —— WindowHandler 同一条注释）。
    private CharacterCasing _casing;
    int _inputHandle;

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var input = DomApiInterop.CreateElement("input");
        DomApiInterop.SetAttribute(input, "type", "text");
        // 与 ButtonHandler/TextBlockHandler 同一条出生约定：绝对定位 + overflow:hidden。
        DomApiInterop.SetStyle(input, "position", "absolute");
        DomApiInterop.SetStyle(input, "overflow", "hidden");
        return new PlatformView<JSObject>(input, nint.Zero, input.Dispose);
    }

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<JSObject> platformView)
    {
        if (platformView.View is not { } input) return;

        _onSelection = ReportSelection;
        _selectionHandle = _listeners.On(input, "selectionchange", _onSelection);
        var weak = new WeakReference<TextBoxHandler>(this);
        _inputHandle = _listeners.OnTextEdit(input, (original, text, caret) =>
            weak.TryGetTarget(out var owner) && owner.VirtualView is ITextBox { IsPassword: false }
                ? Input.TextCasing.ConvertComposition(original, text, caret, owner._casing) : text,
            value => { if (weak.TryGetTarget(out var target)) target.OnInput(value); });
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<JSObject> platformView)
    {
        if (_inputHandle != 0)
        {
            _listeners.Off(_inputHandle);
            _inputHandle = 0;
        }
        if (_selectionHandle != 0) _listeners.Off(_selectionHandle);
        _selectionHandle = 0;
        _onSelection = null;
    }

    void OnInput(string value)
    {
        if (PlatformView?.View is not { } input) return;
        if (base.VirtualView is not ITextBox textBoxView) return;
        if (value == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(value, input, EventArgs.Empty));
    }

    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } input) return;

        DomApiInterop.SetBackgroundColor(
            input,
            brush.TryGetSolid(out var color) ? CssGradientText.ToCssColor(color) : string.Empty);
    }

    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } input) return;

        var css = color is { } c ? CssGradientText.ToCssColor(c) : string.Empty;
        if (DomApiInterop.GetStyle(input, "color") != css)
            DomApiInterop.SetStyle(input, "color", css);
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;
        var text = virtualView.Text ?? string.Empty;
        // value 是 property 不是 attribute（见类型注释 ②）。
        if (input.HasProperty("mxuiCasingPreview") && DomApiInterop.GetProperty(input, "mxuiCasingPreview") == text) return;
        if (DomApiInterop.GetProperty(input, "value") != text)
            DomApiInterop.SetProperty(input, "value", text);
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (DomApiInterop.GetProperty(input, "placeholder") != placeholder)
            DomApiInterop.SetProperty(input, "placeholder", placeholder);
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;

        // 布尔走 attribute 而不是 property（见类型注释 ①）：
        // readonly 的存在性就是开关本身，removeAttribute 才是真正的"撤下"。
        if (virtualView.IsReadOnly) DomApiInterop.SetAttribute(input, "readonly", "");
        else DomApiInterop.RemoveAttribute(input, "readonly");
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;
        var type = virtualView.IsPassword ? "password" : "text";
        if (DomApiInterop.GetAttribute(input, "type") != type)
            DomApiInterop.SetAttribute(input, "type", type);
    }

    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;

        // 0 = 不限：HTML 的 maxlength 属性不存在即不限（0 值会被浏览器当不限处理，
        // 但显式 removeAttribute 语义更干净 —— 与 readonly 的 attribute 口径一致）。
        if (virtualView.MaxLength > 0)
        {
            var max = virtualView.MaxLength.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (DomApiInterop.GetAttribute(input, "maxlength") != max)
                DomApiInterop.SetAttribute(input, "maxlength", max);
        }
        else
        {
            DomApiInterop.RemoveAttribute(input, "maxlength");
        }
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;

        // CSS 的 text-align 是物理口径（Left/Right），与 WinUI/WinForms 同一条记录。
        var align = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => "center",
            TextLayoutAlignment.End => "right",
            _ => "left",
        };
        if (DomApiInterop.GetStyle(input, "text-align") != align)
            DomApiInterop.SetStyle(input, "text-align", align);
    }

    /// <summary>
    /// 字体落地：CSS font-* 内联样式（与 TextMeasurer 是同一排版引擎，量与画同源）。
    /// 默认实例写空串 = 移除该条内联样式，交还页面默认字体。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;

        var style = virtualView.TextStyle;
        var family = WasmFonts.FamilyList(style) ?? string.Empty;
        var weight = Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var fontStyle = style.Style == FontStyle.Italic ? "italic" : string.Empty;
        var size = FontFamilyResolver.UsesNativeDefault(style)
            ? string.Empty
            : FormattableString.Invariant($"{style.FontSize:0.###}px");

        if (DomApiInterop.GetStyle(input, "font-family") != family)
            DomApiInterop.SetStyle(input, "font-family", family);
        if (DomApiInterop.GetStyle(input, "font-size") != size)
            DomApiInterop.SetStyle(input, "font-size", size);
        if (DomApiInterop.GetStyle(input, "font-weight") != weight)
            DomApiInterop.SetStyle(input, "font-weight", weight);
        if (DomApiInterop.GetStyle(input, "font-style") != fontStyle)
            DomApiInterop.SetStyle(input, "font-style", fontStyle);
    }

    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;
        var w = Npx(virtualView.Width);
        if (DomApiInterop.GetStyle(input, "width") != w) DomApiInterop.SetStyle(input, "width", w);
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;
        var h = Npx(virtualView.Height);
        if (DomApiInterop.GetStyle(input, "height") != h) DomApiInterop.SetStyle(input, "height", h);
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var input = GetElement(viewHandler);
        if (input is null) return;

        // CSS px = 逻辑像素，无换算（TextBlockHandler 同一条注释）。
        DomApiInterop.SetStyle(input, "left", Npx(rect.X));
        DomApiInterop.SetStyle(input, "top", Npx(rect.Y));
        DomApiInterop.SetStyle(input, "width", Npx(rect.Width));
        DomApiInterop.SetStyle(input, "height", Npx(rect.Height));
    }

    static string Npx(double value) => FormattableString.Invariant($"{value:0.###}px");

    static JSObject? GetElement(ITextBoxHander? handler)
        => handler?.PlatformView?.View;
}
