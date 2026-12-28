namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「系统主题感知」平台服务通道的<b>框架侧契约</b>回归护栏。
///
/// <para>
/// 锁的核心命题（全部是 <see cref="ThemeService"/> 这个 Core 包装层的策略，
/// 平台桥只是它的下挂实现）：
/// <list type="bullet">
/// <item><b>兜底</b>：没接上平台（还没 <c>Build()</c>、或没 <c>UseSystemTheme</c>）时
/// 查询返回 <c>null</c>、订阅不炸 —— "忘了装配"绝不能表现为 NullReferenceException。</item>
/// <item><b>转发</b>：平台的读数与变化事件如实到达应用侧，事件参数携带新值。</item>
/// <item><b>监听器生命周期</b>：按订阅者数量 0↔1 驱动平台的
/// <see cref="ISystemThemeProvider.StartWatching"/> / <see cref="ISystemThemeProvider.StopWatching"/>，
/// 多订阅者不重复启动、全退订必须停、换实现不停老监听。</item>
/// </list>
/// </para>
///
/// <para>
/// 与 <see cref="DisplayService"/> 系测试的分工相同：这里锁的是策略层；
/// "各平台真的读到了系统主题"属于桥接代码评审与实机验证，
///不在本文件范围内。
/// </para>
/// </summary>
[TestClass]
public class ThemeChangeContractTests
{
    /// <summary>记录启停调用次数、可手动触发事件的假平台实现。</summary>
    sealed class FakeThemeProvider : ISystemThemeProvider
    {
        public bool IsSupported => true;
        public SystemTheme? Current { get; set; } = SystemTheme.Light;
        public int StartCount;
        public int StopCount;

        public SystemTheme? GetCurrentTheme() => Current;
        public void StartWatching() => StartCount++;
        public void StopWatching() => StopCount++;

        public event EventHandler<ThemeChangedEventArgs>? Changed;

        public void Emit(SystemTheme theme) => Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }

    // —— 1. 兜底 ——

    [TestMethod]
    public void 未挂平台实现时查询为null且订阅不炸()
    {
        var service = new ThemeService();

        Assert.IsFalse(service.IsSupported, "没 Attach 过必须报'没接上'");
        Assert.IsNull(service.GetCurrentTheme(), "没接上时读数是 null，不是 Light —— 两个事实不能混");

        SystemTheme? received = null;
        EventHandler<ThemeChangedEventArgs> handler = (_, e) => received = e.NewTheme;
        service.Changed += handler;   // 不抛即通过：订阅一个永远不会有事件的主题服务是合法的
        service.Changed -= handler;
        Assert.IsNull(received);
    }

    [TestMethod]
    public void 挂上平台后查询与IsSupported如实转发()
    {
        var service = new ThemeService();
        var provider = new FakeThemeProvider { Current = SystemTheme.Dark };
        service.Attach(provider);

        Assert.IsTrue(service.IsSupported);
        Assert.AreEqual(SystemTheme.Dark, service.GetCurrentTheme());

        provider.Current = null;
        Assert.IsNull(service.GetCurrentTheme(), "平台读不出时如实转发 null，不擅自收敛");
    }

    // —— 2. 事件转发 ——

    [TestMethod]
    public void 平台事件必须携带新主题并到达订阅方()
    {
        var service = new ThemeService();
        var provider = new FakeThemeProvider();
        service.Attach(provider);

        SystemTheme? received = null;
        service.Changed += (_, e) => received = e.NewTheme;

        provider.Emit(SystemTheme.Dark);

        Assert.AreEqual(SystemTheme.Dark, received, "事件参数必须携带新值（省一次查询往返的契约）");
    }

    // —— 3. 监听器生命周期 ——

    [TestMethod]
    public void 订阅者数量必须驱动平台监听器启停()
    {
        var service = new ThemeService();
        var provider = new FakeThemeProvider();
        service.Attach(provider);

        EventHandler<ThemeChangedEventArgs> h1 = (_, _) => { };
        EventHandler<ThemeChangedEventArgs> h2 = (_, _) => { };

        service.Changed += h1;
        Assert.AreEqual(1, provider.StartCount, "第一个订阅者出现 → 启动监听");

        service.Changed += h2;
        Assert.AreEqual(1, provider.StartCount, "多订阅者不得重复启动");

        service.Changed -= h1;
        Assert.AreEqual(0, provider.StopCount, "还有订阅者在，监听必须保持");

        service.Changed -= h2;
        Assert.AreEqual(1, provider.StopCount, "最后一个订阅者退订 → 必须停掉监听");
    }

    [TestMethod]
    public void 显式StartWatching与订阅是两条独立的理由()
    {
        var service = new ThemeService();
        var provider = new FakeThemeProvider();
        service.Attach(provider);

        service.StartWatching();
        Assert.AreEqual(1, provider.StartCount, "无人订阅也可以显式要求监听");

        var handler = new EventHandler<ThemeChangedEventArgs>((_, _) => { });
        service.Changed += handler;
        Assert.AreEqual(1, provider.StartCount, "已监听时新订阅不得重复启动");

        service.Changed -= handler;
        Assert.AreEqual(0, provider.StopCount, "显式要求仍在，退订不能停");

        service.StopWatching();
        Assert.AreEqual(1, provider.StopCount, "显式要求撤销 → 停");
    }

    [TestMethod]
    public void 先订阅后挂平台不得丢启动机会()
    {
        var service = new ThemeService();
        var provider = new FakeThemeProvider();

        var handler = new EventHandler<ThemeChangedEventArgs>((_, _) => { });
        service.Changed += handler;   // 订阅者比平台先到
        Assert.AreEqual(0, provider.StartCount);

        service.Attach(provider);
        Assert.AreEqual(1, provider.StartCount, "Attach 时必须补上那次 StartWatching");
    }

    [TestMethod]
    public void 换平台实现时旧监听必须停且订阅者不掉线()
    {
        var service = new ThemeService();
        var first = new FakeThemeProvider();
        var second = new FakeThemeProvider();

        var handler = new EventHandler<ThemeChangedEventArgs>((_, _) => { });
        service.Changed += handler;
        service.Attach(first);
        service.Attach(second);

        Assert.AreEqual(1, first.StopCount, "旧实现的监听必须停掉");
        Assert.AreEqual(1, second.StartCount, "新实现立刻按需接上");

        SystemTheme? received = null;
        service.Changed += (_, e) => received = e.NewTheme;   // 订阅者不需要重新订阅
        first.Emit(SystemTheme.Dark);
        Assert.IsNull(received, "旧实现的事件不得再穿透");

        second.Emit(SystemTheme.Light);
        Assert.AreEqual(SystemTheme.Light, received, "新实现的事件正常到达");
    }
}
