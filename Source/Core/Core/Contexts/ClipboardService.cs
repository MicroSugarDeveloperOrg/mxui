namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.Clipboard"/> 上的那个剪切板服务：
/// 一个 <see cref="IClipboardProvider"/>，内部 optionally 包着桥接层实现的
/// <see cref="IClipboardProvider"/>。
///
/// <para>
/// <b>为什么它不是"桥接层实例本身"</b>：有几件事是<b>与平台无关的策略</b>，
/// 放在这里实现一次，八个桥接层就都不用各写一遍：
/// <list type="bullet">
/// <item><b>兜底</b>：没接上平台（还没 <c>Build()</c>、或没 <c>UseClipboard</c>）时
/// 返回 <c>false</c> / <c>null</c> 而不是 <c>null</c> 引用本身 —— 调用点不用写 <c>?.</c>，
/// 也不会在"忘了装配"这种最常见的误用上炸 <c>NullReferenceException</c>。</item>
/// <item><b>入参拦截</b>：<c>SetTextAsync(null)</c> 恒为 <c>false</c>（这是契约里写明的语义），
/// 在这里挡掉，八个桥不必各判一次。</item>
/// <item><b>监听器生命周期</b>：按订阅者数量 0↔1 驱动
/// <see cref="IClipboardProvider.StartWatching"/> / <see cref="StopWatching"/>，
/// 且换平台实现时把旧的停掉。</item>
/// </list>
/// 换句话说：<b>桥接层负责"怎么问操作系统"，这里负责"什么时候问、问不到怎么办"</b>。
/// 两者都实现同一个 <see cref="IClipboardProvider"/>，是组合而非重复。
/// </para>
///
/// <para>
/// <b>不编排线程</b>：剪切板读写必须在 UI 线程上发生（WinForms 要 STA、Android 要主线程、
/// GTK 要持锁），而框架不为这件事做跨线程编排。
/// 下面那把锁只护着"换实现 / 事件表"这几个字段，<b>不</b>让读写变成可跨线程调用。
/// </para>
///
/// <para>
/// <b>不是公共 API</b>：外部只通过 <see cref="IMxuiApplication.Clipboard"/> 拿到它，
/// 且只按 <see cref="IClipboardProvider"/> 使用。构造与
/// <see cref="Attach"/> 都只在 <c>ApplicationBuilder.Build()</c> 里发生。
/// </para>
/// </summary>
internal sealed partial class ClipboardService : IClipboardProvider, IClipboardCapabilitiesProvider, IClipboardDataProvider, IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles { get { lock (_gate) return _provider?.CanPublishFiles() == true; } }
    private FileExportBatch? _filePublication;
    private void ReplaceFilePublication(FileExportBatch? files)
    { FileExportBatch? old; lock (_gate) { old = _filePublication; _filePublication = files; } old?.Dispose(); }
    private async Task<bool> WriteOtherAsync(IClipboardProvider provider, Task<bool> write)
    {
        var written = await write; FileExportBatch? retired = null;
        if (written) lock (_gate) { if (ReferenceEquals(provider, _provider)) { retired = _filePublication; _filePublication = null; } }
        retired?.Dispose(); return written;
    }
    public async Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IClipboardProvider? provider; lock (_gate) provider = _provider;
        if (provider is null) return false;
        var held = files.Retain();
        try
        {
            if (!await provider.SetFilesAsync(held, cancellationToken)) return false;
            FileExportBatch? retired;
            lock (_gate)
            {
                if (!ReferenceEquals(provider, _provider) || !_listeningEnabled) return false;
                retired = _filePublication; _filePublication = held; held = null!;
            }
            retired?.Dispose(); return true;
        }
        finally { held?.Dispose(); }
    }
    public Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IClipboardProvider? provider; lock (_gate) provider = _provider;
        return provider is null ? Task.FromResult<FileImportBatch?>(null) : ClipboardFileImportExtensions.GetFileImportsAsync(provider, cancellationToken);
    }
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IClipboardProvider? provider; lock (_gate) provider = _provider;
        return provider is null ? Task.FromResult(false) : WriteOtherAsync(provider, ClipboardDataExtensions.SetDataAsync(provider, data, cancellationToken));
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IClipboardProvider? provider; lock (_gate) provider = _provider;
        return provider is null ? Task.FromResult<DataTransferPackage?>(null) : ClipboardDataExtensions.GetDataAsync(provider, formats, cancellationToken);
    }
    // 剪切板内容变化通知不保证来自 UI 线程，所以这把锁是必需的；
    // 跨线程可见的状态只有下面四个字段。
    readonly object _gate = new();

    IClipboardProvider? _provider;
    EventHandler? _changed;

    /// <summary>是否已经让当前平台实现处于"监听中"。</summary>
    bool _watching;
    long _watchVersion;
    EventHandler? _forward;

    /// <summary>应用有没有显式调用过 <see cref="StartWatching"/>（与订阅者数量是两条独立的理由）。</summary>
    bool _explicitWatching;
    public ClipboardCapabilities Capabilities
    {
        get
        {
            IClipboardProvider? provider;
            lock (_gate) provider = _provider;
            return provider?.GetCapabilities() ?? ClipboardCapabilities.None;
        }
    }
    bool _listeningEnabled = true;

    // 应用结束时，即使仍有订阅者也必须释放原生监听；保留订阅，允许再次运行时恢复。
    internal void SetListeningEnabled(bool enabled)
    {
        lock (_gate) _listeningEnabled = enabled;
        if (!enabled) ReplaceFilePublication(null);
        SyncWatching();
    }

    /// <inheritdoc />
    public bool IsSupported
    {
        get { lock (_gate) return _provider is not null; }
    }

    /// <inheritdoc />
    public bool IsTextSupported
    {
        get { lock (_gate) return _provider?.IsTextSupported ?? false; }
    }

    /// <inheritdoc />
    public bool IsImageSupported
    {
        get { lock (_gate) return _provider?.IsImageSupported ?? false; }
    }

    /// <inheritdoc />
    public bool IsChangedNotificationSupported
    {
        get { lock (_gate) return _provider?.IsChangedNotificationSupported ?? false; }
    }

    /// <inheritdoc />
    public Task<bool> SetTextAsync(string? text)
    {
        // 契约语义：不接受 null 写（清空语义未进契约）。在这里挡掉，八个桥不必各判一次。
        if (text is null) return Task.FromResult(false);

        IClipboardProvider? provider;
        lock (_gate) provider = _provider;

        return provider is null ? Task.FromResult(false) : WriteOtherAsync(provider, provider.SetTextAsync(text));
    }

    /// <inheritdoc />
    public Task<string?> GetTextAsync()
    {
        IClipboardProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.GetTextAsync() ?? Task.FromResult<string?>(null);
    }

    /// <inheritdoc />
    public Task<bool> SetImageAsync(ClipboardImage image)
    {
        // 同上：null 位图是"写不成"，不是给平台去抛异常的机会。
        if (image is null) return Task.FromResult(false);

        IClipboardProvider? provider;
        lock (_gate) provider = _provider;

        return provider is null ? Task.FromResult(false) : WriteOtherAsync(provider, provider.SetImageAsync(image));
    }

    /// <inheritdoc />
    public Task<ClipboardImage?> GetImageAsync()
    {
        IClipboardProvider? provider;
        lock (_gate) provider = _provider;

        return provider?.GetImageAsync() ?? Task.FromResult<ClipboardImage?>(null);
    }

    /// <inheritdoc />
    public event EventHandler? Changed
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
    /// 传 <c>null</c> 表示"本平台没有剪切板能力"（回到 <see cref="IsSupported"/> 为 <c>false</c>）。
    ///
    /// <para>
    /// 已有订阅者时换实现是被支持的：旧的会先被停掉监听并退订，新的立刻接上并按需启动 ——
    /// 订阅者不会掉线，也不需要重新订阅。
    /// </para>
    /// </summary>
    internal void Attach(IClipboardProvider? provider)
    {
        IClipboardProvider? previous;
        FileExportBatch? retiredFiles;
        bool wasWatching;
        EventHandler? previousHandler;
        lock (_gate)
        {
            previous = _provider;
            if (ReferenceEquals(previous, provider)) return;
            retiredFiles = _filePublication; _filePublication = null;

            _provider = provider;
            ++_contentVersion;
            wasWatching = _watching;
            previousHandler = _forward;
            _forward = null;
            ++_watchVersion;
            _watching = false;
        }
        retiredFiles?.Dispose();
        (previous?.AsContent() as IClipboardContentLifetime)?.ReleaseOwnership();

        // ⚠️ 这里**不订阅** provider 的 Changed：订阅各桥实现里等价于"开始监听"
        // （见各平台类 Changed 的 add 访问器），在 Attach 时订阅就等于"没人订阅也占资源"，
        // 而且会在 Build() 里就去抓平台资源（GTK 实测会直接 NRE）。
        // 订阅与退订都收敛到 SyncWatching 里，跟着"该不该监听"一起做。
        if (previous is not null && wasWatching)
        {
            // 先退订再停监听：StopWatching 期间即使平台还回头调一次也不会漏进来。
            try { previous.Changed -= previousHandler; }
            finally { previous.StopWatching(); }
        }

        // 订阅者可能比平台先到 —— 这时候补上那次监听。
        SyncWatching();
    }

    void OnProviderChanged(long version, EventArgs e)
    {
        lock (_gate)
            if (!_listeningEnabled || !_watching || version != _watchVersion) return;

        EventHandler? handler;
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
        IClipboardProvider? toStart = null;
        IClipboardProvider? toStop = null;
        EventHandler? startHandler = null, stopHandler = null;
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
                // 订阅各桥实现里已等价于开始监听；仍显式调一次 StartWatching，
                // 是为了让契约的显式语义也成立（幂等）—— 万一某个桥的 add 不自动开始，这里兜住。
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
                // 让状态回到"没在监听"，下次订阅还有机会重试；顺手把可能已挂上的订阅摘掉。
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
