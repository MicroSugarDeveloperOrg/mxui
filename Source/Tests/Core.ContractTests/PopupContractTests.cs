namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="Popup"/> 开关状态与事件的契约护栏。
///
/// <para>
/// 锁的是 <see cref="IPopup"/> 承诺过的那条语义：<b>无论是用户轻量关闭、Esc、
/// 还是代码调用 <c>Close</c>，<c>Closed</c> 都会触发</b>；以及它的对偶 ——
/// <c>IsOpen</c> 只在平台<b>确实</b>回报之后才改。
/// </para>
///
/// <para>
/// <b>★ 本文件的时序为什么必须是"异步回执"</b>：这里几乎所有断言都建立在
/// "平台回报晚于 <c>Close()</c> 返回"这一点上。这不是为了刁难实现，而是<b>真实平台的形状</b> ——
/// WinForms 的 <c>Form.Closed</c>、WinUI 的 <c>Popup.Closed</c>、macOS 的
/// <c>DidClose</c>、iOS 的 <c>DidDismissPopover</c>、Android 的 <c>DismissEvent</c>
/// 全部在命令返回<b>之后</b>才到达。
/// 曾经 <c>Popup.Close()</c> 在命令之后立刻把 <c>_isOpen</c> 清成 <c>false</c>，
/// 于是那条迟到的回执被 <c>OnClosed</c> 开头的幂等守卫（<c>if (!_isOpen) return;</c>）整个吞掉 ——
/// <c>Closed</c> 永不触发，而"代码调用 Close 也会触发"正是契约白纸黑字写过的话。
/// </para>
///
/// <para>
/// <b>为什么不能用同步回执的假 Handler 去测</b>：同步回执会让 <c>OnClosed</c> 在
/// <c>_isOpen = false</c> <b>之前</b>执行，于是上面那个 bug 被时序掩盖、测试照样绿 ——
/// 一个"能通过"的测试比没有测试更危险。假 Handler 只记命令、不回报，回执由测试显式触发。
/// </para>
///
/// <para>
/// <b>为什么要 <see cref="DoNotParallelizeAttribute"/></b>：夹具依赖进程级单例
/// <see cref="MxuiApplication.SharedApplication"/>，而 <c>WindowRegistryContractTests</c>
/// 会为每个测试换上一个<b>没有 HandlerProvider</b> 的应用实例。并行跑会让
/// <c>new Popup()</c> 拿到那个实例并当场抛"解析不到 Handler"。
/// </para>
/// </summary>
[TestClass]
[DoNotParallelize]
public class PopupContractTests
{
    // ========================================================================
    //  夹具
    // ========================================================================

    /// <summary>
    /// 假 Handler：只记录收到的命令，<b>绝不</b>自己回报 <c>OnOpened</c> / <c>OnClosed</c>。
    ///
    /// <para>
    /// 回执由测试用 <see cref="Harness.ReportPlatformClosed"/> /
    /// <see cref="Harness.ReportPlatformOpened"/> 显式触发，这样"回执迟到"这个
    /// 真实时序才能被摆到台面上 —— 见类注释。
    /// </para>
    /// </summary>
    sealed class FakePopupHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        /// <summary>收到的命令流水，用来断言"该发的发了、不该发的没发"。</summary>
        public List<string> Commands { get; } = new();

