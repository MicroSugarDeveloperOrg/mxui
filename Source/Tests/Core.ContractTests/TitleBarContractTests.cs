using System.Collections.Generic;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 自定义标题栏（模型 B）的契约护栏。
///
/// <para>
/// 锁的核心命题：<b>标题带内容由 Core 布局，客户区口径不变</b>。最容易破坏的边界：
/// ① 标题带高度侵入内容区的测量与排布（客户区口径 = 不含标题栏，见 IWindow.TitleBarContent）；
/// ② <see cref="IWindow.TitleBarHeight"/> 只能由平台回写，Core 布局只读；
/// ③ <see cref="IWindow.IsTitleBarCustomSupported"/> 的兜底方向 —— "平台没有这个概念"
/// 是常态而非故障，缺键 / 无 handler 时返回 <c>false</c> 而<b>绝不抛</b>
/// （与 IsBackdropSupported 的"未处理读 Result 会抛"方向刻意相反）。
/// </para>
///
/// <para>
/// 各平台真实表现（WinUI 延伸内容 / macOS 全尺寸内容视图 / GTK CSD / WinForms
/// 客户区分行）不属于本文件范围 —— 那是平台能力，靠各 Bridge 的注释与实机验证保证。
/// 本文件只保证 Core 层语义。
/// </para>
/// </summary>
[TestClass]
public class TitleBarContractTests
{
    /// <summary>记录属性通知的假 Handler。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();
        public bool InvokeResult { get; set; } = true;

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            if (!InvokeResult) return false;
            // 能力查询的真分支：只有显式写出 Result 才算"平台宣称支持"。
            (args as TitleBarSupportRequest)?.TrySetResult(true);
            return true;
        }
    }

    /// <summary>
    /// 记录测量约束与排布矩形的假视图。
    /// 实现 <see cref="IButton"/> 只是为了让 <c>RecordingHandlerProvider</c> 能认领
    ///（与 Border/ScrollViewer 契约测试里的 FixedView 同一条路）—— 本测试不用按钮语义。
    /// </summary>
    sealed class RecordingView : View, IButton
    {
        public List<Size> MeasureConstraints { get; } = new();
        public List<Rect> ArrangeRects { get; } = new();

        protected override Size MeasureOverride(Size constraint)
        {
            MeasureConstraints.Add(constraint);
            return new Size(10, 10);
        }

        protected override void ArrangeOverride(Size finalSize)
        {
            ArrangeRects.Add(new Rect(0, 0, finalSize.Width, finalSize.Height));
        }

        public string? Content { get; set; }
        public MicroSugar.Mxui.Media.Color? Foreground { get; set; }
        public bool IsEnabled { get; set; } = true;
        public bool IsEnabledEffective => IsEnabled;

        // 字体（IButton 的成员）：桩里不需要排版语义，如实实现"不干预"即可。
        public MicroSugar.Mxui.Typography.FontDescriptor TextStyle { get; set; } = new();
#pragma warning disable CS0067
        public event EventHandler<ClickEventArgs>? Click;
#pragma warning restore CS0067
        public void OnClick(ClickEventArgs? e = null) { }
    }

    sealed class Fixture
    {
        public Window Window { get; }
        public RecordingHandler Handler { get; } = new();
        public RecordingView TitleContent { get; }
        public RecordingView BodyContent { get; }

        public Fixture()
        {
            // 必须先于任何 View 构造：字段初始化器早于构造函数体，所有 View 都不能放字段上。
            TestAppContext.EnsureInitialized();
            Window = new Window();
            TitleContent = new RecordingView();
            BodyContent = new RecordingView();
            Handler.SetVirtualView(Window);
            Window.Handler = Handler;
            Window.Width = 400;
            Window.Height = 300;
        }

        /// <summary>装好标题栏并给一次平台回写的高度，走完一趟 Measure/Arrange。</summary>
        public void ArrangeWithTitleBar(double titleBarHeight)
        {
            Window.TitleBarContent = TitleContent;
            Window.Content = BodyContent;
            Window.TitleBarHeight = titleBarHeight;   // 平台回写通道
            Window.Measure(400, 300);
            Window.Arrange(new Rect(0, 0, 400, 300));
        }
    }

    // —— 1. 默认值 ——

    [TestMethod]
    public void TitleBarContent默认必须是null()
    {
        var f = new Fixture();
        Assert.AreEqual(null, f.Window.TitleBarContent,
            "默认 null = 系统标题栏（不干预）。标题栏定制是显式 opt-in 的能力。");
    }

    [TestMethod]
    public void TitleBarHeight默认必须是0()
    {
        var f = new Fixture();
        Assert.AreEqual(0d, f.Window.TitleBarHeight,
            "0 = 未启用自定义标题栏或平台不支持。非零默认会让不支持平台的布局凭空留白。");
    }

    // —— 2. 变更必须通知到平台 ——

    [TestMethod]
    public void 设置TitleBarContent必须通知平台()
    {
        var f = new Fixture();
        f.Window.TitleBarContent = new RecordingView();

        CollectionAssert.Contains(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.TitleBarContent),
            "改了标题带内容却没通知平台，平台侧的标题栏装配就不会发生。");
    }

    // —— 3. Parent 语义与 Content 同款 ——

    [TestMethod]
    public void 设置TitleBarContent后其父必须是窗口()
    {
        var f = new Fixture();
        f.Window.TitleBarContent = f.TitleContent;
        Assert.AreEqual(f.Window, f.TitleContent.Parent,
            "标题带内容由 Window 直属（与 Content 同款），Parent 必须指向窗口。");
    }

    [TestMethod]
    public void 换绑TitleBarContent时旧内容的Parent必须清空()
    {
        var f = new Fixture();
        var first = new RecordingView();
        f.Window.TitleBarContent = first;
        f.Window.TitleBarContent = f.TitleContent;
        Assert.AreEqual(null, first.Parent,
            "换绑后旧内容不能继续挂着窗口 —— 与 Content 换绑的语义一致。");
    }

    // —— 4. 布局约束：标题带在 TitleBarHeight 内，内容区不受污染 ——

    [TestMethod]
    public void 标题带测量的高度约束是TitleBarHeight()
    {
        var f = new Fixture();
        f.ArrangeWithTitleBar(titleBarHeight: 40d);

        Assert.IsTrue(f.TitleContent.MeasureConstraints.Count > 0, "标题带必须被测量。");
        var constraint = f.TitleContent.MeasureConstraints[^1];
        Assert.AreEqual(40d, constraint.Height,
            "标题带的高度约束必须是平台回写的 TitleBarHeight —— Core 只在该高度内排布。");
    }

    [TestMethod]
    public void 标题带排布不超过TitleBarHeight()
    {
        var f = new Fixture();
        f.ArrangeWithTitleBar(titleBarHeight: 40d);

        Assert.IsTrue(f.TitleContent.ArrangeRects.Count > 0, "标题带必须被排布。");
        var rect = f.TitleContent.ArrangeRects[^1];
        Assert.IsTrue(rect.Height <= 40d + 0.001d,
            $"标题带排布高度 {rect.Height} 不得超过 TitleBarHeight(40) —— 标题带在客户区之外，不得侵占内容区。");
        Assert.AreEqual(0d, rect.Y,
            "标题带排布的原点是标题栏宿主的 (0,0)，不与内容区坐标系叠加。");
    }

    [TestMethod]
    public void 内容区排布不受标题带影响()
    {
        // 两个独立夹具对比：同一个视图上二次 Arrange 同槽位会被布局早退闸门跳过
        //（_isArrangeValid && _arrangeSlot == rect），那是框架的正确行为，
        // 想观察"有无标题栏"的差别只能换一个没有历史布局的窗口。
        var bare = new Fixture();
        bare.Window.Content = bare.BodyContent;
        bare.Window.Measure(400, 300);
        bare.Window.Arrange(new Rect(0, 0, 400, 300));
        var bareRect = bare.BodyContent.ArrangeRects[^1];

        var withBar = new Fixture();
        withBar.ArrangeWithTitleBar(titleBarHeight: 40d);
        var barRect = withBar.BodyContent.ArrangeRects[^1];

        Assert.AreEqual(bareRect.Height, barRect.Height,
            "Core 的内容区排布不得因标题栏扣减 —— 客户区口径（不含标题栏）由平台回写的 ClientHeight 保证。");
        Assert.AreEqual(bareRect.Y, barRect.Y,
            "内容区的排布原点不受标题带影响 —— 标题带在客户区坐标系之外，两者不叠加换算。");
    }

    [TestMethod]
    public void TitleBarHeight为0时标题带测量塌缩()
    {
        var f = new Fixture();
        // 内容已设但平台没回写高度（不支持的平台/未装配）—— 不抛、不占布局。
        f.Window.TitleBarContent = f.TitleContent;
        f.Window.Content = f.BodyContent;
        f.Window.Measure(400, 300);
        f.Window.Arrange(new Rect(0, 0, 400, 300));

        var constraint = f.TitleContent.MeasureConstraints[^1];
        Assert.AreEqual(0d, constraint.Height,
            "未启用时高度约束为 0，测量结果自然塌缩 —— 不污染布局，也不抛。");
    }

    // —— 5. 能力查询的兜底方向：绝不抛 ——

    [TestMethod]
    public void ActualNativeButtonReservationConstrainsTitleContentWithoutShrinkingBody()
    {
        var f = new Fixture();
        f.Window.TitleBarLayout = new WindowTitleBarLayout(48, new Rect(80, 0, 320, 48), new Rect(0, 12, 68, 16));
        f.ArrangeWithTitleBar(48);
        Assert.AreEqual(320d, f.TitleContent.MeasureConstraints[^1].Width);
        Assert.AreEqual(320d, f.TitleContent.ArrangeRects[^1].Width);
        Assert.AreEqual(400d, f.BodyContent.ArrangeRects[^1].Width);
        Assert.AreEqual(0d, f.TitleContent.ArrangeRects[^1].X, "The platform positions the title host; Core must not add its offset twice.");
    }

    [TestMethod]
    public void RequestedHeightAndPublishedHeightRemainSeparate()
    {
        var f = new Fixture(); f.Window.RequestedTitleBarHeight = 16;
        Assert.AreEqual(32d, WindowTitleBarPolicy.Height(f.Window, 32));
        f.Window.RequestedTitleBarHeight = 64;
        Assert.AreEqual(64d, WindowTitleBarPolicy.Height(f.Window, 32));
        Assert.AreEqual(0d, f.Window.TitleBarHeight);
        Assert.IsTrue(f.Handler.PropertyUpdates.Contains(nameof(IWindow.RequestedTitleBarHeight)));
    }

    [TestMethod]
    public void MacButtonSlotUsesMarginAndPreservesNativeSize()
    {
        var f = new Fixture();
        f.Window.CaptionButtonsArea = new Rect(20, 10, 100, 40);
        f.Window.CaptionButtonsMargin = new Thickness(4, 2, 8, 4);
        var bounds = WindowTitleBarPolicy.PlaceButtons(f.Window, 400, 80, new Size(56, 14), new Rect(7, 7, 56, 14));
        Assert.AreEqual(new Rect(24, 22, 56, 14), bounds);
        f.Window.VisibleCaptionButtons = WindowCaptionButtons.None;
        Assert.AreEqual(Rect.Zero, WindowTitleBarPolicy.PlaceButtons(f.Window, 400, 80, new Size(56, 14), bounds));
    }

    [TestMethod]
    public void ButtonVisibilityAndEnabledStateAreIndependentAndHonorLegacyGates()
    {
        var f = new Fixture();
        f.Window.EnabledCaptionButtons = WindowCaptionButtons.Close;
        Assert.AreEqual(WindowCaptionButtons.All, WindowTitleBarPolicy.Visible(f.Window));
        Assert.AreEqual(WindowCaptionButtons.Close, WindowTitleBarPolicy.Enabled(f.Window));
        f.Window.MaximizeBox = false;
        Assert.AreEqual(WindowCaptionButtons.Close | WindowCaptionButtons.Minimize, WindowTitleBarPolicy.Visible(f.Window));
        f.Window.ControlBox = false;
        Assert.AreEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.Visible(f.Window));
        Assert.AreEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.Enabled(f.Window));
    }

    [TestMethod]
    public void InvalidTitleBarConfigurationIsRejectedBeforeNativeMapping()
    {
        var f = new Fixture();
        var updates = f.Handler.PropertyUpdates.Count;
        f.Window.RequestedTitleBarHeight = double.NaN;
        f.Window.RequestedTitleBarHeight = -1;
        f.Window.CaptionButtonsArea = new Rect(-1, 0, 40, 40);
        f.Window.CaptionButtonsMargin = new Thickness(double.PositiveInfinity);
        f.Window.VisibleCaptionButtons = (WindowCaptionButtons)128;
        Assert.AreEqual(0d, f.Window.RequestedTitleBarHeight);
        Assert.IsNull(f.Window.CaptionButtonsArea);
        Assert.AreEqual(Thickness.Zero, f.Window.CaptionButtonsMargin);
        Assert.AreEqual(WindowCaptionButtons.All, f.Window.VisibleCaptionButtons);
        Assert.AreEqual(updates, f.Handler.PropertyUpdates.Count, "Rejected values must not reach native mappers.");
    }

    [TestMethod]
    public void 无Handler时能力查询返回false而不抛()
    {
        TestAppContext.EnsureInitialized();
        var w = new Window();
        // 构造时 Provider 会自动配一个 NoopHandler，"无 Handler"要显式摘掉。
        w.Handler = null;
        Assert.IsFalse(w.IsTitleBarCustomSupported(),
            "handler 未装配 = 查询不到能力，按不支持处理 —— 移动端/Wasm 是常态而非故障。");
    }

    [TestMethod]
    public void 平台键未注册时能力查询返回false而不抛()
    {
        var f = new Fixture();
        f.Handler.InvokeResult = false;   // 键未映射 → Invoke 失败
        Assert.IsFalse(f.Window.IsTitleBarCustomSupported(),
            "缺键 = 平台没有这个概念，返回 false 而不是抛 —— 与 IsBackdropSupported 的兜底方向相反。");
    }

    [TestMethod]
    public void 平台宣称支持时能力查询返回true()
    {
        var f = new Fixture();
        Assert.IsTrue(f.Window.IsTitleBarCustomSupported(),
            "handler 写回 Result = true 时查询必须透传 true。");
    }
}
