namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.Displays"/> 上的那个屏幕服务：
/// 一个 <see cref="IDisplayProvider"/>，内部 optionally 包着桥接层实现的
/// <see cref="IDisplayProvider"/>。
///
/// <para>
/// <b>为什么它不是"桥接层实例本身"</b>：有几件事是<b>与平台无关的策略</b>，
/// 放在这里实现一次，八个桥接层就都不用各写一遍：
/// <list type="bullet">
/// <item><b>兜底</b>：没接上平台（还没 <c>Build()</c>、或没 <c>UseDisplays</c>）时
/// 返回空列表 / <c>null</c> 而不是 <c>null</c> 引用本身 —— 调用点不用写 <c>?.</c>，
/// 也不会在"忘了装配"这种最常见的误用上炸 <c>NullReferenceException</c>。</item>
/// <item><b>非法坐标拦截</b>：<c>NaN</c> / <c>Infinity</c> 在这里挡掉，不下发给平台。</item>
/// <item><b>监听器生命周期</b>：按订阅者数量 0↔1 驱动
/// <see cref="IDisplayProvider.StartWatching"/> / <see cref="StopWatching"/>，
/// 且换平台实现时把旧的停掉。</item>
/// </list>
/// 换句话说：<b>桥接层负责"怎么问操作系统"，这里负责"什么时候问、问不到怎么办"</b>。
/// 两者都实现同一个 <see cref="IDisplayProvider"/>，是组合而非重复。
/// </para>
///
/// <para>
/// <b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.Displays"/> 拿到它，
/// 且只按 <see cref="IDisplayProvider"/> 使用。构造与
/// <see cref="Attach"/> 都只在 <c>ApplicationBuilder.Build()</c> 里发生。
/// </para>
/// </summary>
internal sealed class DisplayService : IDisplayProvider
{
    // 显示器变化通知经常来自非 UI 线程（拔插显示器），所以这把锁是必需的；
    // 跨线程可见的状态只有下面四个字段。
    readonly object _gate = new();

    IDisplayProvider? _provider;
    EventHandler<DisplayChangedEventArgs>? _changed;

    /// <summary>是否已经让当前平台实现处于"监听中"。</summary>
    bool _watching;
    long _watchVersion;
    EventHandler<DisplayChangedEventArgs>? _forward;

    /// <summary>应用有没有显式调用过 <see cref="StartWatching"/>（与订阅者数量是两条独立的理由）。</summary>
    bool _explicitWatching;
    bool _listeningEnabled = true;

    // 应用结束时，即使仍有订阅者也必须释放原生监听；保留订阅，允许再次运行时恢复。
    internal void SetListeningEnabled(bool enabled)
    {
        lock (_gate) _listeningEnabled = enabled;
        SyncWatching();
    }

    /// <inheritdoc />
    public bool IsSupported
    {
        get { lock (_gate) return _provider is not null; }
    }

    /// <inheritdoc />
    public IReadOnlyList<Display> GetAllDisplays()
    {
        IDisplayProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.GetAllDisplays() ?? Array.Empty<Display>();
    }

    /// <inheritdoc />
    public Display? FromPoint(double logicalX, double logicalY)
    {
        if (double.IsNaN(logicalX) || double.IsInfinity(logicalX) ||
            double.IsNaN(logicalY) || double.IsInfinity(logicalY))
            return null;

        IDisplayProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.FromPoint(logicalX, logicalY);
    }

    /// <inheritdoc />
    public event EventHandler<DisplayChangedEventArgs>? Changed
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
    /// 传 <c>null</c> 表示"本平台没有屏幕能力"（回到 <see cref="IsSupported"/> 为 <c>false</c>）。
    ///
    /// <para>
    /// 已有订阅者时换实现是被支持的：旧的会先被停掉监听并退订，新的立刻接上并按需启动 ——
    /// 订阅者不会掉线，也不需要重新订阅。
    /// </para>
    /// </summary>
    internal void Attach(IDisplayProvider? provider)
    {
        IDisplayProvider? previous;
        bool wasWatching;
        EventHandler<DisplayChangedEventArgs>? previousHandler;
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
            // 先退订再停监听：StopWatching 期间即使平台还回头调一次也不会漏进来。
            try { previous.Changed -= previousHandler; }
            finally { previous.StopWatching(); }
        }


        // 订阅者可能比平台先到 —— 这时候补上那次 StartWatching。
        SyncWatching();
    }

    void OnProviderChanged(long version, DisplayChangedEventArgs e)
    {
        lock (_gate)
            if (!_listeningEnabled || !_watching || version != _watchVersion) return;

        EventHandler<DisplayChangedEventArgs>? handler;
        lock (_gate) handler = _changed;

        handler?.Invoke(this, e);
    }

    /// <summary>
    /// 把"该不该监听"这件事收敛到一处判断：有人在订阅、或应用显式要求 ⇒ 监听。
    /// 平台实现还没挂上时什么都不做（等 <see cref="Attach"/> 再调一次），
    /// 这样"先订阅、后 Build()"这个常见顺序不会把启动机会丢掉。
    /// </summary>
    void SyncWatching()
    {
        IDisplayProvider? toStart = null;
        IDisplayProvider? toStop = null;
        EventHandler<DisplayChangedEventArgs>? startHandler = null, stopHandler = null;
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
                // 让状态回到"没在监听"，下次订阅还有机会重试。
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
