namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「显示密度变化」布局契约的回归护栏（2026-09-15）。
///
/// <para>
/// 锁的核心命题：<b>密度（DPI / 屏幕缩放）变了，即使逻辑尺寸一个字节都没变，
/// 整棵树的 Arrange 结果也必须重新下发一遍</b>。
/// </para>
///
/// <para>
/// <b>为什么这条需要单独的入口，而不能靠既有的失效机制</b>：
/// Core 的布局是逻辑像素，密度变化<b>不改变</b>逻辑布局——所以"布局算错了"不是问题所在；
/// 问题是平台要把逻辑值<b>编码</b>成各自的单位（WinForms→物理像素、Android→dp、
/// GTK/Wasm 本身即逻辑单位），<b>编码变了而逻辑结果没变</b>。两道既有闸门会一起吃掉这次变化：
/// <list type="number">
/// <item>平台回写的新客户区尺寸与上一趟<b>逐位相同</b>（OS 的窗口建议矩形就是为
/// "保持逻辑尺寸"而算的）→ <c>SetValue</c> 的相等短路 → 不触发 <see cref="View.InvalidateMeasure"/>；</item>
/// <item>即便触发了，<see cref="View.Arrange"/> 的早退判据是「槽位没变就跳过」
/// —— 而密度变化恰恰不改变任何槽位。</item>
/// </list>
/// 两者叠加的结果：子控件停在<b>旧密度的物理帧</b>上。150% 下物理 180px 的按钮，
/// 升到 225% 后应该是 270px，却还是 180px —— 相对变小；反过来降缩放时按钮偏大、
/// <b>溢出被裁</b>，用户看到的就是"按钮绘制不全"。
/// </para>
///
/// <para>
/// <b>本文件用同一个树做两次对比</b>：先证明"普通的 <see cref="View.InvalidateMeasure"/>
/// 不足以重放"（这正是缺陷的成因，锁住它以免有人误以为已经覆盖），
/// 再证明 <see cref="View.InvalidateLayoutForDensityChange"/> 能重放。
/// 只写后者的话，读代码的人会以为前者也能做到。
/// </para>
///
/// <para>
/// 平台是否<b>调用</b>了这个入口，属于各桥接的职责（目前只有 WinForms 需要，
/// 因为只有它把逻辑单位翻译成了物理像素；其余七个平台的原生单位本身就是逻辑单位，
/// 换屏/改缩放时不需要重新编码）。那部分靠桥接代码评审与实机验证，不在本文件范围内。
/// </para>
/// </summary>
[TestClass]
public class DensityChangeContractTests
{
    /// <summary>记录"收到哪些命令"的假 Handler —— 本文件只关心 <c>SetFrame</c> 有没有发过来。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<(string Command, object? Args)> Calls { get; } = new();

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            Calls.Add((command, args));
            return true;
        }

        /// <summary>收到的 <c>SetFrame</c> 次数 —— 用来判断"有没有被重新摆放"。</summary>
        public int SetFrameCount => Calls.Count(c => c.Command == LayoutCommands.SetFrame);

        /// <summary>最后一次 <c>SetFrame</c> 的矩形；没收到过则为 <c>null</c>。</summary>
        public Rect? LastSlot
            => Calls.LastOrDefault(c => c.Command == LayoutCommands.SetFrame).Args is Rect r ? r : null;
    }

    /// <summary>
    /// 固定尺寸的叶子控件。刻意显式设 <c>Width</c>/<c>Height</c>，
    /// 让每一层收到的槽位都是确定值 —— 本文件比较的就是"槽位有没有变"。
    ///
    /// <para>
    /// 实现 <see cref="IButton"/> 是<see cref="MxObject"/> 构造函数的要求
    /// （必须能从 <c>SharedApplication.ViewHandlerProvider</c> 解析出 handler，见
    /// <see cref="TestAppContext"/>），与 <c>BorderContractTests.FixedView</c> 同一个理由。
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

        // 前景色（IButton 的成员）：桩里不需要任何着色语义，如实实现"默认不干预"即可。
        public MicroSugar.Mxui.Media.Color? Foreground { get; set; }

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
    /// 三层树：<see cref="Window"/> → <see cref="Panel"/> → <see cref="FixedView"/>。
    ///
    /// <para>
    /// <b>为什么必须是三层而不是两层</b>：<see cref="View.Arrange"/> 的早退是<b>逐节点</b>发生的。
    /// 只有两层时，根（Window）会因 <c>InvalidateMeasure</c> 清掉自己的有效性而重新 Arrange，
    /// 于是"叶子没被重放"这件事被根的重新 Arrange 掩盖掉。
    /// 三层才能暴露"中间层槽位没变 → 叶子收不到 SetFrame"这条真实链路。
    /// </para>
    /// </summary>
    sealed class Fixture
    {
        public Window Window { get; }
        public Panel Panel { get; }
        public FixedView Leaf { get; }

        public RecordingHandler WindowHandler { get; }
        public RecordingHandler PanelHandler { get; }
        public RecordingHandler LeafHandler { get; }

        public Fixture()
        {
            TestAppContext.EnsureInitialized();

            Window = new Window();
            WindowHandler = new RecordingHandler();
            WindowHandler.SetVirtualView(Window);
            Window.Handler = WindowHandler;

            Panel = new Panel();
            PanelHandler = new RecordingHandler();
            PanelHandler.SetVirtualView(Panel);
            Panel.Handler = PanelHandler;

            Leaf = new FixedView(120d, 40d);
            LeafHandler = new RecordingHandler();
            LeafHandler.SetVirtualView(Leaf);
            Leaf.Handler = LeafHandler;

            Panel.Children.Add(Leaf);
            Window.Content = Panel;

            // 客户区尺寸是 Core 布局的可用空间来源（见 Window.GetAvailableSize）。
            // 先设高度再设宽度也行——后者会再触发一趟，最终态一致。
            Window.ClientWidth = 400d;
            Window.ClientHeight = 300d;
        }

        /// <summary>初始那一趟布局必须已经跑过，本文件的所有比较都以它为基准。</summary>
        public void AssertLaidOut()
        {
            Assert.IsTrue(LeafHandler.SetFrameCount > 0,
                "树必须先被排布过一次，否则「有没有重放」无从比较。");
        }
    }

    // —— 1. 缺陷成因：普通失效不足以重放（先把这个事实钉住）——

    /// <summary>
    /// 槽位全都没变时，普通的 <see cref="View.InvalidateMeasure"/> <b>不会</b>把
    /// Arrange 结果重新下发一遍。
    ///
    /// <para>
    /// 这不是 bug，而是 <see cref="View.Arrange"/> 有意为之的早退（"槽位没变就跳过"）——
    /// 正是它在密度变化时变成了坑：密度变化不改变任何槽位。
    /// 之所以把这个"不足"也写成测试，是因为若哪天有人让 <c>InvalidateMeasure</c> 顺带重放全树，
    /// 下面第 2 条测试会失去意义（它就不再是密度变化的专用保障了）—— 那时应该重新审视设计，
    /// 而不是让它悄悄通过。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 普通失效在槽位不变时不重放布局()
    {
        var f = new Fixture();
        f.AssertLaidOut();

        int panelBefore = f.PanelHandler.SetFrameCount;
        int leafBefore = f.LeafHandler.SetFrameCount;

        f.Window.InvalidateMeasure();

        Assert.AreEqual(panelBefore, f.PanelHandler.SetFrameCount,
            "槽位没变时中间层不该被重新摆放 —— 这是既有的早退优化。");
        Assert.AreEqual(leafBefore, f.LeafHandler.SetFrameCount,
            "槽位没变时叶子不该被重新摆放 —— 正是这条让密度变化被漏掉。");
    }

    // —— 2. 契约本体：密度变化必须整树重放 ——

    /// <summary>
    /// 密度变化的专用入口必须让<b>整棵树</b>重新收到 <c>SetFrame</c>，
    /// 即便每一层的槽位与上一趟完全相同。
    /// </summary>
    [TestMethod]
    public void 密度变化必须重放整棵树的布局()
    {
        var f = new Fixture();
        f.AssertLaidOut();

        int panelBefore = f.PanelHandler.SetFrameCount;
        int leafBefore = f.LeafHandler.SetFrameCount;

        f.Window.InvalidateLayoutForDensityChange();

        Assert.IsTrue(f.PanelHandler.SetFrameCount > panelBefore,
            "密度变了，中间层的物理编码就过期了，必须重新下发 SetFrame。");
        Assert.IsTrue(f.LeafHandler.SetFrameCount > leafBefore,
            "密度变了，叶子的物理编码同样过期 —— 漏掉它就会出现「按钮大小没跟着缩放」。");
    }

    /// <summary>
    /// 重放时各层拿到的<b>槽位值必须与上一趟完全一致</b>。
    ///
    /// <para>
    /// <b>为什么这条必须单独锁</b>：本入口的整个存在前提就是"逻辑布局没变、只有编码变了"。
    /// 若重放顺手把槽位算成了别的值，那它就不是"重放"而是"重算"——
    /// 等于用密度变化偷偷改了布局语义，问题会从"尺寸不对"升级成"布局飘了"。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 密度变化重放时槽位值必须逐位不变()
    {
        var f = new Fixture();
        f.AssertLaidOut();

        var panelSlot = f.PanelHandler.LastSlot;
        var leafSlot = f.LeafHandler.LastSlot;
        Assert.IsNotNull(panelSlot);
        Assert.IsNotNull(leafSlot);

        f.Window.InvalidateLayoutForDensityChange();

        Assert.AreEqual(panelSlot!.Value, f.PanelHandler.LastSlot!.Value,
            "中间层的槽位在密度变化前后必须完全相同 —— 变了的只是它在平台上的编码。");
        Assert.AreEqual(leafSlot!.Value, f.LeafHandler.LastSlot!.Value,
            "叶子的槽位同理。");
    }

    /// <summary>
    /// 调用两次就要重放两次。
    ///
    /// <para>
    /// 用户的操作是"<b>不断</b>切换缩放级别"，所以这个入口必须<b>每次都生效</b>，
    /// 而不是只在第一次（或第一次之后）生效 —— 用一次性开关实现会在这里露馅。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 连续多次密度变化每次都要重放()
    {
        var f = new Fixture();
        f.AssertLaidOut();

        int leafBefore = f.LeafHandler.SetFrameCount;

        f.Window.InvalidateLayoutForDensityChange();
        f.Window.InvalidateLayoutForDensityChange();
        f.Window.InvalidateLayoutForDensityChange();

        Assert.AreEqual(leafBefore + 3, f.LeafHandler.SetFrameCount,
            "每次密度变化都必须重放一次，否则「连续切换缩放」时会出现漏掉的那几次。");
    }
}
