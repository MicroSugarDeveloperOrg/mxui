namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 「系统剪切板」应用级服务（<see cref="IMxuiApplication.Clipboard"/>，一个
/// <see cref="IClipboardProvider"/>）的契约护栏。2026-09-29 立，与 Provider 一起落地。
///
/// <para>
/// 钉住六件事，每一条都是刻意的设计决定：
/// <list type="number">
/// <item><b>归属划分</b>：剪切板是<b>操作系统级的单一事实</b>（进程里只有一块），
/// 所以服务挂在 <see cref="IMxuiApplication"/> 上、与 <see cref="IMxuiApplication.Displays"/>
/// 同形 —— 用反射钉死，加一条"类型必须是接口"（平台要能换实现）。</item>
/// <item><b>单一入口</b>（2026-09-29 二次收敛）：虚拟对象那条旧入口
///（<c>Clipboard.Shared</c> + 八桥 Handler）已整体移除，<see cref="IClipboardProvider"/> 是唯一入口；
/// 用反射钉住"别长回来"。DrawControls 依赖的 <see cref="ITextClipboard"/> 由它直接实现。</item>
/// <item><b>服务永远非 <c>null</c></b>：没接上平台 ⇒ 读写返回 <c>false</c> / <c>null</c>，<b>不抛</b>；
/// 但 <see cref="IClipboardProvider.IsSupported"/> 必须如实为 <c>false</c>，
/// 好让调用方分清"没接上"和"剪切板是空的"（两者都读回 null）。</item>
/// <item><b>入参在 Core 侧拦截</b>：<c>SetTextAsync(null)</c> 恒为 <c>false</c>（契约语义），
/// 且<b>不得下发到平台</b>；<c>SetImageAsync(null)</c> 同理。</item>
/// <item><b>通知的生命周期由订阅者数量驱动</b>：第一个订阅者启动平台监听、最后一个退订停掉，
/// 且不重复启停；在平台接上之前订阅也必须安全。</item>
/// <item><b>能力位如实透传</b>：平台报不支持就说 <c>false</c>，Core 不替它"乐观"。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>本文件验不到的那件事</b>（与其它闸门测试一样必须说清）：八个桥各自的原生读写对不对
/// （单位、图片编解码、监听真的挂上了）—— 那只能靠各桥自己的探针实测。Core 的契约测试
/// 只能证明"装配、转发、降级、生命周期"这一半。
/// </para>
/// </summary>
[TestClass]
public class ClipboardProviderContractTests
{
    // 剪切板服务挂在应用实例上，而应用是进程级单例（SharedApplication）：
    // 每个测试前后都要把平台实现摘干净，否则"第一个订阅者"之类的计数断言
    // 会随测试执行顺序漂移（与 DisplayQueryContractTests 同一条理由）。
    MxuiApplication _app = default!;

    [TestInitialize]
    public void ResetBefore()
    {
        _app = TestAppContext.EnsureInitialized();
        _app.AttachClipboardProvider(null);
    }

    [TestCleanup]
    public void ResetAfter() => _app.AttachClipboardProvider(null);

    /// <summary>记录调用、可控返回的假平台。用来验 Core 侧的转发与生命周期，不碰任何原生 API。</summary>
    sealed class FakeClipboardProvider : IClipboardProvider
    {
        public int StartCount;
        public int StopCount;
        public int SetTextCalls;
        public int GetTextCalls;
        public int SetImageCalls;
        public int GetImageCalls;

        public string? TextToReturn { get; set; } = "来自平台";
        public bool SetTextResult { get; set; } = true;
        public ClipboardImage? ImageToReturn { get; set; }
        public bool SetImageResult { get; set; } = true;

        public bool IsSupported { get; set; } = true;
        public bool IsTextSupported { get; set; } = true;
        public bool IsImageSupported { get; set; } = true;
        public bool IsChangedNotificationSupported { get; set; } = true;

        public Task<bool> SetTextAsync(string? text)
        {
            SetTextCalls++;
            LastText = text;
            return Task.FromResult(SetTextResult);
        }

        public string? LastText { get; private set; }

        public Task<string?> GetTextAsync()
        {
            GetTextCalls++;
            return Task.FromResult(TextToReturn);
        }

        public Task<bool> SetImageAsync(ClipboardImage image)
        {
            SetImageCalls++;
            return Task.FromResult(SetImageResult);
        }

