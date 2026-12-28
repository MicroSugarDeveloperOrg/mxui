using System;
using System.Collections.Generic;
using System.Linq;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="ScrollViewer"/> 的<b>契约</b>回归护栏。
///
/// <para>
/// 本控件是本框架第一个"内容可以比容器大"的容器，也是第一个"偏移双向"的控件。
/// 它打破的既有约定与新增的通道都在这里被钉住，破坏症状分别是：
/// <list type="bullet">
/// <item><b>内容不超出视口</b>（退回了普通 Panel 的钳制）—— 滚动范围恒为 0，
/// 于是"能滚"这件事整个消失，且<b>没有任何报错</b>，只是滚不动。</item>
/// <item><b>子视图按视口而不是内容尺寸落位</b> —— 内容被压回视口大小，
/// 症状与上一条相同但成因不同，两个测试分开才好在失败时定位。</item>
/// <item><b>平台回灌的偏移倒流回平台</b> —— <c>Core → 平台 → Core</c> 死循环，
/// 表现为滚动时 CPU 打满 / 栈溢出。</item>
/// <item><b>偏移不钳制</b> —— 滚到内容之外，露出空白。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>这些测试覆盖的是 Core 侧语义</b>：各平台是否真的滚起来了，靠像素取证
/// ，不是本文件的职责 —— 与 <c>BorderContractTests</c> 同一分工。
/// </para>
/// </summary>
[TestClass]
public class ScrollViewerContractTests
{
    /// <summary>记录"发给平台的命令"与"属性通知"的假 Handler（与 BorderContractTests 同形）。</summary>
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
    }

    /// <summary>
    /// 固定尺寸的叶子控件。实现 <see cref="IButton"/> 的理由见
    /// <c>BorderContractTests.FixedView</c> —— 八个平台的 provider 只认三类接口，
    /// 裸 <c>View</c> 子类在真实平台上同样解析不出 Handler。
    /// </summary>
    sealed class FixedView : View, IButton
    {
        public FixedView(double width, double height)
        {
            Width = width;
            Height = height;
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

    sealed class ScrollViewerFixture
    {
        public ScrollViewer Scroller { get; }
        public RecordingHandler ScrollerHandler { get; }
        public FixedView Content { get; }
        public RecordingHandler ContentHandler { get; }

        public ScrollViewerFixture(double contentWidth, double contentHeight)
        {
            TestAppContext.EnsureInitialized();

            Scroller = new ScrollViewer();
            ScrollerHandler = new RecordingHandler();
            ScrollerHandler.SetVirtualView(Scroller);
            Scroller.Handler = ScrollerHandler;

            Content = new FixedView(contentWidth, contentHeight);
            ContentHandler = new RecordingHandler();
            ContentHandler.SetVirtualView(Content);
            Content.Handler = ContentHandler;

            Scroller.Children.Add(Content);
        }

        /// <summary>
        /// 显式喂约束跑一趟完整布局。为什么必须显式，见 <c>BorderFixture.Layout</c> 的注释。
        /// </summary>
        public void Layout(double viewportWidth, double viewportHeight)
        {
            Scroller.Measure(viewportWidth, viewportHeight);
            Scroller.Arrange(new Rect(0, 0, viewportWidth, viewportHeight));
        }
    }

    /// <summary>
    /// 锁：<b>上报给父容器的是视口，另存的是内容</b>。
    ///
    /// <para>
    /// 这是本控件存在的全部理由 —— 普通容器一律 <c>if (h &gt; constraint.Height) h = constraint.Height</c>。
    /// 破坏症状：视口 300 高、内容 1000 高时 Extent 也变成 300 → 可滚范围 0 → 滚不动且无任何报错。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 上报视口尺寸但另存内容尺寸_内容不受约束钳制()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        Assert.AreEqual(500d, f.Scroller.DesiredSize.Width, 1e-9, "上报给父容器的必须是视口宽度");
        Assert.AreEqual(300d, f.Scroller.DesiredSize.Height, 1e-9, "上报给父容器的必须是视口高度");

        Assert.AreEqual(800d, f.Scroller.ExtentWidth, 1e-9, "内容宽度不受视口约束");
        Assert.AreEqual(1000d, f.Scroller.ExtentHeight, 1e-9, "内容高度不受视口约束");
    }

    /// <summary>
    /// 锁：<b>子视图按内容尺寸落位（内容坐标系）</b>。
    ///
    /// <para>
    /// 成因与"Extent 被钳"不同：这一条是 <c>ArrangeOverride</c> 传了 <c>finalSize</c>
    /// 而不是 <c>_extent</c>。症状同样是滚不动，但 Extent 本身是对的 —— 两个测试分开才定位得到。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 子视图按内容尺寸落位_而不是视口尺寸()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        Assert.AreEqual(1000d, f.Content.LayoutRect.Height, 1e-9,
            "子视图必须拿到内容那么大的空间，否则内容又被压回视口");
        Assert.AreEqual(0d, f.Content.LayoutRect.Y, 1e-9, "内容坐标系：起点在原点，平移由平台负责");
    }

    /// <summary>
    /// 锁：<b>偏移钳在 [0, Extent − Viewport]</b>。破坏症状：滚到内容之外露出空白。
    /// </summary>
    [TestMethod]
    public void 程序化滚动超出范围时被钳制()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        f.Scroller.ScrollTo(99999d, 99999d);

        Assert.AreEqual(300d, f.Scroller.HorizontalOffset, 1e-9, "横向最大 800 − 500");
        Assert.AreEqual(700d, f.Scroller.VerticalOffset, 1e-9, "纵向最大 1000 − 300");

        f.Scroller.ScrollTo(-50d, -50d);
        Assert.AreEqual(0d, f.Scroller.HorizontalOffset, 1e-9, "负值归零");
        Assert.AreEqual(0d, f.Scroller.VerticalOffset, 1e-9, "负值归零");
    }

    /// <summary>
    /// 锁：<b>平台回灌的偏移不得倒流回平台</b> —— 这是本控件防死循环的唯一闸门。
    ///
    /// <para>
    /// 破坏症状最凶：Core 下发 → 平台滚动 → 原生事件上报 → Core 又下发… 死循环。
    /// 注意平台桥<b>不参与</b>这个闸门（桥只管"收到就报"），所以这条契约必须在 Core 侧测。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 平台回灌的偏移不再下发回平台()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        f.ScrollerHandler.PropertyUpdates.Clear();
        f.Scroller.OnScrollOffsetChanged(50d, 60d);

        Assert.AreEqual(50d, f.Scroller.HorizontalOffset, 1e-9, "回灌的值要落进 Core 的模型");
        Assert.AreEqual(60d, f.Scroller.VerticalOffset, 1e-9);

        CollectionAssert.DoesNotContain(
            f.ScrollerHandler.PropertyUpdates,
            nameof(IScrollViewer.HorizontalOffset),
            "平台回灌若再下发一次就形成 Core → 平台 → Core 死循环");
        CollectionAssert.DoesNotContain(
            f.ScrollerHandler.PropertyUpdates,
            nameof(IScrollViewer.VerticalOffset));
    }

    /// <summary>
    /// 锁：<b>程序化滚动确实下发到平台</b>（与上面那条成对，防止闸门关过头）。
    /// 破坏症状：<c>ScrollTo</c> 静默无效 —— 值在 Core 里变了，屏幕上不动。
    /// </summary>
    [TestMethod]
    public void 程序化滚动会下发到平台()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        f.ScrollerHandler.PropertyUpdates.Clear();
        f.Scroller.ScrollTo(0d, 100d);

        CollectionAssert.Contains(
            f.ScrollerHandler.PropertyUpdates,
            nameof(IScrollViewer.VerticalOffset),
            "程序化滚动必须通知平台，否则值只在 Core 里变了");
    }

    [TestMethod]
    public void 程序化滚动和直接赋值都通知偏移变化()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);
        var notifications = new List<(double H, double V)>();
        f.Scroller.ScrollOffsetChanged += (_, _) =>
            notifications.Add((f.Scroller.HorizontalOffset, f.Scroller.VerticalOffset));

        f.Scroller.ScrollTo(50d, 60d);
        CollectionAssert.AreEqual(new[] { (50d, 60d) }, notifications,
            "两个方向同时变更时应只通知一次，且订阅方看到最终状态");

        f.Scroller.VerticalOffset = 70d;
        CollectionAssert.AreEqual(new[] { (50d, 60d), (50d, 70d) }, notifications);

        f.Scroller.ScrollTo(50d, 70d);
        Assert.HasCount(2, notifications, "偏移没有变化时不重复通知");
    }

    [TestMethod]
    public void 内容缩小或视口扩大时校正旧偏移_即使滚动被禁用()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);
        f.Scroller.ScrollTo(300d, 700d);
        f.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        f.ScrollerHandler.PropertyUpdates.Clear();

        f.Content.Width = 600d;
        f.Content.Height = 400d;
        f.Scroller.InvalidateMeasure();
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        Assert.AreEqual(100d, f.Scroller.HorizontalOffset, 1e-9);
        Assert.AreEqual(100d, f.Scroller.VerticalOffset, 1e-9);
        CollectionAssert.Contains(f.ScrollerHandler.PropertyUpdates, nameof(IScrollViewer.HorizontalOffset));
        CollectionAssert.Contains(f.ScrollerHandler.PropertyUpdates, nameof(IScrollViewer.VerticalOffset));

        f.Layout(viewportWidth: 600d, viewportHeight: 400d);
        Assert.AreEqual(0d, f.Scroller.HorizontalOffset, 1e-9);
        Assert.AreEqual(0d, f.Scroller.VerticalOffset, 1e-9);
    }

    /// <summary>
    /// 锁：<b><see cref="ScrollBarVisibility.Disabled"/> 时程序化滚动也不生效</b>。
    ///
    /// <para>
    /// 这一半语义在 Wasm 上<b>平台做不到</b>（<c>overflow:hidden</c> 仍可被脚本滚动，
    /// 2026-09-16 实测），所以必须由 Core 拦住。放在 Core 测试里，
    /// 将来任何平台补上了原生能力也不会与本契约冲突。
    /// </para>
    /// </summary>
    [TestMethod]
    public void Disabled时程序化滚动不生效()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        f.Scroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        f.Scroller.ScrollTo(0d, 500d);

        Assert.AreEqual(0d, f.Scroller.VerticalOffset, 1e-9, "Disabled 的语义是连程序化滚动也不行");
    }

    /// <summary>
    /// 锁：<b>内容尺寸变化会通知平台</b>（"内容尺寸"是本控件新增的通道，普通容器没有）。
    /// 破坏症状：内容变大了但平台的滚动范围没变，于是后半截永远滚不到。
    /// </summary>
    [TestMethod]
    public void 内容尺寸变化会通知平台()
    {
        var f = new ScrollViewerFixture(contentWidth: 800d, contentHeight: 1000d);
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        f.ScrollerHandler.PropertyUpdates.Clear();
        f.Content.Height = 2400d;
        f.Scroller.InvalidateMeasure();
        f.Layout(viewportWidth: 500d, viewportHeight: 300d);

        Assert.AreEqual(2400d, f.Scroller.ExtentHeight, 1e-9);
        CollectionAssert.Contains(
            f.ScrollerHandler.PropertyUpdates,
            nameof(IScrollViewer.ExtentHeight),
            "内容尺寸变了必须通知平台，否则原生滚动范围停留在旧值");
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void UnconstrainedPremeasureDoesNotResetAcceptedScrollPosition(bool horizontal, bool vertical)
    {
        var f = new ScrollViewerFixture(800, 1600);
        f.Layout(500, 300);
        f.Scroller.ScrollTo(200, 900);
        f.ScrollerHandler.PropertyUpdates.Clear();

        // Grid measures children without constraints before resolving its star-sized slots.
        f.Scroller.Measure(horizontal ? double.PositiveInfinity : 500,
            vertical ? double.PositiveInfinity : 300);

        Assert.AreEqual(200d, f.Scroller.HorizontalOffset);
        Assert.AreEqual(900d, f.Scroller.VerticalOffset);
        Assert.IsFalse(f.ScrollerHandler.PropertyUpdates.Contains(nameof(IScrollViewer.HorizontalOffset)));
        Assert.IsFalse(f.ScrollerHandler.PropertyUpdates.Contains(nameof(IScrollViewer.VerticalOffset)));
        Assert.IsFalse(double.IsInfinity(f.Scroller.ViewportWidth));
        Assert.IsFalse(double.IsInfinity(f.Scroller.ViewportHeight));
        Assert.IsFalse(double.IsInfinity(f.Scroller.DesiredSize.Width));
        Assert.IsFalse(double.IsInfinity(f.Scroller.DesiredSize.Height));

        f.Layout(500, 300);
        Assert.AreEqual(200d, f.Scroller.HorizontalOffset);
        Assert.AreEqual(900d, f.Scroller.VerticalOffset);
        f.Layout(700, 1000);
        Assert.AreEqual(100d, f.Scroller.HorizontalOffset);
        Assert.AreEqual(600d, f.Scroller.VerticalOffset);
    }

    [TestMethod]
    public void UnconstrainedMeasureThenFiniteArrangeEstablishesARealViewport()
    {
        var f = new ScrollViewerFixture(800, 1600);
        f.Scroller.Measure(double.PositiveInfinity, double.PositiveInfinity);
        Assert.AreEqual(new Size(800, 1600), f.Scroller.DesiredSize);
        Assert.AreEqual(0d, f.Scroller.ViewportHeight);
        f.Scroller.Arrange(new Rect(0, 0, 500, 300));
        Assert.AreEqual(500d, f.Scroller.ViewportWidth);
        Assert.AreEqual(300d, f.Scroller.ViewportHeight);
        f.Scroller.ScrollTo(double.MaxValue, double.MaxValue);
        Assert.AreEqual(300d, f.Scroller.HorizontalOffset);
        Assert.AreEqual(1300d, f.Scroller.VerticalOffset);
    }

    [TestMethod]
    public void BringIntoViewUsesMinimalOffsetsAndTheEffectiveNativeViewport()
    {
        var f = new ScrollViewerFixture(800, 1600);
        f.Layout(500, 300); f.Scroller.ScrollTo(100, 600);
        f.Scroller.BringIntoView(new Rect(150, 650, 50, 100));
        Assert.AreEqual(100d, f.Scroller.HorizontalOffset); Assert.AreEqual(600d, f.Scroller.VerticalOffset);
        f.Scroller.BringIntoView(new Rect(80, 580, 50, 40));
        Assert.AreEqual(80d, f.Scroller.HorizontalOffset); Assert.AreEqual(580d, f.Scroller.VerticalOffset);
        f.Scroller.BringIntoView(new Rect(600, 900, 50, 40));
        Assert.AreEqual(150d, f.Scroller.HorizontalOffset); Assert.AreEqual(640d, f.Scroller.VerticalOffset);
        f.Scroller.OnViewportChanged(480, 280);
        f.Scroller.BringIntoView(new Rect(600, 900, 50, 40));
        Assert.AreEqual(170d, f.Scroller.HorizontalOffset); Assert.AreEqual(660d, f.Scroller.VerticalOffset);
        f.Scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        f.Scroller.BringIntoView(new Rect(0, 0, 40, 40));
        Assert.AreEqual(170d, f.Scroller.HorizontalOffset); Assert.AreEqual(0d, f.Scroller.VerticalOffset);
    }

    [TestMethod]
    public void BringIntoViewHandlesOversizedTargetsUnmeasuredViewportAndInvalidBounds()
    {
        var f = new ScrollViewerFixture(800, 1600);
        f.Scroller.BringIntoView(new Rect(0, 1000, 30, 40));
        Assert.AreEqual(0d, f.Scroller.VerticalOffset);
        f.Layout(500, 300); f.Scroller.ScrollTo(100, 600);
        f.Scroller.BringIntoView(new Rect(0, 500, 800, 1000));
        Assert.AreEqual(100d, f.Scroller.HorizontalOffset); Assert.AreEqual(600d, f.Scroller.VerticalOffset);
        f.Scroller.BringIntoView(new Rect(0, 700, 800, 600));
        Assert.AreEqual(700d, f.Scroller.VerticalOffset);
        f.Scroller.BringIntoView(new Rect(0, 0, 800, 600));
        Assert.AreEqual(300d, f.Scroller.VerticalOffset);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => f.Scroller.BringIntoView(new Rect(0, double.NaN, 1, 1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => f.Scroller.BringIntoView(new Rect(0, 0, -1, 1)));
    }
}
