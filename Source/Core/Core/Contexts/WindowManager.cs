using System.Collections.Generic;

namespace MicroSugar.Mxui;

/// <summary>
/// 挂在 <see cref="IMxuiApplication.Windows"/> 上的窗口登记册。
///
/// <para>
/// <b>与 <see cref="DisplayService"/> 的形态差别（重要）</b>：那个是"包着一个桥接层实现"，
/// 本类是<b>纯 Core 逻辑</b> —— 里面没有一行代码需要问操作系统，所以八个桥不需要为它
/// 写任何东西（见 <see cref="IWindowManager"/> 顶部的说明）。唯一的平台接口是
/// <see cref="RequestShutdown"/> 这个委托，由 <see cref="MxuiApplication"/> 接到
/// <see cref="IApplicationLifeCycle.RequestShutdown"/> 上。
/// </para>
///
/// <para>
/// <b>弱引用登记（本类最容易改错的地方）</b>：登记册<b>观察</b>窗口，不<b>拥有</b>窗口。
/// 用 <see cref="WeakReference{T}"/> 而不是强引用，是因为强引用会让"已关闭的窗口"
/// 永远无法被回收 —— 登记册自己就成了泄漏源。代价是"窗口没走 <c>Unregister</c> 就消失"
/// 时册子里会留下空壳，所以读取路径（<see cref="All"/>）会顺手清理死项。
/// </para>
///
/// <para>
/// <b>线程约定</b>：窗口的创建 / 显示 / 关闭都在 UI 线程上，所以本类<b>不加锁</b> ——
/// 与 <see cref="DisplayService"/> 不同（那个必须加，因为拔插显示器的事件来自非 UI 线程）。
/// 从后台线程碰本类属于用法错误。
/// </para>
/// </summary>
internal sealed class WindowManager : IWindowManager
{
    /// <summary>owner 链的深度上限，同时也是级联关闭的轮数上限 —— 纯防御，正常远用不到。</summary>
    const int MaxOwnerChainDepth = 64;

    /// <summary>一条登记项：只持弱引用，见类注释。</summary>
    sealed class Entry
    {
        public Entry(IWindow window) => Ref = new WeakReference<IWindow>(window);

        public WeakReference<IWindow> Ref { get; }
    }

    readonly List<Entry> _entries = new();
    WeakReference<IWindow>? _active;
    EventHandler<WindowCollectionChangedEventArgs>? _changed;

    // 主窗口的身份。由 MxuiApplication.RunAsync 在登记主窗口时告知 ——
    // 读 MxuiApplication.SharedApplication.MainView 也能拿到，但那会让本类依赖全局状态，
    // 在单元测试里就构造不出场景；显式注入更干净。
    IWindow? _mainWindow;

    // "主窗口露过面吗"。没有这一位，OnMainWindowClosed 会在"主窗口还没 Show() 就被别的
    // 窗口先关掉"时误判为"主窗口已关闭"从而提前退出。见 MainWindowGone()。
    bool _mainWindowEverRegistered;

    // 退出只请求一次。契约要求 RequestShutdown 幂等，但重复请求本身就是噪声。
    bool _shutdownRequested;
    bool _requestingExit;
    internal bool ForceClosing { get; private set; }

    // 批量关闭（CloseAll / 级联）进行中：此时每次 Unregister 都去判定退出是错的 ——
    // 批次还没走完，"还剩几个窗口"的答案随时在变。由批次发起者统一收尾判定一次。
    bool _closingBatch;
    int _exitDeferrals;
    bool _exitPending;

    /// <summary>本平台是否支持多窗口。由 <c>ApplicationBuilder.UseSingleWindow()</c> 声明。</summary>
    internal bool MultiWindowSupported { get; set; } = true;

    /// <summary>退出策略。对外经 <see cref="IMxuiApplication.ExitMode"/> 读写。</summary>
    internal AppExitMode ExitMode { get; set; } = AppExitMode.OnMainWindowClosed;

