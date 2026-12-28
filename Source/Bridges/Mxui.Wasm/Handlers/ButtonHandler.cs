using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using IButtonHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

public class ButtonHandler : ViewHandler<IButton, PlatformView<JSObject>>, IButtonHander, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter
{
    private readonly ViewListeners _listeners = new();

    public ButtonHandler()
        : base(ButtonMapper, ButtonCommandMapper)
    {
        _onDomClick = OnDomClick;
    }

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

    // click 监听句柄（句柄式 API，Off 时按句柄精确移除，不依赖代理引用一致性）。
    int _clickHandle;

    readonly Action _onDomClick;

    /// <summary>
    /// 建按钮元素：绝对定位 + <b>显式声明 <c>overflow:hidden</c></b>。
    ///
    /// <para>
    /// <b>为什么 <c>overflow</c> 必须显式写、不能留给 UA 默认</b>：按钮是<b>叶子控件</b>，
    /// 没有子视图，所以 <see cref="IView.ClipToBounds"/> 对它<b>不适用</b>（本 handler
    /// 刻意不声明 <c>IClipBoundsSetter</c>，理由见该接口）。但它的<b>自身内容</b>（文字）
    /// 仍可能大于盒子 —— 那是另一件事。这条不写，可见性就落在浏览器 UA 的默认值上，
    /// 等于<b>没人做过这个决定</b>：2026-09-18 实测到盒子被压成 0 高时，
    /// <b>文字从按钮外飘出来</b>，而同一页上容器里的同类控件却被自己的
    /// <c>overflow:hidden</c> 整块裁掉 —— 同一份代码里两种行为，且都没写在契约里。
    /// </para>
    ///
    /// <para>
    /// <b>取值依据</b>：与 WPF / WinForms 同侧（内容放不下就是看不见），也与框架既有主张
    /// 一致 —— <see cref="IView.ClipToBounds"/> 的默认值正是 <c>true</c>。按钮文字溢出到
    /// 盒子外会压到别的控件上，没有正当用法。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这是平台侧的决定，不是 Core 契约</b>：Core 目前没有"控件自身内容大于盒子怎么办"
    /// 的契约（<c>GridDefinitions.cs</c> 里"不引入 MinHeight / MaxHeight……等有需求再加"
    /// 留的是同一处空白）。一旦 Core 立了那条契约（例如 <c>IView</c> 级的内容溢出属性），
    /// <b>这里要改成读那个属性</b>，不要在本文件里长期维护第二份策略。
    /// </para>
    ///
    /// <para>
    /// <b>不牵连什么</b>：<c>overflow</c> 只裁内容与子元素，按钮自己的 UA 边框与
    /// <c>:focus</c> 轮廓都画在盒子外侧、不受影响；本桥不给按钮设 <c>border-radius</c>，
    /// 所以也不存在"圆角形状被 overflow 改变"的问题。
    /// </para>
    /// </summary>
    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var button = DomApiInterop.CreateElement("button");
        DomApiInterop.SetStyle(button, "position", "absolute");

        // 与 position 一样只在"出生"时写一次：它是常量，不随任何属性变化。
        // ⚠️ 以后要往按钮上加任何 overflow 相关样式，必须只加在本方法里
        // （与 PanelHandler 的同一条约定一致），否则两处写入会互相覆盖。
        DomApiInterop.SetStyle(button, "overflow", "hidden");

