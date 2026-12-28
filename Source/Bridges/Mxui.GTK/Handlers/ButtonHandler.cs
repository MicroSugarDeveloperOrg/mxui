using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Button>>;

namespace MicroSugar.Mxui.GTK;

public class ButtonHandler : ViewHandler<IButton, PlatformView<Native.Gtk.Button>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
    }

    /// <summary>
    /// 承载按钮底色用的 CSS class 名。
    ///
    /// <para>
    /// 与容器侧用 class 而不是节点名是同一个理由（见 <c>PanelHandler.BackgroundCssClass</c>
    /// 的长注释）：CSS class 加在控件自己身上就一定匹配得上，不依赖 GTK 给这个节点
    /// 起的是什么名字。这里另起一个名字而不是复用容器的 <c>brush-host</c>，
    /// 是因为两者会挂在不同控件上、规则内容也不同 —— 分开更好排查。
    /// </para>
    /// </summary>
    const string BackgroundCssClass = "mxui-button-bg";

    /// <summary>
    /// 承载按钮文字色用的 CSS class 名。
    ///
    /// <para>
    /// 与背景那个 class <b>刻意分开</b>：两者是两段互不相干的规则
    /// （<c>background-*</c> 与 <c>color</c>），而且它们的"撤下"时机彼此独立 ——
    /// 用户可能只改背景、也可能只改前景。合成一个 class 就得让一次改动
    /// 重新生成另一边的 CSS，反而把两件事绑在一起。
    /// </para>
    /// </summary>
    const string ForegroundCssClass = "mxui-button-fg";

    /// <summary>
    /// 承载按钮字体用的 CSS class 名（<c>IButton.TextStyle</c>）。
    ///
    /// <para>
    /// 与前两个 class <b>刻意分开</b>：字体是第三段互不相干的规则
    /// （<c>font-family</c> / <c>font-size</c> / <c>font-weight</c> / <c>font-style</c>），
    /// 撤下时机也与背景 / 前景彼此独立。
    /// </para>
    /// </summary>
    const string FontCssClass = "mxui-button-font";

    // gtk_style_context_add_provider 只做「插入」不做「替换」，每次重新映射都新挂一个
    // provider 会让 cascade 单调增长、旧样式一直留在表里。
    // 所以由 Handler 持有当前 provider，重挂前先 RemoveProvider 再 Dispose。
    Native.CssProvider? _backgroundProvider;

    // 同上，但这一份只承载 color。
    Native.CssProvider? _foregroundProvider;

    // 同上，但这一份只承载 font-*（字号/字重会改变按钮的内容尺寸，见 MapTextStyle）。
    Native.CssProvider? _fontProvider;

    /// <summary>
    /// <see cref="IView.Background"/> 的 GTK3 落地。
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
    /// <b>为什么单靠 <c>background-color</c> 不够，必须同时写 <c>background-image: none</c></b>：
    /// GTK 的按钮主题（Adwaita）是<b>用 <c>background-image</c> 画按钮底色的</b>
    /// （一段 <c>linear-gradient</c>），而 CSS 里 <c>background-image</c> 画在
    /// <c>background-color</c> <b>之上</b>。只设颜色的话，主题那层渐变会把我们盖掉 ——
    /// 表现为"设了背景完全没反应"，正是这个属性当初被报成静默失效的形态。
    /// 显式写 <c>none</c> 把主题那层撤掉，颜色才露得出来。
    /// </para>
    ///
    /// <para>
    /// <b>容器侧不需要这一句</b>（<c>PanelHandler</c> 只写 <c>background-color</c>）：
    /// 容器是自研的 <c>Layout</c>，主题没给它画底色的规则，所以没有东西来盖我们。
    /// <b>同一个属性在这里必须写、在容器那边绝不能写</b> —— 改这段代码时不要"对齐"过去。
    /// </para>
    ///
    /// <para>
    /// <b>为什么这里要接住异常</b>：GTK 的 CSS 解析器容错方式是
    /// "抛 <c>GLib.GException</c> + 整条规则作废"，而不是 Web 那种"忽略未知属性"
    /// （2026-09-15 写 <c>box-sizing</c> 时实机崩过一次）。
    /// 而 <see cref="IBackgroundSetter"/> 的硬约束是<b>绝不抛</b> —— 背景是纯外观属性，
    /// 不配让一次属性赋值变成整个应用的崩溃。所以这里把失败收敛成"不干预"。
    /// 两条规则本身都已在 GTK3 3.24 上实测可用（见本方法的落地验证记录）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView.Peer<Button>() is not { } button) return;

        var style = Native.StyleContext.Get(button.Handle);

        // 让选择器有东西可匹配：class 加在控件自己身上。
        // 先用 HasClass 探一下 —— 重复连接时不会把同一个 class 累积成一长串。
        if (!style.HasClass(BackgroundCssClass)) style.AddClass(BackgroundCssClass);

        // 先撤下上一次的 provider。下面若判定为"不干预"就到此为止。
        if (_backgroundProvider is not null)
        {
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        // 纯色之外一律不干预：null（不干预）/ 渐变 / 贴图 / 认不出的形态。
        if (!brush.TryGetSolid(out var color)) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(BuildCss(color));
        }
        catch (Exception)
        {
            // 见方法注释：GTK 的 CSS 容错是"抛异常 + 整段作废"，而本接口不许抛。
            // 认不出就退化成"不干预"，与其它形态的降级路径汇合。
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;

        // AddProvider 会 invalidate 样式并触发重绘，但那一步未必同步落到本帧上；
        // 而"底色变了、尺寸没变"正是最容易漏掉重绘的场景。显式排一次更稳。
        Native.Abi.gtk_widget_queue_draw(button.Handle);
    }

    /// <summary>
    /// 生成那一段 CSS。<c>background-image: none</c> 的理由见
    /// <see cref="IBackgroundSetter.SetBackground"/>。
    ///
    /// <para>
    /// 颜色文本复用共享的 <see cref="CssGradientText.ToCssColor"/>，
    /// 与容器/窗口侧逐字同源 —— 不在这里自己拼一遍 RGBA。
    /// </para>
    /// </summary>
    static string BuildCss(Color color)
        => FormattableString.Invariant(
            $".{BackgroundCssClass} {{ background-image: none; background-color: {CssGradientText.ToCssColor(color)}; }}");

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 GTK3 落地：给按钮挂一段 <c>color</c>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// CSS 的 <c>color</c> 就是一个颜色，<b>没有任何降级分支</b>
    /// （这是前景收 <c>Color</c> 而非 <c>Brush</c> 的直接收益）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么单独一个 provider、单独一个 class</b>：与背景是两段互不相干的规则，
    /// 撤下时机也彼此独立 —— 合成一份就得让"只改前景"重新生成背景那段 CSS。
    /// 两个 provider 都挂在同一个 <c>StyleContext</c> 上、同为
    /// <c>StyleProviderPriority.Application</c>，规则里的属性名不重叠，不会互相覆盖。
    /// </para>
    ///
    /// <para>
    /// <b>选择器要不要连内部 <c>label</c> 一起命中 —— 实测不必</b>：
    /// <c>Gtk.Button</c> 的标题由它内部的 <c>GtkLabel</c> 子节点绘制
    /// （<c>Button.Label</c> 就是设给那个子节点的），而 CSS 的 <c>color</c> 是<b>可继承</b>属性，
    /// 所以只写在按钮自己身上就能落到标题上（GTK3 / GTK4 都实测确认）。
    /// 主题若在子节点上直接写过 <c>color</c>，继承才会被那条规则的"直接命中"顶掉 ——
    /// 真遇到那种主题时，本选择器要连子节点一起写（`…, .mxui-button-fg label`）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么限定 <c>:not(:disabled)</c> —— 把禁用态让回给主题</b>
    /// （这是本方法与<b>背景侧刻意不同</b>的一处）：我们的规则挂在
    /// <c>StyleProviderPriority.Application</c>，而 GTK 的层叠是
    /// <b>提供者优先级压倒选择器特异性</b>的，所以一条不带伪类的
    /// <c>.mxui-button-fg { color: … }</c> 会连主题的 <c>button:disabled { color: … }</c>
    /// 一起盖住 ⇒ <b>禁用态的文字仍是我们的颜色、按钮看起来还能点</b>。
    /// 加上 <c>:not(:disabled)</c> 之后，禁用时本规则不匹配、主题自己的灰化照常生效。
    /// <b>于是本平台"灰着的按钮看起来还是灰的"成立</b>，与 WinForms/WinUI 一致。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 背景侧目前没有这一层限定</b>（<c>SetBackground</c> 的规则不带伪类），
    /// 所以设过底色的按钮在禁用时底色仍是我们的颜色。这<b>是有意留的未决项，不是疏漏</b>：
    /// 改不改取决于"禁用态要不要连底色一起交还主题"这个取舍，
    /// 改动处就是在 <c>SetBackground</c> 的 CSS 里加同一个 <c>:not(:disabled)</c>。
    /// </para>
    ///
    /// <para>
    /// <b>实测记录（2026-09-16，<c>btnfg-mxui-probe</c>：黑窗口 + 七格，抓屏后按控件矩形做颜色直方图）</b>：
    /// <list type="bullet">
    /// <item>深底白字：字色 <c>#FFFFFF</c> 289 像素（底色 <c>#000080</c> 19395 像素）。</item>
    /// <item>浅底黑字：<c>#000000</c> 331 像素（底色 <c>#FFFFFF</c> 19365 像素）。</item>
    /// <item><b>只设前景、不设背景</b>：<c>#FF0000</c> 243 像素，而底色是主题默认脸
    /// <c>#F6F5F4</c> ⇒ 前景与背景完全解耦，不是"靠背景带着一起生效"。</item>
    /// <item>前景 <c>null</c> + 橙底：文字落回<b>主题默认字色</b>（与"两样都不设"的对照格同一个色）
    /// ⇒ "不干预"真的撤下了，没有残留在上一轮的颜色上。</item>
    /// <item>半透明前景 <c>A=128</c>：<b>不抛异常</b>，且文字像素是 <c>#804000</c>
    /// = 红 50% 叠在绿底（<c>#008000</c>）上 ⇒ <b>alpha 真的与底色合成</b>
    /// （与背景侧同一条结论：GTK 是合成而不是预乘）。</item>
    /// <item><b>禁用态 A/B</b>：不带伪类时禁用格的文字是纯白 364 像素（与启用态一样）；
    /// 加上 <c>:not(:disabled)</c> 后变成主题默认灰 <c>#D4CFCA</c> 364 像素
    /// —— 计数逐位相同、只是颜色换了主体，说明<b>只改动了"由谁决定颜色"，没有动字形覆盖</b>；
    /// 同一趟里启用态三格逐位不变。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>为什么要接住异常</b>：与背景侧同一条铁律 —— GTK 的 CSS 解析器容错方式是
    /// "抛 <c>GLib.GException</c> + 整段作废"，而 <see cref="IForegroundSetter"/> 的硬约束是
    /// <b>绝不抛</b>。解析失败就退化成"不干预"。
    /// 另外 <c>color</c> 是 GTK CSS 受支持的属性（背景侧踩过的
    /// <c>box-sizing</c> 才是"Web 有、GTK 没有"的那种），所以正常情况下不会走到这里。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView.Peer<Button>() is not { } button) return;

        var style = Native.StyleContext.Get(button.Handle);

        // 让选择器有东西可匹配（与背景侧同一个做法）。
        if (!style.HasClass(ForegroundCssClass)) style.AddClass(ForegroundCssClass);

        // 先撤下上一次的 provider，下面若判定为"不干预"就到此为止。
        if (_foregroundProvider is not null)
        {
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        // null = 不干预：撤下规则，文字交还主题默认色。
        // class 留着无害（没有规则匹配它），而反复 Add/Remove 反而多两次属性变更。
        if (color is not { } c) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(BuildForegroundCss(c));
        }
        catch (Exception)
        {
            // 见方法注释：GTK 的 CSS 容错是"抛异常 + 整段作废"，而本接口不许抛。
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _foregroundProvider = provider;

        // 与背景侧同理："颜色变了、尺寸没变"最容易漏掉重绘，显式排一次。
        Native.Abi.gtk_widget_queue_draw(button.Handle);
    }

    /// <summary>
    /// 生成那段 <c>color</c> 规则。颜色文本复用共享的
    /// <see cref="CssGradientText.ToCssColor"/> ——
    /// 与背景、边框、窗口侧逐字同源，不在这里自己拼一遍 RGBA。
    /// </summary>
    static string BuildForegroundCss(Color color)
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

    protected override PlatformView<Native.Gtk.Button> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.Button();
        var button = native;
        Native.Gtk.WidgetLayout.AlignStart(button.Handle);
        return new GtkPlatformView<Native.Gtk.Button>(native);
    }

    private UIntPtr _clicked;

    protected override void ConnectHandler(IButton virtualView, PlatformView<Native.Gtk.Button> platformView)
    {
        // 点击上报：原生信号 → VirtualView.OnClick()（平台 → 虚拟的既定上报模式，
        // 与 WindowHandler 的 DeleteEvent → OnClosing 同一结构）。
        var weak = new WeakReference<ButtonHandler>(this);
        _clicked = platformView.View!.Connect("clicked", () =>
        {
            if (weak.TryGetTarget(out var handler))
                handler.Button_Clicked(handler.PlatformView.Peer<Button>(), EventArgs.Empty);
        }, GtkPeers.Report);
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<Native.Gtk.Button> platformView)
    {
        _scope.Apply(platformView.View, null);
        platformView.View!.Disconnect(_clicked);
        _clicked = UIntPtr.Zero;

        // provider 是我们自己 new 出来的托管资源，不主动放掉会跟着 handler 泄漏
        // （平台视图本身由基类 Dispose，管不到它）。
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _fontProvider?.Dispose();
        _fontProvider = null;
    }

    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 GTK3 落地：与背景 / 前景同一套机制 ——
    /// 给按钮的 <c>StyleContext</c> 加一个自己的 class，再挂一段只含 <c>font-*</c> 的 CSS。
    ///
    /// <para>
    /// ★ <b>字号用磅而不是逻辑像素</b>：GTK 的 <c>font-size</c> 收印刷磅，而
    /// <see cref="Typography.FontDescriptor.FontSize"/> 是逻辑像素 ⇒ 过
    /// <see cref="Typography.FontUnits.ToPoints"/> 换算（该换算与 DPI 无关，见那个类的说明）。
    /// 这与 <c>TextBlockHandler.BuildFontCss</c> 是<b>同一段语义</b>（本仓惯例是各控件各写一份、
    /// 两边必须同步改，见 <c>TextMeasurer</c> 里那条同类注释）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>改字体会改变按钮的内容尺寸</b>，但重新测量的时机由 Core 负责
    ///（<c>Button</c> 把失效排在 Handler 下发之后，见 <see cref="IButton.TextStyle"/>）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;

        var handler = (ButtonHandler)viewHandler;
        var styleContext = Native.StyleContext.Get(button.Handle);
        if (!styleContext.HasClass(FontCssClass)) styleContext.AddClass(FontCssClass);

        if (BuildFontCss(virtualView.TextStyle) is not { } css)
        {
            // 默认描述符（= 不干预）：撤下这一份 provider，交还平台默认字体。
            if (handler._fontProvider is null) return;
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
            return;
        }

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(css);
        }
        catch (Exception)
        {
            // CSS 不合法时宁可保持上一次的样式，也不把按钮搞花（与背景 / 前景同一条立场）。
            provider.Dispose();
            return;
        }

        // 重挂前先摘旧的：add_provider 只插入不替换，不摘就会让 cascade 单调增长。
        handler._fontProvider?.Dispose();
        styleContext.AddProvider(provider, StyleProviderPriority.Application);
        handler._fontProvider = provider;
        Native.Abi.gtk_widget_queue_resize(button.Handle);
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

    // 上报平台原始数据（见 ClickEventArgs）。GTK 的 Clicked 信号不带参数，
    // sender 就是按钮，所以 NativeEvent 传它 —— 本平台能提供的最完整的一份。
    void Button_Clicked(object? sender, System.EventArgs e)
        => (VirtualView as IButton)?.OnClick(ClickEventArgs.FromNativeEvent(sender, e));

    // 静态 Map* 只拿得到接口形式的 handler，而 IViewHandler.PlatformView 的实现转发到泛型基类
    // 那个 `?? throw` 的属性 —— 未装配时会抛而不是返回 null。退回可空的非泛型 ViewHandler 再转型。
    static Button? GetButton(IButtonHander? handler)
        => handler?.PlatformView.Peer<Button>();

    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView.View;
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
        if ((Native.Abi.gtk_widget_get_sensitive(button.Handle) != 0) != virtualView.IsEnabledEffective)
            Native.Abi.gtk_widget_set_sensitive(button.Handle, virtualView.IsEnabledEffective ? 1 : 0);
    }

    /// <summary>
    /// <see cref="IView.Width"/> → GTK 的尺寸请求。
    ///
    /// <para>
    /// <b>单位必须与 <see cref="MapSetFrame"/> 一致</b>：<c>WidthRequest</c> 与
    /// <c>SetSizeRequest</c> 改的是<b>同一个原生属性</b>（<c>gtk_widget_set_size_request</c>），
    /// 两者是"谁后写谁生效"的关系。而 <c>IView.Width</c> 是 Core 的 DIP、
    /// GTK 收的是应用像素，在 Windows 分数缩放下差一个因子 ——
    /// <b>一边换算一边不换算，就等于让"哪个映射先跑"决定控件的实际尺寸。</b>
    /// </para>
    ///
    /// <para>
    /// <b>这不是理论风险，2026-09-17 在真样例上量到过</b>：Canvas 里第一个按钮
    /// （<c>Width=140, Height=44</c>）被排成 <c>210x44</c> —— 宽过了换算（210 = 140×1.5）、
    /// 高没过（应为 66）。成因就是本方法写 140/44（未换算）、<c>MapSetFrame</c> 写
    /// 210/66（已换算），而三个映射的执行顺序把它们交叉在一起，最终高取到了未换算的那一份。
    /// 表现是"这个按钮比旁边同样 44 高的按钮矮一截"。
    /// </para>
    /// </summary>
    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        int w = Dpi.ToPixel(virtualView.Width, button);
        Native.Gtk.WidgetLayout.Width(button.Handle, w);
    }

    /// <summary>见 <see cref="MapWidth"/>：单位与 <c>MapSetFrame</c> 同源。</summary>
    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;
        int h = Dpi.ToPixel(virtualView.Height, button);
        Native.Gtk.WidgetLayout.Height(button.Handle, h);
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = GetButton(viewHandler);
        if (button is null) return;

        // ① 尺寸落地 —— 写在自己身上，与容器无关。
        //
        // 不能移除这句至关重要：一旦移除 HorizontalAlignment 和 VerticalAlignment 将失效。
        // GTK3 的 Halign / Valign 只有在控件有明确的尺寸请求时才生效（实测）。
        // 单位：rect 是 DIP，SetSizeRequest 收应用像素 —— 过 Dpi（Windows 分数缩放下差 1.5 倍）。
        Native.Abi.gtk_widget_set_size_request(button.Handle, Dpi.ToPixel(rect.Width, button), Dpi.ToPixel(rect.Height, button));

        // ② 位置落地 —— 交给"父容器"去做，但**不问父容器的类型**。
        //
        // GTK 没有 child.SetPosition(x, y) 这样的 API，位置只能由父容器在它自己的
        // 分配阶段落地（GTK3 走 SizeAllocate，GTK4 走 Allocate 的 transform 参数）。
        // 所以这一步必须转交出去 —— 与 WinForms / WinUI / iOS / Wasm 那些
        // "位置写在子控件自己身上"的平台不同，这是 GTK 工具箱的固有限制。
        //
        // 但"转交给谁"不能靠列举容器类型。原写法是：
        //     if (button.Parent is Fixed) Move(...) else if (button.Parent is Layout) …
        // 那样每加一种容器就要回来改这里，而且 else 没有兜底 ——
        // 新容器会静默拿到"不定位"，控件停在 (0,0)，是最难查的一类坏法。
        //
        // 现在改成**能力查询**：父能不能接纳一个帧？能就交给它，不能就什么都不做。
        // 新增容器只需"实现 IGtkFrameHost + 登记"，不需要动这里一行代码。
        //
        // rect 是**相对父容器**的坐标（Core 算出来的就是），
        // GtkFrameHosts 后面拿到的是承载子元素的那个 Widget ——
        // 与 button.Parent 是同一个对象，所以直接查表即命中。
        GtkFrameHosts.From(GtkPeers.Parent(button))?.SetChildFrame(button, rect);
    }

    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 GTK3 落地：<c>gtk_widget_get_preferred_size()</c>。
    ///
    /// <para>
    /// <b>取 natural 而不是 minimum</b>：natural 是"这块内容排开需要多大"，
    /// minimum 是"再压也不能低于"（可以低到把文字省略）。Core 要的是前者 ——
    /// 它被拿去当父容器的布局输入，用 minimum 会让按钮一开场就被压到最小。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：GTK 报的是<b>应用像素</b>，而 Core 的口径是 DIP ——
    /// 过 <c>Dpi.ToDip</c>（与 <c>MapSetFrame</c> 里 <c>Dpi.ToPixel</c> 反方向）。
    /// 本机 150% 屏上这两个口径差 1.5 倍，不过换算会把按钮尺寸算错。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不能糊弄成"反正 Core 也会 SetSizeRequest"</b>：那是<b>画</b>的尺寸，
    /// 这里是<b>量</b>的尺寸。量与画不同源，就会出现"框给了 80、内容要 100"的裁字 ——
    /// <c>TextLayoutRequest</c> 的注释把这种"分家"点名为最容易犯的错。
    /// </para>
    /// </summary>
    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView.Peer<Button>() is not { } button) return false;

        try
        {
            var natural = Native.Gtk.WidgetLayout.NaturalSize(button.Handle);
            if (natural.Width <= 0 || natural.Height <= 0) return false;

            size = new Size(Dpi.ToDip(natural.Width, button), Dpi.ToDip(natural.Height, button));
            return size.Width > 0 && size.Height > 0;
        }
        catch
        {
            // 控件未 realize / GDK 未初始化 / 已释放：按"答不出"处理，Core 会退回缺省 0。
            // 宁可这一次量不出来，也不能让布局因为一次查询失败而崩 ——
            // 与 Dpi / GtkFrameHosts 里那些 catch 同一个立场。
            return false;
        }
    }
}