    /// <summary>
    /// "该收摊了"时调什么。由 <see cref="MxuiApplication.RunAsync()"/> 接到
    /// <see cref="IApplicationLifeCycle.RequestShutdown"/> 上。
    ///
    /// <para>
    /// <b>为什么是委托而不是本类直接调平台</b>：让进程退出是<b>生命周期</b>的职责，
    /// 登记册只负责"判定该不该"。守住这条边界，换平台时只需要各桥实现
    /// <c>RequestShutdown</c>，本类一行都不用改。
    /// </para>
    /// </summary>
    internal Action? RequestShutdown { get; set; }

    /// <summary>The windows that open dialogs block.</summary>
    internal ModalWindowTracker Modal { get; }

    public WindowManager() => Modal = new(() => All);

    /// <inheritdoc />
    public bool IsMultiWindowSupported => MultiWindowSupported;

    /// <inheritdoc />
    public IReadOnlyList<IWindow> All
    {
        get
        {
            PruneDead();

            if (_entries.Count == 0) return Array.Empty<IWindow>();

            var list = new List<IWindow>(_entries.Count);
            foreach (var entry in _entries)
            {
                // 显式再判一次 null：netstandard2.0 的 WeakReference<T>.TryGetTarget
                // 没有 [NotNullWhen(true)] 标注，编译器认为 out 出来的是 IWindow?。
                if (entry.Ref.TryGetTarget(out var window) && window is not null)
                    list.Add(window);
            }
            return list;
        }
    }

    /// <inheritdoc />
    public IWindow? Active
    {
        get
        {
            if (_active is null) return null;
            if (!_active.TryGetTarget(out var window)) return null;

            // 读侧再确认一次"它还在册"。会破坏这条不变量的路径本应已经全被堵住
            // （SetActive 拦、RemoveCore 清、单窗口挤出时清），但破坏后的表现是
            // "Active 返回一个 All 里没有的窗口" —— 这种错在调用点几乎察觉不到，
            // 只会在别处表现为"某个窗口莫名其妙地既关闭又激活"。
            // 窗口数量是几个量级，多一次遍历让不变量无条件成立，划算。
            return Contains(window) ? window : null;
        }
    }

    /// <inheritdoc />
    public event EventHandler<WindowCollectionChangedEventArgs>? Changed
    {
        add => _changed += value;
        remove => _changed -= value;
    }

    /// <summary>
    /// 告知登记册当前主窗口；启动和应用级窗口交接都使用此入口。
    /// 传 <c>null</c> 表示本应用的主视图不是窗口（平台自定义根视图），
    /// 此时 <see cref="AppExitMode.OnMainWindowClosed"/> 退化为
    /// <see cref="AppExitMode.OnLastWindowClosed"/>。
    /// </summary>
    internal void SetMainWindow(IWindow? window, bool previouslyRegistered = false)
    {
        _mainWindow = window;
        _mainWindowEverRegistered = window is not null && (previouslyRegistered || Contains(window));
    }

    internal void BeginRun() { _shutdownRequested = false; _exitPending = false; SetMainWindow(null); }
    internal IDisposable DeferExit() { _exitDeferrals++; _exitPending = true; return new ExitDeferral(this); }
    private sealed class ExitDeferral(WindowManager owner) : IDisposable
    {
        private WindowManager? _owner = owner;
        public void Dispose()
        {
            var current = _owner; _owner = null;
            if (current is null || --current._exitDeferrals != 0 || !current._exitPending) return;
            current._exitPending = false;
            current.EvaluateExit();
        }
    }

    /// <inheritdoc />
    public void Register(IWindow window)
    {
        if (window is null) return;

        // 幂等：重复 Show() 不该产生第二条登记项（那会让 All.Count 虚高，
        // 从而让"最后一个窗口关了"永远等不到）。
        if (IndexOf(window) >= 0) return;

        if (ReferenceEquals(window, _mainWindow)) _mainWindowEverRegistered = true;

        _entries.Add(new Entry(window));

        // 单窗口平台：册子最多留一项。这里保留**最新**那个 —— 平台的语义是
        // "新的顶层窗口取代旧的"，留最新与之一致。
        // 代价要说清楚：被挤掉的那个窗口此后不再被登记册跟踪，它的关闭不会触发判定。
        // 在单窗口平台上这是可接受的降级（退出本来由操作系统接管），
        // 但**不要**在桌面平台上把 MultiWindowSupported 设成 false 来"简化问题"。
        if (!MultiWindowSupported && _entries.Count > 1)
        {
            _entries.RemoveRange(0, _entries.Count - 1);

            // 挤掉的不只是"不再登记"：被挤掉的那个若正是当前激活窗口，
            // 激活记录必须一并摘掉，否则 Active 会指向一个不在 All 里的窗口。
            // （这里走的是 _entries 直接删除，不过 RemoveCore，所以 _active 不会自动清。）
            if (!ActiveStillRegistered()) _active = null;
        }

        RaiseChanged(WindowCollectionChangeKind.Opened, window);
    }