        return new PlatformView<JSObject>(button, nint.Zero, button.Dispose);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<JSObject> platformView)
    {
        // 点击上报：DOM click → VirtualView.OnClick()（平台 → 虚拟的既定上报模式）。
        if (platformView.View is { } button)
            _clickHandle = _listeners.On(button, "click", _onDomClick);
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<JSObject> platformView)
    {
        if (_clickHandle != 0)
        {
            _listeners.Off(_clickHandle);
            _clickHandle = 0;
        }
    }

    /// <summary>
    /// <see cref="IView.Background"/> 的 Wasm 落地：写按钮元素的 <c>background-color</c> 内联样式。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>background-color</c>。</item>
    /// <item>渐变 / 贴图 / 其它形态 —— <b>降级为不干预</b>（清空这条内联样式，
    /// 让 CSS 里可能存在的规则（主题类）重新生效）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>颜色文本复用 <see cref="CssGradientText.ToCssColor"/></b>
    /// —— 与容器侧 <c>BackgroundStyles.Resolve</c> 产出的是同一个函数、同一份格式，
    /// 所以按钮与容器上的"同一个颜色"逐字相同。不在这里自己拼 RGBA。
    /// </para>
    ///
    /// <para>
    /// <b>为什么不像容器那样连 <c>background-image</c> 一起写</b>：容器要写满五条，
    /// 是因为它可能在上一次设过渐变/贴图、必须把残留的 <c>background-image</c> 清掉；
    /// 而按钮只认纯色，<c>background-image</c> 在它身上<b>永远是我们自己清过的空值</b>，
    /// 没有残留可清。真要扩到渐变时，落点就是这里 —— 那时才需要补上那四条，
    /// 并按容器侧的做法挂 <c>SetFrame</c>（CSS 渐变的角度取决于盒子宽高比）。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } button) return;

        // 空字符串 = 移除该条内联样式（与 border 那两条同义，见 DomApiInterop.SetStyle）。
        DomApiInterop.SetBackgroundColor(
            button,
            brush.TryGetSolid(out var color) ? CssGradientText.ToCssColor(color) : string.Empty);
    }

    /// <summary>
    /// <see cref="IButton.Foreground"/> 的 Wasm 落地：写按钮元素的内联 <c>color</c>。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：<b>一切 <c>Color</c> 值</b> ——
    /// CSS 的 <c>color</c> 就是一个颜色，<b>没有任何降级分支</b>
    /// （这是前景收 <c>Color</c> 而不是 <c>Brush</c> 的直接收益）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是内联 <c>style.color</c>、而不是像容器那样挂一条 <c>&lt;style&gt;</c> 规则</b>：
    /// 按钮元素里就是一个文本节点，<c>color</c> 直接命中它，没有"子元素要区分"的问题；
    /// 而内联样式的优先级天然高于 UA 与页面样式表，不需要再操心层叠顺序。
    /// 容器侧之所以要挂规则，是因为它可能在上一次设过渐变/贴图、必须成套地清残留
    /// （见 <c>SetBackground</c> 的同类说明）。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 禁用态在本平台<b>不会</b>自动变灰</b>：浏览器 UA 样式表给
    /// <c>button:disabled</c> 准备了自己的文字色，但<b>内联样式优先级更高</b> ——
    /// 所以设过前景的按钮被禁用时，文字仍是我们的颜色，看起来和可用时一样。
    /// 这不是可以顺手补掉的疏漏（要补得把颜色从内联样式挪进一条
    /// <c>:not(:disabled)</c> 规则里，那是与"一个属性赋值"不成比例的机器），
    /// 所以在此写明：<b>本平台"禁用态看起来还是灰的"这条不成立</b>，
    /// 需要视觉上区分禁用态时请在 Core 侧配合其它手段（如改文字内容或另设前景色）。
    /// </para>
    ///
    /// <para>
    /// <b>空字符串 = 移除该条内联样式</b>（见 <see cref="DomApiInterop.SetStyle"/> 与其
    /// JS 实现：<c>el.style[prop] = ""</c> 在 CSSOM 里就是"删掉这条声明"），
    /// 于是文字色回到样式表决定的值 —— 这就是"不干预"。
    /// </para>
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } button) return;

        var css = color is { } c ? CssGradientText.ToCssColor(c) : string.Empty;

        // 值没变就不写 —— 与宽度/高度映射同一做法（见 IForegroundSetter 的实现要求）。
        // 注意比的是**内联值**（GetStyle 读的是 el.style，不是计算后的样式），
        // 所以"上一次设过、这一次相同"能精确命中，不会误判成需要重写。
        if (DomApiInterop.GetStyle(button, "color") != css)
            DomApiInterop.SetStyle(button, "color", css);
    }

    // 点击上报：DOM click → VirtualView.OnClick()。
    //
    // 八个平台里<b>只有 Wasm 真拿得到坐标</b>（MouseEvent 自带），但 ClickEventArgs
    // 刻意不含坐标（见其类型注释）—— 所以这里同样只把原生事件对象转述出去，
    // 需要坐标的调用方从 NativeEvent 里自行读（代价是平台耦合）。
    // 当前回调签名无参，暂不携带 MouseEvent；将来要透传时改 On 的回调形态即可。
    void OnDomClick() => (VirtualView as IButton)?.OnClick(new ClickEventArgs());
    static void MapContent(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var content = virtualView.Content ?? string.Empty;
        if (DomApiInterop.GetText(button) != content)
            DomApiInterop.SetText(button, content);
    }

    // DOM 的 disabled 是布尔属性：设属性存在 = 禁用，移除属性 = 启用。
    // 不能走 SetProperty("disabled", "false")——字符串 "false" 在 JS 里是真值。
    //
    // ⚠️ 判"属性在不在"必须用 HasAttribute，不能拿 GetAttribute 去比 null。
    // 本桥的 getter 统一"永远返回字符串、缺失给空串"，所以 GetAttribute 永远不会是 null，
    // 那句 `is not null` / `is null` 实际恒真 / 恒假 —— 分支写着却从不生效，
    // 症状是"设了禁用依然能点"，而代码读起来完全正确。详见 DomApiInterop.HasAttribute。
    //
    // 读的是<b>合成启用态</b>（用户意图 且 命令可执行），不是 IButton.IsEnabled 那个纯用户意图。
    // 通知键名仍是 IsEnabled —— Core 在合成值变化时用同一个键下发，所以本文件不知道
    // 命令的存在，也不需要知道（理由见 IButton.IsEnabledEffective）。
    static void MapIsEnabled(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        if (virtualView.IsEnabledEffective)
        {
            if (DomApiInterop.HasAttribute(button, "disabled"))
                DomApiInterop.RemoveAttribute(button, "disabled");
        }
        else
        {
            if (!DomApiInterop.HasAttribute(button, "disabled"))
                DomApiInterop.SetAttribute(button, "disabled", string.Empty);
        }
    }

    static void MapWidth(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var w = $"{virtualView.Width}px";
        if (DomApiInterop.GetStyle(button, "width") != w)
            DomApiInterop.SetStyle(button, "width", w);
    }

    static void MapHeight(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;
        var h = $"{virtualView.Height}px";
        if (DomApiInterop.GetStyle(button, "height") != h)
            DomApiInterop.SetStyle(button, "height", h);
    }

    static void MapSetFrame(IButtonHander viewHandler, IButton virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var left = $"{rect.X}px";
        var top = $"{rect.Y}px";
        var width = $"{rect.Width}px";
        var height = $"{rect.Height}px";

        if (DomApiInterop.GetStyle(button, "left") != left) DomApiInterop.SetStyle(button, "left", left);
        if (DomApiInterop.GetStyle(button, "top") != top) DomApiInterop.SetStyle(button, "top", top);
        if (DomApiInterop.GetStyle(button, "width") != width) DomApiInterop.SetStyle(button, "width", width);
        if (DomApiInterop.GetStyle(button, "height") != height) DomApiInterop.SetStyle(button, "height", height);
    }


    /// <summary>
    /// <see cref="IIntrinsicSizeReporter"/> 的 Wasm 落地：交给 <c>mxui.js</c> 的 <c>measureButton</c>，
    /// 它在<b>常驻隐藏宿主</b>里用一个离场 <c>&lt;button&gt;</c> 量出内容尺寸。
    ///
    /// <para>
    /// <b>为什么不用活跃元素自己量</b>：本桥的落帧把 <c>left</c> / <c>top</c> / <c>width</c> /
    /// <c>height</c> 直接写进元素的内联样式（见 <c>MapSetFrame</c>），所以活跃元素的
    /// <c>getBoundingClientRect()</c> 报的是<b>上一步布局给它的框</b>，不是内容想要的尺寸 ——
    /// 量它就是把"画"回声成"量"（与 WinForms 桥实测栽的那个坑同类）。
    /// 离场副本没有那四个几何样式，量出来才是内容尺寸。
    /// </para>
    ///
    /// <para>
    /// <b>为什么这在本平台成立</b>：浏览器按元素自己的字体与内边距算布局，离场副本只要
    /// <b>在同一个文档里</b>就拿到同样的度量；本桥的按钮不设字体（用浏览器默认），
    /// 所以复制文本 + 非几何内联样式即已同源。做法与既有的 <c>measureTextBlock</c>
    /// （常驻 <c>visibility:hidden</c> 宿主）完全一致。
    /// </para>
    ///
    /// <para>
    /// <b>单位</b>：JS 侧报的是 CSS 像素，就是 Core 的逻辑像素 —— 不需要换算
    /// （设备像素比由框架的密度通道统一处理）。
    /// </para>
    /// </summary>
    /// <summary>
    /// <see cref="IButton.TextStyle"/> 的 Wasm 落地：把四个 <c>font-*</c> 写成**内联样式**；
    /// 默认描述符（= 不干预）时清空这四个属性、交还浏览器默认字体。
    ///
    /// <para>
    /// ★ <b>四个属性都必须显式写</b>（默认态写 <c>normal</c> 而不是"不写"）：
    /// 否则按钮会继承父级的字重 / 斜体，而 Core 那边的"不干预"语义是"用按钮自己的默认"。
    /// 与 <c>TextBlockHandler.MapTextStyle</c> 同一写法。
    /// </para>
    ///
    /// <para>
    /// ★ 内联样式还有一层好处：本桥的固有尺寸测量（<c>mxui.js</c> 的 <c>measureButton</c>）
    /// 会把源元素的 <b>inline style 原样复制</b>到探针上（只排除定位与宽高）⇒
    /// 字体自动跟着过去，测量探针不需要单独同步（WinUI 那边就必须显式同步）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 改字体会改变按钮的内容尺寸，但重新测量的时机由 Core 负责
    ///（<c>Button</c> 把失效排在 Handler 下发之后，见 <see cref="IButton.TextStyle"/>）。
    /// </para>
    /// </summary>
    static void MapTextStyle(IButtonHander viewHandler, IButton virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var button = viewHandler.PlatformView?.View;
        if (button is null) return;

        var style = virtualView.TextStyle;
        if (Typography.FontFamilyResolver.UsesNativeDefault(style))
        {
            SetStyleIfChanged(button, "font-family", string.Empty);
            SetStyleIfChanged(button, "font-size", string.Empty);
            SetStyleIfChanged(button, "font-weight", string.Empty);
            SetStyleIfChanged(button, "font-style", string.Empty);
            return;
        }

        SetStyleIfChanged(button, "font-family", WasmFonts.FamilyList(style) ?? string.Empty);
        SetStyleIfChanged(button, "font-size", $"{style.FontSize:0.###}px");
        SetStyleIfChanged(button, "font-weight",
            Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight).ToString(System.Globalization.CultureInfo.InvariantCulture));
        SetStyleIfChanged(button, "font-style",
            style.Style == Typography.FontStyle.Italic ? "italic" : "normal");
    }

    /// <summary>只在真的变了才写：避免每次映射都碰 DOM（与 <c>TextBlockHandler</c> 的同名助手同义）。</summary>
    static void SetStyleIfChanged(JSObject element, string property, string value)
    {
        if (DomApiInterop.GetStyle(element, property) != value)
            DomApiInterop.SetStyle(element, property, value);
    }

    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (PlatformView?.View is not { } button) return false;

        try
        {
            var measured = DomApiInterop.MeasureButton(button);
            if (measured is not { Length: >= 2 }) return false;

            double w = measured[0];
            double h = measured[1];
            if (!(w > 0) || !(h > 0) || double.IsInfinity(w) || double.IsInfinity(h)) return false;

            size = new Size(w, h);
            return true;
        }
        catch
        {
            // 宿主未就绪 / DOM 异常：按"答不出"处理（Core 退回缺省 0），不抛。
            return false;
        }
    }
}
