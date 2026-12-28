namespace MicroSugar.Mxui.PortalTheme;

/// <summary>
/// GTK3 / GTK4 桥共用的系统主题服务：通过 XDG Desktop Portal 把"系统当前是浅色还是深色"
/// 翻译给 Core 的 <see cref="SystemTheme"/> 值对象。
/// </summary>
/// <remarks>
/// <para>
/// 由应用启动时注册：<c>.UseSystemTheme&lt;SystemThemeProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.SystemTheme</c> 取用。
/// <b>漏写这一句的后果是 <see cref="ISystemThemeProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="ISystemThemeProvider.GetCurrentTheme"/> 恒为 <c>null</c></b> ——
/// 不会崩，但应用会以为这台机器读不到主题。
/// </para>
/// <para>
/// <b>为什么不是 <c>Mxui.GTK</c> / <c>Mxui.GTK4</c> 各自一份</b>：GTK 工具箱本身
/// 读不到系统颜色方案（<c>Gtk.Settings</c> 里的 <c>gtk-application-prefer-dark-theme</c>
/// 是<b>应用自设</b>，不是系统值）—— 两桥读系统主题用的是同一条通道（XDG portal），
/// 落点放在独立的 <c>Mxui.Dbus.SystemTheme</c> 工程里让两桥共用，与
/// <c>Mxui.Dbus.StatusNotifier</c>（两托盘桥共用同一份 StatusNotifierHost）是同一结构。
/// </para>
/// <para>
/// <b>无会话总线</b>（纯 Wayland 极简会话 / 老桌面）→
/// <see cref="StartWatching"/> 静默无通知、<see cref="GetCurrentTheme"/> 返回 <c>null</c>
///（"读不出"分支，<b>不</b>自动收敛 Light，见 <see cref="ISystemThemeProvider.GetCurrentTheme"/>
/// 的约定）。<b>不阻断应用启动</b> —— 与托盘的 Linux 姿态一致。
/// </para>
/// </remarks>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    /// <summary>
    /// 本桥确实提供主题能力，恒为 <c>true</c>。
    /// 这个位由 Core 的兜底实现报 <c>false</c>，用来区分"没接上"与"portal 读不出"
    ///（见 <see cref="ISystemThemeProvider.IsSupported"/>）。
    /// </summary>
    public bool IsSupported => true;

    /// <inheritdoc />
    public event EventHandler<ThemeChangedEventArgs>? Changed;

    /// <summary>
    /// 底层 portal 客户端：持有连接生命周期、信号订阅、ReadOne 调用。
    /// 本类只是把它对接到 <see cref="ISystemThemeProvider"/> 的同步契约。
    /// </summary>
    readonly PortalThemeClient _client = new();

    /// <summary>
    /// 监听中标志。<b>仅做幂等判定，不保证连接已建立</b> ——
    /// <see cref="StartWatching"/> 是 fire-and-forget，<see cref="PortalThemeClient.StartAsync"/>
    /// 异步完成；若其间调用 <see cref="GetCurrentTheme"/>，会拿到 <c>null</c>
    ///（"还没就绪"），这是契约允许的正常分支。
    /// </summary>
    bool _watching;
    private int _generation;
    private long _signalVersion;
    public bool LastSignalHasPreference { get; private set; }

    /// <summary>
    /// 构造时不订阅。理由与 WinForms / WinUI / Wasm 三桥逐字相同
    ///（<see cref="ISystemThemeProvider"/> 契约里"没人订阅不该占系统资源"那条）。
    /// </summary>
    public SystemThemeProvider() { }

    /// <summary>
    /// <see cref="GetCurrentTheme"/> 同步等待 portal 回复的上限。
    ///
    /// <para>
    /// <b>为什么必须有</b>：<see cref="ISystemThemeProvider.GetCurrentTheme"/> 是<b>同步</b> API，
    /// 而它要的值在 D-Bus 的另一头（<see cref="PortalThemeClient.ReadColorSchemeAsync"/>）。
    /// portal 进程"活着但不响应"时，那次往返会一直挂着，把调用线程一起冻住；
    /// 而它<b>可以从 UI 线程被调到</b> —— <c>MxuiApplication.SharedApplication.SystemTheme</c>
    /// 是同步公开 API（Core 的 <c>ThemeService</c> 只做转发），屏幕上没有任何异常可查。
    /// </para>
    ///
    /// <para>
    /// <b>取值依据</b>：同机到 portal 的一次往返是毫秒量级，250ms 留了两个数量级余量；
    /// 超时按"这一刻读不出"返回 <c>null</c>（与"portal 未连接"走<b>同一个</b>契约分支，
    /// <b>不</b>擅自收敛成 Light）。
    /// <b>怎么证伪</b>：量一次真机上"正常 portal 往返耗时"—— 若接近或超过这个上限，
    /// 说明太紧（会把本可读到的主题误报成"读不出"），需要放宽。
    /// </para>
    /// </summary>
    static readonly TimeSpan ReadTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// 每次现读 portal，<b>不缓存</b>（见 <see cref="ISystemThemeProvider.GetCurrentTheme"/>
    /// 的"每次调用都问平台"约定），但给这次现读一个时间上限（见 <see cref="ReadTimeout"/>）。
    ///
    /// <para>
    /// ⚠️ <b>不要改成"缓存上次结果"</b>：那与 <see cref="ISystemThemeProvider.GetCurrentTheme"/>
    /// 的契约直接冲突，而且有实打实的洞 —— <see cref="StartWatching"/> 由 Core 在<b>第一个订阅者
    /// 出现时</b>才调，没人订阅时没有推送通道，缓存会<b>无限期</b>地把过期值交出去。
    /// 本平台的"变了就知道"由 <see cref="Changed"/> 承担，不靠缓存。
    /// </para>
    ///
    /// <para>
    /// <b>无连接时返回 <c>null</c></b>：<see cref="StartWatching"/> 还没被调过、
    /// 或会话总线不存在 / portal 未运行 —— 都落到这个分支。
    /// 这与 <see cref="ISystemThemeProvider.GetCurrentTheme"/> 注释里
    /// "portal 未连接等能力分支"逐字对齐：让"读不出"保持可见，
    /// 需要必然有值的消费方写 <c>?? SystemTheme.Light</c>。
    /// </para>
    /// <para>
    /// <b>关于"无总线" vs "default"的区别</b>：portal 给出变体字符串 <c>"default"</c>
    ///（用户没表态）在读取端保留 null，由 GTK 工具箱基准或应用解析；
    /// 而<b>连接本身失败</b>是"读不出"，返回 <c>null</c> —— 两件事不混淆。
    /// </para>
    /// </summary>
    public SystemTheme? GetCurrentTheme()
    {
        var read = _client.ReadColorSchemeAsync();
        try
        {
            return read.Wait(ReadTimeout) ? Translate(read.GetAwaiter().GetResult()) : null;
        }
        catch
        {
            // ReadColorSchemeAsync 内部已把"读失败"吞成 null（含 portal 无响应、连接被掐）；
            // 这里兜的是它自身抛出的意外 —— 同样只能是"读不出"。
            return null;
        }
    }

    /// <summary>
    /// 异步建立会话总线连接并订阅 <c>SettingChanged</c>。
    /// <para>
    /// <b>不抛</b>：无会话总线 / portal 未运行 / 信号订阅失败都返回 false（在
    /// <see cref="PortalThemeClient.StartAsync"/> 内部已吞掉），不冒到这里。
    /// 这是<b>本平台没有变化通知能力时的如实回答</b>，与契约要求的"实现成空方法"
    /// 同一条姿态 —— <see cref="Changed"/> 永不触发，<see cref="GetCurrentTheme"/>
    /// 仍可现读（拿到 <c>null</c>）。
    /// </para>
    /// <para>
    /// <b>fire-and-forget</b>：本方法是同步 void，把 <see cref="PortalThemeClient.StartAsync"/>
    /// 丢到后台执行 —— 不阻塞调用方（Core 的 <c>ThemeService.SyncWatching</c> 在第一个订阅者出现时
    /// 调到这里，它本来就不该被 DBus 握手卡住）。
    /// </para>
    /// </summary>
    public void StartWatching()
    {
        if (_watching) return;
        _watching = true;
        var generation = ++_generation;
        _ = InitializeWatching(generation);
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        if (!_watching) return;
        _watching = false;
        _generation++;
        _ = _client.StopAsync();
    }

    /// <summary>
    /// portal 推送 <c>appearance/color-scheme</c> 变化时的回调。
    /// <para>
    /// <b>可能来自 DBus 任意线程</b>（<c>org.freedesktop.portal.Settings.SettingChanged</c>
    /// 是会话总线广播，Tmds.DBus 在工作线程派发），直接转发 <see cref="Changed"/> ——
    /// 与 <see cref="ISystemThemeProvider.Changed"/> 的"可能来自任意线程"约定一致。
    /// 要在 UI 上做事的订阅方走 <c>IMxuiDispatcher</c>。
    /// </para>
    /// </summary>
    void OnPortalChanged(string raw)
    {
        if (!_watching) return;
        if (raw is not ("default" or "prefer-light" or "prefer-dark")) return;
        System.Threading.Interlocked.Increment(ref _signalVersion);
        LastSignalHasPreference = raw != "default";
        Changed?.Invoke(this, new ThemeChangedEventArgs(Translate(raw) ?? SystemTheme.Light));
    }
    private async Task InitializeWatching(int generation)
    {
        if (!await _client.StartAsync(OnPortalChanged).ConfigureAwait(false)) return;
        var version = System.Threading.Interlocked.Read(ref _signalVersion);
        var raw = await _client.ReadColorSchemeAsync().ConfigureAwait(false);
        if (_watching && generation == _generation && version == System.Threading.Interlocked.Read(ref _signalVersion) && raw is not null) OnPortalChanged(raw);
    }

    /// <summary>
    /// portal 变体字符串 → <see cref="SystemTheme"/> 的语义翻译。
    /// </summary>
    /// <param name="raw">
    /// portal 返回的变体字符串：<c>"default"</c> / <c>"prefer-light"</c> / <c>"prefer-dark"</c>，
    /// 或 <c>null</c>（无连接 / 读失败 / 类型不符）。
    /// </param>
    /// <returns>
    /// <c>Light</c> / <c>Dark</c>；<b>未知值或 <c>null</c> → <c>null</c></b>
    ///（"读不出"分支，不擅自收敛，让消费方决定）。
    /// </returns>
    static SystemTheme? Translate(string? raw) => raw switch
    {
        "prefer-dark" => SystemTheme.Dark,
        "default" => null, // No preference; GTK may resolve the desktop toolkit baseline.
        "prefer-light" => SystemTheme.Light,
        _ => null,
    };
}
