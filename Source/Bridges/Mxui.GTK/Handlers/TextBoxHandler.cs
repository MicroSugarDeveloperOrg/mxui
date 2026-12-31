using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBoxHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBox, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Entry>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="ITextBox"/> 的 GTK3 落地：宿主 <see cref="Gtk.Entry"/>。
///
/// <para>
/// <b>与 GTK4 侧逐条对应</b>（两个桥的硬约定：渲染结果一致优先，CSS 文本逐字一致），
/// 差别只在 API 形态：GTK3 是 <c>new CssProvider()</c> + <c>LoadFromData</c> +
/// <c>Widget.StyleContext</c>，GTK4 是 <c>CssProvider.New()</c> + <c>LoadFromString</c> +
/// <c>GetStyleContext()</c>。能力边界也一致：
/// Text/Placeholder（3.6+，GTK 3.24 支持）/ReadOnly/密码/MaxLength/对齐全有原生表达。
/// </para>
///
/// <para>
/// <b>密码模式的落点是 <c>Visibility = false</c></b>：GTK 语义是"隐藏文本"，
/// 回显符用默认不可见字符（GTA 的安全字符）—— 与 WinForms 的"用系统回显符"同一立场。
/// </para>
///
/// <para>
/// <b>只读 = <c>IsEditable = false</c></b>：Entry 保持可选中可复制，与 Core 契约
/// "只读 ≠ 禁用"逐字一致（本平台不需要降级）。
/// </para>
///
/// <para>
/// <b>TextChanged 双层防回环</b>：Entry 的 <c>Changed</c> 信号对程序化写 Text 同样触发，
/// 上报前先做桥侧值比较（WinForms 侧同一注释）；Core 侧闸门是第二道兜底。
/// </para>
/// </summary>
public partial class TextBoxHandler : ViewHandler<ITextBox, PlatformView<Native.Gtk.Entry>>, ITextBoxHander, IBackgroundSetter, IForegroundSetter, Input.IKeyboardCompositionSource, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    private readonly PlatformPreferences.GtkInputCasing _casing = new(gtk4: false);
    private static void MapCasing(ITextBoxHander handler, ITextBox view)
    {
        if (handler is TextBoxHandler owner)
            owner._casing.Mode = !view.IsPassword && view is Input.ITextInputCasing option
                ? option.CharacterCasing : CharacterCasing.Normal;
    }

    public bool IsComposing { get; private set; }
    private void Entry_PreeditChanged(IntPtr text)
    {
        IsComposing = !string.IsNullOrEmpty(Native.Utf8.Read(text));
        if (IsComposing) (VirtualView as Input.ITextInputPreeditTarget)?.CancelOwnedPreedit();
    }
    public TextBoxHandler()
        : base(TextBoxMapper, TextBoxCommandMapper)
    {
    }

    // CSS class 命名与 TextBlockHandler 同一前缀约定；font/bg/fg 各一个 class，
    // 各自独立 provider（"为什么刻意分开"见 TextBlockHandler 同名常量的注释）。
    const string FontCssClass = "mxui-textbox-font";
    const string ForegroundCssClass = "mxui-textbox-fg";
    const string BackgroundCssClass = "mxui-textbox-bg";

    Native.CssProvider? _fontProvider;
    Native.CssProvider? _foregroundProvider;
    Native.CssProvider? _backgroundProvider;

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

    protected override PlatformView<Native.Gtk.Entry> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.Entry();
        var entry = native;
        Native.Gtk.WidgetLayout.AlignStart(entry.Handle);
        return new GtkPlatformView<Native.Gtk.Entry>(native);
    }

    private UIntPtr _changed, _cursor, _bound, _preedit;

    protected override void ConnectHandler(ITextBox virtualView, PlatformView<Native.Gtk.Entry> platformView)
    {
        // 文本变化上报：Changed 信号 → VirtualView.OnTextChanged()，上报前先比较
        //（见类型注释 —— 程序化写 Text 也触发 Changed）。
        if (platformView.View is not { } native) return;
        var weak = new WeakReference<TextBoxHandler>(this);
        try
        {
            _casing.Connect(native.Handle);
            _changed = native.Connect("changed", () =>
            {
                if (weak.TryGetTarget(out var handler))
                    handler.Entry_Changed(handler.PlatformView.Peer<Entry>(), EventArgs.Empty);
            }, GtkPeers.Report);
            var selection = new Native.Callbacks.Operation((_, _) =>
            {
                if (weak.TryGetTarget(out var handler) && handler.PlatformView.Peer<Entry>() is { } entry)
                    handler.ReportSelection(entry);
            }, GtkPeers.Report);
            _cursor = Native.Callbacks.ConnectNotify(native.Handle, "cursor-position", selection);
            _bound = Native.Callbacks.ConnectNotify(native.Handle, "selection-bound", selection);
            _preedit = Native.Callbacks.ConnectWithArgument(native.Handle, "preedit-changed",
                new Native.Callbacks.Operation((_, text) => { if (weak.TryGetTarget(out var handler)) handler.Entry_PreeditChanged(text); }, GtkPeers.Report));
        }
        catch { DisconnectSignals(native); throw; }
    }

    private void DisconnectSignals(Native.Gtk.Entry entry)
    {
        _casing.Disconnect();
        entry.Disconnect(_changed);
        entry.Disconnect(_cursor);
        entry.Disconnect(_bound);
        entry.Disconnect(_preedit);
        _changed = _cursor = _bound = _preedit = UIntPtr.Zero;
    }

    protected override void DisconnectHandler(ITextBox virtualView, PlatformView<Native.Gtk.Entry> platformView)
    {
        _scope.Apply(platformView.View, null);
        IsComposing = false;
        if (platformView.View is { } native) DisconnectSignals(native);
        _keyboardHintEditor = null;

        // provider 是我们自己 new 出来的托管资源（TextBlockHandler 同一条注释）。
        _fontProvider?.Dispose();
        _fontProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
    }

    void Entry_Changed(object? sender, EventArgs e)
    {
        if (PlatformView.View is not { } entry) return;
        if (VirtualView is not ITextBox textBoxView) return;
        if (entry.Text == textBoxView.Text && textBoxView is not Input.ITextInputPreeditTarget { HasOwnedPreedit: true }) return;

        textBoxView.OnTextChanged(new TextChangedEventArgs(entry.Text, sender, e));
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 GTK3 落地 —— 与 TextBlockHandler 同构。
    /// 带 <c>background-image: none</c>：Entry 与 Button 同属"主题会画底"的控件
    ///（Adwaita 的输入框有边框+底色样式），需要按钮那句 antidote 压掉主题底图。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView.Peer<Entry>() is not { } entry) return;

        var style = Native.StyleContext.Get(entry.Handle);
        if (!style.HasClass(BackgroundCssClass)) style.AddClass(BackgroundCssClass);

        if (_backgroundProvider is not null)
        {
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (!brush.TryGetSolid(out var color)) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(FormattableString.Invariant(
                $".{BackgroundCssClass} {{ background-color: {CssGradientText.ToCssColor(color)}; background-image: none; }}"));
        }
        catch (Exception)
        {
            // GTK 的 CSS 容错是"抛异常 + 整段作废"，本接口不许抛（TextBlockHandler 同一条注释）。
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;
        Native.Abi.gtk_widget_queue_draw(entry.Handle);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 GTK3 落地：纯 <c>color</c> 规则
    ///（与 TextBlockHandler 同构，无 <c>:not(:disabled)</c> —— 文本编辑没有按钮那种
    /// "禁用态交还主题灰化"要保的场景）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView.Peer<Entry>() is not { } entry) return;

        var style = Native.StyleContext.Get(entry.Handle);
        if (!style.HasClass(ForegroundCssClass)) style.AddClass(ForegroundCssClass);

        if (_foregroundProvider is not null)
        {
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        if (color is not { } c) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(FormattableString.Invariant(
                $".{ForegroundCssClass} {{ color: {CssGradientText.ToCssColor(c)}; }}"));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _foregroundProvider = provider;
        Native.Abi.gtk_widget_queue_draw(entry.Handle);
    }

    static void MapText(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;
        var text = virtualView.Text ?? string.Empty;
        var casing = (viewHandler as TextBoxHandler)?._casing;
        if (casing is not null) casing.Assigning = true;
        try { if (entry.Text != text) entry.Text = text; }
        finally { if (casing is not null) casing.Assigning = false; }
    }

    static void MapPlaceholder(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;
        var placeholder = virtualView.Placeholder ?? string.Empty;
        if (entry.PlaceholderText != placeholder) entry.PlaceholderText = placeholder;
    }

    static void MapIsReadOnly(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;
        // IsEditable=false 保留选中/复制能力，与 Core "只读 ≠ 禁用"契约一致（见类型注释）。
        if (entry.IsEditable == virtualView.IsReadOnly) entry.IsEditable = !virtualView.IsReadOnly;
    }

    // Standard TextInputContentType: the entry's input purpose (on-screen keyboard layout).
    static void MapContentType(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (viewHandler.PlatformView.View is not { } entry) return;
        var purpose = (int)MicroSugar.Mxui.PlatformPreferences.GtkTextInputPurpose.For(Input.TextInputMethod.DirectInputFor(virtualView));
        if (entry.InputPurpose != purpose) entry.InputPurpose = purpose;
    }

    static void MapIsPassword(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;
        // Visibility=false = 隐藏文本（见类型注释）；不可见字符用 GTK 默认，不自己钉。
        if (entry.Visibility == virtualView.IsPassword) entry.Visibility = !virtualView.IsPassword;
    }

    // 0 = 不限，GTK 与 Core 同语义（gtk_entry_set_max_length 文档原话），直接透传。
    static void MapMaxLength(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;
        if (entry.MaxLength != virtualView.MaxLength) entry.MaxLength = virtualView.MaxLength;
    }

    static void MapTextAlignment(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = viewHandler.PlatformView.View;
        if (entry is null) return;

        // Xalign 是 0..1 的相对口径（0 = 左 / 0.5 = 中 / 1 = 右），物理口径；
        // RTL + Start 的差异与 WinForms 同一条能力矩阵记录。
        var xalign = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => 0.5f,
            TextLayoutAlignment.End => 1.0f,
            _ => 0.0f,
        };
        if (Math.Abs(entry.Xalign - xalign) > 1e-6) entry.Xalign = xalign;
    }

    /// <summary>
    /// 字体落地：CSS font-* 规则（与 <see cref="TextBlockHandler.BuildFontCss"/> 逐字一致，
    /// <b>font-size 用 pt</b> —— 与 TextBlockHandler 同一条 2026-09-29 修复：磅由 Pango 按
    /// Windows DPI 解析，px 直通设备像素两种乘法实测都不对）。默认实例返回 null = 撤下 provider。
    /// </summary>
    static void MapTextStyle(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;

        var handler = (TextBoxHandler)viewHandler;
        var style = Native.StyleContext.Get(entry.Handle);
        if (!style.HasClass(FontCssClass)) style.AddClass(FontCssClass);

        if (handler._fontProvider is not null)
        {
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
        }

        var css = BuildFontCss(virtualView.TextStyle, entry);
        if (css is null) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(css);
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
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
        int w = Dpi.ToPixel(virtualView.Width, entry);
        Native.Gtk.WidgetLayout.Width(entry.Handle, w);
    }

    static void MapHeight(ITextBoxHander viewHandler, ITextBox virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;
        int h = Dpi.ToPixel(virtualView.Height, entry);
        Native.Gtk.WidgetLayout.Height(entry.Handle, h);
    }

    static void MapSetFrame(ITextBoxHander viewHandler, ITextBox virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var entry = GetEntry(viewHandler);
        if (entry is null) return;

        // ① 尺寸；② 位置转交能力查询 —— 与 TextBlockHandler.MapSetFrame 完全同构。
        Native.Abi.gtk_widget_set_size_request(entry.Handle, Dpi.ToPixel(rect.Width, entry), Dpi.ToPixel(rect.Height, entry));
        GtkFrameHosts.From(GtkPeers.Parent(entry))?.SetChildFrame(entry, rect);
    }

    static Entry? GetEntry(ITextBoxHander? handler)
        => handler?.PlatformView.Peer<Entry>();
}
