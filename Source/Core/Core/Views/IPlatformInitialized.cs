namespace MicroSugar.Mxui;

/// <summary>
/// 「平台已就绪」的能力声明 —— 此后平台侧才<b>能</b>回答那些只有原生控件才知道的问题
///（典型是内容固有尺寸，见 <see cref="IIntrinsicSizeReporter"/>）。
///
/// <para>
/// ★ <b>谁实现：只有窗口</b>（<c>Window</c>，经 <see cref="IWindow"/> 暴露给桥侧）。
/// 这不是保守，是照实描述 —— <b>八个桥的上报点全部是窗口视图</b>：五个桌面桥的 handler
/// 虚视图类型本来就是 <c>IWindow</c>，三个移动端本来就用 <c>mainView is IWindow windowView</c>。
/// <b>没有任何一个平台会为"某个控件"报这件事。</b>
/// </para>
///
/// <para>
/// ★ <b>为什么不在 <see cref="View"/> / <see cref="IView"/> 上</b>（2026-09-30 收窄，
/// 这段是本契约最容易走回头路的地方）：
/// <list type="bullet">
/// <item><b>挂在 <see cref="IView"/> 上</b>显然不行：<see cref="IView"/> 同时是
/// <see cref="DrawControls.IDrawingElement"/> 的基接口，自绘控件一族根本没有原生 peer，
/// 等于给一整族用不到它的类型强加一个永不触发的事件。</item>
/// <item><b>挂在 <see cref="View"/> 上（曾经的做法）</b>更隐蔽地错：它确实能让控件也收到
/// 事件 —— 靠 Core 在窗口就绪时<b>顺虚拟树级联下发</b>给全部控件。但那是 Core 单方面推销
/// 下去的：平台侧并没有"这个控件活了"这个信号，事件描述的事实<b>只有窗口那一个</b>。
/// 代价是必须在文档里为"浮层是级联的例外"写一整节（浮层的原生宿主是独立顶层、弹出前根本
/// 不存在，级联照常下发就会把"已就绪"谎报给浮层里的控件），而且"每个控件都长出一个自己
/// 永远不会触发的成员"这件事无从解释。</item>
/// <item><b>收窄到窗口之后</b>，级联、级联的例外、以及"控件级会不会被谎报成就绪"这一整类
/// 问题<b>在结构上消失</b>，不需要任何标记位去兜。桥侧零改动（它们的引用本来就是
/// <see cref="IWindow"/> 型）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>它报的不是"窗口发生了什么"</b>（那是 <see cref="IWindow.Shown"/> /
/// <see cref="IView.Loaded"/> 那一族）：本事件报的是"<b>平台从此能回答只有原生控件才知道的
/// 问题</b>"，因而<b>通常更晚</b>。
///
/// <para>
/// ★ <b>它常被读成"首次 <c>Loaded</c>"，这个读法对一半、错一半，必须分开说</b>：
/// <list type="bullet">
/// <item><b>在原生语义上对</b>：桥挂的就是原生窗口的"首次上树/上屏"信号 —— WinUI 是
/// <c>FrameworkElement.Loaded</c>（字面同名）、GTK 两桥是 <c>Widget::map</c>、WinForms 是
/// <c>Form.Shown</c>、Android 是内容附着进活着的 Activity 之后、iOS 是
/// <c>MakeKeyAndVisible</c> 之后、macOS 是 <c>DidBecomeKey</c>、Wasm 是 <c>appendChild</c>
/// 进 <c>document.body</c> 之后。</item>
/// <item><b>在 Core 语义上错</b>：<see cref="IView.Loaded"/> 是<b>虚拟树</b>事件 ——
/// 它在 <c>ViewChildrenCollection.Attach</c> 里<b>同步</b>触发，也就是
/// <c>panel.Children.Add(view)</c> 那一行，发生在<b>页面构造期、窗口还不存在</b>的时候。
/// 它报的是"进了虚拟树"，与平台毫无关系。</item>
/// <item><b>而且两者在 WinUI 上实测不同时</b>：窗口首次 <c>Activated</c> 时内容根的
/// <c>XamlRoot</c> 仍是 <c>null</c>，那一趟量到的只能是 <c>0×0</c> —— 这正是本事件存在的
/// 全部理由。在 GTK3 上两者则同时刻（探针实测 <c>Shown</c> 那一刻已答得出正确尺寸）。
/// 所以"它是不是首次 Loaded"按平台而异，<b>引用它时永远以本事件为准</b>，
/// 不要去推断 <c>Loaded</c> 的时序。</item>
/// </list>
/// </para>
/// </para>
///
/// <para>
/// <b>谁报、报在哪一刻</b>：<b>八个桥都报</b>，各自报在"本平台的原生窗口真的活了"那一刻：
/// <list type="bullet">
/// <item><b>WinUI</b>：窗口内容根 <c>FrameworkElement.Loaded</c>（此刻 <c>XamlRoot</c> 已有）。</item>
/// <item><b>GTK3 / GTK4</b>：窗口 <c>map</c>（子控件随窗口一并 realize/map）。</item>
/// <item><b>WinForms</b>：<c>Form.Shown</c>（句柄树已建、已显示过一趟）。</item>
/// <item><b>Android</b>：<c>StartApplication</c> 里内容附着之后。<b>iOS</b>：<c>MakeKeyAndVisible</c>
/// 之后。<b>Wasm</b>：内容 <c>appendChild</c> 进 <c>document.body</c> 之后。</item>
/// <item><b>macOS</b>：<c>DidBecomeKey</c> —— ⚠️ 该桥<b>没有</b> <c>Loaded</c>/<c>Shown</c>，
/// 这是它唯一的"窗口上屏"信号。</item>
/// </list>
/// 除 WinUI 外，其余七桥的<b>准确时机尚未在本机验收</b>（跑不了那些平台）—— 它们报的时刻
/// 至少严格不早于 <c>Shown</c>，且与 GTK3 一样"平台那时本来就答得出"。
/// </para>
///
/// <para>
/// ★ <b>事件处理器里读到的已经是重测后的值</b>：报本事件的桥必须在触发它<b>之前</b>先对
/// 布局根补一次失效（WinUI 就是这么做的），所以 <c>DesiredSize</c> / <c>LayoutRect</c>
/// 在这一刻已经对得上画面。<b>顺序是契约的一半</b> —— 先报后测等于事件白报。
/// </para>
///
/// <para>
/// ★ <b>"等不到本事件"仍然是正常状态</b>（与 <see cref="IIntrinsicSizeReporter"/>
/// "答不出就返回 <c>false</c>"是同一种姿态）：控件族根本不实现本契约（见上），应用也可能
/// 跑在"平台在 <c>Shown</c> 时就已经答得出"的路径上。应用应当退回 <c>Shown</c> /
/// 用户交互之后再刷新，而<b>不要</b>自己用延时去猜平台什么时候就绪 —— 那正是本事件要消灭的东西。
/// </para>
///
/// <para>
/// <b>一次性、单调</b>：报了就不会退回未就绪，所以<b>没有</b>对应的"未就绪"事件。
/// <see cref="OnPlatformInitialized"/> 自身幂等（与 <c>WebView</c> 的 <c>Initialized</c>
/// 同一条"桥侧自己去重 + 这里再兜一层"的约定）。
/// </para>
///
/// <para>
/// <b>与 <c>WebView.Initialized</c> 的关系（刻意不合并）</b>：那条报的是
/// <b>WebView 引擎</b>（WebView2 的 <c>CoreWebView2</c>）起来了，回答的是"能跑我的代码
/// 了吗"；本接口报的是<b>窗口的原生 peer 活了</b>，回答的是"能回答我的问题了吗"。
/// 两者时点不同，失败语义也不同（引擎有明确的失败事件与错误原文，peer 就绪没有）。
/// 只是名字相邻，不构成重复。
/// </para>
///
/// <para>
/// ★ <b>三个成员为什么仍带 <c>Platform</c> 前缀</b>（诚实说明）：当初加这个前缀是<b>硬需求</b>
/// —— 契约挂在 <see cref="View"/> 上，而 <c>WebView : View</c> 已经有一组同义的
/// <c>Initialized</c> / <c>IsInitialized</c> / <c>OnInitialized</c>（引擎就绪），
/// 必然撞名（<c>override</c> 会让 peer 就绪顺着虚调用静默触发引擎就绪那条路径，
/// <c>new</c> 则留下"一个名字两个含义"）。
/// <b>收窄到窗口之后那个冲突已经不存在</b>（<c>Window</c> 不是 <c>WebView</c>）。前缀保留下来
/// 是为了另外两件事：八个桥的上报点、样例与文档都已按 <c>OnPlatformInitialized</c> 调用，
/// 改名是纯改名的破坏性变更；以及 <c>Window</c> 与 <c>WebView</c> 同属 <see cref="View"/> 族，
/// 两边各有一个"就绪"（窗口侧 vs 引擎侧），裸名会让它们在阅读时、乃至将来若有共同基类收拢时
/// 再次被合并 —— 而那是两个不同的事实。
/// </para>
/// </summary>
public interface IPlatformInitialized
{
    /// <summary>
    /// 平台已就绪。<b>一次性、单调</b>：每个窗口最多报一次，报了不回退。
    ///
    /// <para>
    /// 订阅方在本事件里读到的布局值已经是对账过的（见接口注释的"顺序是契约的一半"）。
    /// 晚于这一刻才挂上的订阅者收不到它 —— 请改读 <see cref="IsPlatformInitialized"/>。
    /// </para>
    /// </summary>
    event EventHandler? PlatformInitialized;

