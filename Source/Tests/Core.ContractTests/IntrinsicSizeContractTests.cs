using MicroSugar.Mxui.Contexts;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「原生控件固有尺寸」通道（<see cref="IIntrinsicSizeReporter"/>）的契约回归护栏。
///
/// <para>
/// <b>测什么</b>：<c>Button.GetNaturalSize</c> 与平台上报值之间的<b>取舍规则</b> ——
/// 显式尺寸是否优先、平台答不出是否退回缺省 0、约束是否仍然夹得住、
/// 以及"两维都显式时是否一次都不打扰平台"。
/// </para>
///
/// <para>
/// <b>不测什么</b>：平台侧量得准不准（GDI 的 <c>PreferredSize</c>、Pango 的
/// <c>get_preferred_size</c>）不在本文件射程内 —— 那是各桥自己的事，
/// 且需要真机。这里用<b>假 reporter</b>把 Core 这一侧的规则钉死。
/// </para>
///
/// <para>
/// <b>为什么兜底必须是 0</b>：没实现 <see cref="IIntrinsicSizeReporter"/> 的 handler
/// 必须<b>逐位保持</b>"缺省尺寸按 0"的旧行为 —— 那是八桥可以逐个接入的前提，
/// 也是文本阶段"零破坏"契约的一部分（见 <c>NaturalSizeContractTests</c>）。
/// 本文件第 2、3 条就是这个前提的护栏。
/// </para>
/// </summary>
[TestClass]
public class IntrinsicSizeContractTests
{
    /// <summary>平台上报的固有尺寸，用来与断言里的期望值对照。</summary>
    static readonly Size PlatformSize = new(88d, 33d);

    /// <summary>
    /// 把按钮的 handler 换成"会自报尺寸"的那个。<c>Dispose</c> 时换回原容器
    /// （<see cref="TestAppContext.OverrideProvider"/> 保证失败路径也还原）。
    /// </summary>
    static (IDisposable Scope, ReportingProvider Provider) UseReporter(bool answer = true)
    {
        var provider = new ReportingProvider(answer);
        var scope = TestAppContext.OverrideProvider(previous =>
        {
            provider.Fallback = previous;
            return provider;
        });
        return (scope, provider);
    }