        public Task<ClipboardImage?> GetImageAsync()
        {
            GetImageCalls++;
            return Task.FromResult(ImageToReturn);
        }

        public void StartWatching() => StartCount++;
        public void StopWatching() => StopCount++;

        public event EventHandler? Changed;

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }

    static ClipboardImage SampleImage() => new(2, 1, new byte[8]);

    // ————————————————— 1. 归属划分（反射钉死） —————————————————

    [TestMethod]
    public void 剪切板服务的归属必须钉住_在应用上且类型是接口()
    {
        var app = typeof(IMxuiApplication);
        var clipboard = app.GetProperty(nameof(IMxuiApplication.Clipboard));

        Assert.IsNotNull(clipboard,
            "剪切板服务必须挂在应用上 —— 它是进程级单一事实，应用是进程里唯一的天然单例。");
        Assert.AreEqual(typeof(IClipboardProvider), clipboard!.PropertyType,
            "Clipboard 的类型必须是 IClipboardProvider，而不是某个具体类 —— 平台要能换实现。");

        // 反面：它不该长回某个虚拟视图上（那正是"借用 IVirtualView 拿 Handler"那条老路的形状）。
        Assert.IsNull(typeof(IWindow).GetProperty("Clipboard"),
            "剪切板不得挂在窗口上：它在进程里只有一块，与窗口数量无关。");
    }

    [TestMethod]
    public void 虚拟对象入口必须保持移除状态()
    {
        // 2026-09-29 二次收敛：应用级 Provider 证明可用后，虚拟对象那条入口
        //（IClipboard / IClipboardPresenter / Clipboard.Shared / 八桥 ClipboardHandler）已整体移除。
        // 这条断言把"移除"钉在代码里 —— 那套形状要是长回来，就是一次没有经过拍板的倒退。
        var controls = typeof(IView).Assembly;
        Assert.IsNull(controls.GetType("MicroSugar.Mxui.Clipboard"),
            "Clipboard 虚拟对象单例不得复活：app.Clipboard 是唯一入口。");
        Assert.IsNull(controls.GetType("MicroSugar.Mxui.IClipboard"),
            "IClipboard 契约不得复活。");
        Assert.IsNull(controls.GetType("MicroSugar.Mxui.IClipboardPresenter"),
            "IClipboardPresenter 契约不得复活。");

        // 仍然要钉：DrawControls 依赖的文本契约由应用级 Provider 直接满足 ——
        // app.Clipboard 可以直接喂给 drawingScene.TextClipboard。
        Assert.IsTrue(typeof(ITextClipboard).IsAssignableFrom(typeof(IClipboardProvider)),
            "IClipboardProvider 必须继承 ITextClipboard —— 否则它没法替代现有的文本消费点。");
    }

    // ————————————————— 2. 服务的兜底 —————————————————

    [TestMethod]
    public async Task 没接上平台时_读写必须静默降级且_is_supported_为_false()
    {
        _app.AttachClipboardProvider(null);

        var clipboard = _app.Clipboard;

        Assert.IsNotNull(clipboard, "服务本身必须永远非 null —— 否则调用点会炸 NRE。");
        Assert.IsFalse(clipboard.IsSupported, "没接上平台时 IsSupported 必须为 false。");
        Assert.IsFalse(clipboard.IsTextSupported);
        Assert.IsFalse(clipboard.IsImageSupported);
        Assert.IsFalse(clipboard.IsChangedNotificationSupported);

        Assert.IsFalse(await clipboard.SetTextAsync("x"), "写应返回 false 而不是抛。");
        Assert.IsNull(await clipboard.GetTextAsync(), "读应返回 null 而不是抛。");
        Assert.IsFalse(await clipboard.SetImageAsync(SampleImage()));
        Assert.IsNull(await clipboard.GetImageAsync());
    }

    [TestMethod]
    public async Task 接上平台后_读写必须原样透传()
    {
        var provider = new FakeClipboardProvider { TextToReturn = "平台的文本" };
        _app.AttachClipboardProvider(provider);

        Assert.IsTrue(_app.Clipboard.IsSupported);

        Assert.IsTrue(await _app.Clipboard.SetTextAsync("写下去"));
        Assert.AreEqual("写下去", provider.LastText, "文本必须原样交给平台 —— Core 不做任何加工。");
        Assert.AreEqual(1, provider.SetTextCalls);

        Assert.AreEqual("平台的文本", await _app.Clipboard.GetTextAsync());
        Assert.AreEqual(1, provider.GetTextCalls);

        var image = SampleImage();
        Assert.IsTrue(await _app.Clipboard.SetImageAsync(image));
        Assert.AreEqual(1, provider.SetImageCalls);
        Assert.IsNull(await _app.Clipboard.GetImageAsync(), "平台返回 null 时如实给出 null（不编一个空位图）。");
        Assert.AreEqual(1, provider.GetImageCalls);
    }

