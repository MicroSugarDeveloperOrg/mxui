namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="PointerHitTest"/> 的契约护栏 —— "这个坐标落在哪个控件上"。
///
/// <para>
/// 锁的核心命题有四条，每条都对应算法里一个"写错了会静默给错答案"的地方：
/// <list type="number">
/// <item><b>层次</b>：子视图优先于容器自己，且<b>倒序</b>扫描（Core 的顺序语义是
/// "后加的画在上面"）。写成正序会得到"永远命中最早加的那个"。</item>
/// <item><b>坐标下沉</b>：逐层减掉 <see cref="IView.LayoutRect"/> 原点，
/// 而 <c>LayoutRect</c> 已扣 Margin、已施加对齐 —— 所以这两件事不需要额外代码，
/// 但也必须被锁住（否则将来有人在 Core 里改了 Arrange 的语义，这里会静默失效）。</item>
/// <item><b>滚动偏移</b>：滚动容器的子视图 <c>LayoutRect</c> 是<b>内容坐标</b>，
/// 必须补回 <see cref="IScrollViewer"/> 的偏移。漏掉的话"滚过之后点错控件"，
/// 而且偏移越大错得越远。</item>
/// <item><b>能力边界</b>：不建模裁剪 / 可见性 / 输入闸门 / 捕获；
/// <c>Window</c> 要能穿过（它不是 <see cref="IPointerTarget"/>），
/// 而 <c>TitleBarContent</c> 必须<b>排除</b>（它在客户区坐标系之外）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>用真实控件而不是替身</b>：命中测试的全部输入都是布局结果，
/// 用假的 <c>IPanel</c> 就得自己实现 Measure / Arrange 才算得出 <c>LayoutRect</c> ——
/// 那测的是假货自己的布局，不是框架的。所以这里一律用 <c>Canvas</c> / <c>Panel</c> /
/// <c>Stack</c> / <c>ScrollViewer</c> / <c>Window</c> 搭真树，
/// 靠 <c>InvalidateMeasure()</c> 触发一整趟真实的 Measure + Arrange。
/// </para>
///
/// <para>
/// 树搭好之后统一调 <see cref="Relayout"/> 强制重排：控件在 <c>Children.Add</c> 时
/// 就会自发跑一趟布局，但那趟的输入（Left / Top / 尺寸）可能还没配齐 ——
/// 显式重排一次，测试的因果才清楚。
/// </para>
/// </summary>
[TestClass]
public class PointerHitTestContractTests
{
    /// <summary>
    /// 每个测试方法前确保 TestAppContext 已初始化（与 PointerContractTests 同模式）——
    /// <c>MxObject</c> 的构造函数强制要求 ViewHandlerProvider 可用，
    /// 否则 <c>new Panel()</c> 会当场抛。
    /// </summary>
    [TestInitialize]
    public void Initialize()
    {
        TestAppContext.EnsureInitialized();
    }

    // ==================================================================
    //  辅助
    // ==================================================================

    /// <summary>强制一整趟布局（Measure + Arrange）。见类注释。</summary>
    static void Relayout(IView root) => root.InvalidateMeasure();

    /// <summary>叶子控件：没有子视图，所以它自己就是命中结果。</summary>
    static Panel Leaf(double w, double h) => new() { Width = w, Height = h };

    /// <summary>绝对定位的画布，用来精确摆放子视图（Canvas.Left / Canvas.Top）。</summary>
    static Canvas Board(double w, double h) => new() { Width = w, Height = h };

    /// <summary>把子视图摆到画布上的指定坐标。</summary>
    static void Place(IVirtualView child, double left, double top)
    {
        Canvas.SetLeft((BindableObject)child, left);
        Canvas.SetTop((BindableObject)child, top);
    }

    // ==================================================================
    //  1. 层次：子视图优先 + 倒序扫描
    // ==================================================================