    /// <inheritdoc />
    public void Unregister(IWindow window)
    {
        if (window is null) return;

        // 不在册（重复关闭，或被 CloseAll(force) 提前摘牌）→ 什么都不做。
        // 这一条同时保证了"同一个窗口只触发一次退出判定"。
        if (IndexOf(window) < 0) return;

        RemoveCore(window);
        RaiseChanged(WindowCollectionChangeKind.Closed, window);
        OnWindowClosed();
    }

    /// <inheritdoc />
    public void SetActive(IWindow window)
    {
        if (window is null) return;

        // 不变量：Active ∈ All ∪ {null} —— 不在册的窗口不能成为激活窗口。
        // 走到这里的"不在册"只有两种可能，它们的正确答案都是**忽略**：
        //   ① 迟到的激活事件（窗口已经关了，平台还在报 Activated）；
        //   ② 平台在 Show() 之前就报了激活（此时登记尚未发生）。
        // 绝不能"顺手把它登记进来" —— 那会把一个已经关闭的窗口拉进册子，
        // 于是它重新参与"还剩几个窗口""主窗口还在吗"的判定，退出决策直接失真。
        // 登记册只承认自己跟踪着的窗口。
        if (!Contains(window)) return;

        if (_active is not null && _active.TryGetTarget(out var current) && ReferenceEquals(current, window))
            return;   // 已经是它了，不重复发事件

        _active = new WeakReference<IWindow>(window);
        RaiseChanged(WindowCollectionChangeKind.Activated, window);
    }

    /// <inheritdoc />
    public void ClearActive(IWindow window)
    {
        if (window is null || _active is null) return;

        if (!_active.TryGetTarget(out var current))
        {
            _active = null;   // 目标已回收，顺手清掉
            return;
        }

        // 失活事件会迟到（A 失活、B 已激活，然后才收到 A 的失活）。
        // 只认"当前激活的那个"，否则会把已经转移的激活状态误清成 null。
        if (!ReferenceEquals(current, window)) return;

        _active = null;
        RaiseChanged(WindowCollectionChangeKind.Activated, null);
    }

    /// <inheritdoc />
    public void CloseAll(bool force = false) => CloseBatch(force);

    internal bool Shutdown(bool force)
    {
        if (_shutdownRequested) return true;
        if (_requestingExit)
        {
            // A Closing handler can escalate a cancellable request without starting another batch.
            ForceClosing |= force;
            return ForceClosing;
        }

        _requestingExit = true;
        ForceClosing = force;
        try
        {
            CloseBatch(force);
            if (!ForceClosing && All.Count != 0) return false;
            SignalShutdown();
            return true;
        }
        finally
        {
            ForceClosing = false;
            _requestingExit = false;
        }
    }

    private bool HasRegisteredChild(IWindow owner)
    {
        foreach (var entry in _entries)
            if (entry.Ref.TryGetTarget(out var child) && ReferenceEquals(child.Owner, owner))
                return true;
        return false;
    }