    /// <summary>
    /// 是否已经报过 <see cref="PlatformInitialized"/>。<b>只读、单调</b>（<c>false</c> → <c>true</c>，不回退）。
    ///
    /// <para>
    /// <b>为什么事件之外还要一个属性</b>：<c>PlatformInitialized</c> 是"只报一次"的时点，
    /// 而订阅者可能<b>晚于</b>那一刻才挂上（典型是"先 <c>Show</c>、后 <c>+=</c>"）。属性让这件事
    /// 可以被<b>事后查询</b>，不必猜"我订阅晚了吗"。这与 <c>WebView</c> 上
    /// <c>IsInitialized</c> 是同一条理由；差别只在那边把只读属性放在具体类上，
    /// 这里收进契约 —— 因为"事后可查询"正是本契约的一半，实现者不该各自决定给不给。
    /// </para>
    /// </summary>
    bool IsPlatformInitialized { get; }

    /// <summary>
    /// 由桥在<b>平台确认窗口就绪</b>时调用，触发 <see cref="PlatformInitialized"/>。
    ///
    /// <para>
    /// <b>幂等</b>：已经就绪时重复调用不会重复触发 —— 订阅方不必自己防重。
    /// 调用方<b>必须在此之前</b>先完成"让平台重新测量"的那一步（先失效、再报，
    /// 见接口注释的"顺序是契约的一半"），否则处理器里读到的还是旧值。
    /// </para>
    ///
    /// <para>
    /// <b>去重的责任仍在桥侧</b>：这里兜一层只是防止"重复触发让订阅方重复执行动作"，
    /// 不改变"桥必须保证每条就绪链只报一次"这条约定 —— 所以各桥都还有一道"本窗口只报一次"
    /// 的挡板（GTK3/GTK4/macOS/WinUI 用 <c>bool</c> 字段并在换窗口时复位）。
    /// </para>
    /// </summary>
    void OnPlatformInitialized();
}