    [TestMethod]
    public void 命中_子视图优先于容器自己()
    {
        var canvas = Board(100, 100);
        var child = Leaf(100, 100);
        canvas.Children.Add(child);
        Relayout(canvas);

        Assert.AreSame(child, canvas.HitTest(50, 50),
            "子视图盖住了整块画布，应当命中子视图而不是画布自己。");
    }

    [TestMethod]
    public void 命中_重叠时后加的在上()
    {
        var canvas = Board(100, 100);
        var lower = Leaf(50, 50);
        var upper = Leaf(50, 50);
        canvas.Children.Add(lower);
        canvas.Children.Add(upper);
        Relayout(canvas);

        Assert.AreSame(upper, canvas.HitTest(10, 10),
            "两个子视图完全重叠时，Core 的顺序语义是「后加的画在上面」。");
    }

    [TestMethod]
    public void 命中_倒序扫描_插入到首位即变成最底层()
    {
        // 这条与上一条是一对：上一条证明"末尾优先"，这条证明"顺序真的被读了"。
        // 只测上一条的话，一个"永远取最后一个子视图"的实现也能通过。
        var canvas = Board(100, 100);
        var a = Leaf(50, 50);
        var b = Leaf(50, 50);
        canvas.Children.Add(a);          // [a]
        canvas.Children.Insert(0, b);    // [b, a] —— a 成了最后一个 = 最上层
        Relayout(canvas);

        Assert.AreSame(a, canvas.HitTest(10, 10),
            "b 插到 0 位之后，a 才是最后加上的那个（最上层）。");
    }

    [TestMethod]
    public void 命中_点在子视图之外则落回容器自己()
    {
        // 容器（Panel 一族经 PointerView）本身就是 IPointerTarget ——
        // "点在容器的空白处"应当如实返回容器，而不是 null。
        var canvas = Board(100, 100);
        var child = Leaf(20, 20);
        canvas.Children.Add(child);
        Relayout(canvas);

        Assert.AreSame(child, canvas.HitTest(10, 10));
        Assert.AreSame(canvas, canvas.HitTest(80, 80),
            "空白处命中的是容器自己（它确实收到了这次指针事件）。");
    }

    // ==================================================================
    //  2. 坐标下沉：LayoutRect 的语义被正确使用
    // ==================================================================

    [TestMethod]
    public void 命中_逐层下沉_三层嵌套的偏移要累加()
    {
        // 三层各自带偏移，只有逐层减才落得对。
        // 少减一层就会"整体偏掉那一层的原点"，而且偏得不大不小 —— 最难查的一类。
        var root = Board(300, 300);
        var mid = Board(200, 200);
        var leaf = Leaf(50, 50);
        Place(mid, 40, 30);
        Place(leaf, 100, 80);
        mid.Children.Add(leaf);
        root.Children.Add(mid);
        Relayout(root);

        // 40 + 100 = 140、30 + 80 = 110 → 叶子占 (140,110)-(190,160)
        Assert.AreSame(leaf, root.HitTest(150, 120));
        Assert.AreSame(mid, root.HitTest(60, 50), "落在 mid 内、leaf 外。");
        Assert.AreSame(root, root.HitTest(250, 250), "落在 mid 之外、root 的空白处。");
    }

    [TestMethod]
    public void 命中_Margin让出来的那一圈不算命中()
    {
        // LayoutRect 是 Arrange 的结果，已经扣掉了 Margin（View.Arrange → ApplyAlignment）。
        // 所以"Margin 之内、视图之外"的那一圈天然不命中 —— 不需要额外代码，
        // 但这条语义必须被锁住：它是"为什么命中测试不处理 Margin"的答案。
        var canvas = Board(200, 200);
        var child = new Panel { Width = 60, Height = 60, Margin = new Thickness(20) };
        canvas.Children.Add(child);
        Relayout(canvas);

        Assert.AreEqual(20d, child.LayoutRect.X, 1e-9, "前置条件：Margin 已从占位里扣掉。");
        Assert.AreSame(child, canvas.HitTest(30, 30), "占位 (20,20)-(80,80) 之内。");
        Assert.AreSame(canvas, canvas.HitTest(10, 10), "Margin 之内、占位之外 —— 不属于子视图。");
        Assert.AreSame(canvas, canvas.HitTest(85, 85), "占位之外（另一侧的 Margin）。");
    }

