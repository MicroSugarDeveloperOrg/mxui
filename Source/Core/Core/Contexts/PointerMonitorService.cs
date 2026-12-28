using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.PointerMonitor"/> 上的那个全局指针监控服务：
/// 一个 <see cref="IPointerMonitorProvider"/>，内部 optionally 包着桥接层实现的
/// <see cref="IPointerMonitorProvider"/>。
///
/// <para>
/// 职责划分与 <see cref="ThemeService"/> / <see cref="DisplayService"/> 逐条相同：
/// <b>桥接层负责"怎么问操作系统"，这里负责"什么时候问、问不到怎么办、问到的给谁"</b> ——
/// <list type="bullet">
/// <item><b>兜底</b>：没接上平台时 <see cref="Poll"/> 返回 <c>null</c> 而不是炸
/// NullReferenceException；<see cref="IsSupported"/> 表达"没接上"，
/// <see cref="Mode"/> 表达"接上了能做到什么"。</item>
/// <item><b>监听器生命周期</b>：按订阅者数量 0↔1 驱动
/// <see cref="IPointerMonitorProvider.StartWatching"/> / <see cref="StopWatching"/>，
/// 且换平台实现时把旧的停掉；应用显式调 <see cref="StartWatching"/> 也走同一条收敛。</item>
/// <item><b>喂给快照服务</b>：把上报来的快照写进 <see cref="PointerStateService"/>
///（<see cref="PointerStateService.UpdateFromMonitor"/>）—— 桥接层不碰这一层，
/// 免得八个桥各接一遍。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.PointerMonitor"/> 拿到它。
/// 构造与 <see cref="Attach"/> 都只在 <c>ApplicationBuilder.Build()</c> 里发生。
/// </para>
/// </summary>
internal sealed class PointerMonitorService : IPointerMonitorProvider
{
    // 指针变化通知可能来自非 UI 线程（轮询定时器在线程池上跑），
    // 所以这把锁是必需的；跨线程可见的状态只有下面四个字段。
    readonly object _gate = new();

    // 快照的落脚点：本服务收到的每一条全局读数都喂给它。
    readonly PointerStateService _state;

    IPointerMonitorProvider? _provider;
    EventHandler<PointerStateChangedEventArgs>? _changed;

    /// <summary>是否已经让当前平台实现处于"监控中"。</summary>
    bool _watching;
    long _watchVersion;
    EventHandler<PointerStateChangedEventArgs>? _forward;

    /// <summary>应用有没有显式调用过 <see cref="StartWatching"/>（与订阅者数量是两条独立的理由）。</summary>
    bool _explicitWatching;
    bool _listeningEnabled = true;

    // 应用结束时，即使仍有订阅者也必须释放原生监听；保留订阅，允许再次运行时恢复。
    internal void SetListeningEnabled(bool enabled)
    {
        lock (_gate) _listeningEnabled = enabled;
        SyncWatching();
    }

    internal PointerMonitorService(PointerStateService state) => _state = state;

    /// <summary>
    /// 宿主有没有挂上平台实现 —— 与 <see cref="ISystemThemeProvider.IsSupported"/> 同义。
    ///
    /// <para>
    /// <b>注意它与"本平台能不能做"是两件事</b>：这一位只说"注册了没"。
    /// 注册了但平台结构上做不到（iOS / Android / Wayland / GTK3）时这一位是 <c>true</c>、
    /// 而 <see cref="Mode"/> 是 <see cref="PointerMonitorMode.None"/>。
    /// 两者合起来才能分清"忘了写 UsePointerMonitor"与"本平台确实不行"。
    /// </para>
    /// </summary>
    public bool IsSupported
    {
        get { lock (_gate) return _provider is not null; }
    }

    /// <inheritdoc />
    public PointerMonitorMode Mode
    {
        get
        {
            IPointerMonitorProvider? provider;
            lock (_gate) provider = _provider;
            return provider?.Mode ?? PointerMonitorMode.None;
        }
    }

    /// <summary>
    /// 读一次当前的全局指针状态，并把它喂给 <see cref="PointerStateService"/>。
    ///
    /// <para>
    /// <b>只读不发事件</b>：<see cref="Changed"/> 表达"平台主动发现变化了"，
    /// 而这里只是消费方主动要一份快照 —— 混在一起会让"我调了一次 Poll"
    /// 变成"所有订阅者都被叫醒"，语义上说不通。
    /// </para>
    /// </summary>
    public PointerState? Poll()
    {
        IPointerMonitorProvider? provider;
        lock (_gate) provider = _provider;

        var sampled = provider?.Poll();
        if (sampled is null) return null;

        // 落库并拿回落库后的那一份（已盖 Source=Poll 戳）再返回 ——
        // 于是调用方从 Poll() 拿到的 Source，与随后读 PointerStateService.Current 得到的一致。
        return _state.UpdateFromMonitor(sampled);
    }