        /// <summary>
        /// <c>false</c> 时 <c>Invoke</c> 一律返回 <c>false</c> —— 模拟
        /// "本平台压根没注册这条命令"（缺键不映射，见 <see cref="IPopup"/> 的类型注释）。
        /// </summary>
        public bool CommandsRegistered { get; set; } = true;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            if (!CommandsRegistered) return false;
            Commands.Add(command);
            return true;
        }

        public int CountOf(string command) => Commands.Count(c => c == command);
    }

    /// <summary>一个浮层 + 它的假 Handler + 事件计数。</summary>
    sealed class Harness
    {
        public Popup Popup { get; }
        public FakePopupHandler Handler { get; }

        public int Opened;
        public int Closed;

        public Harness()
        {
            TestAppContext.EnsureInitialized();

            Popup = new Popup();
            Handler = new FakePopupHandler();
            Handler.SetVirtualView(Popup);
            Popup.Handler = Handler;

            Popup.Opened += (_, _) => Opened++;
            Popup.Closed += (_, _) => Closed++;
        }

        /// <summary>模拟平台异步回报"浮层真的显示出来了"（原生 opened 事件）。</summary>
        public void ReportPlatformOpened() => Popup.OnOpened(EventArgs.Empty);

        /// <summary>
        /// 模拟平台异步回报"浮层真的关掉了"（原生 closed 事件 / DidClose / DismissEvent）。
        /// 桌面七桥与 Wasm 桥的关闭路径最终都会走到这一句。
        /// </summary>
        public void ReportPlatformClosed() => Popup.OnClosed(EventArgs.Empty);
    }

    // ========================================================================
    //  代码调用 Close：Closed 必须触发
    // ========================================================================

    [TestMethod]
    public void 代码调用Close后平台异步回执必须触发Closed事件()
    {
        var h = new Harness();
        h.Popup.Open();
        h.ReportPlatformOpened();
        Assert.IsTrue(h.Popup.IsOpen, "前置：平台回报已打开后 IsOpen 应为 true。");

        h.Popup.Close();
        Assert.AreEqual(1, h.Handler.CountOf(PopupCommands.Close), "Close 必须把关闭命令下给平台。");

        // ★ 关键一步：真实平台的关闭回执在 Close() 返回之后才到。
        h.ReportPlatformClosed();

        Assert.AreEqual(1, h.Closed,
            "IPopup.Closed 明确承诺过'代码调用 Close 也会触发' —— 回执迟到不等于事件可以不发。" +
            "若这里为 0，说明 Close() 抢先把状态清了，把回执路径的幂等守卫变成了事件黑洞。");
        Assert.IsFalse(h.Popup.IsOpen, "回执到达后状态必须同步回 false。");
        Assert.AreEqual(1, h.Opened, "Opened 事件不该被关闭路径重复触发。");
    }

    [TestMethod]
    public void 平台主动关闭必须触发Closed并同步状态()
    {
        var h = new Harness();
        h.Popup.Open();
        h.ReportPlatformOpened();

        // 轻量关闭 / Esc：平台不等 Close 命令，直接回报。
        h.ReportPlatformClosed();

        Assert.AreEqual(1, h.Closed);
        Assert.IsFalse(h.Popup.IsOpen);
        Assert.AreEqual(0, h.Handler.CountOf(PopupCommands.Close),
            "平台自己关的，Core 不该再补一条关闭命令下去。");
    }

    [TestMethod]
    public void 重复回执只触发一次Closed()
    {
        var h = new Harness();
        h.Popup.Open();
        h.ReportPlatformOpened();

        h.ReportPlatformClosed();
        h.ReportPlatformClosed();   // 平台重复上报 / 迟到回执

        Assert.AreEqual(1, h.Closed, "OnClosed 自带幂等守卫，重复回执不得重复发事件。");
    }

    // ========================================================================
    //  平台取消关闭：状态必须诚实地留在"已打开"
    // ========================================================================

    [TestMethod]
    public void 平台取消关闭时状态必须留在已打开()
    {
        var h = new Harness();
        h.Popup.Open();
        h.ReportPlatformOpened();

        h.Popup.Close();
        // 平台把关闭取消了（如 WinForms 的 FormClosing 里 e.Cancel = true）：不回报 OnClosed。

        Assert.IsTrue(h.Popup.IsOpen,
            "没有回执就不能把 IsOpen 说成 false —— 那会让状态说谎：屏幕上一个浮层还在，Core 却认为它关了。");
        Assert.AreEqual(0, h.Closed, "没有回执就不该有 Closed 事件。");

        // 状态还是"开着"，所以再 Close 一次仍应把命令发出去（否则浮层再也关不掉）。
        h.Popup.Close();
        Assert.AreEqual(2, h.Handler.CountOf(PopupCommands.Close));
    }

    // ========================================================================
    //  Open / Close 的边界
    // ========================================================================

    [TestMethod]
    public void 未打开时Close不发命令()
    {
        var h = new Harness();

        h.Popup.Close();

        Assert.AreEqual(0, h.Handler.Commands.Count, "没开过的浮层不该收到关闭命令。");
        Assert.AreEqual(0, h.Closed);
    }

    [TestMethod]
    public void AnUnanchoredOpenCanBeRetriedAfterSettingTheTarget()
    {
        var h = new Harness();
        h.Popup.Open(); // Mapped, but no native popup and no acknowledgement.
        Assert.IsFalse(h.Popup.IsOpen);
        Assert.AreEqual(0, h.Opened);
        h.Popup.Close();
        Assert.AreEqual(0, h.Handler.CountOf(PopupCommands.Close));

        using var anchor = new Button();
        h.Popup.PlacementTarget = anchor;
        h.Popup.Open();
        Assert.AreEqual(2, h.Handler.CountOf(PopupCommands.Open));
        Assert.IsFalse(h.Popup.IsOpen);
        h.ReportPlatformOpened();
        Assert.IsTrue(h.Popup.IsOpen);
        Assert.AreEqual(1, h.Opened);
    }

    [TestMethod]
    public void 重复Open只下一条命令()
    {
        var h = new Harness();

        h.Popup.Open();
        h.ReportPlatformOpened();
        h.Popup.Open();

        Assert.AreEqual(1, h.Handler.CountOf(PopupCommands.Open),
            "重复 Open 不该开两次 —— 那会开出两个原生浮层。");
    }

    [TestMethod]
    public void 平台没注册Open命令时状态必须留在false()
    {
        var h = new Harness();
        h.Handler.CommandsRegistered = false;

        h.Popup.Open();

        Assert.IsFalse(h.Popup.IsOpen,
            "命令都没下出去，状态就不能说'已打开' —— 否则 IsOpen 会说谎：" +
            "Close() 会去关一个不存在的东西，而 Open() 又被幂等挡住，浮层从此再也打不开。");
    }
}