    void CloseBatch(bool force)
    {
        var ordered = OrderByDependency(All);
        if (ordered.Count == 0) return;

        _closingBatch = true;
        try
        {
            foreach (var window in ordered)
            {
                // Children are visited first. Closing an owner would ask a remaining
                // child again or force it closed despite its cancellation.
                if (!force && !ForceClosing && HasRegisteredChild(window)) continue;
                try
                {
                    window.Close();
                }
                catch
                {
                    // 单个窗口关不掉不该拖住其余窗口 —— 收摊流程要能走完。
                }

                // force 的含义：不理会 IWindow.Closing 里的取消。Core 拿不到"是否被取消"
                // 的回执（IWindow.Close 无返回值），所以只能用"关完还在不在册"来判定，
                // 在册就摘牌 —— 否则被拒绝关闭的窗口会永远把登记册钉住，
                // "应用收摊"就永远等不到清空。
                //
                // ⚠️ 局限：摘牌只让**登记册**不再被它拖住，原生窗口是否真的消失取决于平台。
                // 用户拒绝关闭时窗口留在屏幕上是符合预期的（那是他的选择）。
                if (force || ForceClosing) RemoveCore(window);
            }
        }
        finally
        {
            _closingBatch = false;
        }

        EvaluateExit();
    }

    // ========================================================================
    //  内部实现
    // ========================================================================

    /// <summary>窗口关闭后的收尾：先级联关掉孤儿，再判定要不要退出。</summary>
    void OnWindowClosed()
    {
        // 批次进行中：每次出册都判定是错的（见 _closingBatch 的注释）。
        if (_closingBatch) return;

        _closingBatch = true;
        try
        {
            CascadeCloseOwned();
        }
        finally
        {
            _closingBatch = false;
        }

        EvaluateExit();
    }

    /// <summary>
    /// 关掉"owner 已经不在册"的窗口 —— 这就是"消灭孤儿窗口"的实现。
    ///
    /// <para>
    /// <b>为什么要循环</b>：一次关闭可能暴露出新的孤儿（A 带 B、B 带 C：
    /// A 关闭 → B 成孤儿；B 被关掉 → C 又成孤儿）。所以扫到没有孤儿为止。
    /// 每轮都记下"已经试过的"，避免被 <c>Closing</c> 拒绝关闭的窗口把轮次耗尽。
    /// </para>
    ///
    /// <para>
    /// <b>判据是"owner 不在册"，不是"owner 被关闭过"</b>：登记册不记历史。
    /// 由此带来一个可预期的后果 —— 若把 <see cref="IWindow.Owner"/> 指向一个
    /// <b>从未 Show() 过</b>的窗口，那个子窗口在任何一次关闭事件后都会被当作孤儿收掉。
    /// 这属于"声明了一个不存在的主人"，语义上说得通（主人不在，自然无人照看），
    /// 但写代码时应当避免。
    /// </para>
    /// </summary>
    void CascadeCloseOwned()
    {
        var attempted = new HashSet<IWindow>();

        for (int round = 0; round < MaxOwnerChainDepth; round++)
        {
            var live = All;
            if (live.Count == 0) return;

            var liveSet = new HashSet<IWindow>(live);

            IWindow? orphan = null;
            foreach (var window in live)
            {
                if (window.Owner is not { } owner) continue;
                if (liveSet.Contains(owner)) continue;      // 主人还在册 → 不是孤儿
                if (!attempted.Add(window)) continue;       // 这轮之前试过了（多半被 Closing 拒了）
                orphan = window;
                break;
            }

            if (orphan is null) return;

            try
            {
                orphan.Close();
            }
            catch
            {
                // 连关闭都抛了，说明这个窗口已经不可控 —— 摘牌，别让它把整条级联卡住。
                RemoveCore(orphan);
            }
        }
    }

    /// <summary>按 <see cref="ExitMode"/> 判定该不该收摊，该则请求一次退出。</summary>
    internal void EvaluateExit()
    {
        if (_requestingExit || _closingBatch) return;
        if (_exitDeferrals != 0) { _exitPending = true; return; }
        if (_shutdownRequested) return;

        bool shouldExit = ExitMode switch
        {
            AppExitMode.OnLastWindowClosed => All.Count == 0,
            AppExitMode.OnMainWindowClosed => MainWindowGone(),
            // Never：关窗口从不导致进程退出，退出时机完全由应用自己决定。
            _ => false,
        };

        if (shouldExit) SignalShutdown();
    }

    void SignalShutdown()
    {
        if (_shutdownRequested) return;
        _shutdownRequested = true;
        RequestShutdown?.Invoke();
    }

