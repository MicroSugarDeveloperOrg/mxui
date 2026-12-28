using System.Collections.Generic;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 窗口登记册（<see cref="IWindowManager"/> / <see cref="WindowManager"/>）的契约护栏。
///
/// <para>
/// 锁的是<b>消灭孤儿窗口</b>与<b>退出判定</b>这两条策略的语义，不锁平台表现 ——
/// "窗口在屏幕上长什么样"归各 Bridge 的注释与实机验证，本文件只保证 Core 层的判断正确。
/// </para>
///
/// <para>
/// <b>为什么每条断言都要写理由</b>：本文件里几乎每一条都是"看起来显然、但改一行就会破"
/// 的不变量（出册时机、级联顺序、退出只请求一次、主窗口未露面时不能提前退出）。
/// 理由写在断言里，是为了让日后改坏它的人当场看见自己踩了什么。
/// </para>
///
/// <para>
/// <b>夹具为什么每测一个新应用</b>：登记册挂在应用实例上，而
/// <see cref="MxuiApplication.SharedApplication"/> 是进程级单例。共享同一个应用会让
/// <c>_shutdownRequested</c>（退出只请求一次）、主窗口身份、"露过面"标记这些
/// <b>一次性状态</b>在测试之间互相污染 —— 那会让"第二次调用不该再请求"这类断言
/// 变成假绿。所以每个测试装配一个全新应用。
/// </para>
/// </summary>
[TestClass]
[DoNotParallelize]
public class WindowRegistryContractTests
{
    // ========================================================================
    //  夹具
    // ========================================================================

    /// <summary>
    /// 假 Handler：让 <see cref="Window"/> 脱离平台跑起来，并且能按测试的意愿
    /// 触发（或故意不触发）"窗口真的关掉了"这个回执。
    /// </summary>
    sealed class FakeWindowHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        /// <summary>本条窗口的名字，用于把"谁被关了"记进 <see cref="CloseLog"/>。</summary>
        public string? Name { get; set; }

        /// <summary>共享的关闭流水，用来验证级联顺序。</summary>
        public List<string>? CloseLog { get; set; }

