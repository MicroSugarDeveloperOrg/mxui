using Gtk;
using GObject;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="ITextBox"/> 的 GTK4 落地：宿主 <see cref="Gtk.Entry"/>。
///
/// <para>
/// <b>与 GTK3 侧逐条对应</b>（两个桥的硬约定：渲染结果一致优先，CSS 文本逐字一致），
/// 差别只在 API 形态（GTK3 侧类型注释里有对照）。能力边界一致：
/// Text/Placeholder/ReadOnly/
/// 密码/MaxLength/对齐全有原生表达。
/// </para>
///
/// <para>
/// <b>密码/只读语义与 GTK3 侧同一套</b>：Visibility=false 隐藏文本、
/// IsEditable=false 保持可选中复制（Core "只读 ≠ 禁用"契约）。
/// </para>
///
/// <para>
/// <b>Changed 信号</b>：与 ButtonHandler.OnClicked 同一套 GirCore 句柄模式 ——
/// 委托自己持有、Connect/Disconnect 成对挂摘（C# 委托不持留会被回收）。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<Entry>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.IKeyboardCompositionSource, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    private readonly PlatformPreferences.GtkInputCasing _casing = new(gtk4: true);
    private Gtk.EventControllerKey? _historyKeys;

    // GtkText restores deleted text through insert-text too. Observe its own
    // undo/redo gestures without consuming the event or changing the bindings.
    private void ObserveHistory(Gtk.Entry entry)
    {
        var keys = _historyKeys = Gtk.EventControllerKey.New();
        keys.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        keys.OnKeyPressed += Gtk4WeakSignal.WithResult<TextBoxHandler, Gtk.EventControllerKey, Gtk.EventControllerKey.KeyPressedSignalArgs>(
            this, static (handler, _, args) =>
            {
                if (handler._casing.Mode == CharacterCasing.Normal) return false;
                var key = new KeyEventArgs(Gtk4KeyMap.ToKey(args.Keyval), Gtk4KeyMap.ToModifiers(args.State), false);
                handler._casing.Replaying = Input.TextEditingGestures.IsPlatformGesture(Input.ApplicationCommands.Undo, key) ||
                    Input.TextEditingGestures.IsPlatformGesture(Input.ApplicationCommands.Redo, key);
                return false;
            });
        keys.OnKeyReleased += Gtk4WeakSignal.WithArgs<TextBoxHandler, Gtk.EventControllerKey, Gtk.EventControllerKey.KeyReleasedSignalArgs>(
            this, static (handler, _, _) => handler._casing.Replaying = false);
        entry.AddController(keys);
    }

    private static void MapCasing(ITextBoxHander handler, ITextBox view)
    {
        if (handler is TextBoxHandler owner)
            owner._casing.Mode = !view.IsPassword && view is Input.ITextInputCasing option
                ? option.CharacterCasing : CharacterCasing.Normal;
    }

    public bool IsComposing { get; private set; }
    private GObject.SignalHandler<Gtk.Text, Gtk.Text.PreeditChangedSignalArgs>? _onPreeditChanged;
    private Gtk.Text? _imeText;
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    // CSS class 命名与 TextBlockHandler/ButtonHandler 同一前缀约定。
    const string FontCssClass = "mxui-textbox-font";
    const string ForegroundCssClass = "mxui-textbox-fg";
    const string BackgroundCssClass = "mxui-textbox-bg";

    CssProvider? _fontProvider;
    CssProvider? _foregroundProvider;
    CssProvider? _backgroundProvider;

    public static IPropertyMapper<ITextBox, ITextBoxHander> TextBoxMapper = new PropertyMapper<ITextBox, ITextBoxHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBox.Text)] = MapText,
        [nameof(Input.ITextInputKeyboardOptions.UseSystemSoftKeyboard)] = MapUseSystemSoftKeyboard,
        [nameof(Input.ITextInputKeyboardOptions.ReturnKey)] = MapReturnKey,
        ["ReturnCommand"] = MapReturnKey,
        [nameof(ITextBox.Placeholder)] = MapPlaceholder,
        [nameof(ITextBox.IsReadOnly)] = MapIsReadOnly,
        [nameof(Input.ITextInputCasing.CharacterCasing)] = MapCasing,
        [nameof(ITextBox.IsPassword)] = static (handler, view) => { MapCasing(handler, view); MapIsPassword(handler, view); },
        [nameof(Input.ITextInputContentOptions.ContentType)] = MapContentType,
        [nameof(Input.ITextInputMethodOptions.IsInputMethodEnabled)] = MapContentType,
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

    protected override PlatformView<Entry> CreatePlatformElement()
    {
        var entry = Gtk.Entry.New();
        // GTK4 默认 Fill：不设 Start 时 SetSizeRequest 只是"最小尺寸"请求
        //（TextBlockHandler 同一条注释）。
        entry.Halign = Align.Start;
        entry.Valign = Align.Start;
        entry.Hexpand = false;
        entry.Vexpand = false;
        return new PlatformView<Entry>(entry, entry.Handle.DangerousGetHandle(), entry.Dispose);
    }

    GObject.SignalHandler<Gtk.Editable>? _onChanged;
    GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? _onNotify;

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<Entry> platformView)
    {
        // 文本变化上报：Changed 信号 → VirtualView.OnTextChanged()，上报前先比较
        //（程序化写 Text 也触发 Changed，与 GTK3 侧同一注释）。
        // Changed 信号挂在 Gtk.Editable 接口上（Entry 显式实现），按接口订阅。
        if (platformView.View is { } entry)
        {
            _onChanged = Gtk4WeakSignal.For<TextBoxHandler, Gtk.Editable>(this, static (handler, sender, args) => handler.Entry_Changed(sender, args));
            _onNotify = Gtk4WeakSignal.WithArgs<TextBoxHandler, GObject.Object, GObject.Object.NotifySignalArgs>(this, static (handler, sender, args) => handler.SelectionNotify(sender, args));
            entry.OnNotify += _onNotify;
            _onPreeditChanged = Gtk4WeakSignal.WithArgs<TextBoxHandler, Gtk.Text, Gtk.Text.PreeditChangedSignalArgs>(this, static (handler, _, e) =>
            {
                handler.IsComposing = !string.IsNullOrEmpty(e.Preedit);
                if (handler.IsComposing) (handler.VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit();
            });
            ((Gtk.Editable)entry).OnChanged += _onChanged;
            ObserveHistory(entry);
            _imeText = ((Gtk.Editable)entry).GetDelegate() as Gtk.Text;
            if (_imeText is not null) _casing.Connect(_imeText.Handle.DangerousGetHandle());
            if (_imeText is not null) _imeText.OnPreeditChanged += _onPreeditChanged;
        }
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<Entry> platformView)
    {
        _scope.Apply(platformView.View, null);
        IsComposing = false;
        if (_imeText is not null && _onPreeditChanged is not null) _imeText.OnPreeditChanged -= _onPreeditChanged;
        if (_historyKeys is { } keys) platformView.View?.RemoveController(keys);
        _historyKeys = null;
        _casing.Replaying = false;
        _casing.Disconnect();
        _imeText = null;
        _onPreeditChanged = null;
        if (platformView.View is { } entry && _onChanged is not null)
            ((Gtk.Editable)entry).OnChanged -= _onChanged;
        _onChanged = null;
        if (platformView.View is { } selectionEntry && _onNotify is not null) selectionEntry.OnNotify -= _onNotify;
        _onNotify = null;

        // provider 是我们自己 new 出来的托管资源（TextBlockHandler 同一条注释）。
        _fontProvider?.Dispose();
        _fontProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
    }

    void Entry_Changed(Gtk.Editable sender, EventArgs args)
    {
        if (VirtualView is not ITextBox textBoxView) return;
        var text = sender.GetText();
        if (text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(text, sender, args));
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 GTK4 落地 —— 与 TextBlockHandler 同构，
    /// 带 <c>background-image: none</c>（Entry 与 Button 同属"主题会画底"的控件，
    /// 理由见 GTK3 侧同名方法）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } entry) return;

        var styleContext = entry.GetStyleContext();
        if (!styleContext.HasClass(BackgroundCssClass)) styleContext.AddClass(BackgroundCssClass);

        if (_backgroundProvider is not null)
        {
            styleContext.RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (!brush.TryGetSolid(out var color)) return;

        var provider = CssProvider.New();
        try
        {
            provider.LoadFromString(FormattableString.Invariant(
                $".{BackgroundCssClass} {{ background-color: {CssGradientText.ToCssColor(color)}; background-image: none; }}"));
        }
        catch (Exception)
        {
            // GTK 的 CSS 容错是"抛异常 + 整段作废"，本接口不许抛（TextBlockHandler 同一条注释）。
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;
        entry.QueueDraw();
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 GTK4 落地：纯 <c>color</c> 规则
    ///（与 TextBlockHandler 同构，无 <c>:not(:disabled)</c>，理由见 GTK3 侧）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } entry) return;

        var styleContext = entry.GetStyleContext();
        if (!styleContext.HasClass(ForegroundCssClass)) styleContext.AddClass(ForegroundCssClass);

        if (_foregroundProvider is not null)
        {
            styleContext.RemoveProvider(_foregroundProvider);
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        if (color is not { } c) return;

        var provider = CssProvider.New();
        try
        {
            provider.LoadFromString(FormattableString.Invariant(
                $".{ForegroundCssClass} {{ color: {CssGradientText.ToCssColor(c)}; }}"));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _foregroundProvider = provider;
        entry.QueueDraw();
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editable = GetEditable(viewHandler);
        if (editable is null) return;
        var text = virtualView.Text ?? string.Empty;
        // GirCore 把 Editable 的文本属性绑定成 Text_（"Text" 撞名加下划线），
        // 走 GetText/SetText 方法更可读。
        var casing = (viewHandler as TextBoxHandler)?._casing;
        if (casing is not null) casing.Assigning = true;
        try { if (editable.GetText() != text) editable.SetText(text); }
        finally { if (casing is not null) casing.Assigning = false; }
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (entry.PlaceholderText != placeholder) entry.PlaceholderText = placeholder;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editable = GetEditable(viewHandler);
        if (editable is null) return;
        // 变更条件写成了同值比较：Editable 应等于 !IsReadOnly，二者相同才需要动
        //（GTK3 侧同一条表达式，那里的注释有逐分支验证）。
        if (editable.Editable == virtualView.IsReadOnly) editable.Editable = !virtualView.IsReadOnly;
    }

    // Standard TextInputContentType: the entry's input purpose (on-screen keyboard layout).
    static void MapContentType(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (viewHandler.PlatformView?.View is not { } entry) return;
        var purpose = MicroSugar.Mxui.PlatformPreferences.GtkTextInputPurpose.For(Input.TextInputMethod.DirectInputFor(virtualView));
        if (entry.InputPurpose != purpose) entry.InputPurpose = purpose;
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        if (entry.Visibility == virtualView.IsPassword) entry.Visibility = !virtualView.IsPassword;
    }

    // 0 = 不限，GTK 与 Core 同语义（GTK3 侧同一条注释）。
    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        if (entry.MaxLength != virtualView.MaxLength) entry.MaxLength = virtualView.MaxLength;
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var editable = GetEditable(viewHandler);
        if (editable is null) return;

        // Xalign 是 0..1 的相对口径（物理），挂在 Gtk.Editable 接口上；
        // RTL + Start 的差异与 WinForms 同一条记录。
        var xalign = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => 0.5f,
            TextLayoutAlignment.End => 1.0f,
            _ => 0.0f,
        };
        if (Math.Abs(editable.Xalign - xalign) > 1e-6) editable.Xalign = xalign;
    }

    /// <summary>
    /// 字体落地：CSS font-* 规则，与 GTK3 侧 <c>BuildFontCss</c> 逐字一致
    ///（两桥渲染一致的硬约定）。默认实例返回 null = 撤下 provider。
    /// <b>font-size 用 pt</b>（与 TextBlockHandler 同一条 2026-09-29 修复：磅由 Pango
    /// 按 Windows DPI 解析，px 直通设备像素两种乘法实测都不对）。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;

        var handler = (TextBoxHandler)viewHandler;
        var styleContext = entry.GetStyleContext();
        if (!styleContext.HasClass(FontCssClass)) styleContext.AddClass(FontCssClass);

        if (handler._fontProvider is not null)
        {
            styleContext.RemoveProvider(handler._fontProvider);
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
        }

        var css = BuildFontCss(virtualView.TextStyle, entry);
        if (css is null) return;

        var provider = CssProvider.New();
        try
        {
            provider.LoadFromString(css);
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        handler._fontProvider = provider;
    }

    static string? BuildFontCss(Typography.FontDescriptor style, Entry entry)
    {
        if (Typography.FontFamilyResolver.UsesNativeDefault(style)) return null;

        var parts = new List<string>(4);
        if (GtkFonts.CssFamilyList(style) is { } family)
            parts.Add(FormattableString.Invariant($"font-family: {family};"));
        parts.Add(FormattableString.Invariant(
            $"font-size: {Typography.FontUnits.ToPoints(style.FontSize):0.###}pt;"));
        parts.Add("font-weight: " + Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight).ToString(System.Globalization.CultureInfo.InvariantCulture) + ";");
        if (style.Style == Typography.FontStyle.Italic) parts.Add("font-style: italic;");
        return $".{FontCssClass} {{ {string.Join(" ", parts)} }}";
    }

    static void MapWidth(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        int w = Dpi.ToGtkSize(virtualView.Width, entry);
        if (entry.WidthRequest != w) entry.WidthRequest = w;
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        int h = Dpi.ToGtkSize(virtualView.Height, entry);
        if (entry.HeightRequest != h) entry.HeightRequest = h;
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;

        // ① 尺寸落地；② 位置落地转交能力查询 —— 与 TextBlockHandler.MapSetFrame 完全同构
        //（GTK 的位置只能随 Allocate 下发，逐条理由见那边的注释）。
        entry.SetSizeRequest(Dpi.ToGtkSize(rect.Width, entry), Dpi.ToGtkSize(rect.Height, entry));
        GtkFrameHosts.From(entry.Parent)?.SetChildFrame(entry, rect);
    }

    // GTK4 里 Entry 的 Text / Editable 都在 Gtk.Editable 接口上（Entry 显式实现），
    // 走接口取用；其余属性（Xalign/MaxLength/Visibility/PlaceholderText）是 Entry 自有。
    static Gtk.Editable? GetEditable(ITextBoxHander? handler)
        => handler?.PlatformView?.View as Gtk.Editable;

    static Entry? GetEntry(ITextBoxHander? handler)
        => handler?.PlatformView?.View as Entry;
}
