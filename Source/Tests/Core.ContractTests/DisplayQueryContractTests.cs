namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「屏幕信息」这一族 API 的契约回归护栏（2026-09-16 立，随功能一起落地；
/// 同日两度重构：<c>Display</c> 静态面 → <c>IDisplayProvider</c> 挂在 <c>IApplication</c> 上）。
///
/// <para>
/// 钉住七件事，每一条都是刻意的设计决定：
/// <list type="number">
/// <item><b>归属划分</b>：枚举 / 点查询 / 变化通知是<b>操作系统级能力</b>，在
/// <see cref="IMxuiApplication.Displays"/>（一个 <see cref="IDisplayProvider"/>）上；
/// 只有"<b>本窗口</b>在哪块屏"跟窗口有关。这条用反射钉死 —— 谁把枚举搬回
/// <see cref="IWindow"/>，就是让"这台机器有几块屏"必须先造一个窗口才能问。
/// 同样钉死的还有：<c>Display</c> 上<b>不得再出现静态查询面</b> —— 那与
/// <see cref="IDisplayProvider"/> 是同一件事的两套表达。</item>
/// <item><b>服务永远非 <c>null</c></b>：没接上平台 ⇒ 空列表 / <c>null</c>，<b>不抛</b>；
/// 但 <see cref="IDisplayProvider.IsSupported"/> 必须如实为 <c>false</c>，
/// 好让调用方分清"没接上"和"机器上真没有屏"。</item>
/// <item><b>通知的生命周期由订阅者数量驱动</b>：第一个订阅者启动平台监听、
/// 最后一个退订停掉，且不重复启停。</item>
/// <item><b>Core 对几何零加工</b>：平台报什么就原样给出，不换算、不求交、不排序过滤。</item>
/// <item><b>"工作区拿不到"必须能被表达</b>：<see cref="Display.WorkArea"/> 为 <c>null</c>，
/// 而不是退化成"整块屏都可用" —— 后者会让应用以为自己躲开了任务栏。</item>
/// <item><b>窗口侧的兜底方向</b>：键未注册 / handler 为 <c>null</c> ⇒ <c>null</c>（不抛）；
/// 但<b>注册了键却没写 <c>Result</c> ⇒ 抛</b> —— 静默返回会把桥接层缺陷伪装成"平台不支持"。</item>
/// <item><b>非法坐标在 Core 侧拦截</b>：<c>NaN</c> / <c>Infinity</c> 不得进入
/// <see cref="IDisplayProvider"/>（各平台对它们的表现是"未定义"，有几个会抛）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本文件验不到的那件事</b>（与其它闸门测试一样必须说清）：八个桥各自的
/// 原生单位换算对不对、有没有真的把平台事件接上 —— 那只能靠各桥自己的探针实测
/// （WinForms 已用 <c>display-probe</c> 反向核算过：逻辑 × Density == Win32 物理值，
/// 双屏 144/216 各自正确）。
/// </para>
/// </summary>
[TestClass]
public class DisplayQueryContractTests
{
    // 屏幕服务挂在应用实例上，而应用是进程级单例（SharedApplication）：
    // 每个测试前后都要把平台实现摘干净，否则"第一个订阅者"之类的计数断言
    // 会随测试执行顺序漂移。
    MxuiApplication _app = default!;

    [TestInitialize]
    public void ResetBefore()
    {
        _app = TestAppContext.EnsureInitialized();
        _app.AttachDisplayProvider(null);
    }

    [TestCleanup]
    public void ResetAfter() => _app.AttachDisplayProvider(null);

    static Display Sample(string id = "D1", bool primary = true, double x = 0, double y = 0) =>
        new(id, primary, new Rect(x, y, 1920, 1080), new Rect(x, y, 1920, 1040), 1.5f);

    /// <summary>记录调用、可控返回的假平台。用来验 Core 侧的转发与生命周期，不碰任何原生 API。</summary>
    sealed class FakeDisplayProvider : IDisplayProvider
    {
        public int StartCount;
        public int StopCount;
        public List<(double X, double Y)> PointQueries { get; } = new();
        public IReadOnlyList<Display>? List { get; set; }
        public Display? PointResult { get; set; }