        /// <summary>
        /// <c>true</c> 时 Close 命令<b>不</b>回执 <c>OnClosed</c> —— 模拟"平台把关闭取消了"
        /// （WinForms 的 <c>FormClosing</c> 里 <c>e.Cancel = true</c>）。
        /// </summary>
        public bool SuppressCloseCallback { get; set; }

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }

        public bool Invoke(string command, object? args = null)
        {
            if (command != nameof(IWindow.Close)) return true;

            if (CloseLog is not null && Name is not null) CloseLog.Add(Name);

            // 真实平台在 Close 之后会同步回调"窗口已关闭"。夹具照做，
            // 好让 Window.OnClosed → 出册 → 级联 → 退出判定 这条链完整跑一遍。
            if (!SuppressCloseCallback && VirtualView is IWindow window)
                window.OnClosed(EventArgs.Empty);

            return true;
        }
    }

    /// <summary>一个窗口 + 它的假 Handler。</summary>
    sealed class Harness
    {
        public Window Window { get; }
        public FakeWindowHandler Handler { get; }

        public Harness(string name, List<string>? closeLog = null)
        {
            Window = new Window();
            Handler = new FakeWindowHandler { Name = name, CloseLog = closeLog };
            Handler.SetVirtualView(Window);
            Window.Handler = Handler;
        }

        /// <summary>模拟平台回报"这个窗口真的关掉了"。</summary>
        public void SimulatePlatformClose() => Window.OnClosed(EventArgs.Empty);
    }

    /// <summary>每个测试一个全新应用 —— 见类注释里"夹具为什么每测一个新应用"。</summary>
    sealed class RegistryTestApplication : MxuiApplication
    {
        /// <summary>给 RunAsync 集成测试用：让 OnCreating 返回一个真实窗口。</summary>
        public IVirtualView? MainViewToCreate { get; set; }

        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult(MainViewToCreate);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    /// <summary>记录 RequestShutdown 被请求了几次。</summary>
    sealed class CountingLifeCycle : IBlockingLifeCycle
    {
        public int ShutdownRequests { get; private set; }

        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public Task<bool> RunMessageLoop(IVirtualView mainView, Action? onRunning = null) => Task.FromResult(true);

        public void RequestShutdown() => ShutdownRequests++;
    }

    MxuiApplication _app = default!;
    WindowManager _registry = default!;
    int _shutdownCount;

    [TestInitialize]
    public void Setup()
    {
        // 借用已装配好的 Handler Provider（MxObject 的构造函数强制要求能解析出 Handler），
        // 但换一个全新的应用实例 —— 理由见类注释。
        var provider = TestAppContext.EnsureInitialized().ViewHandlerProvider;

        _app = new RegistryTestApplication();
        _app.ViewHandlerService.AppendViewHandlerProvider(provider);
        MxuiApplication.SharedApplication = _app;

        _registry = (WindowManager)_app.Windows;
        _registry.RequestShutdown = () => _shutdownCount++;
    }

    [TestCleanup]
    public void Cleanup() => _registry.CloseAll(force: true);

    // ========================================================================
    //  1. 自动登记 —— 本设计的核心取舍
    // ========================================================================

    [TestMethod]
    public void Show必须自动登记不需要应用手动Register()
    {
        var w = new Harness("w");
        Assert.AreEqual(0, _registry.All.Count);

        w.Window.Show();

        Assert.AreEqual(1, _registry.All.Count,
            "登记必须由 Show() 自己完成。若改成让应用显式 Register，'忘了登记'就成了新的孤儿来源 ——"
            + "等于用手写 Register() 替换手写 Closed += ...，错误照犯。");
    }

    [TestMethod]
    public void 重复Show不产生第二条登记项()
    {
        var w = new Harness("w");
        w.Window.Show();
        w.Window.Show();
        w.Window.Show();

        Assert.AreEqual(1, _registry.All.Count,
            "重复 Show 若产生多条登记项，All.Count 会虚高 —— '最后一个窗口关了'于是永远等不到，进程不退出。");
    }

    [TestMethod]
    public void 窗口真的关闭后必须出册()
    {
        var w = new Harness("w");
        w.Window.Show();

        w.SimulatePlatformClose();

        Assert.AreEqual(0, _registry.All.Count,
            "平台回报已关闭就必须出册 —— 否则登记册会认为窗口还活着，退出判定永远不成立。");
    }

    [TestMethod]
    public void 重复出册不重复触发判定()
    {
        // 显式用 OnLastWindowClosed 让"判定确实发生过"这件事可观测。
        // 默认的 OnMainWindowClosed 在"主视图不是窗口"时退化为同一判据，
        // 但本测试锁的是**判定次数**，与用哪条策略无关，所以把策略写死在这里，
        // 免得日后改默认值把这条断言变成"恰好也成立"。
        _app.ExitMode = AppExitMode.OnLastWindowClosed;

        var w = new Harness("w");
        w.Window.Show();

        w.SimulatePlatformClose();
        w.SimulatePlatformClose();
        w.SimulatePlatformClose();

        Assert.AreEqual(0, _registry.All.Count);
        Assert.AreEqual(1, _shutdownCount,
            "出册只认第一次：Unregister 对不在册的窗口直接返回，判定因而只发生一次。"
            + "平台重复回报 Closed 是常事（关闭回调与销毁回调常常各报一次），"
            + "没有这道闸就会把 RequestShutdown 打成连发。");
    }

    [TestMethod]
    public void Close本身不出册因为关闭可能被平台取消()
    {
        var w = new Harness("w");
        w.Window.Show();

        // 模拟"平台把这次关闭取消了"（WinForms FormClosing 的 e.Cancel = true）：
        // Close 命令发出去了，但没有 OnClosed 回执。
        w.Handler.SuppressCloseCallback = true;
        w.Window.Close();

        Assert.AreEqual(1, _registry.All.Count,
            "出册只能发生在平台回报'确实关了'的 OnClosed 里。若在 Close() 里就摘牌，"
            + "一次被取消的关闭会让登记册凭空少掉一个屏幕上还活着的窗口 —— 这是孤儿问题的镜像。");
    }

    [TestMethod]
    public void All返回的是快照不是活视图()
    {
        var w = new Harness("w");
        var snapshot = _registry.All;

        w.Window.Show();

        Assert.AreEqual(0, snapshot.Count,
            "All 每次访问都返回当下快照。返回活视图会让调用方在遍历途中被增删打断，"
            + "也会让'拿到的列表'与'当时的真相'悄悄不一致。");
    }

    // ========================================================================
    //  2. Owner 级联关闭 —— 消灭孤儿窗口的实现
    // ========================================================================

    [TestMethod]
    public void 主人关闭时子窗口被级联关闭()
    {
        var main = new Harness("main");
        var child = new Harness("child");
        child.Window.Owner = main.Window;

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        child.Window.Show();
        Assert.AreEqual(2, _registry.All.Count);

        main.SimulatePlatformClose();

        Assert.AreEqual(0, _registry.All.Count,
            "关掉主人，子窗口必须跟着走 —— 否则它就是一个既无任务栏入口、又无父窗口的幽灵窗口。");
    }

    [TestMethod]
    public void 级联必须先关子窗口再关主窗口()
    {
        var order = new List<string>();
        var main = new Harness("main");
        var child = new Harness("child");
        child.Window.Owner = main.Window;

        main.Window.Closed += (_, _) => order.Add("main");
        child.Window.Closed += (_, _) => order.Add("child");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        child.Window.Show();

        main.SimulatePlatformClose();

        CollectionAssert.AreEqual(new[] { "child", "main" }, order.ToArray(),
            "顺序有语义：子窗口先各自走完 Closing（拿得到取消机会），再轮到主窗口 —— "
            + "反过来则是主窗口一关、子窗口随进程一起消失，它们连拒绝的机会都没有。");
    }

    [TestMethod]
    public void 主人仍在册时子窗口不被误关()
    {
        var main = new Harness("main");
        var child = new Harness("child");
        child.Window.Owner = main.Window;

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        child.Window.Show();

        // 关掉一个与它们无关的窗口，借它触发一次级联扫描。
        var unrelated = new Harness("unrelated");
        unrelated.Window.Show();
        unrelated.SimulatePlatformClose();

        Assert.AreEqual(2, _registry.All.Count,
            "级联的判据是'owner 不在册'。主人明明还在册，子窗口不该被当孤儿收掉。");
    }

    [TestMethod]
    public void 多级Owner链会被逐层收掉()
    {
        var a = new Harness("a");
        var b = new Harness("b");
        var c = new Harness("c");
        b.Window.Owner = a.Window;
        c.Window.Owner = b.Window;

        _registry.SetMainWindow(a.Window);
        a.Window.Show();
        b.Window.Show();
        c.Window.Show();
        Assert.AreEqual(3, _registry.All.Count);

        a.SimulatePlatformClose();

        Assert.AreEqual(0, _registry.All.Count,
            "A 关掉后 B 才成为孤儿，B 被收掉后 C 才成为孤儿 —— 一次扫描收不干净，必须循环到没有新孤儿。");
    }

    [TestMethod]
    public void Owner成环不会死循环()
    {
        var a = new Harness("a");
        var b = new Harness("b");
        a.Window.Owner = b.Window;
        b.Window.Owner = a.Window;

        a.Window.Show();
        b.Window.Show();

        // CloseAll 内部要按 owner 链深度排序，这里正是环会被踩到的地方。
        _registry.CloseAll(force: true);

        Assert.AreEqual(0, _registry.All.Count,
            "A 的 owner 是 B、B 的 owner 是 A 属于用法错误，但框架不能因此卡死 —— "
            + "排序与级联都必须对环做截断。");
    }

    [TestMethod]
    public void Owner指向未登记的窗口时子窗口被当孤儿收掉()
    {
        var neverShownOwner = new Harness("ghost");
        var child = new Harness("child");
        child.Window.Owner = neverShownOwner.Window;
        child.Window.Show();

        var unrelated = new Harness("unrelated");
        unrelated.Window.Show();
        unrelated.SimulatePlatformClose();

        Assert.AreEqual(0, _registry.All.Count,
            "这是记录在案的语义：级联判据是'owner 不在册'，而登记册不记历史。"
            + "把 Owner 指向一个从未 Show() 的窗口，等于声明了一个不存在的主人 ——"
            + "语义上说得通（主人不在，自然无人照看），但写代码时应当避免。");
    }

    // ========================================================================
    //  3. 退出判定 —— AppExitMode 三态
    // ========================================================================

    [TestMethod]
    public void 默认退出策略是主窗口关闭即收摊()
    {
        Assert.AreEqual(AppExitMode.OnMainWindowClosed, _app.ExitMode,
            "绝大多数桌面应用的心智模型是'主窗口是应用的本体'，所以它是默认值。");
    }

    [TestMethod]
    public void 主窗口关闭即请求退出哪怕还有别的窗口()
    {
        var main = new Harness("main");
        var independent = new Harness("independent");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        independent.Window.Show();

        main.SimulatePlatformClose();

        Assert.AreEqual(1, _shutdownCount,
            "OnMainWindowClosed 的语义是'主窗口没了应用就没了'，不管还剩几个独立窗口。");
        Assert.AreEqual(1, _registry.All.Count,
            "未被主窗口拥有的窗口不参与级联，它仍在册（进程退出时由平台一并收走）。");
    }

    [TestMethod]
    public void 关闭非主窗口不请求退出()
    {
        var main = new Harness("main");
        var other = new Harness("other");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        other.Window.Show();

        other.SimulatePlatformClose();

        Assert.AreEqual(0, _shutdownCount,
            "关掉一个附属窗口时主窗口还在 —— 这时候退出是明显的错误行为。");
    }

    [TestMethod]
    public void 活到最后一个窗口时主窗口关闭不收摊()
    {
        _app.ExitMode = AppExitMode.OnLastWindowClosed;

        var main = new Harness("main");
        var independent = new Harness("independent");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        independent.Window.Show();

        main.SimulatePlatformClose();

        Assert.AreEqual(0, _shutdownCount,
            "OnLastWindowClosed 下主窗口只是普通一员：它关闭不该触发退出（常驻挂件场景正是要这个）。");
        Assert.AreEqual(1, _registry.All.Count);
    }

    [TestMethod]
    public void 活到最后一个窗口时清空才收摊()
    {
        _app.ExitMode = AppExitMode.OnLastWindowClosed;

        var main = new Harness("main");
        var independent = new Harness("independent");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        independent.Window.Show();

        main.SimulatePlatformClose();
        Assert.AreEqual(0, _shutdownCount);

        independent.SimulatePlatformClose();
        Assert.AreEqual(1, _shutdownCount, "册子清空才是收摊时机。");
    }

    [TestMethod]
    public void Never模式下窗口全关也不请求退出()
    {
        _app.ExitMode = AppExitMode.Never;

        var main = new Harness("main");
        _registry.SetMainWindow(main.Window);
        main.Window.Show();

        main.SimulatePlatformClose();

        Assert.AreEqual(0, _shutdownCount,
            "Never 是托盘常驻应用要的：'窗口全关了但进程还在'是预期行为，不是缺陷。"
            + "排查'进程为什么不退'时先确认没设成这个值。");
    }

    [TestMethod]
    public void 退出只请求一次()
    {
        var main = new Harness("main");
        var independent = new Harness("independent");

        _registry.SetMainWindow(main.Window);
        main.Window.Show();
        independent.Window.Show();

        main.SimulatePlatformClose();
        Assert.AreEqual(1, _shutdownCount);

        // 再关一个窗口 —— 此时又会走一遍判定，且"主窗口已不在册"依然成立。
        independent.SimulatePlatformClose();

        Assert.AreEqual(1, _shutdownCount,
            "退出只请求一次。重复请求本身是噪声，而且会掩盖'谁先触发的'这条线索。");
    }

    [TestMethod]
    public void 主窗口尚未露面时关掉别的窗口不得提前退出()
    {
        var main = new Harness("main");
        var child = new Harness("child");

        // 只告知身份，**不** Show() —— 主窗口还没露过面。
        _registry.SetMainWindow(main.Window);

        child.Window.Show();
        child.SimulatePlatformClose();

        Assert.AreEqual(0, _shutdownCount,
            "主窗口'从未登记过'时，它的不在册说明不了任何事。没有这条护栏，"
            + "应用会在'主窗口还没显示就先关掉一个子窗口'时提前退出。");
    }

    // ========================================================================
    //  4. 单窗口平台降级
    // ========================================================================

    [TestMethod]
    public void 单窗口平台册子最多保留一项()
    {
        _app.AttachWindowManager(multiWindowSupported: false);
        Assert.IsFalse(_registry.IsMultiWindowSupported,
            "移动端 / Wasm 必须能明确报出'本平台不支持多窗口'，让调用方分支而不是去猜'为什么 Open 没反应'。");

        var a = new Harness("a");
        var b = new Harness("b");
        a.Window.Show();
        b.Window.Show();

        Assert.AreEqual(1, _registry.All.Count,
            "单窗口平台上保留**最新**那个窗口与平台语义一致（新的顶层窗口取代旧的）。");
        Assert.AreSame(b.Window, _registry.All[0]);
    }

    [TestMethod]
    public void 桌面平台默认支持多窗口()
    {
        Assert.IsTrue(_registry.IsMultiWindowSupported,
            "八个平台里只有三个是单窗口的，默认必须是 true —— 让少数派显式声明。");

        var a = new Harness("a");
        var b = new Harness("b");
        a.Window.Show();
        b.Window.Show();

        Assert.AreEqual(2, _registry.All.Count,
            "All.Count == 1 不能反推出 IsMultiWindowSupported 为 true（桌面平台只开一个窗口时正是那个状态），"
            + "反过来也一样：桌面平台开了两个就该有两个。");
    }

    // ========================================================================
    //  5. 激活窗口
    // ========================================================================

    [TestMethod]
    public void 激活后Active返回该窗口()
    {
        var w = new Harness("w");
        w.Window.Show();
        Assert.IsNull(_registry.Active);

        w.Window.OnActivated(EventArgs.Empty);

        Assert.AreSame(w.Window, _registry.Active);
    }

    [TestMethod]
    public void 失活后Active为null()
    {
        var w = new Harness("w");
        w.Window.Show();
        w.Window.OnActivated(EventArgs.Empty);

        w.Window.OnDeactivated(EventArgs.Empty);

        Assert.IsNull(_registry.Active);
    }

    [TestMethod]
    public void 激活转移后迟到的失活事件不得误清Active()
    {
        var a = new Harness("a");
        var b = new Harness("b");
        a.Window.Show();
        b.Window.Show();

        a.Window.OnActivated(EventArgs.Empty);
        b.Window.OnActivated(EventArgs.Empty);

        // A 的失活事件迟到（B 已经激活之后才到）。
        a.Window.OnDeactivated(EventArgs.Empty);

        Assert.AreSame(b.Window, _registry.Active,
            "失活事件会迟到。只认'当前激活的那个'，否则会把已经转移的激活状态误清成 null。");
    }

    [TestMethod]
    public void 关闭激活中的窗口会清掉Active()
    {
        var w = new Harness("w");
        w.Window.Show();
        w.Window.OnActivated(EventArgs.Empty);

        w.SimulatePlatformClose();

        Assert.IsNull(_registry.Active,
            "窗口都没了还报它是激活窗口，会让调用方拿到一个已经关闭的对象。");
    }

    [TestMethod]
    public void 未登记的窗口不得成为Active也不得发激活事件()
    {
        var kinds = new List<WindowCollectionChangeKind>();
        _registry.Changed += (_, e) => kinds.Add(e.Kind);

        var w = new Harness("w");
        // 故意不 Show() —— 登记册根本不认识它。
        w.Window.OnActivated(EventArgs.Empty);

        Assert.IsNull(_registry.Active,
            "不变量 Active ∈ All ∪ {null}：不在册的窗口不能成为激活窗口。"
            + "若为了让'这个窗口能成为 Active'而顺手把它登记进来，后果更糟 —— "
            + "那会把一个已经关闭的窗口重新拉进册子，让它再次参与退出判定。");

        // 为什么还要额外断言"不发事件"：只读 Active 是不够的。
        // 读取侧有兜底（Active 会顺手确认一次在册），就算写入侧放行了，
        // Active 也照样返回 null —— 只断言 Active 会变成一条**永远不会失败**的测试。
        // "广播了一个外界从未见过的状态变化"才是写入侧漏锁时真正的可观测后果。
        CollectionAssert.DoesNotContain(kinds.ToArray(), WindowCollectionChangeKind.Activated,
            "不在册的窗口连'激活变化'事件都不该发 —— 发了就是向外界宣告一次登记册"
            + "从未跟踪过的状态变化，监听方据此刷新 UI 只会刷出幽灵。");
    }

    [TestMethod]
    public void 已关闭窗口的迟到激活事件不得复活Active()
    {
        var kinds = new List<WindowCollectionChangeKind>();
        var w = new Harness("w");
        w.Window.Show();
        _registry.Changed += (_, e) => kinds.Add(e.Kind);

        // 平台在窗口关闭之后才送来激活回执 —— 真实平台上这是常事。
        w.SimulatePlatformClose();
        w.Window.OnActivated(EventArgs.Empty);

        Assert.IsNull(_registry.Active,
            "窗口已经出册，迟到的激活事件必须被忽略。放行它会让调用方"
            + "拿到一个既已关闭、又是'当前激活'的窗口 —— 自相矛盾的状态。");
        CollectionAssert.DoesNotContain(kinds.ToArray(), WindowCollectionChangeKind.Activated,
            "出册之后就不该再有它的任何广播。同上：这条断言锁的是写入侧，"
            + "只断言 Active 会被读取侧的兜底掩盖。");
    }

    [TestMethod]
    public void 单窗口平台挤出旧窗口时Active不能留在被挤掉的窗口上()
    {
        _app.AttachWindowManager(multiWindowSupported: false);

        var a = new Harness("a");
        var b = new Harness("b");
        a.Window.Show();
        a.Window.OnActivated(EventArgs.Empty);
        Assert.AreSame(a.Window, _registry.Active);

        // B 顶掉 A：A 从此不在册。
        b.Window.Show();

        Assert.IsNull(_registry.Active,
            "被挤掉的 A 已经不在 All 里，Active 就不能还指着它 ——"
            + "那正是'Active 返回一个 All 里没有的窗口'。"
            + "⚠️ 这条路径直接删 _entries（不过 RemoveCore），_active 不会自动清，必须显式处理；"
            + "当初就是这里漏了才值得单独立一条测试。");
    }

    // ========================================================================
    //  6. 变化通知
    // ========================================================================

    [TestMethod]
    public void 登记与出册都触发Changed()
    {
        var kinds = new List<WindowCollectionChangeKind>();
        _registry.Changed += (_, e) => kinds.Add(e.Kind);

        var w = new Harness("w");
        w.Window.Show();
        w.SimulatePlatformClose();

        CollectionAssert.AreEqual(
            new[] { WindowCollectionChangeKind.Opened, WindowCollectionChangeKind.Closed },
            kinds.ToArray(),
            "本事件是粗粒度的'有变化，请重新拉取'，但增删这两件事必须报出来 ——"
            + "否则应用没法知道自己该重新读 All。");
    }

    [TestMethod]
    public void 激活切换也触发Changed()
    {
        var kinds = new List<WindowCollectionChangeKind>();
        var w = new Harness("w");
        w.Window.Show();

        _registry.Changed += (_, e) => kinds.Add(e.Kind);
        w.Window.OnActivated(EventArgs.Empty);

        CollectionAssert.Contains(kinds.ToArray(), WindowCollectionChangeKind.Activated,
            "激活窗口换了会改变 Active 的读数，所以也算'登记册内容变化'。");
    }

    [TestMethod]
    public void Changed事件参数带上涉及的窗口()
    {
        IWindow? reported = null;
        var w = new Harness("w");
        _registry.Changed += (_, e) => reported = e.Window;

        w.Window.Show();

        Assert.AreSame(w.Window, reported,
            "事件参数要能指出是哪个窗口 —— 否则多窗口应用只能靠对比前后快照去反推。");
    }

    // ========================================================================
    //  7. 弱引用登记
    // ========================================================================

    [TestMethod]
    public void 窗口被回收后登记册自动清掉空壳()
    {
        // ⚠️ 本测试对"读 All 的时机"极敏感，改它之前先读完这段。
        //
        // All 会 new 一个 List<IWindow> 并把窗口装进去。而 Debug 构建下 JIT 不做精确
        // 存活分析 —— 那个临时 List 会被当作"整个方法期间都活着"。于是只要在 GC **之前**
        // 读一次 All（哪怕只是为了 Assert 一下"确实登记上了"），窗口就被测试自己钉住了，
        // 后面必然回收不掉，断言会以一个误导人的方式失败。
        //
        // 所以这里：确认"登记发生过"改用 Changed 事件，不碰 All；All 只在 GC 之后读。
        int openedCount = 0;
        _registry.Changed += (_, e) =>
        {
            if (e.Kind == WindowCollectionChangeKind.Opened) openedCount++;
        };

        var probe = RegisterDetachedWindow(_registry);
        Assert.AreEqual(1, openedCount, "登记必须先发生 —— 否则下面测的是'空册子'，不是'清空壳'。");

        // 三连而不是单次 Collect：MxObject 带终结器（~MxObject → Dispose(false)），
        // 有终结器的对象要等终结器跑完才真正可回收。
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        // 先钉住前提：窗口确实被回收了。
        // 没有这一条，下面那条断言一旦失败就分不清是"登记册没清空壳"还是
        // "别处（Handler / 静态表 / 夹具 / 本方法自己的临时变量）在强引用它" ——
        // 后者会把排查引向 WindowManager，而那是错的。
        // 泛型 WeakReference<T> 没有 IsAlive（那是非泛型版的成员），只能试取。
        Assert.IsFalse(probe.TryGetTarget(out _),
            "本测试的前提是'该窗口除登记册的弱引用外无人引用'。这条先挂说明是别处有强引用，"
            + "不是登记册的问题 —— 请先查根，别去改 WindowManager。");

        Assert.AreEqual(0, _registry.All.Count,
            "登记册**观察**窗口，不**拥有**窗口。用强引用会让已关闭的窗口永远无法回收 ——"
            + "登记册自己就成了泄漏源。所以读取路径必须顺手清理弱引用已断的空壳。");
    }

    /// <summary>
    /// 造一个"只有登记册的弱引用指向它"的窗口，并把探针（弱引用）交回调用方 ——
    /// 好让测试能区分"登记册没清理"与"窗口压根没被回收"。
    ///
    /// <para>
    /// 写成 <c>static</c> 并让登记册从参数进来，是为了让 <c>window</c> 这个局部变量
    /// 随本方法的栈帧一起消失 —— 测试方法自己的帧里不要出现任何指向该窗口的局部。
    /// </para>
    /// </summary>
    static WeakReference<Window> RegisterDetachedWindow(WindowManager registry)
    {
        var window = new Window();
        var handler = new FakeWindowHandler();
        handler.SetVirtualView(window);
        window.Handler = handler;
        registry.Register(window);
        return new WeakReference<Window>(window);
    }

    // ========================================================================
    //  8. 与 RunAsync 的接线（端到端）
    // ========================================================================

    [TestMethod]
    public async Task RunAsync必须自动登记主窗口()
    {
        var main = new Harness("main");
        var lifecycle = new CountingLifeCycle();

        var app = new RegistryTestApplication
        { 
            MainViewToCreate = main.Window,
            LifeCycle = lifecycle,
        };
        app.ViewHandlerService.AppendViewHandlerProvider(TestAppContext.EnsureInitialized().ViewHandlerProvider);
        MxuiApplication.SharedApplication = app;

        await app.RunAsync();

        var registry = app.Windows;
        Assert.AreEqual(1, registry.All.Count,
            "某些平台的主窗口由平台自己显示（不走 Window.Show），所以 RunAsync 必须补一次登记 ——"
            + "否则它会缺席登记册，'关闭主窗口'这条判定永远不成立。");
        Assert.AreSame(main.Window, registry.All[0]);
    }

    [TestMethod]
    public async Task RunAsync必须把退出动作接到生命周期上()
    {
        var main = new Harness("main");
        var lifecycle = new CountingLifeCycle();

        var app = new RegistryTestApplication
        {
            MainViewToCreate = main.Window,
            LifeCycle = lifecycle,
        };
        app.ViewHandlerService.AppendViewHandlerProvider(TestAppContext.EnsureInitialized().ViewHandlerProvider);
        MxuiApplication.SharedApplication = app;

        await app.RunAsync();
        Assert.AreEqual(0, lifecycle.ShutdownRequests, "还没关窗口，不该请求退出。");

        // 用户关掉主窗口。
        main.SimulatePlatformClose();

        Assert.AreEqual(1, lifecycle.ShutdownRequests,
            "这条链必须完整：窗口关闭 → 登记册判定该收摊 → 请求 IApplicationLifeCycle 结束消息循环。"
            + "在本机制出现之前，这个时刻没有任何东西在做事，进程会一直空转到用户手动结束。");
    }
}