    [TestMethod]
    public void 平台报得出时按钮采用平台固有尺寸()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter();
        using var _ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);

        Assert.AreEqual(PlatformSize.Width, b.DesiredSize.Width, 1e-9,
            "没设尺寸 ⇒ 宽取平台报的固有尺寸。");
        Assert.AreEqual(PlatformSize.Height, b.DesiredSize.Height, 1e-9,
            "没设尺寸 ⇒ 高取平台报的固有尺寸。");

        // 计数从"已经测过一趟"之后开始：构造期设 Content 会触发一趟"失效即算"的布局
        // （与设 Width / Height / Margin 同理，见下面 显式尺寸优先 那条的说明）——
        // 那是既有布局行为，不是本能力的缺陷。本条要锁的是"一次显式 Measure 只问平台一次"。
        provider.ResetCalls();
        b.Measure(600d, 400d);

        Assert.AreEqual(0, provider.Calls, "相同约束的有效测量应命中缓存，不重复询问平台。");
        b.Measure(601d, 400d);
        Assert.AreEqual(1, provider.Calls, "约束改变时只询问平台一次。");
    }

    [TestMethod]
    public void 平台答不出时退回缺省_0()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter(answer: false);
        using var _ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);

        Assert.AreEqual(0d, b.DesiredSize.Width, 1e-9,
            "平台答不出（TryGetIntrinsicSize 返回 false）⇒ 退回缺省 0，不抛。");
        Assert.AreEqual(0d, b.DesiredSize.Height, 1e-9);
        Assert.IsTrue(provider.Calls > 0, "确实问过平台，只是它答不出 —— 而不是压根没问。");
    }

    [TestMethod]
    public void handler_没实现该接口时退回缺省_0()
    {
        // 不换 provider：默认容器给的是 NoopHandler，它没有声明 IIntrinsicSizeReporter。
        TestAppContext.EnsureInitialized();
        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);

        Assert.AreEqual(0d, b.DesiredSize.Width, 1e-9,
            "未接入该能力的桥行为必须逐位不变 —— 这是各桥能逐个接入的前提。");
        Assert.AreEqual(0d, b.DesiredSize.Height, 1e-9);
    }

    [TestMethod]
    public void 显式尺寸优先且两维就位后不再打扰平台()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter();
        using var _ = scope;

        // 注意：构造期设属性会触发 InvalidateMeasure（"失效即算"），
        // 于是"宽已设、高还没设"那一瞬间会被测一次 —— 那是既有布局行为，
        // 不是本能力的缺陷。所以计数从"两维都已就位"之后开始。
        var b = new Button { Content = "确定", Width = 180d, Height = 38d };
        b.Measure(600d, 400d);
        provider.ResetCalls();

        b.Measure(600d, 400d);

        Assert.AreEqual(180d, b.DesiredSize.Width, 1e-9, "显式宽优先于平台固有尺寸。");
        Assert.AreEqual(38d, b.DesiredSize.Height, 1e-9, "显式高优先于平台固有尺寸。");
        Assert.AreEqual(0, provider.Calls,
            "两维都显式 ⇒ 不该再问平台（平台测量不是免费的同义词，同 TextBlock 的立场）。");
    }

    [TestMethod]
    public void 只设一维时另一维取平台值()
    {
        TestAppContext.EnsureInitialized();
        var (scope, _) = UseReporter();
        using var __ = scope;

        var b = new Button { Content = "确定", Height = 40d };
        b.Measure(600d, 400d);

        Assert.AreEqual(PlatformSize.Width, b.DesiredSize.Width, 1e-9, "宽没设 ⇒ 取平台值。");
        Assert.AreEqual(40d, b.DesiredSize.Height, 1e-9, "高显式 ⇒ 压过平台值。");
    }

    [TestMethod]
    public void 平台值仍受约束裁剪()
    {
        TestAppContext.EnsureInitialized();
        var (scope, _) = UseReporter();
        using var __ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(50d, 400d);      // 约束宽 50 < 平台报的 88

        Assert.AreEqual(50d, b.DesiredSize.Width, 1e-9,
            "固有尺寸不能突破父容器给的约束（与叶子默认实现同一语义）。");
    }

    [TestMethod]
    public void 固有尺寸不会让_Stretch_失效()
    {
        // 已记录的结论：对齐是"布置"，Stretch 填满槽位、与期望值无关。
        // 这条锁住它 —— 免得将来有人"顺手"把 GetNaturalSize 的结果也塞进 Arrange。
        TestAppContext.EnsureInitialized();
        var (scope, _) = UseReporter();
        using var __ = scope;

        var b = new Button { Content = "确定" };
        var panel = new Panel();
        panel.Children.Add(b);
        panel.Measure(600d, 400d);
        panel.Arrange(new Rect(0d, 0d, 600d, 400d));

        Assert.AreEqual(PlatformSize.Width, b.DesiredSize.Width, 1e-9, "期望尺寸来自平台。");
        Assert.AreEqual(600d, b.LayoutRect.Width, 1e-9,
            "但默认 Stretch 仍然填满 Panel 的槽位 —— 固有尺寸不参与 Arrange 的取值规则。");
    }

    /// <summary>
    /// ★ <b>内容变化必须"先下发给平台、再重新测量"</b> ——
    /// 本能力里唯一一处"顺序有讲究"的地方（2026-09-30 实测）。
    ///
    /// <para>
    /// <see cref="Button"/> 的尺寸是<b>问原生控件要</b>的（<c>Button.GetNaturalSize</c> →
    /// <see cref="IIntrinsicSizeReporter"/>），而把新文字写进原生控件的正是 Handler 下发。
    /// 因此失效一旦发生在下发<b>之前</b>（= 写成 <c>ContentProperty</c> 的
    /// <c>propertyChanged</c>，也就是 <see cref="TextBlock"/> / <see cref="Image"/>
    /// 那种"看起来更一致"的写法 —— <c>BindableObject.SetValue</c> 里
    /// metadata 的 <c>PropertyChanged</c> 先于 Handler 下发），这趟测量量到的就是<b>旧文字</b>，
    /// 症状是"框不跟着变大、长文字溢出框外"。
    /// </para>
    ///
    /// <para>
    /// <b>判据取调用顺序、不取尺寸值</b>：下面这个假 handler 没有"文字落地"这一环，
    /// 只看尺寸值的话，改成 <c>propertyChanged</c> 也照样通过 —— 那护栏就白设了。
    /// 顺序是这条契约里唯一有分辨力的观测量。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 内容变化先下发给平台再重新测量()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter();
        using var _ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);
        provider.ResetLog();

        b.Content = "一段明显更长的按钮文字";

        // 一条断言锁两件事：① 内容变化确实触发了一趟测量（否则这里只有 UpdateValue）；
        // ② 那趟测量发生在下发之后。写成 propertyChanged 的话顺序会反过来，这条必红。
        //
        // 不断言 DesiredSize：按钮此时游离于任何容器之外，"失效即算"那趟用的是
        // 它自己的 (0,0) 可用尺寸，平台答什么都会被约束夹成 0 —— 那是既有布局行为，
        // 与"顺序对不对"无关，写进来只会让断言显得在验别的命题。
        CollectionAssert.AreEqual(
            new[] { "UpdateValue:Content", "Measure" },
            provider.Log.ToArray(),
            "必须先让平台收到新内容（UpdateValue），再重新问尺寸；顺序反了就会量到旧文字。");
    }

    /// <summary>
    /// ★ <b>宽/高变化必须"先下发给平台、再重新测量"</b> —— 与
    /// <see cref="内容变化先下发给平台再重新测量"/> <b>同一个顺序陷阱的镜像</b>
    /// （2026-09-30 取证并修复）。
    ///
    /// <para>
    /// 两个通道写的是<b>同一个原生属性</b>：属性通道（桥的 <c>MapWidth</c>）写用户期望值，
    /// 布局通道（<c>LayoutCommands.SetFrame</c>，由 <c>Arrange</c> 发出）写布局结果值 ——
    /// 而 <c>View.Arrange</c> 的注释写明"<b>平台只认 <c>LayoutRect</c></b>"。
    /// 失效若发生在下发<b>之前</b>（= 写成 <c>WidthProperty</c> 的 <c>propertyChanged</c>），
    /// 那趟布局先把结果值写进平台、紧接着下发又用期望值把它覆盖 ⇒
    /// 平台尺寸与 <c>LayoutRect</c> <b>长期不一致</b>。
    /// 实测症状：<c>Width = 0</c>（未设置）让按钮塌成 0 宽消失；<c>Width = 40</c> 而
    /// <c>MinWidth = 120</c> 时平台停在 40，把 <c>Min*</c> 兜底绕过。
    /// </para>
    ///
    /// <para>
    /// <b>判据仍取调用顺序、不取尺寸值</b>：下面这个假 handler 既不落帧也不产生原生尺寸，
    /// 只比尺寸值的话改成 <c>propertyChanged</c> 也照样通过 —— 那护栏就白设了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 宽度变化先下发给平台再重新测量()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter();
        using var _ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);
        provider.ResetLog();

        b.Width = 120d;

        // 顺序反了会变成 ["Measure", "UpdateValue:Width"]：布局先把结果值写进平台，
        // 下发再把它覆盖掉 —— 平台尺寸与 LayoutRect 就此长期不一致。
        CollectionAssert.AreEqual(
            new[] { "UpdateValue:Width", "Measure" },
            provider.Log.ToArray(),
            "必须先让平台收到新的期望宽度（UpdateValue:Width），再重新测量；"
            + "顺序反了，那趟布局写下的结果值会被期望值覆盖。");
    }

    /// <summary>
    /// ★ <b>字体变化必须"先下发给平台、再重新测量"</b> —— 与
    /// <see cref="内容变化先下发给平台再重新测量"/> / <see cref="宽度变化先下发给平台再重新测量"/>
    /// <b>同一个顺序陷阱的第三个成员</b>（<c>Button.TextStyle</c>，2026-09-30 随该属性一起落地）。
    ///
    /// <para>
    /// 理由同 <c>Content</c>：按钮的尺寸是<b>问原生按钮要</b>的，而"把字体写进原生控件"正是
    /// Handler 下发那一句（各桥的 <c>MapTextStyle</c>）。字号 / 字重都会改变内容尺寸，
    /// 所以失效一旦发生在下发<b>之前</b>，这趟测量量到的就是<b>旧字号</b>的尺寸 ——
    /// 症状是"字号变大、框没跟着变大"。
    /// </para>
    ///
    /// <para>
    /// <b>判据仍取调用顺序、不取尺寸值</b>：下面这个假 handler 既不落字体也不量真实文本，
    /// 只比尺寸值的话改成 <c>propertyChanged</c> 也照样通过 —— 那护栏就白设了。
    /// </para>
    /// </summary>
    [TestMethod]
    public void 字体变化先下发给平台再重新测量()
    {
        TestAppContext.EnsureInitialized();
        var (scope, provider) = UseReporter();
        using var _ = scope;

        var b = new Button { Content = "确定" };
        b.Measure(600d, 400d);
        provider.ResetLog();

        b.TextStyle = new FontDescriptor("Arial", 24d, FontWeight.Bold, FontStyle.Normal);

        CollectionAssert.AreEqual(
            new[] { "UpdateValue:TextStyle", "Measure" },
            provider.Log.ToArray(),
            "必须先让平台收到新字体（UpdateValue:TextStyle），再重新测量；"
            + "顺序反了，那趟测量量到的是旧字体的尺寸。");
    }

    // ======================================================================
    //  桩
    // ======================================================================
    /// <summary>
    /// 只认 <see cref="IButton"/> 的 provider：按钮给自报尺寸的 handler，
    /// 其余类型交回原容器（<see cref="TestAppContext.OverrideProvider"/> 的约定：
    /// 替身在前、旧容器兜底在后）。
    /// </summary>
    sealed class ReportingProvider : ViewHandlerProviderBase
    {
        readonly bool _answer;

        public ReportingProvider(bool answer) => _answer = answer;

        /// <summary>旧容器，由 <c>OverrideProvider</c> 的回调装上。</summary>
        public IViewHandlerProvider? Fallback { get; set; }

        /// <summary>平台被告知被问了几次 —— 用来验"显式尺寸时一次都不问"。</summary>
        public int Calls { get; private set; }

        internal void CountCall() => Calls++;

        internal void ResetCalls() => Calls = 0;

        /// <summary>
        /// 平台侧收到的调用<b>顺序</b>（<c>UpdateValue:属性名</c> / <c>Measure</c>）。
        /// 「先下发、再重测」这条契约只能靠顺序观察 —— 尺寸值看不出先后。
        /// </summary>
        readonly List<string> _log = new();

        public IReadOnlyList<string> Log => _log;

        internal void LogCall(string entry) => _log.Add(entry);

        internal void ResetLog() => _log.Clear();

        internal bool Answer => _answer;

        protected override IViewHandler? OnCreateViewHandler(Type type)
        {
            if (typeof(IButton).IsAssignableFrom(type)) return new ReportingHandler(this);
            return Fallback?.CreateViewHandler(type);
        }
    }

    /// <summary>会自报固有尺寸的 handler；其余成员与测试夹具里的 NoopHandler 同义。</summary>
    sealed class ReportingHandler : IViewHandler, IIntrinsicSizeReporter
    {
        readonly ReportingProvider _owner;

        public ReportingHandler(ReportingProvider owner) => _owner = owner;

        public IVirtualView? VirtualView { get; private set; }

        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;

        public void UpdateValue(string property) => _owner.LogCall($"UpdateValue:{property}");

        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null) => true;

        public bool TryGetIntrinsicSize(out Size size)
        {
            _owner.LogCall("Measure");
            _owner.CountCall();
            size = PlatformSize;
            return _owner.Answer;
        }
    }
}