    [TestMethod]
    public void 命中_边界是半开的_右下边不属于子视图()
    {
        // Rect.Contains 是半开区间（x ∈ [X, X+W)）—— 相邻子视图共用边时不会同时命中，
        // 与"最顶层优先"配合，答案唯一。这是刻意的，不是巧合。
        var canvas = Board(100, 100);
        var child = Leaf(50, 50);
        canvas.Children.Add(child);
        Relayout(canvas);

        Assert.AreSame(child, canvas.HitTest(49.999, 49.999));
        Assert.AreSame(canvas, canvas.HitTest(50, 50), "右/下边界不属于子视图（半开区间）。");
    }

    // ==================================================================
    //  3. 滚动偏移：内容坐标 → 视口坐标
    // ==================================================================

    [TestMethod]
    public void 命中_纵向滚动偏移必须补回来()
    {
        // 滚动容器的子视图 LayoutRect 是**内容坐标**（见 ScrollViewer 的类型注释：
        // 平移由平台负责，LayoutRect 不随偏移变化），而命中测试的入参是**视口坐标**。
        // 漏掉这一步的话，同一个视口坐标在滚动前后会命中同一个控件 —— 明显是错的。
        var scroll = new ScrollViewer { Width = 100, Height = 100 };
        var stack = new StackPanel { Width = 100, Height = 200 };
        var first = Leaf(100, 100);
        var second = Leaf(100, 100);
        stack.Children.Add(first);
        stack.Children.Add(second);
        scroll.Children.Add(stack);
        Relayout(scroll);

        Assert.AreSame(first, scroll.HitTest(50, 30), "偏移 0 时命中的是第一个。");

        scroll.ScrollTo(0, 100);

        Assert.AreSame(second, scroll.HitTest(50, 30),
            "滚了 100 之后，同一个视口坐标落在第二个上。");
    }

    [TestMethod]
    public void 命中_横向滚动偏移必须补回来()
    {
        // 与纵向那条是一对：偏移有两个字段，写反 / 漏写一个都会被这条抓住。
        var scroll = new ScrollViewer { Width = 100, Height = 100 };
        var stack = new StackPanel
        {
            Width = 200,
            Height = 100,
            Orientation = Orientation.Horizontal,
        };
        var first = Leaf(100, 100);
        var second = Leaf(100, 100);
        stack.Children.Add(first);
        stack.Children.Add(second);
        scroll.Children.Add(stack);
        Relayout(scroll);

        Assert.AreSame(first, scroll.HitTest(30, 50));

        scroll.ScrollTo(100, 0);

        Assert.AreSame(second, scroll.HitTest(30, 50));
    }

    [TestMethod]
    public void 命中_滚出视口的子视图不再被命中()
    {
        // 补回偏移之后，"已被滚出视口"是**自然结果**，不需要额外判断视口边界 ——
        // 换算后的内容坐标与那个子视图的区间对不上。
        // 这条把该性质锁住：将来若有人加了一句"顺手再裁一下视口"，行为会变。
        var scroll = new ScrollViewer { Width = 100, Height = 100 };
        var stack = new StackPanel { Width = 100, Height = 200 };
        var first = Leaf(100, 100);
        var second = Leaf(100, 100);
        stack.Children.Add(first);
        stack.Children.Add(second);
        scroll.Children.Add(stack);
        Relayout(scroll);

        scroll.ScrollTo(0, 100);

        var hit = scroll.HitTest(50, 30);
        Assert.AreSame(second, hit);
        Assert.AreNotSame(first, hit, "第一个已经被滚到视口上方了。");
    }