        public event EventHandler<DisplayChangedEventArgs>? Changed;

        public bool IsSupported => true;

        public IReadOnlyList<Display> GetAllDisplays() => List ?? Array.Empty<Display>();

        public Display? FromPoint(double logicalX, double logicalY)
        {
            PointQueries.Add((logicalX, logicalY));
            return PointResult;
        }

        public void StartWatching() => StartCount++;
        public void StopWatching() => StopCount++;

        public void Raise(DisplayChangedEventArgs e) => Changed?.Invoke(this, e);
    }

    /// <summary>键未注册的假 handler（<c>Invoke</c> 返回 false ⇒ 静默降级）。</summary>
    sealed class UnregisteredHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => false;
        public void DisconnectHandler() { }
    }

    /// <summary>声称注册了键、却什么都不写的假 handler（桥接层的"忘写 Result"缺陷）。</summary>
    sealed class SilentHandler : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;
        public void DisconnectHandler() { }
    }

    // ————————————————— 1. 归属划分（反射钉死） —————————————————

    [TestMethod]
    public void 屏幕能力的归属必须钉住_枚举与点查询在应用上_只有当前屏在窗口上()
    {
        var window = typeof(IWindow);

        Assert.IsNotNull(window.GetMethod(nameof(IWindow.GetCurrentDisplay)),
            "窗口上必须保留 GetCurrentDisplay —— 它是屏幕能力里唯一需要窗口的一项。");
        Assert.IsNull(window.GetMethod("GetDisplays"),
            "枚举不得回到窗口上：那意味着「这台机器有几块屏」要先造一个窗口才能问。");
        Assert.IsNull(window.GetMethod("GetDisplayAt"),
            "点查询不得回到窗口上：它同样不依赖窗口。");
        Assert.IsNull(window.GetEvent("DisplayChanged"),
            "变化通知不得回到窗口上：那会退化成「每个窗口一份」，多窗口时重复通知。");

        // 服务的位置：应用上，且只有一个入口。
        var app = typeof(IMxuiApplication);
        var displays = app.GetProperty(nameof(IMxuiApplication.Displays));
        Assert.IsNotNull(displays, "屏幕服务必须挂在应用上 —— 它是进程级能力，应用是进程里唯一的天然单例。");
        Assert.AreEqual(typeof(IDisplayProvider), displays!.PropertyType,
            "Displays 的类型必须是 IDisplayProvider，而不是某个具体类 —— 平台要能换实现。");

        // 反面：Display 不得再长回一张静态面 —— 那与 IDisplayProvider 是同一件事的两套表达
        // （静态锁 + 静态事件 + AttachProvider 都要在值类型上重来一遍）。
        var display = typeof(Display);
        Assert.IsNull(display.GetMethod("GetAllDisplays"),
            "Display 上不得再有静态枚举：查询能力只在 IDisplayProvider 上。");
        Assert.IsNull(display.GetMethod("FromPoint"), "Display 上不得再有静态点查询。");
        Assert.IsNull(display.GetEvent("Changed"), "Display 上不得再有静态变化事件。");
    }

    // ————————————————— 2. 服务的兜底 —————————————————

    [TestMethod]
    public void 没接上平台时_查询必须静默降级且_is_supported_为_false()
    {
        _app.AttachDisplayProvider(null);

        Assert.IsNotNull(_app.Displays, "服务本身必须永远非 null —— 否则调用点会炸 NRE。");
        Assert.IsFalse(_app.Displays.IsSupported, "没接上平台时 IsSupported 必须为 false。");
        Assert.AreEqual(0, _app.Displays.GetAllDisplays().Count, "枚举应返回空列表而不是抛。");
        Assert.IsNull(_app.Displays.FromPoint(10, 10), "点查询应返回 null 而不是抛。");
    }

    [TestMethod]
    public void 接上平台后_枚举必须原样透传_不排序不过滤()
    {
        var provider = new FakeDisplayProvider
        {
            List = new List<Display> { Sample("D2", primary: false, x: -1920), Sample("D1") },
        };
        _app.AttachDisplayProvider(provider);

        Assert.IsTrue(_app.Displays.IsSupported);
        var got = _app.Displays.GetAllDisplays();

        Assert.AreEqual(2, got.Count);
        Assert.AreEqual("D2", got[0].Id,
            "Core 不得重排顺序（「主屏不保证在第一位」的约定由此钉住 —— 调用方要用 IsPrimary 判断）。");
        Assert.AreEqual(-1920d, got[0].Bounds.X, "负坐标（副屏在主屏左侧）必须原样保留。");
    }

    [TestMethod]
    public void 点查询必须把逻辑坐标原样交给平台()
    {
        var provider = new FakeDisplayProvider { PointResult = Sample("D2", primary: false, x: -1920) };
        _app.AttachDisplayProvider(provider);

        var hit = _app.Displays.FromPoint(-123.5, 456.25);

        Assert.IsNotNull(hit);
        Assert.AreEqual("D2", hit!.Id);
        Assert.AreEqual(1, provider.PointQueries.Count);
        Assert.AreEqual(-123.5, provider.PointQueries[0].X,
            "X 必须原样透传 —— 换算成原生单位是桥接层的职责（见 IDisplayProvider.FromPoint 的约定）。");
        Assert.AreEqual(456.25, provider.PointQueries[0].Y);
    }

    [TestMethod]
    public void 点查询遇到_NaN_或_Infinity_必须在_core_侧挡掉不送到平台()
    {
        var provider = new FakeDisplayProvider();
        _app.AttachDisplayProvider(provider);

        Assert.IsNull(_app.Displays.FromPoint(double.NaN, 0));
        Assert.IsNull(_app.Displays.FromPoint(0, double.NaN));
        Assert.IsNull(_app.Displays.FromPoint(double.PositiveInfinity, 0));
        Assert.IsNull(_app.Displays.FromPoint(0, double.NegativeInfinity));

        // 这类值送下去各平台的表现是"未定义"（有几个会抛），必须在 Core 就截住。
        Assert.AreEqual(0, provider.PointQueries.Count, "非法坐标不得进入 IDisplayProvider。");
    }

    [TestMethod]
    public void 摘掉平台后必须回到不支持状态()
    {
        _app.AttachDisplayProvider(new FakeDisplayProvider { List = new List<Display> { Sample() } });
        Assert.IsTrue(_app.Displays.IsSupported);

        _app.AttachDisplayProvider(null);

        Assert.IsFalse(_app.Displays.IsSupported);
        Assert.AreEqual(0, _app.Displays.GetAllDisplays().Count);
        Assert.IsNull(_app.Displays.FromPoint(0, 0));
    }

    // ————————————————— 3. 通知的生命周期由订阅者数量驱动 —————————————————

    [TestMethod]
    public void 第一个订阅者到来时必须启动平台监听_最后一个退订时必须停掉()
    {
        var provider = new FakeDisplayProvider();
        _app.AttachDisplayProvider(provider);

        Assert.AreEqual(0, provider.StartCount, "没人订阅时不该启动平台监听（观察器是有成本的）。");

        EventHandler<DisplayChangedEventArgs> first = (_, _) => { };
        EventHandler<DisplayChangedEventArgs> second = (_, _) => { };

        _app.Displays.Changed += first;
        Assert.AreEqual(1, provider.StartCount, "第一个订阅者触发一次 StartWatching。");

        _app.Displays.Changed += second;
        Assert.AreEqual(1, provider.StartCount, "第二个订阅者不得重复启动。");

        _app.Displays.Changed -= first;
        Assert.AreEqual(0, provider.StopCount, "还有订阅者时不得停掉监听。");

        _app.Displays.Changed -= second;
        Assert.AreEqual(1, provider.StopCount, "最后一个订阅者退订才停掉监听。");
    }

    [TestMethod]
    public void 在平台接上之前订阅也必须安全_接上后补启动监听()
    {
        var provider = new FakeDisplayProvider();

        EventHandler<DisplayChangedEventArgs> handler = (_, _) => { };

        // 顺序倒过来是**正常**的：应用可能在 Build() 之前就订阅。
        _app.Displays.Changed += handler;
        Assert.AreEqual(0, provider.StartCount, "还没接上平台，无处可启动 —— 但也不能抛。");

        _app.AttachDisplayProvider(provider);
        Assert.AreEqual(1, provider.StartCount, "接上平台时必须补上那次启动，否则订阅者永远收不到通知。");

        _app.Displays.Changed -= handler;
        Assert.AreEqual(1, provider.StopCount);
    }

    [TestMethod]
    public void 平台报出变化时必须转发给进程级订阅者()
    {
        var provider = new FakeDisplayProvider();
        _app.AttachDisplayProvider(provider);

        var received = new List<DisplayChangedEventArgs>();
        EventHandler<DisplayChangedEventArgs> handler = (_, e) => received.Add(e);
        _app.Displays.Changed += handler;

        try
        {
            provider.Raise(new DisplayChangedEventArgs(DisplayChangeKind.Removed, "\\\\.\\DISPLAY2"));

            Assert.AreEqual(1, received.Count);
            Assert.AreEqual(DisplayChangeKind.Removed, received[0].Kind);
            Assert.AreEqual("\\\\.\\DISPLAY2", received[0].DisplayId,
                "Removed 时 DisplayId 往往是唯一还剩的信息，必须原样带到订户手上。");
        }
        finally
        {
            _app.Displays.Changed -= handler;
        }
    }

    [TestMethod]
    public void 换掉平台时旧平台必须停掉监听且不再转发()
    {
        var old = new FakeDisplayProvider();
        var fresh = new FakeDisplayProvider();

        _app.AttachDisplayProvider(old);
        var received = 0;
        EventHandler<DisplayChangedEventArgs> handler = (_, _) => received++;
        _app.Displays.Changed += handler;

        try
        {
            _app.AttachDisplayProvider(fresh);
            Assert.AreEqual(1, old.StopCount, "换平台时旧的必须停掉监听（否则监听器泄漏）。");
            Assert.AreEqual(1, fresh.StartCount, "新平台必须立刻开始监听，因为订阅者还在。");

            old.Raise(new DisplayChangedEventArgs(DisplayChangeKind.Added));
            Assert.AreEqual(0, received, "已摘掉的平台的回调不得再转发给订阅者。");

            fresh.Raise(new DisplayChangedEventArgs(DisplayChangeKind.Added));
            Assert.AreEqual(1, received, "新平台的回调必须转发。");
        }
        finally
        {
            _app.Displays.Changed -= handler;
        }
    }

    // ————————————————— 4. 窗口侧的兜底 —————————————————

    [TestMethod]
    public void 窗口侧未注册该键时必须返回_null_而不是抛()
    {
        TestAppContext.EnsureInitialized();

        Assert.IsNull(new Window { Handler = null }.GetCurrentDisplay(),
            "handler 为 null 时（测试与防御路径）应返回 null。");
        Assert.IsNull(new Window { Handler = new UnregisteredHandler() }.GetCurrentDisplay(),
            "键未注册 = 平台没有这个概念，是正常分支 —— 不能抛（与 IsTitleBarCustomSupported 同一条）。");
    }

    [TestMethod]
    public void 窗口侧桥接了键却不写结果_必须抛而不是伪装成不支持()
    {
        TestAppContext.EnsureInitialized();

        // 与上一条刻意相反：静默返回 null 会让"桥接层漏写 Result"看起来像"平台不支持"，
        // 那是最难定位的一类缺陷。抛出来根因一句话到位（与 GetDisplayDensity 同一条态度）。
        var w = new Window { Handler = new SilentHandler() };
        Assert.ThrowsExactly<InvalidOperationException>(() => w.GetCurrentDisplay());
    }

    [TestMethod]
    public void 屏幕查询的键名必须与接口成员一致()
    {
        // 键名是 Core 与八个桥之间**唯一**的耦合点：谁改了接口成员名而没改注册，
        // 平台会静默失效（Invoke 返回 false，不抛）。这条把名字钉死。
        Assert.AreEqual("GetCurrentDisplay", typeof(IWindow).GetMethod(nameof(IWindow.GetCurrentDisplay))!.Name);
    }

    // ————————————————— 5. 值语义（沿用第一轮，随类型一起搬家） —————————————————

    [TestMethod]
    public void 工作区拿不到时_必须是_null_而不是退化成整块屏()
    {
        // 语义上的关键区分：null = "本平台报不出"，而不是"整块屏都可用"。
        // 把"不知道"伪装成"全屏可用"会让代码以为自己躲开了任务栏（GTK4 就是这种情况：
        // gdk_monitor_get_workarea 已被 GDK 移除）。
        var s = new Display("D1", true, new Rect(0, 0, 1920, 1080), workArea: null, density: 1f);

        Assert.IsNull(s.WorkArea, "报不出工作区必须是 null。");
        Assert.IsFalse(s.HasWorkArea);
        Assert.AreEqual(new Rect(0, 0, 1920, 1080), s.EffectiveWorkArea,
            "取值入口退化到 Bounds，但 WorkArea 本身保持 null —— 两个语义不能混。");
    }

    [TestMethod]
    public void 非法密度必须被钳到_1_而不是抛异常()
    {
        // 密度是下游一切换算的乘数/除数，带着 0 或 NaN 流下去会污染整条链路；
        // 而显示器信息来自平台，拔插瞬间确实可能短暂报出非法值 ——
        // 所以在构造时钳制，而不是在用户的窗口事件里炸掉。
        foreach (var bad in new[] { 0f, -1.5f, float.NaN })
        {
            var s = new Display("D1", true, new Rect(0, 0, 100, 100), null, bad);
            Assert.AreEqual(1f, s.Density, $"非法密度 {bad} 应被钳到 1。");
        }
    }

    [TestMethod]
    public void 空_id_必须当场抛()
    {
        // 与"非法密度钳制"方向相反的一条：Id 取不到说明桥接层没正确映射，是**代码缺陷**，
        // 当场抛比让它带着 null 进字典/去重逻辑里好（与 WindowShape 的"构造即校验"同一精神）。
        Assert.ThrowsExactly<ArgumentException>(
            () => new Display("", true, new Rect(0, 0, 100, 100), null, 1f));
        Assert.ThrowsExactly<ArgumentException>(
            () => new Display("   ", true, new Rect(0, 0, 100, 100), null, 1f));
    }

    // ————————————— 8. 窗口级「换屏」通知（2026-09-20 新增） —————————————
    //
    // 起因（用户报告）：把窗口拖到另一块显示器，"本窗口所在屏幕"读数不刷新；
    // 探针实测定位到根因 —— GetCurrentDisplay() 查询本身是对的（手动刷新即正确），
    // 缺的是"值变了"这个**信号**：
    //   · IDisplayProvider.Changed 只在**显示器配置**变化时来，拖窗口跨屏不算配置变化；
    //   · LocationChanged 只说"窗口动了"，且同一块屏内拖动会连报几十次。
    // 于是框架补 IWindow.CurrentDisplayChanged，由 Core 在位置变化时自动解析 + 去重。

    /// <summary>按脚本回答"本窗口在哪块屏"的假 handler（不碰任何原生 API）。</summary>
    sealed class ScriptedDisplayHandler : IViewHandler
    {
        public Display? Current { get; set; }

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }

        public bool Invoke(string command, object? args = null)
        {
            if (command == nameof(IWindow.GetCurrentDisplay) && args is CurrentDisplayRequest req)
            {
                req.TrySetResult(Current);
                return true;
            }

            return false;
        }

        public void DisconnectHandler() { }
    }

    /// <summary>装好一个"当前屏由脚本控制"的窗口，返回窗口与收集到的事件。</summary>
    (Window Window, ScriptedDisplayHandler Handler, List<CurrentDisplayChangedEventArgs> Seen)
        MakeWindow(Display? initial)
    {
        var handler = new ScriptedDisplayHandler { Current = initial };
        var w = new Window();
        handler.SetVirtualView(w);
        w.Handler = handler;

        var seen = new List<CurrentDisplayChangedEventArgs>();
        w.CurrentDisplayChanged += (_, e) => seen.Add(e);
        return (w, handler, seen);
    }

    [TestMethod]
    public void 换屏才报_同一块屏内移动不报()
    {
        var d1 = Sample("D1");
        var d2 = Sample("D2", primary: false, x: 1920);
        _app.AttachDisplayProvider(new FakeDisplayProvider { List = new[] { d1, d2 } });

        var (w, handler, seen) = MakeWindow(d1);

        w.OnLocationChanged(EventArgs.Empty);
        Assert.AreEqual(0, seen.Count,
            "第一次解析只建立基线 —— 把『初始化』伪装成『换屏』会让订阅方在启动时白跑一趟。");

        handler.Current = d1;
        w.OnLocationChanged(EventArgs.Empty);
        w.OnLocationChanged(EventArgs.Empty);
        Assert.AreEqual(0, seen.Count,
            "同一块屏内移动不报 —— 拖拽中位置事件会连报几十次，每次都报就等于没有这个事件。");

        handler.Current = d2;
        w.OnLocationChanged(EventArgs.Empty);
        Assert.AreEqual(1, seen.Count, "真的换屏了必须报一次。");
        Assert.AreEqual("D2", seen[0].Display.Id);
        Assert.AreEqual("D1", seen[0].Previous.Id, "载荷必须给出『前一块屏』。");
    }

    [TestMethod]
    public void 平台报不出当前屏时不报_且不污染基线()
    {
        var d1 = Sample("D1");
        var d2 = Sample("D2", primary: false, x: 1920);
        _app.AttachDisplayProvider(new FakeDisplayProvider { List = new[] { d1, d2 } });

        var (w, handler, seen) = MakeWindow(d1);
        w.OnLocationChanged(EventArgs.Empty);      // 基线 = D1

        handler.Current = null;
        w.OnLocationChanged(EventArgs.Empty);
        Assert.AreEqual(0, seen.Count,
            "『报不出来』是能力缺口，不是『换屏』 —— 报出去会让订阅方拿到空载荷做无意义分支。");

        handler.Current = d2;
        w.OnLocationChanged(EventArgs.Empty);
        Assert.AreEqual(1, seen.Count,
            "中间那次 null 不得把基线洗掉 —— 否则『B 屏报不出 → 回到 A 屏』会被误报成一次换屏。");
    }

    [TestMethod]
    public void 上一块屏已消失时不报_那是_Displays_Changed_的职责()
    {
        var d1 = Sample("D1");
        var d2 = Sample("D2", primary: false, x: 1920);
        var provider = new FakeDisplayProvider { List = new[] { d1, d2 } };
        _app.AttachDisplayProvider(provider);

        var (w, handler, seen) = MakeWindow(d1);
        w.OnLocationChanged(EventArgs.Empty);      // 基线 = D1

        provider.List = new[] { d2 };              // D1 被拔掉，清单里查不到它了
        handler.Current = d2;
        w.OnLocationChanged(EventArgs.Empty);

        Assert.AreEqual(0, seen.Count,
            "载荷要求前后两块屏都解析得出来；『屏没了』由 IDisplayProvider.Changed 表达，两条通路不重叠。");
    }

    [TestMethod]
    public void 换屏通知的归属与触发器形状必须钉住()
    {
        var window = typeof(IWindow);

        Assert.IsNotNull(window.GetEvent(nameof(IWindow.CurrentDisplayChanged)),
            "『本窗口在哪块屏』是每窗口各一份的事实，通知也应当在窗口上。");
        Assert.IsNull(window.GetEvent("DisplayChanged"),
            "进程级的 DisplayChanged 仍不得回到窗口上（第 1 条已钉）。");
        Assert.IsNull(window.GetMethod("OnCurrentDisplayChanged"),
            "刻意**不提供**公开触发器：解析 + 去重的状态只该由 Core 持有，"
            + "桥接层自己构造载荷会绕过去重、给出与 GetCurrentDisplay() 不一致的答案。");

        // 载荷两个属性都必须非 null —— 语义见 CurrentDisplayChangedEventArgs 的类型注释。
        var args = new CurrentDisplayChangedEventArgs(Sample("D2"), Sample("D1"));
        Assert.AreEqual("D2", args.Display.Id);
        Assert.AreEqual("D1", args.Previous.Id);
        Assert.ThrowsExactly<ArgumentNullException>(() => new CurrentDisplayChangedEventArgs(null!, Sample("D1")));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CurrentDisplayChangedEventArgs(Sample("D2"), null!));
    }
}
