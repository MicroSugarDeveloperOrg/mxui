using Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<Gtk.Button>>;

namespace MicroSugar.Mxui.GTK4;

public class ButtonHandler : ViewHandler<IButton, PlatformView<Button>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    /// <summary>
    /// 承载按钮底色用的 CSS class 名。与 GTK3 侧同名同义
    /// （<c>PanelHandler</c> 上那段"为什么用 class 而不是节点名"的说明在此同样成立）。
    /// </summary>
    const string BackgroundCssClass = "mxui-button-bg";

    /// <summary>
    /// 承载按钮文字色用的 CSS class 名。与 GTK3 侧同名同义
    /// （"为什么与背景那个 class 分开"的理由见 GTK3 侧的同名常量）。
    /// </summary>
    const string ForegroundCssClass = "mxui-button-fg";

    /// <summary>
    /// 承载按钮字体用的 CSS class 名（<c>IButton.TextStyle</c>）。与 GTK3 侧同名同义
    /// （"为什么与前两个 class 分开"的理由见 GTK3 侧的同名常量）。
    /// </summary>
    const string FontCssClass = "mxui-button-font";

    // gtk_style_context_add_provider 只做「插入」不做「替换」：重挂前先 RemoveProvider 再 Dispose。
    CssProvider? _backgroundProvider;

    // 同上，但这一份只承载 color。
    CssProvider? _foregroundProvider;

    // 同上，但这一份只承载 font-*。
    CssProvider? _fontProvider;

    /// <summary>
    /// <see cref="IView.Background"/> 的 GTK4 落地。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— 一段 <c>background-color</c>。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（撤下 provider，交还主题默认外观）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>实现与 GTK3 侧逐条对应</b>，CSS 文本<b>逐字一致</b>（两个桥的硬约定：
    /// 渲染结果一致优先，所以不各拼一套）。差别只在 API 形态：
    /// GTK3 是 <c>new CssProvider()</c> + <c>LoadFromData</c> + <c>Widget.StyleContext</c>，
    /// GTK4 是 <c>Gtk.CssProvider.New()</c> + <c>LoadFromString</c> + <c>Widget.GetStyleContext()</c>。
    /// </para>
    ///
    /// <para>
    /// <b><c>background-image: none</c> 为什么必须有</b>：GTK 的按钮主题用 <c>background-image</c>
    /// 画按钮底色，而它画在 <c>background-color</c> <b>之上</b> —— 只写颜色会被主题那层渐变压掉，
    /// 表现为"设了背景完全没反应"。完整理由与"容器侧绝不能写这一句"的对照，
    /// 见 GTK3 侧同名方法的注释（两边结论相同，不在这里各写一份）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么这里要接住异常</b>：GTK 的 CSS 解析容错是"抛 <c>GLib.GException</c> +
    /// 整条规则作废"，而 <see cref="IBackgroundSetter"/> 的硬约束是<b>绝不抛</b>。
    /// 所以把解析失败收敛成"不干预"，与其它画不出来的形态汇合（理由同 GTK3 侧）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        var styleContext = button.GetStyleContext();

        // 让选择器有东西可匹配：class 加在控件自己身上。
        if (!styleContext.HasClass(BackgroundCssClass)) styleContext.AddClass(BackgroundCssClass);

        // 先撤下上一次的 provider。下面若判定为"不干预"就到此为止。
        if (_backgroundProvider is not null)
        {
            styleContext.RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        // 纯色之外一律不干预：null（不干预）/ 渐变 / 贴图 / 认不出的形态。
        if (!brush.TryGetSolid(out var color)) return;

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(BuildCss(color));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;

        // "底色变了、尺寸没变"最容易漏掉重绘 —— 显式排一次（与容器侧一致）。
        button.QueueDraw();
    }

    /// <summary>
    /// 生成那一段 CSS。与 GTK3 侧逐字一致（见方法注释里的桥级约定）。
    /// </summary>
    static string BuildCss(MicroSugar.Mxui.Media.Color color)
        => FormattableString.Invariant(
            $".{BackgroundCssClass} {{ background-image: none; background-color: {CssGradientText.ToCssColor(color)}; }}");

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 GTK4 落地：给按钮挂一段 <c>color</c>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b>，没有降级分支
    /// （CSS 的 <c>color</c> 就是一个颜色；理由同 GTK3 侧）。
    /// </para>
    ///
    /// <para>
    /// <b>实现与 GTK3 侧逐条对应</b>，CSS 文本<b>逐字一致</b>（两个桥的硬约定：
    /// 渲染结果一致优先，所以不各拼一套）。差别只在 API 形态：
    /// GTK3 是 <c>new CssProvider()</c> + <c>LoadFromData</c> + <c>Widget.StyleContext</c>，
    /// GTK4 是 <c>Gtk.CssProvider.New()</c> + <c>LoadFromString</c> + <c>Widget.GetStyleContext()</c>。
    /// 两条与 GTK3 完全相同的结论在这里同样成立，理由不重复：
    /// <list type="number">
    /// <item><b>只写按钮自己身上就够</b>，不必连内部的 <c>label</c> 子节点一起命中
    /// （<c>color</c> 可继承，GTK4 实测同结论）。</item>
    /// <item><b>选择器限定在 <c>:not(:disabled)</c></b>：GTK 的层叠是提供者优先级压倒特异性的，
    /// 不带伪类会把主题的禁用灰化一起盖住。限定之后禁用态交还主题，
    /// <b>本平台"灰着的按钮看起来还是灰的"成立</b>（<c>SetBackground</c> 那边没有这一层限定，
    /// 见 GTK3 侧对这一处不对称的说明）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>实测记录（2026-09-16，<c>btnfg-mxui-probe</c>；GTK4 的字形比 GTK3 更细，
    /// 小字号下**没有**纯色核心像素，所以判据是"混合色落在哪条线上"）</b>：
    /// <list type="bullet">
    /// <item>深底白字：文字像素是 <c>#BFBFDF</c>(95) / <c>#8080C0</c>(139) / <c>#4040A0</c>(90)
    /// —— 全部落在<b>白↔<c>#000080</c></b> 这条混合线上（三档覆盖率）。
    /// 若文字用的是主题默认灰，混合线会是"灰↔深蓝"，绝不会出现 <c>#BFBFDF</c> 这种高亮度值
    /// （灰 146 与深蓝的 75% 混合只有 <c>#6D6FAF</c>）⇒ <b>字色确实是白</b>。</item>
    /// <item>浅底黑字：<c>#7F7F7F</c>(130) / <c>#000000</c>(120) / <c>#BFBFBF</c>(76) —— 落在黑↔白线上 ✓。</item>
    /// <item>只设前景（无背景）：<c>#FD3E3E</c>(97) / <c>#FF0000</c>(87) / <c>#FC7B7B</c>(71) ✓，
    /// 底色是主题默认脸（GTK4 的默认脸本身是一段近白渐变）。</item>
    /// <item>半透明前景 <c>A=128</c>：不抛异常，文字像素 <c>#207000</c> / <c>#605000</c> / <c>#804000</c>
    /// 全部落在"红↔绿底"的合成线上（对应 12.6% / 37.5% / 50% 覆盖率 × alpha）
    /// ⇒ <b>alpha 与底色合成</b>。</item>
    /// <item><b>禁用态 A/B</b>：不加伪类时禁用格是白↔青混合（<c>#FFFFFF</c>127 / <c>#BFDFDF</c>140 /
    /// <c>#40A0A0</c>156）；加上 <c>:not(:disabled)</c> 后同一格的计数**逐位不变**、
    /// 但换成了灰↔青混合（<c>#929595</c>127 / <c>#6D9090</c>140 / <c>#258585</c>156）
    /// ⇒ 禁用态回到主题默认字色，且字形覆盖一个像素都没动。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么要接住异常</b>：GTK 的 CSS 解析容错是"抛 <c>GLib.GException</c> +
    /// 整段作废"，而 <see cref="IForegroundSetter"/> 的硬约束是<b>绝不抛</b> ——
    /// 解析失败退化成"不干预"（理由同 GTK3 侧）。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(MicroSugar.Mxui.Media.Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        var styleContext = button.GetStyleContext();

        // 让选择器有东西可匹配（与背景侧同一个做法）。
        if (!styleContext.HasClass(ForegroundCssClass)) styleContext.AddClass(ForegroundCssClass);

        // 先撤下上一次的 provider，下面若判定为"不干预"就到此为止。
        if (_foregroundProvider is not null)
        {
            styleContext.RemoveProvider(_foregroundProvider);
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        // null = 不干预：撤下规则，文字交还主题默认色。
        if (color is not { } c) return;

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(BuildForegroundCss(c));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _foregroundProvider = provider;

        // "颜色变了、尺寸没变"最容易漏掉重绘 —— 显式排一次（与背景侧一致）。
        button.QueueDraw();
    }

    /// <summary>生成那段 <c>color</c> 规则。与 GTK3 侧逐字一致（见方法注释里的桥级约定）。</summary>
    static string BuildForegroundCss(MicroSugar.Mxui.Media.Color color)
        => FormattableString.Invariant(
            $".{ForegroundCssClass}:not(:disabled) {{ color: {CssGradientText.ToCssColor(color)}; }}");

    public static IPropertyMapper<IButton, IButtonHander> ButtonMapper = new PropertyMapper<IButton, IButtonHander>(ViewHandler.ViewMapper)
    {
        [nameof(IButton.Content)] = MapContent,
        [nameof(IButton.IsEnabled)] = MapIsEnabled,
        [nameof(IButton.Width)] = MapWidth,
        [nameof(IButton.Height)] = MapHeight,
        // 前景键在本桥自己的 ButtonMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(IButton.Foreground)] = ForegroundMapping.Map,

        // 字体同理注册在本桥自己的 ButtonMapper 上，落地见 MapTextStyle。
        [nameof(IButton.TextStyle)] = MapTextStyle,
    };

    public static ICommandMapper<IButton, IButtonHander> ButtonCommandMapper = new CommandMapper<IButton, IButtonHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Button> CreatePlatformElement()
    {
        Button button = Button.New();
        // GTK4 里 GtkWidget 默认 Fill：不写 Halign / Valign 时按钮会被父容器拉到满格，
        // WidthRequest / HeightRequest 只作为"最小尺寸"参与布局，观感上等于没生效。
        // 必须设为 Start 才能让 Width / Height 映射成实际尺寸。
        button.Halign = Align.Start;
        button.Valign = Align.Start;
        button.Hexpand = false;
        button.Vexpand = false;
        return new PlatformView<Button>(button, button.Handle.DangerousGetHandle(), button.Dispose);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        // 点击上报：原生信号 → VirtualView.OnClick()。与 WindowHandler 的
        // OnCloseRequest 同一结构 —— 句柄式订阅，字段持引用保证 Unsubscribe 对得上。
        if (platformView.View is { } button)
        {
            _onClicked = Gtk4WeakSignal.For<ButtonHandler, Button>(this, static (handler, sender, args) => handler.Button_Clicked(sender, args));
            button.OnClicked += _onClicked;
        }
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<Button> platformView)
    {
        _scope.Apply(platformView.View, null);
        if (platformView.View is { } button && _onClicked is not null)
            button.OnClicked -= _onClicked;
        _onClicked = null;

        // provider 是我们自己 new 出来的托管资源，不主动放掉会跟着 handler 泄漏
        // （平台视图本身由基类 Dispose，管不到它）。
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _fontProvider?.Dispose();
        _fontProvider = null;
    }

    GObject.SignalHandler<Button>? _onClicked;

    // 上报平台原始数据（见 ClickEventArgs）。GTK4 的 OnClicked 信号不带参数，
    // sender 就是按钮，所以 NativeEvent 传它 —— 本平台能提供的最完整的一份。
    void Button_Clicked(Button sender, EventArgs args)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, args));

    // 静态 Map* 只拿得到接口形式的 handler，而 IViewHandler.PlatformView 的实现转发到泛型基类
    // 那个 `?? throw` 的属性 —— 未装配时会抛而不是返回 null。退回可空的非泛型 ViewHandler 再转型。
    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 GTK4 落地：与背景 / 前景同一套机制 ——
    /// 给按钮的 <c>StyleContext</c> 加自己的 class，再挂一段只含 <c>font-*</c> 的 CSS。
    ///
    /// <para>
    /// ★ <b>字号用磅而不是逻辑像素</b>：GTK 的 <c>font-size</c> 收印刷磅，而
    /// <see cref="Typography.FontDescriptor.FontSize"/> 是逻辑像素 ⇒ 过
    /// <see cref="Typography.FontUnits.ToPoints"/> 换算（与 DPI 无关）。
    /// 与 <c>TextBlockHandler</c> 里那段是<b>同一语义</b>（本仓惯例：各控件各写一份、两边同步改）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>改字体会改变按钮的内容尺寸</b>，但重新测量的时机由 Core 负责（<c>Button</c> 把失效
    /// 排在 Handler 下发之后，见 <see cref="IButton.TextStyle"/>）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;

        var handler = (ButtonHandler)viewHandler;
        var styleContext = button.GetStyleContext();
        if (!styleContext.HasClass(FontCssClass)) styleContext.AddClass(FontCssClass);

        if (BuildFontCss(virtualView.TextStyle) is not { } css)
        {
            // 默认描述符（= 不干预）：撤下这一份 provider，交还平台默认字体。
            if (handler._fontProvider is null) return;
            styleContext.RemoveProvider(handler._fontProvider);
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
            return;
        }

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(css);
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        if (handler._fontProvider is { } previous) styleContext.RemoveProvider(previous);
        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        handler._fontProvider = provider;
        button.QueueResize();
    }

    /// <summary>把描述符编成一段只作用于本 class 的 CSS；默认描述符返回 <c>null</c>（= 不干预）。</summary>
    static string? BuildFontCss(Typography.FontDescriptor style)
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

    static Button? GetButton(IButtonHander? handler)
        => handler?.PlatformView?.View as Button;

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        var content = virtualView.Content ?? string.Empty;
        if (button.Label != content) button.Label = content;
    }

    // GTK 的"启用态"叫 Sensitive：不敏感时灰显且不派发事件。
    //
    // 读的是<b>合成启用态</b>（用户意图 且 命令可执行），不是 IButton.IsEnabled 那个纯用户意图。
    // 通知键名仍是 IsEnabled —— Core 在合成值变化时用同一个键下发，所以本文件不知道
    // 命令的存在，也不需要知道（理由见 IButton.IsEnabledEffective）。
    static void MapIsEnabled(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        if (button.Sensitive != virtualView.IsEnabledEffective) button.Sensitive = virtualView.IsEnabledEffective;
    }

    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        // 与 MapSetFrame 走同一个 DPI 换算入口：两者改的是同一个原生属性（最小尺寸请求），
        // 必须同一套单位/取整规则，否则"谁后写谁生效"会让控件尺寸取决于映射顺序。
        // GTK3 桥就是这么踩的坑（2026-09-17：Canvas 里第一个按钮 210x44 而非 210x66）。
        int w = Dpi.ToGtkSize(virtualView.Width, button);
        if (button.WidthRequest != w) button.WidthRequest = w;
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        int h = Dpi.ToGtkSize(virtualView.Height, button);
        if (button.HeightRequest != h) button.HeightRequest = h;
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;

        // ① 尺寸落地 —— 写在自己身上，与容器无关。
        // GTK4 里 SetSizeRequest 是 widget 的最小尺寸请求，Halign/Valign 依赖它才有意义。
        button.SetSizeRequest(Dpi.ToGtkSize(rect.Width, button), Dpi.ToGtkSize(rect.Height, button));

        // ② 位置落地 —— 交给"父容器"去做，但**不问父容器的类型**。
        //
        // GTK 没有 child.SetPosition(x, y) 这样的 API：GTK4 里位置只能作为
        // child.Allocate(w, h, -1, Gsk.Transform.Translate(point)) 的第四个参数传下去，
        // 而**谁来调 Allocate** 由父容器的 layout manager 决定。
        // 所以这一步必须转交出去 —— 与 WinForms / WinUI / iOS / Wasm 那些
        // "位置写在子控件自己身上"的平台不同，这是 GTK 工具箱的固有限制。
        //
        // 但"转交给谁"不能靠列举容器类型。原写法是：
        //     if (button.Parent is Fixed) Move(...)
        //     else if (button.Parent is Box box && Layout.From(box) is { } host) …
        // 那样每加一种容器就要回来改这里，而且 else 没有兜底 ——
        // 新容器会静默拿到"不定位"，控件停在 (0,0)，是最难查的一类坏法。
        //
        // 现在改成**能力查询**：父能不能接纳一个帧？能就交给它，不能就什么都不做。
        // 新增容器只需"实现 IGtkFrameHost + 登记"，不需要动这里一行代码。
        //
        // rect 是**相对父容器**的坐标（Core 算出来的就是），
        // GtkFrameHosts 后面拿到的是承载子元素的那个 Widget（Layout 登记的是它的 Box、
        // Canvas 登记的是 Fixed）—— 与 button.Parent 是同一个对象，所以直接查表即命中。
        GtkFrameHosts.From(button.Parent)?.SetChildFrame(button, rect);
    }


    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 GTK4 落地：<c>gtk_widget_get_preferred_size()</c>。
    ///
    /// <para>
    /// <b>与 GTK3 桥是同一个调用</b>：GirCore 与旧版 GtkSharp 都曾把这个 C API 绑成
    /// <c>GetPreferredSize(out Requisition minimum, out Requisition natural)</c>
    /// （唯一差别是 <c>Requisition</c> 的成员在 GirCore 上是<b>属性</b>、在 GtkSharp 上是<b>字段</b>）。
    /// GTK3 那条路已<b>真机验证</b>"分配无关"：realize 之后再 <c>SizeAllocate(300x90)</c>，
    /// natural 逐位不变；换长文字才变大。GTK4 用的是同一个 C API，语义相同。
    /// </para>
    ///
    /// <para>
    /// <b>取 natural 而不是 minimum</b>：natural 是"内容排开需要多大"，minimum 是"再压也不能低于"
    /// （可以低到省略文字）。Core 拿它当父容器的布局输入，用 minimum 会让按钮一开场就被压到最小。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：GTK 报的是<b>应用像素</b>，Core 的口径是 DIP —— 过 <see cref="Dpi.ToDip"/>
    /// （与 <c>MapSetFrame</c> 里 <c>Dpi.ToGtkSize</c> 反方向）。150% 缩放下不过换算差 1.5 倍。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>未 realize 时 GTK 会报 0</b>（GTK3 已实测；GTK4 <b>未在本机验证</b> —— 本机没有 GTK4 原生库）。
    /// 那种时候本方法返回 <c>false</c>，Core 退回"缺省 0"，与既有行为一致、无害。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        try
        {
            button.GetPreferredSize(out _, out var natural);
            if (natural.Width <= 0 || natural.Height <= 0) return false;

            size = new Size(Dpi.ToDip(natural.Width, button), Dpi.ToDip(natural.Height, button));
            return size.Width > 0 && size.Height > 0;
        }
        catch
        {
            // 控件未 realize / GDK 未初始化 / 已释放：按"答不出"处理（Core 退回缺省 0）。
            // 宁可这一次量不出来，也不能让布局因为一次查询失败而崩 —— 与 Dpi 里那些 catch 同一立场。
            return false;
        }
    }
}