    [TestMethod]
    public async Task 平台的失败必须如实上报_不得被_core_改写成成功()
    {
        // 契约："绝不抛"是底线，但"写失败"仍然要如实是 false —— 把 false 吞成 true
        // 会让调用方以为复制成功了（Linux 系剪贴板在内容所有者退出后就是这个下场）。
        var provider = new FakeClipboardProvider { SetTextResult = false, SetImageResult = false };
        _app.AttachClipboardProvider(provider);

        Assert.IsFalse(await _app.Clipboard.SetTextAsync("x"));
        Assert.IsFalse(await _app.Clipboard.SetImageAsync(SampleImage()));
    }

    // ————————————————— 3. 入参拦截 —————————————————

    [TestMethod]
    public async Task 写_null_文本必须在_core_侧挡掉_不下发到平台()
    {
        var provider = new FakeClipboardProvider();
        _app.AttachClipboardProvider(provider);

        // 契约语义：不接受 null 写（清空语义未进契约）。挡在 Core 侧，
        // 八个桥就不必各判一次 —— 这正是"服务层承担与平台无关的策略"的分工。
        Assert.IsFalse(await _app.Clipboard.SetTextAsync(null));
        Assert.AreEqual(0, provider.SetTextCalls, "null 不得进入 IClipboardProvider。");
    }

    [TestMethod]
    public async Task 写_null_位图必须在_core_侧挡掉_不下发到平台()
    {
        var provider = new FakeClipboardProvider();
        _app.AttachClipboardProvider(provider);

        Assert.IsFalse(await _app.Clipboard.SetImageAsync(null!));
        Assert.AreEqual(0, provider.SetImageCalls, "null 位图不得进入 IClipboardProvider。");
    }

    // ————————————————— 4. 能力位透传 —————————————————

    [TestMethod]
    public async Task 能力位必须如实透传_不得由_core_乐观估计()
    {
        // 现实例子：Android v1 没有干净的图片剪切路径 ⇒ IsImageSupported 必须是 false，
        // 调用方据此把菜单项置灰，而不是写下去撞一个 false。
        var provider = new FakeClipboardProvider
        {
            IsImageSupported = false,
            IsChangedNotificationSupported = false,
        };
        _app.AttachClipboardProvider(provider);

        Assert.IsTrue(_app.Clipboard.IsTextSupported);
        Assert.IsFalse(_app.Clipboard.IsImageSupported, "平台说不支持就必须是 false。");
        Assert.IsFalse(_app.Clipboard.IsChangedNotificationSupported);
        Assert.IsTrue(_app.Clipboard.IsSupported, "IsSupported 说的是『平台接上了』，与单项能力无关。");

        // 能力位为 false 时操作仍要安全（返回中性值），不能抛。
        Assert.IsNull(await _app.Clipboard.GetImageAsync());
    }

    [TestMethod]
    public void 摘掉平台后必须回到不支持状态()
    {
        _app.AttachClipboardProvider(new FakeClipboardProvider());
        Assert.IsTrue(_app.Clipboard.IsSupported);

        _app.AttachClipboardProvider(null);

        Assert.IsFalse(_app.Clipboard.IsSupported);
        Assert.IsFalse(_app.Clipboard.IsTextSupported);
    }

    // ————————————————— 5. 通知的生命周期由订阅者数量驱动 —————————————————

    [TestMethod]
    public void 第一个订阅者到来时必须启动平台监听_最后一个退订时必须停掉()
    {
        var provider = new FakeClipboardProvider();
        _app.AttachClipboardProvider(provider);

        Assert.AreEqual(0, provider.StartCount, "没人订阅时不该启动平台监听（监听器是有成本的）。");

        EventHandler first = (_, _) => { };
        EventHandler second = (_, _) => { };

        _app.Clipboard.Changed += first;
        Assert.AreEqual(1, provider.StartCount, "第一个订阅者触发一次 StartWatching。");

        _app.Clipboard.Changed += second;
        Assert.AreEqual(1, provider.StartCount, "第二个订阅者不得重复启动。");

        _app.Clipboard.Changed -= first;
        Assert.AreEqual(0, provider.StopCount, "还有订阅者时不得停掉监听。");

        _app.Clipboard.Changed -= second;
        Assert.AreEqual(1, provider.StopCount, "最后一个订阅者退订才停掉监听。");
    }