    /// <summary>
    /// 主窗口是否"已经不在了"。只在 <see cref="AppExitMode.OnMainWindowClosed"/> 下被问。
    ///
    /// <para>
    /// 三种情形分开处理，因为它们的正确答案不同：
    /// <list type="bullet">
    /// <item>主视图<b>不是窗口</b>（平台自定义根视图）→ 无从判断"主窗口还在不在"，
    /// 退化为"册子清空才退"（<see cref="AppExitMode.OnLastWindowClosed"/> 的判据）。
    /// 宁可多活一会儿，也不要凭一个不存在的概念提前退出。</item>
    /// <item>主窗口<b>从未登记过</b>（还没 <c>Show()</c>）→ 它的"不在册"不说明任何事，
    /// 返回 <c>false</c>。没有这一条，应用会在"主窗口尚未露面时先关掉一个子窗口"
    /// 这种情况下提前退出。</item>
    /// <item>主窗口登记过、现在不在册 → 真的关掉了，返回 <c>true</c>。</item>
    /// </list>
    /// </para>
    /// </summary>
    bool MainWindowGone()
    {
        var main = _mainWindow;

        if (main is null) return All.Count == 0;
        if (!_mainWindowEverRegistered) return false;

        return !Contains(main);
    }

    /// <summary>
    /// 把在册窗口按"先子后父"排序（owner 链的叶子优先）。
    ///
    /// <para>
    /// 顺序很重要：先关子窗口，子窗口各自走完 <see cref="IWindow.Closing"/>（有取消的机会），
    /// 再关主窗口。反过来则是主窗口一关、子窗口被级联或随进程一起消失，拿不到取消机会。
    /// </para>
    /// </summary>
    static List<IWindow> OrderByDependency(IReadOnlyList<IWindow> windows)
    {
        var depths = new Dictionary<IWindow, int>();
        var result = new List<IWindow>(windows.Count);
        foreach (var window in windows) result.Add(window);

        result.Sort((a, b) => Depth(b).CompareTo(Depth(a)));   // 深的（叶子）先
        return result;

        int Depth(IWindow window)
        {
            if (depths.TryGetValue(window, out var cached)) return cached;

            int depth = 0;
            var seen = new HashSet<IWindow>();
            var current = window;

            // 环与超深都要能停：Owner 是用户可设的，A→B→A 这种写法不该把框架拖死。
            while (current is not null)
            {
                if (!seen.Add(current)) break;
                if (current.Owner is not { } owner) break;
                current = owner;
                depth++;
                if (depth >= MaxOwnerChainDepth) break;
            }

            depths[window] = depth;
            return depth;
        }
    }

    /// <summary>从册中移除，并同步清理激活记录。不发事件、不判定 —— 那是调用方的编排。</summary>
    void RemoveCore(IWindow window)
    {
        int index = IndexOf(window);
        if (index < 0) return;

        _entries.RemoveAt(index);
        Modal.Forget(window);

        if (_active is not null && _active.TryGetTarget(out var current) && ReferenceEquals(current, window))
            _active = null;
    }

    /// <summary>清理弱引用已断的登记项。读取路径顺手做，避免册子里留空壳。</summary>
    void PruneDead()
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            if (!_entries[i].Ref.TryGetTarget(out _)) _entries.RemoveAt(i);
        }
    }

    /// <summary>
    /// <c>_active</c> 是否仍指向一个在册窗口。维持不变量 <c>Active ∈ All ∪ {null}</c> 用。
    /// </summary>
    bool ActiveStillRegistered()
    {
        if (_active is null) return false;
        if (!_active.TryGetTarget(out var current)) return false;
        return Contains(current);
    }

    int IndexOf(IWindow window)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Ref.TryGetTarget(out var current) && ReferenceEquals(current, window))
                return i;
        }
        return -1;
    }

    internal bool Contains(IWindow window) => IndexOf(window) >= 0;

    void RaiseChanged(WindowCollectionChangeKind kind, IWindow? window)
        => _changed?.Invoke(this, new WindowCollectionChangedEventArgs(kind, window));
}
