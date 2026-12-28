using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="Border"/> 控件的<b>布局契约</b>回归护栏。
///
/// <para>
/// 锁的核心命题：<b>边框厚度参与布局、边框颜色与圆角不参与</b>。
/// 这条分界是本控件的设计核心（见 <see cref="IBorder"/> 的说明），
/// 破坏它的症状有两个方向：
/// <list type="bullet">
/// <item>厚度不参与布局 → 内容压在边框上（内容区没内缩）。</item>
/// <item>颜色/圆角参与了布局 → 改个颜色就触发整棵树的重新测量，纯属浪费。</item>
/// </list>
/// </para>
///
/// <para>
/// 另有一条是"别把边框塞进全局键空间"的护栏：<see cref="ViewHandler.ViewMapper"/>
/// 是八个平台所有 handler 共享的上游，边框只对容器有意义，
/// 往全局加键会让窗口、按钮全部无条件收到边框通知
///（<c>MapperContractTests.ViewMapper_键空间必须保持最小</c> 从另一侧兜住了同一件事，
/// 这里从"Border 有没有偷偷注册全局键"这一侧再验一次）。
/// </para>
///
/// <para>
/// <b>为什么不需要加载平台程序集</b>：上面两条都是 Core 层的语义。
/// 各平台是否真的画出了圆角，靠 <c>IBorderSetter</c> 的契约注释与代码评审保证 ——
/// 那是另一层的事，不是这些测试能触及的。
/// </para>
/// </summary>
[TestClass]
public class BorderContractTests
{
    /// <summary>
    /// 记录"容器发给平台的命令"与"属性通知"的假 Handler。
    ///
    /// <para>
    /// 有了它就能观察 Core 侧向外发了什么 —— 布局是"结果"（SetFrame），
    /// 属性通知是"过程"（UpdateValue）。本文件两者都要用到：
    /// 内缩靠 <c>SetFrame</c> 的坐标验证，不参与布局靠 <c>UpdateValue</c> 的调用序列验证。
    /// </para>
    /// </summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<(string Command, object? Args)> Calls { get; } = new();
        public List<string> PropertyUpdates { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            Calls.Add((command, args));
            return true;
        }

        /// <summary>取最后一次指定命令的参数；参数类型不符或该命令没出现过则返回 <c>null</c>。</summary>
        public T? Last<T>(string command) where T : class
            => Calls.LastOrDefault(c => c.Command == command).Args as T;