    // ==================================================================
    //  4. 非指针目标的容器：Window 要能穿过
    // ==================================================================

    [TestMethod]
    public void 命中_Window不是指针目标_必须能穿到Content里的控件()
    {
        // Window 刻意不实现 IPointerTarget（见 PointerView 的类注释），
        // 所以"点在没有内容的客户区上"应当返回 null —— 这正是它的价值：
        // 它是唯一能让命中测试给出 null 的容器。
        var window = new Window { Width = 300, Height = 200 };
        var content = new Panel
        {
            Width = 100,
            Height = 100,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var leaf = Leaf(50, 50);
        content.Children.Add(leaf);
        window.Content = content;
        Relayout(window);

        Assert.AreSame(leaf, window.HitTest(25, 25), "要能穿过 Window 找到 Content 里的控件。");
        Assert.AreSame(content, window.HitTest(75, 75), "落在 Content 的空白处。");
        Assert.IsNull(window.HitTest(250, 150),
            "落在所有指针目标之外（客户区空白）—— Window 不是指针目标，如实返回 null。");
    }

    [TestMethod]
    public void 命中_标题带内容不参与客户区命中()
    {
        // TitleBarContent 的 Arrange 矩形是"相对标题栏宿主"的坐标 ——
        // 标题带在客户区**之外**（见 IWindow.TitleBarContent 的说明）。
        // 它与 Content 都以 (0,0) 附近起算，所以一旦混进遍历，
        // 客户区顶部的点会稳定地命中标题带里的控件 —— 一个"看起来只是差一点"的错。
        var window = new Window { Width = 300, Height = 200 };
        var content = new Panel { Width = 300, Height = 200 };
        var titleBar = new Panel { Width = 300, Height = 28 };
        var titleLeaf = Leaf(100, 28);
        titleBar.Children.Add(titleLeaf);
        window.Content = content;
        window.TitleBarContent = titleBar;
        window.TitleBarHeight = 28;
        Relayout(window);

        Assert.AreSame(content, window.HitTest(10, 10),
            "客户区顶部的点属于 Content；标题带在客户区之外，绝不能命中它的子控件。");
        Assert.AreNotSame(titleLeaf, window.HitTest(10, 10));
    }

    // ==================================================================
    //  5. 能力边界：刻意不做的事
    // ==================================================================

    [TestMethod]
    public void 命中_忽略裁剪_越界子视图仍按几何命中()
    {
        // ClipToBounds 默认 true，但这个子视图远大于画布 ——
        // 本方法给的是"按布局算，它在不在这儿"，不是"平台会不会把事件路由给它"。
        // 理由见 IView.ClipToBounds 的说明（裁剪与命中在八平台上本来就不联动）。
        var canvas = Board(100, 100);
        var oversized = new Panel { Width = 300, Height = 300 };
        canvas.Children.Add(oversized);
        Relayout(canvas);

        Assert.IsTrue(canvas.ClipToBounds, "前置条件：裁剪默认是开的。");
        Assert.AreSame(oversized, canvas.HitTest(250, 250),
            "裁剪不参与命中测试：越界的部分按布局算仍然覆盖该点。");
    }

    [TestMethod]
    public void 命中_空引用与无几何的视图都返回空()
    {
        // 与 PointerPosition.ToLocal 同一道守卫：布局语义长在 IView 那一半上，
        // 只有 IVirtualView 两个成员的对象答不了几何问题 —— 宁可说"答不了"。
        Assert.IsNull(PointerHitTest.HitTest(null, 0, 0));

        IVirtualView bare = new BareVirtualView();
        Assert.IsNull(bare.HitTest(0, 0));
    }

    // ==================================================================
    //  6. 两个入口：本地坐标 / 屏幕坐标
    // ==================================================================

    [TestMethod]
    public void 屏幕坐标入口_没有坐标映射能力时返回空()
    {
        // 没挂任何 handler（更没有实现 IScreenCoordinateMapper 的祖先）——
        // 换算不出来就是 null，不能把"本地坐标"当屏幕坐标硬算。
        var canvas = Board(100, 100);
        canvas.Children.Add(Leaf(50, 50));
        Relayout(canvas);

        Assert.IsNull(canvas.HitTestScreenPoint(10, 20),
            "屏幕坐标 → 本地坐标这一步读不出来时，整条链如实返回 null。");
    }

    [TestMethod]
    public void 屏幕坐标入口_等于先换算再命中()
    {
        // 锁住组合关系：HitTestScreenPoint = ToLocal + HitTest，两步都不另开一条路。
        // 假 mapper 把屏幕坐标平移 (1000, 2000) 就得到本地坐标。
        var canvas = Board(100, 100);
        var child = Leaf(50, 50);
        canvas.Children.Add(child);

        var mapper = new OffsetMapper { OffsetX = 1000d, OffsetY = 2000d };
        canvas.Handler = mapper;
        mapper.SetVirtualView(canvas);

        Relayout(canvas);

        Assert.AreSame(child, canvas.HitTestScreenPoint(1010, 2020), "换算得 (10,20) → 落在子视图上。");
        Assert.AreSame(canvas, canvas.HitTestScreenPoint(1090, 2090), "换算得 (90,90) → 落在画布空白处。");
    }

    // ==================================================================
    //  7. 接口实现与静态算法同解
    // ==================================================================

    [TestMethod]
    public void 命中_IHitTest实现与静态算法同解()
    {
        // 三条路径必须给出同一个答案：接口（桥的入口）、扩展方法（调用方）、
        // 静态类（测试与内部）。它们都委托到 PointerHitTest，这里把这件事锁住 ——
        // 将来谁在 View 上加了一个自己的 HitTest，这条会立刻红。
        var canvas = Board(100, 100);
        var child = Leaf(50, 50);
        canvas.Children.Add(child);
        Relayout(canvas);

        Assert.IsTrue(canvas is IHitTest, "所有真实视图都应当满足 IHitTest（实现在 View 上）。");

        var viaInterface = ((IHitTest)canvas).HitTest(10, 10);
        Assert.AreSame(child, viaInterface);
        Assert.AreSame(viaInterface, canvas.HitTest(10, 10), "扩展方法必须与接口同解。");
        Assert.AreSame(viaInterface, PointerHitTest.HitTest(canvas, 10, 10), "静态入口必须与接口同解。");
    }

    // ==================================================================
    //  8. 样例那行"命中自检"的三个定点（实机验收的 pass/fail 信号）
    // ==================================================================

    [TestMethod]
    public void 命中_样例自检的三个定点在真实布局下都成立()
    {
        // SampleCore/SystemInfoWindow 里那行"命中自检"是实机验收的 pass/fail 信号，
        // 但那行代码只在 GUI 里跑，CI 跑不到 —— 它自己错了也没人知道。
        // 所以把同样的三定点、同样的算术在这里对真实的 Window + Stack 跑一遍：
        // 这条红了，样例那行就必然红（或更糟：恒绿而看不出错）。
        var window = new Window { Width = 860, Height = 760 };
        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8,
            Padding = new Thickness(16),
        };
        var probeArea = new Panel
        {
            Width = 780,
            Height = 120,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var upper = ReadoutButton("上");
        var lower = ReadoutButton("下");
        stack.Children.Add(probeArea);
        stack.Children.Add(upper);
        stack.Children.Add(lower);
        window.Content = stack;
        Relayout(window);

        var contentRect = stack.LayoutRect;
        Assert.IsTrue(contentRect.Width > 0d && contentRect.Height > 0d,
            "前置条件：布局必须真的跑过，否则三个定点会全落在同一个空矩形上。");

        // ① 探测区中心 → 探测区自己。
        var probeCenter = CenterInContent(contentRect, probeArea);
        Assert.AreSame(probeArea, window.HitTest(probeCenter.X, probeCenter.Y),
            "定点①：叶子优先。");

        // ② 上下两颗按钮之间那条缝的中点 → 容器自己（既不是上、也不是下）。
        var gap = GapCenterInContent(contentRect, upper, lower);
        var gapHit = window.HitTest(gap.X, gap.Y);
        Assert.AreSame(stack, gapHit,
            "定点②：缝不属于任何子视图，于是轮到容器 —— 容器自己就是指针目标。");
        Assert.AreNotSame(upper, gapHit, "缝里绝不能命中上面那颗按钮。");
        Assert.AreNotSame(lower, gapHit, "缝里绝不能命中下面那颗按钮。");

        // ③ 内容之外 → null（Window 不是指针目标）。
        Assert.IsNull(window.HitTest(contentRect.X - 1d, contentRect.Y - 1d),
            "定点③：内容占位之外，而 Window 不是指针目标 ⇒ 整条链返回 null。");
    }

    /// <summary>样例里那种"用 Button 当只读标签"的读数控件（Core 不从文字推尺寸，必须显式给 Width）。</summary>
    static Button ReadoutButton(string text) => new()
    {
        Content = text,
        Width = 780,
        Height = 30,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// <summary>
    /// 与 <c>SystemInfoWindow.CenterInContent</c> 同一份算术的<b>转录</b>。
    ///
    /// <para>
    /// ⚠️ 它的价值<b>不是</b>"两份实现互相印证"（同一份算术转录两遍当然一致），
    /// 而是把"这份算术 + 真实布局引擎 + 命中算法"三者放在一起验证 ——
    /// 样例里那行拿不到真实布局之外的任何保障，这里能拿到。
    /// </para>
    ///
    /// <para>
    /// 算术依据：<see cref="IView.LayoutRect"/> 是相对<b>父容器</b>的，
    /// 所以子视图的窗口本地坐标 = 内容矩形原点 + 子视图矩形原点。
    /// </para>
    /// </summary>
    static Point CenterInContent(Rect contentRect, IView child)
    {
        var r = child.LayoutRect;
        return new Point(
            contentRect.X + r.X + r.Width / 2d,
            contentRect.Y + r.Y + r.Height / 2d);
    }

    /// <summary>
    /// 与 <c>SystemInfoWindow.GapCenterInContent</c> 同一份算术的转录：
    /// 两个纵向相邻子视图之间那条缝的中点（横向取上者的中心）。
    /// </summary>
    static Point GapCenterInContent(Rect contentRect, IView upper, IView lower)
    {
        var a = upper.LayoutRect;
        var b = lower.LayoutRect;
        var gapTop = a.Y + a.Height;
        var midY = gapTop + (b.Y - gapTop) / 2d;
        return new Point(contentRect.X + a.X + a.Width / 2d, contentRect.Y + midY);
    }

    // ==================================================================
    //  替身
    // ==================================================================

    /// <summary>只有 <see cref="IVirtualView"/> 两个成员、没有任何几何的对象。</summary>
    sealed class BareVirtualView : IVirtualView
    {
        public IViewHandler? Handler { get; set; }
        public IVirtualView? Parent { get; set; }
    }

    /// <summary>
    /// 假的坐标映射能力：把屏幕坐标平移一个固定量当作本地坐标。
    /// 用它就能在不碰任何平台 API 的前提下验证 <c>ToLocal + HitTest</c> 的组合。
    /// </summary>
    sealed class OffsetMapper : IViewHandler, IScreenCoordinateMapper
    {
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => false;

        public Point? ScreenToLocal(double screenX, double screenY)
            => new Point(screenX - OffsetX, screenY - OffsetY);
    }
}