    [TestMethod]
    public void 在平台接上之前订阅也必须安全_接上后补启动监听()
    {
        var provider = new FakeClipboardProvider();
        EventHandler handler = (_, _) => { };

        // 顺序倒过来是**正常**的：应用可能在 Build() 之前就订阅。
        _app.Clipboard.Changed += handler;
        Assert.AreEqual(0, provider.StartCount, "还没接上平台，无处可启动 —— 但也不能抛。");

        _app.AttachClipboardProvider(provider);
        Assert.AreEqual(1, provider.StartCount, "接上平台时必须补上那次启动，否则订阅者永远收不到通知。");

        _app.Clipboard.Changed -= handler;
        Assert.AreEqual(1, provider.StopCount);
    }

    [TestMethod]
    public void 平台报出变化时必须转发给进程级订阅者()
    {
        var provider = new FakeClipboardProvider();
        _app.AttachClipboardProvider(provider);

        var received = 0;
        EventHandler handler = (_, _) => received++;
        _app.Clipboard.Changed += handler;

        try
        {
            provider.Raise();
            Assert.AreEqual(1, received);
            provider.Raise();
            Assert.AreEqual(2, received, "每一次平台回调都要转发（粒度无保证是平台的事，Core 不合并）。");
        }
        finally
        {
            _app.Clipboard.Changed -= handler;
        }
    }

    [TestMethod]
    public void 换掉平台时旧平台必须停掉监听且不再转发()
    {
        var old = new FakeClipboardProvider();
        var fresh = new FakeClipboardProvider();

        _app.AttachClipboardProvider(old);
        var received = 0;
        EventHandler handler = (_, _) => received++;
        _app.Clipboard.Changed += handler;

        try
        {
            _app.AttachClipboardProvider(fresh);
            Assert.AreEqual(1, old.StopCount, "换平台时旧的必须停掉监听（否则监听器泄漏）。");
            Assert.AreEqual(1, fresh.StartCount, "新平台必须立刻开始监听，因为订阅者还在。");

            old.Raise();
            Assert.AreEqual(0, received, "已摘掉的平台的回调不得再转发给订阅者。");

            fresh.Raise();
            Assert.AreEqual(1, received, "新平台的回调必须转发。");
        }
        finally
        {
            _app.Clipboard.Changed -= handler;
        }
    }

    // ————————————————— 6. 经 ApplicationBuilder 的装配通道 —————————————————

    [TestMethod]
    public async Task 经_ApplicationBuilder_注册的剪切板必须到达应用()
    {
        // 与能力注册表那条同款断言：示例里只证明它编译得过，这里证明它真的接上了。
        var provider = new FakeClipboardProvider();
        var previous = MxuiApplication.SharedApplication;

        try
        {
            var app = TestAppContext.CreateBuilder()
                .UseClipboard(() => provider)
                .Build();

            // app.Clipboard 是 Core 的包装服务（不是 provider 本身）—— 所以验的是"注册真的生效了"：
            // IsSupported 变 true，且调用真的到达那个实例。
            Assert.IsTrue(app.Clipboard.IsSupported,
                "UseClipboard 注册的实现必须经 Build() 到达应用，否则会降级成『不支持』。");
            Assert.IsTrue(await app.Clipboard.SetTextAsync("经装配通道"));
            Assert.AreEqual("经装配通道", provider.LastText,
                "注册的实例必须真的在接收调用（而不是被某层空实现挡掉）。");
        }
        finally
        {
            // Build() 会把结果赋给进程级单例，用完还回去。
            MxuiApplication.SharedApplication = previous;
        }
    }

    [TestMethod]
    public void 不注册_UseClipboard_时必须降级而不是抛()
    {
        var previous = MxuiApplication.SharedApplication;

        try
        {
            TestAppContext.CreateBuilder().Build();

            Assert.IsFalse(MxuiApplication.SharedApplication.Clipboard.IsSupported,
                "没注册 = 平台没这个概念，是正常分支 —— 不能抛（与 UseDisplays 同一条）。");
        }
        finally
        {
            MxuiApplication.SharedApplication = previous;
        }
    }
}