        /// <summary>
        /// 取最后一次指定命令的值类型参数（如 <see cref="Rect"/>）。
        ///
        /// <para>
        /// 单开一个重载是因为 <see cref="Rect"/> 是 <c>struct</c>：既不能当 <c>as</c> 的泛型实参，
        /// 也不能用 <c>null</c> 表示"没找到"。所以这里用 <c>Nullable&lt;T&gt;</c> 表达缺席，
        /// 与 <c>IVirtualView.Handler</c> 那种引用类型走上面那个重载。
        /// </para>
        /// </summary>
        public T? LastValue<T>(string command) where T : struct
            => Calls.LastOrDefault(c => c.Command == command).Args is T v ? v : null;
    }

    /// <summary>
    /// 固定尺寸的叶子控件，用来给 <see cref="Border"/> 提供可预测的内容尺寸。
    ///
    /// <para>
    /// <b>为什么实现 <see cref="IButton"/> 而不是什么都不实现</b>：
    /// <see cref="MxObject"/> 的构造函数强制要求能解析出 Handler，而八个平台的
    /// <c>OnCreateViewHandler</c> 只认 <see cref="IWindow"/> / <see cref="IPanel"/> /
    /// <see cref="IButton"/> 三类接口（见 <c>Mxui.WinForms/ViewHandlerProvider.cs</c>）。
    /// 一个"裸 View 子类"在真实平台上同样会解析失败 —— 那是框架的既有行为，不是本测试的假设。
    /// 挂上 <see cref="IButton"/> 让它成为一个<b>真实存在</b>的叶子控件，
    /// 于是它拿到的 Handler 与真实场景一致。
    /// </para>
    ///
    /// <para>
    /// 之所以不复用现成的 <c>Button</c>：本类要显式设 <see cref="View.Width"/> /
    /// <see cref="View.Height"/> 来给容器一个确定的期望尺寸，而那正是
    /// <see cref="View.MeasureOverride"/> 的默认叶子行为 —— 用 <c>Button</c> 也一样，
    /// 但单独一个类能让"这里的尺寸是测试给定的"这件事一眼可见。
    /// </para>
    /// </summary>
    sealed class FixedView : View, IButton
    {
        public FixedView(double width, double height)
        {
            Width = width;
            Height = height;
        }

        public string? Content { get; set; }

        // 测试桩不需要真实的点击语义 —— IButton 新增成员后各补一个空实现即可。
        public bool IsEnabled { get; set; } = true;

        // 前景色（IButton 的成员）：桩里不需要任何着色语义，
        // 如实实现"默认不干预"即可 —— 默认值必须是 null（见 ForegroundGateContractTests）。
        public Color? Foreground { get; set; }

        // 合成启用态。桩里没有命令，退化为用户意图（与 Button 的规则一致）。
        public bool IsEnabledEffective => IsEnabled;

        // 字体（IButton 的成员）：桩里不需要排版语义，如实实现"不干预"即可。
        public MicroSugar.Mxui.Typography.FontDescriptor TextStyle { get; set; } = new();
#pragma warning disable CS0067
        public event EventHandler<ClickEventArgs>? Click;
#pragma warning restore CS0067
        public void OnClick(ClickEventArgs? e = null) { }
    }

    /// <summary>
    /// 造一个带两个假 handler 的组合：一个是 Border 自己的（观察它发出的通知），
    /// 一个是子视图的（观察它收到的 <c>SetFrame</c>）。
    ///
    /// <para>
    /// <b>为什么子视图要单独挂 handler</b>：<c>SetFrame</c> 是发给<b>子视图自己</b>的
    /// handler 的（见 <see cref="View.Arrange"/>），不是发给容器的。
    /// 只给 Border 挂 handler 的话，观察到的永远是 Border 自己被摆到哪，
    /// 而不是"内容区被算成了多大" —— 后者才是 <see cref="Border"/> 的契约所在。
    /// </para>
    /// </summary>
    sealed class BorderFixture
    {
        public Border Border { get; }
        public RecordingHandler BorderHandler { get; }
        public FixedView Child { get; }
        public RecordingHandler ChildHandler { get; }

        /// <param name="childWidth">
        /// 子视图的显式宽度。<b>传 0 表示"不设"</b> —— 于是子视图按
        /// <see cref="HorizontalAlignment.Stretch"/> 填满内容区，
        /// 这正是"内容区有多大"这类测试需要的前提（见 <c>View.ResolveAxis</c>：
        /// 显式尺寸优先于 Stretch）。要测别的（如子视图自己的期望尺寸）就传真实值。
        /// </param>
        /// <param name="childHeight">同 <paramref name="childWidth"/>，纵向。</param>
        public BorderFixture(double childWidth, double childHeight)
        {
            TestAppContext.EnsureInitialized();

            Border = new Border();
            BorderHandler = new RecordingHandler();
            BorderHandler.SetVirtualView(Border);
            Border.Handler = BorderHandler;

            Child = new FixedView(childWidth, childHeight);
            ChildHandler = new RecordingHandler();
            ChildHandler.SetVirtualView(Child);
            Child.Handler = ChildHandler;

            Border.Children.Add(Child);
        }

        /// <summary>
        /// 跑一趟完整的测量 + 排布。
        ///
        /// <para>
        /// <b>为什么必须显式调用而不是靠 <c>InvalidateMeasure</c> 自动重排</b>：
        /// <see cref="View.InvalidateMeasure"/> 只在"没有父容器"时才当场
        /// <c>PerformLayout()</c>，而那时它会用 <see cref="View.GetAvailableSize()"/>
        /// ——对一个没有显式尺寸的视图来说那是 <c>(0, 0)</c>，于是期望尺寸被约束成 0。
        /// 真实场景里 Border 总有父容器（它是别人布局的一环），
        /// 所以测试里显式喂一个约束才是与真实一致的做法。
        /// </para>
        /// </summary>
        public void Layout(double constraint = 500d)
        {
            Border.Measure(constraint, constraint);
            Border.Arrange(new Rect(0d, 0d, Border.DesiredSize.Width, Border.DesiredSize.Height));
        }

        /// <summary>子视图最后一次收到的 <c>SetFrame</c> —— 也就是 Core 算出的内容区。</summary>
        public Rect? ChildSlot => ChildHandler.LastValue<Rect>(LayoutCommands.SetFrame);
    }

    // —— 1. 边框厚度参与布局 ——

    [TestMethod]
    public void 边框厚度必须计入自身期望尺寸()
    {
        var f = new BorderFixture(100d, 50d);
        f.Border.BorderThickness = new Thickness(5, 6, 7, 8);

        // 用无穷约束：这时"期望尺寸"表达的就是内容的最小需求，不受外部挤压。
        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);

        // 期望尺寸 = 子视图期望 + 左右厚度 / 上下厚度。
        Assert.AreEqual(100d + 5d + 7d, f.Border.DesiredSize.Width, 1e-9, "宽度期望应含左右边框厚度");
        Assert.AreEqual(50d + 6d + 8d, f.Border.DesiredSize.Height, 1e-9, "高度期望应含上下边框厚度");
    }

    [TestMethod]
    public void 边框厚度必须与Padding叠加内缩内容区()
    {
        var f = new BorderFixture(100d, 50d);
        f.Border.BorderThickness = new Thickness(4d);
        f.Border.Padding = new Thickness(3d);

        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);

        // 内缩量 = 边框 4 + 内边距 3 = 每边 7。
        Assert.AreEqual(100d + 14d, f.Border.DesiredSize.Width, 1e-9);
        Assert.AreEqual(50d + 14d, f.Border.DesiredSize.Height, 1e-9);
    }

    [TestMethod]
    public void 内容区必须落在边框内侧()
    {
        var f = new BorderFixture(50d, 50d);
        f.Border.BorderThickness = new Thickness(10d);

        f.Layout(200d);

        // 子视图收到的 SetFrame 原点应当是"边框内缩后"的 (10, 10)。
        var slot = f.ChildSlot;
        Assert.IsNotNull(slot, "子视图必须收到 SetFrame");
        Assert.AreEqual(10d, slot.Value.X, 1e-9, "内容区左边应让出左边框厚度");
        Assert.AreEqual(10d, slot.Value.Y, 1e-9, "内容区上边应让出上边框厚度");
    }

    [TestMethod]
    public void 内容区尺寸必须扣掉两侧边框厚度()
    {
        // 子视图<b>不设显式尺寸</b>，这样它默认 Stretch 填满槽位 ——
        // 观察到的就是完整的内容区尺寸。
        //
        // 反过来说：显式尺寸优先于 Stretch（见 View.ResolveAxis），
        // 所以若这里给子视图设了 Width=50，"它收到多宽"回答的是它自己要多大，
        // 而不是内容区有多大 —— 那是另一个契约，不该混在本测试里。
        var f = new BorderFixture(0d, 0d);
        f.Border.BorderThickness = new Thickness(10d, 20d, 30d, 40d);
        // 自己显式设尺寸，让外框确定为 500×500（不受子视图期望影响）。
        f.Border.Width = 500d;
        f.Border.Height = 500d;

        f.Layout(500d);

        var slot = f.ChildSlot;
        Assert.IsNotNull(slot);

        // 内容区宽 = 500 - 左 10 - 右 30；高 = 500 - 上 20 - 下 40。
        Assert.AreEqual(460d, slot.Value.Width, 1e-9);
        Assert.AreEqual(440d, slot.Value.Height, 1e-9);
    }

    [TestMethod]
    public void 没有画笔时厚度仍然占位()
    {
        // 设计要点：占位与描边是两件事。给边框做淡入动画时不能因为
        // BorderBrush 为 null 就让内容跳一下（见 Border.MeasureOverride 的注释）。
        var f = new BorderFixture(100d, 100d);
        f.Border.BorderThickness = new Thickness(8d);
        Assert.IsNull(f.Border.BorderBrush, "本测试的前提是画笔为 null");

        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);

        Assert.AreEqual(116d, f.Border.DesiredSize.Width, 1e-9, "画笔为 null 不该让边框停止占位");
        Assert.AreEqual(116d, f.Border.DesiredSize.Height, 1e-9);
    }

    // —— 2. 边框颜色与圆角不参与布局 ——

    [TestMethod]
    public void 边框画笔不参与布局()
    {
        var f = new BorderFixture(100d, 50d);
        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);
        var before = f.Border.DesiredSize;

        f.Border.BorderBrush = new SolidColorBrush(Colors.Red);

        // 颜色只该通知平台重绘，不该重算布局。
        Assert.AreEqual(before, f.Border.DesiredSize, "改画笔不应改变期望尺寸");
        CollectionAssert.Contains(f.BorderHandler.PropertyUpdates.ToArray(), nameof(IBorder.BorderBrush),
            "改画笔必须通知平台（否则屏幕上不更新）");
    }

    [TestMethod]
    public void 圆角不参与布局()
    {
        var f = new BorderFixture(100d, 50d);
        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);
        var before = f.Border.DesiredSize;

        f.Border.CornerRadius = new CornerRadius(12d);

        Assert.AreEqual(before, f.Border.DesiredSize, "改圆角不应改变期望尺寸");
        CollectionAssert.Contains(f.BorderHandler.PropertyUpdates.ToArray(), nameof(IBorder.CornerRadius),
            "改圆角必须通知平台（否则屏幕上不更新）");
    }

    [TestMethod]
    public void 改边框厚度必须触发重新测量()
    {
        var f = new BorderFixture(100d, 50d);
        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(100d, f.Border.DesiredSize.Width, 1e-9, "前提：零厚度时期望尺寸等于内容");

        // 厚度参与布局，所以改它必须让测量失效。
        // Border 在这里没有父容器，于是 InvalidateMeasure 会当场重跑一趟
        // PerformLayout（见 View.InvalidateMeasure）；那一趟用的约束是
        // GetAvailableSize()，对没有显式尺寸的视图是 (0,0)，
        // 所以重跑后 DesiredSize 会被钳到 0 —— 这说明"确实重跑过了"。
        f.Border.BorderThickness = new Thickness(10d);
        Assert.AreEqual(0d, f.Border.DesiredSize.Width, 1e-9,
            "改厚度必须让测量失效（重跑时受 (0,0) 约束钳制，期望尺寸归零即是证据）");

        // 再用一次正常约束，验证新的厚度确实参与了计算。
        f.Border.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(120d, f.Border.DesiredSize.Width, 1e-9,
            "新厚度必须立刻参与布局（100 + 左右各 10）");
    }

    // —— 3. 边框不得污染全局键空间 ——

    [TestMethod]
    public void 边框不得注册到全局ViewMapper()
    {
        // ViewMapper 是八个平台每一个 handler 的共同上游。
        // 边框只对容器有意义，往这里加键会让窗口、按钮全部无条件生效。
        var keys = ViewHandler.ViewMapper.GetKeys().ToArray();

        CollectionAssert.DoesNotContain(keys, nameof(IBorder.BorderThickness),
            "BorderThickness 属于容器级能力，不能进全局 ViewMapper");
        CollectionAssert.DoesNotContain(keys, nameof(IBorder.BorderBrush),
            "BorderBrush 属于容器级能力，不能进全局 ViewMapper");
        CollectionAssert.DoesNotContain(keys, nameof(IBorder.CornerRadius),
            "CornerRadius 属于容器级能力，不能进全局 ViewMapper");
    }

    // —— 4. CornerRadius 值语义 ——

    [TestMethod]
    public void CornerRadius零点必须等于Zero且判为零()
    {
        var zero = new CornerRadius(0d, 0d, 0d, 0d);

        Assert.AreEqual(CornerRadius.Zero, zero);
        Assert.IsTrue(zero.IsZero);
        Assert.IsFalse(new CornerRadius(0d, 1d, 0d, 0d).IsZero, "只要有一角非 0 就不是零圆角");
    }

    [TestMethod]
    public void CornerRadius构造顺序必须是顺时针()
    {
        // 顺序是左上 → 右上 → 右下 → 左下（与 WPF / MAUI / WinUI 一致）。
        // 换成 CSS 的"左上右上左下右下"会让从别处迁过来的人静默写错，所以锁住。
        var r = new CornerRadius(1d, 2d, 3d, 4d);

        Assert.AreEqual(1d, r.TopLeft);
        Assert.AreEqual(2d, r.TopRight);
        Assert.AreEqual(3d, r.BottomRight, "第三个值必须是右下");
        Assert.AreEqual(4d, r.BottomLeft, "第四个值必须是左下");
    }

    [TestMethod]
    public void CornerRadius双参构造必须走对角()
    {
        // 两参版本给的是"左上与右下"和"右上与左下"，与 CSS 的两值 border-radius 同义。
        var r = new CornerRadius(5d, 9d);

        Assert.AreEqual(5d, r.TopLeft);
        Assert.AreEqual(9d, r.TopRight);
        Assert.AreEqual(5d, r.BottomRight);
        Assert.AreEqual(9d, r.BottomLeft);
    }

    [TestMethod]
    public void CornerRadius单参构造必须四角同值()
    {
        var r = new CornerRadius(7d);

        Assert.IsTrue(r == new CornerRadius(7d, 7d, 7d, 7d));
        Assert.AreEqual(7d, r.Max);
    }

    [TestMethod]
    public void CornerRadius隐式转换必须等同单参构造()
    {
        CornerRadius r = 6d;

        Assert.AreEqual(new CornerRadius(6d), r);
    }

    [TestMethod]
    public void CornerRadius相等性必须逐角比较()
    {
        var a = new CornerRadius(1d, 2d, 3d, 4d);

        Assert.AreEqual(a, new CornerRadius(1d, 2d, 3d, 4d));
        Assert.AreNotEqual(a, new CornerRadius(1d, 2d, 3d, 5d));
        Assert.IsTrue(a != new CornerRadius(4d, 3d, 2d, 1d),
            "四角顺序不同必须判为不等 —— 否则镜像圆角会被当成同一个值而跳过重绘");
        Assert.AreEqual(a.GetHashCode(), new CornerRadius(1d, 2d, 3d, 4d).GetHashCode());
    }

    // —— 5. Border 与 Panel 的关系 ——

    [TestMethod]
    public void Border必须同时是Panel和IBorder()
    {
        TestAppContext.EnsureInitialized();
        var border = new Border();

        // 这两条决定了"Border 不需要新平台 handler"，
        // 以及"平台侧能按 IBorder 做能力查询"。任何一条断了，八个平台都要改代码。
        Assert.IsInstanceOfType<Panel>(border, "Border 必须是 Panel 的子类（复用平台 PanelHandler）");
        Assert.IsInstanceOfType<IBorder>(border, "Border 必须实现 IBorder（平台的能力查询入口）");
        Assert.IsInstanceOfType<IPanel>(border, "Border 必须实现 IPanel（ViewHandlerProvider 按它分发）");
    }

    [TestMethod]
    public void Border默认值必须是不画边框()
    {
        TestAppContext.EnsureInitialized();
        var border = new Border();

        Assert.AreEqual(Thickness.Zero, border.BorderThickness);
        Assert.IsNull(border.BorderBrush, "默认不画边框，保留平台原生观感");
        Assert.AreEqual(CornerRadius.Zero, border.CornerRadius);
    }
}