    /// <summary>
    /// 查询某个鼠标按钮此刻是否按着 —— 纯转发，不落库。
    ///
    /// <para>
    /// <b>为什么不像 <see cref="Poll"/> 那样喂 <see cref="PointerStateService"/></b>：
    /// <see cref="Poll"/> 拿的是"整份快照"，落库是为了让
    /// <see cref="PointerStateService.Current"/> 保持最新；而本方法只回答"这一个键的是非"，
    /// 手里根本没有一份完整快照可落 —— 硬造一份（只填 Buttons、位置留空）会把
    /// <see cref="PointerStateService"/> 里那份好数据覆盖成一个残废值，
    /// 这正是"用默认值冒充"那类错误的另一种写法。查询就只是查询。
    /// </para>
    ///
    /// <para>
    /// 没接上平台实现时返回 <c>false</c>（不抛）—— 与
    /// <see cref="KeyboardService.IsKeyDown"/> 的兜底逐条同形。
    /// </para>
    /// </summary>
    /// <param name="button">要查询的按钮。</param>
    /// <returns>此刻按着为 <c>true</c>；没按、或本平台查不出来为 <c>false</c>。</returns>
    public bool IsPointerDown(MouseButton button)
    {
        IPointerMonitorProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.IsPointerDown(button) ?? false;
    }

    /// <inheritdoc />
    public event EventHandler<PointerStateChangedEventArgs>? Changed
    {
        add
        {
            lock (_gate) _changed += value;
            SyncWatching();
        }
        remove
        {
            lock (_gate) _changed -= value;
            SyncWatching();
        }
    }

    /// <inheritdoc />
    public void StartWatching()
    {
        lock (_gate) _explicitWatching = true;
        SyncWatching();
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        lock (_gate) _explicitWatching = false;
        SyncWatching();
    }

    /// <summary>
    /// 由 <c>ApplicationBuilder.Build()</c> 挂上 / 摘下桥接层的实现。
    /// 传 <c>null</c> 表示"宿主没注册指针监控能力"。已有订阅者时换实现同样被支持
    ///（订阅者不掉线，语义见 <see cref="DisplayService.Attach"/>）。
    /// </summary>
    internal void Attach(IPointerMonitorProvider? provider)
    {
        IPointerMonitorProvider? previous;
        bool wasWatching;
        EventHandler<PointerStateChangedEventArgs>? previousHandler;
        lock (_gate)
        {
            previous = _provider;
            if (ReferenceEquals(previous, provider)) return;

            _provider = provider;
            wasWatching = _watching;
            previousHandler = _forward;
            _forward = null;
            ++_watchVersion;
            _watching = false;
        }

        if (previous is not null && wasWatching)
        {
            // 先退订再停监控：StopWatching 期间即使平台还回头调一次也不会漏进来。
            try { previous.Changed -= previousHandler; }
            finally { previous.StopWatching(); }
        }


        // 订阅者可能比平台先到 —— 这时候补上那次 StartWatching。
        SyncWatching();
    }

    void OnProviderChanged(long version, PointerStateChangedEventArgs e)
    {
        lock (_gate)
            if (!_listeningEnabled || !_watching || version != _watchVersion) return;

        // 先落库再分发：订阅者回调里立刻读 Current 也该看到新值。
        // UpdateFromMonitor 返回落库后的那一份（已盖 Source=Poll 戳），
        // 用它分发，订阅者看到的 Source 就与 Current 一致 —— 同一份快照
        // 在两条出口上报出不同的来源，是最容易让消费方踩坑的一类不一致。
        var state = e.State is null ? null : _state.UpdateFromMonitor(e.State);

        EventHandler<PointerStateChangedEventArgs>? handler;
        lock (_gate) handler = _changed;

        handler?.Invoke(this, state is null ? e : new PointerStateChangedEventArgs(state));
    }

    /// <summary>
    /// 把"该不该监控"收敛到一处：有人在订阅、或应用显式要求 ⇒ 监控。
    /// 平台实现还没挂上时什么都不做（等 <see cref="Attach"/> 再调一次）。
    /// </summary>
    void SyncWatching()
    {
        IPointerMonitorProvider? toStart = null;
        IPointerMonitorProvider? toStop = null;
        EventHandler<PointerStateChangedEventArgs>? startHandler = null, stopHandler = null;
        long startVersion = 0;

        lock (_gate)
        {
            var shouldWatch = _listeningEnabled && (_explicitWatching || _changed is not null);

            if (shouldWatch && !_watching && _provider is not null)
            {
                _watching = true;
                toStart = _provider;
                startVersion = ++_watchVersion;
                var version = startVersion;
                startHandler = _forward = (_, args) => OnProviderChanged(version, args);
            }
            else if (!shouldWatch && _watching)
            {
                _watching = false;
                toStop = _provider;
                stopHandler = _forward;
                _forward = null;
                ++_watchVersion;
            }
        }

        // 平台回调可能来自任意线程，所以一律在锁外调用。
        if (toStop is not null)
        {
            try { toStop.Changed -= stopHandler; }
            finally { toStop.StopWatching(); }
        }

        if (toStart is not null)
        {
            try
            {
                toStart.Changed += startHandler;
                toStart.StartWatching();
                // 原生启动可能同步回调，回调里也可能终止本服务。
                bool active;
                lock (_gate) active = _listeningEnabled && _watching && _watchVersion == startVersion;
                if (!active)
                {
                    try { toStart.Changed -= startHandler; }
                    finally { toStart.StopWatching(); }
                }
            }
            catch
            {
                // 让状态回到"没在监控"，下次订阅还有机会重试。
                // 不吞异常 —— 桥接层在 StartWatching 里炸掉是缺陷，该暴露。
                lock (_gate)
                {
                    if (_watchVersion == startVersion)
                    {
                        _watching = false;
                        _forward = null;
                        ++_watchVersion;
                    }
                }
                try { toStart.Changed -= startHandler; } catch { }
                try { toStart.StopWatching(); } catch { }
                throw;
            }
        }
    }
}
