using System;
using System.Threading;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.WinForms.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 的 WinForms 落地：
/// 把 guest 顶层 HWND 降级为宿主控件的子窗口（<c>SetParent</c> + <c>WS_CHILD</c>），
/// 布局槽变化同步为 <see cref="HostInterop.MoveWindow"/>，失联由
/// <see cref="ForeignWindowSessionRegistry"/> 的两路监听（进程退出 / WinEvent）上报。
///
/// <para>
/// <b>状态机</b>：Detached → Attaching → Attached →（Lost 终态 | 回到 Detached）。
/// Lost 与 Detached 是两种结局：失联（Lost）没有还原可言；解挂（Detach）才承诺尽力还原（R-4）。
/// </para>
///
/// <para>
/// <b>线程</b>：本类的全部方法都假定在 UI 线程执行（R-7）——
/// mapper / 命令路径本来就是 UI 线程；注册表的两路回调经
/// <c>Control.BeginInvoke</c> 封送后才进来。状态机因此永远单线程，不加锁（与
/// 窗口登记表保持一致：单线程事实不买锁的复杂度）。
/// </para>
///
/// <para>
/// <b>跨进程同步代价</b>：guest 是别的进程的窗口，SetParent / MoveWindow 会对它的消息循环
/// 做跨进程同步等待 —— guest 无响应时本调用也会停在那里。这是 Win32 嵌挂的固有代价，
/// spike之前不做"假异步"包装。
/// </para>
/// </summary>
public sealed class ForeignWindowHostHandler : ViewHandler<IForeignWindowHost, PlatformView<Control>>, IForeignWindowHostPresenter
{
    public ForeignWindowHostHandler() : base(Mapper, CommandMapper) { }

    /// <summary>
    /// 属性映射。两个键注册在本 handler 的 mapper 上（不进全局 <c>ViewHandler.ViewMapper</c>
    /// —— 那里的键空间被契约测试锁在"所有视图共有"的最小集，嵌挂不是全体视图的语义）。
    /// </summary>
    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IForeignWindowHost.GuestWindowHandle)] = MapGuestWindowHandle,
            [nameof(IForeignWindowHost.Chrome)] = MapChrome,
        };

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostHandler>(ViewHandler.ViewCommandMapper)
        {
            [LayoutCommands.SetFrame] = MapSetFrame,
        };

    // —— 平台元素 ——

    Control? _control;

    internal Control? Control => _control;

    protected override PlatformView<Control> CreatePlatformElement()
    {
        // 平面板：guest 盖住客户区，板面只在 resize 的缝隙里露出来（配色走系统工作区色，不用黑/白）。
        var panel = new System.Windows.Forms.Panel
        {
            BackColor = System.Drawing.SystemColors.AppWorkspace,
            TabStop = false,
        };
        return new PlatformView<Control>(panel, panel.Handle, panel.Dispose);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<Control> platformView)
    {
        _view = virtualView;
        _control = platformView.View;

        if (_control is { } control)
        {
            control.ClientSizeChanged += OnControlClientSizeChanged;
            control.ParentChanged += OnControlParentChanged;
            control.HandleDestroyed += OnControlHandleDestroyed;
        }
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<Control> platformView)
    {
        // R-3：会话归属宿主视图 —— handler 拆卸时解挂还原，孤儿会话在结构上不可能存在。
        DetachCurrent();

        if (_control is { } control)
        {
            control.ClientSizeChanged -= OnControlClientSizeChanged;
            control.ParentChanged -= OnControlParentChanged;
            control.HandleDestroyed -= OnControlHandleDestroyed;
        }
        _control = null;
        _view = null;
    }

    IForeignWindowHost? _view;

    // —— attach / detach 状态机 ——

    HostedWindowSession? _session;
    SessionBox? _sessionBox;

    /// <summary>当前会话；<c>null</c> = 未嵌挂。供 <see cref="IForeignWindowHostPresenter.Session"/> 读。</summary>
    public HostedWindowSession? Session => _session;

    // 权威状态存这里的盒子，会话（Core 侧只读类型）经构造闭包投影它。
    // 每个会话一个盒子：失联的旧会话冻结在自己的盒子里，不会被新会话的更新污染。
    sealed class SessionBox
    {
        public HostedWindowState State;
        public uint Pid;
    }

    // 还原记录（R-4 的依据）。只在 Attached（或 Attaching 中途）状态下有意义。
    nint _originalStyle;
    nint _originalExStyle;
    nint _originalParent;
    HostInterop.RECT _originalRect;
    bool _originalVisible;
    bool _hasRestoreRecord;

    /// <summary>
    /// 属性通道与 <see cref="IForeignWindowHost.TryAttach"/> 的共同入口。
    /// </summary>
    internal void SetGuestHandle(IntPtr hwnd)
    {
        if (_session is { } current && _sessionBox is { } box)
        {
            // 幂等：Attached 态重复设置同一窗口直接返回（R-2：一窗一挂，不重入）；
            // Lost 会话则收走（无还原可言），给新 attach 腾位。
            if (box.State == HostedWindowState.Attached && current.GuestWindowHandle == hwnd) return;
            DetachCore(current, box, restore: box.State == HostedWindowState.Attached);
        }

        if (hwnd != IntPtr.Zero) AttachCore(hwnd);
    }

    /// <inheritdoc cref="IForeignWindowHostPresenter.RetryAttach" />
    public void RetryAttach() => SetGuestHandle(_view?.GuestWindowHandle ?? IntPtr.Zero);

    /// <summary><see cref="HostedWindowSession.Detach"/> 的落点。</summary>
    internal void DetachSession(HostedWindowSession session)
    {
        // 会话可能已经不是"当前"会话（应用拿着旧引用调 Detach）：不是当前就无事可做 ——
        // 它要么已收走，要么已 Lost，两个方向都没有本侧资源需要释放。
        if (!ReferenceEquals(_session, session) || _sessionBox is not { } box) return;
        DetachCore(session, box, restore: box.State == HostedWindowState.Attached);
    }

    /// <summary>生命周期触发的解挂（handler 拆卸 / 控件脱出原生树 / 控件句柄销毁）。</summary>
    internal void DetachCurrent()
    {
        if (_session is not { } session || _sessionBox is not { } box) return;
        DetachCore(session, box, restore: box.State == HostedWindowState.Attached);
    }

    static void MapGuestWindowHandle(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView)
        => viewHandler.SetGuestHandle(virtualView.GuestWindowHandle);

    void AttachCore(IntPtr hwnd)
    {
        var control = _control!;
        var view = _view;

        var box = new SessionBox { State = HostedWindowState.Attaching };
        HostedWindowSession session = null!;   // 闭包要引用它自己 —— 先声明后赋值
        session = new HostedWindowSession(
            hwnd,
            stateReader: () => box.State,
            processIdReader: () => box.Pid,
            detach: () => DetachSession(session),
            winEventSink: winEvent => OnSessionWinEvent(session, winEvent),
            processExitedSink: () => OnSessionProcessExited(session));
        _session = session;
        _sessionBox = box;
        TransitionState(box, HostedWindowState.Attaching);

        // —— 前置校验：失败即 Lost，绝不抛（R-1）。——
        if (!HostInterop.IsWindow(hwnd))
        {
            Fail(session, box, HostLostReason.GuestWindowInvalid);
            return;
        }
        if (HostInterop.GetAncestor(hwnd, HostInterop.GA_ROOT) != hwnd)
        {
            Fail(session, box, HostLostReason.NotTopLevel);
            return;
        }

        // —— 记录原始状态：此后任何失败 / 将来的 Detach 都按它还原（R-4）。——
        _ = HostInterop.GetWindowThreadProcessId(hwnd, out var pid);
        box.Pid = pid;
        _originalStyle = User32Interop.GetWindowLongPtr(hwnd, HostInterop.GWL_STYLE);
        _originalExStyle = User32Interop.GetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE);
        _ = HostInterop.GetWindowRect(hwnd, out _originalRect);
        _originalVisible = HostInterop.IsWindowVisible(hwnd);
        _originalParent = HostInterop.GetAncestor(hwnd, HostInterop.GA_PARENT);   // 顶层窗口通常是 NULL
        _hasRestoreRecord = true;

        // 最小化窗口无法可靠改样式 / 摆位，先还原再挂。
        if (HostInterop.IsIconic(hwnd)) _ = HostInterop.ShowWindow(hwnd, HostInterop.SW_RESTORE);

        // 样式先行：弹出态（WS_POPUP）不能直接 SetParent，必须先转成子态；
        // Borderless 在此同时剥非客户区（外框由宿主 UI 提供，guest 不需要自己的标题栏）。
        var style = view != null && view.Chrome == HostedWindowChrome.Borderless
            ? StripFrame(_originalStyle)
            : ((_originalStyle & ~(nint)HostInterop.WS_POPUP) | (nint)HostInterop.WS_CHILD);
        _ = User32Interop.SetWindowLongPtr(hwnd, HostInterop.GWL_STYLE, style);

        // —— 嵌挂本体。 ——
        _ = HostInterop.SetParent(hwnd, control.Handle);
        if (HostInterop.GetAncestor(hwnd, HostInterop.GA_PARENT) != control.Handle)
        {
            // 成败不能用 SetParent 返回值判（顶层窗口的前一父本来就是 NULL，见 HostInterop 注释），
            // 用"现在父窗口是谁"判。最常见的失败是完整性级别不足（ERROR_ACCESS_DENIED）。
            RestoreByRecord(hwnd);
            Fail(session, box, HostLostReason.AccessDenied);
            return;
        }

        // 摆进宿主客户区（原点对齐，铺满），并按原可见性放出来。
        SyncGuestBounds();
        if (_originalVisible) _ = HostInterop.ShowWindow(hwnd, HostInterop.SW_SHOW);

        TransitionState(box, HostedWindowState.Attached);
        ForeignWindowSessionRegistry.Adopt(session);
    }

    void DetachCore(HostedWindowSession session, SessionBox box, bool restore)
    {
        if (ReferenceEquals(_session, session))
        {
            _session = null;
            _sessionBox = null;
        }
        ForeignWindowSessionRegistry.Release(session);

        var previous = box.State;
        if (restore && HostInterop.IsWindow(session.GuestWindowHandle)) RestoreByRecord(session.GuestWindowHandle);
        ClearRestoreRecord();

        if (previous != HostedWindowState.Detached) TransitionState(box, HostedWindowState.Detached);
    }

    /// <summary>按还原记录把 guest 放回原位（R-4：尽力 —— 每步失败都静默，保证走完全部步骤）。</summary>
    void RestoreByRecord(nint hwnd)
    {
        if (!_hasRestoreRecord) return;

        // 先摘父子再还原样式：顺序反了会出现"WS_POPUP 样式的子窗口"中间态。
        _ = HostInterop.SetParent(hwnd, _originalParent);
        _ = User32Interop.SetWindowLongPtr(hwnd, HostInterop.GWL_STYLE, _originalStyle);
        _ = User32Interop.SetWindowLongPtr(hwnd, User32Interop.GWL_EXSTYLE, _originalExStyle);
        User32Interop.RefreshFrame(hwnd);
        if (_originalVisible)
            _ = HostInterop.MoveWindow(hwnd, _originalRect.Left, _originalRect.Top,
                HostInterop.Width(in _originalRect), HostInterop.Height(in _originalRect), repaint: true);
    }

    void ClearRestoreRecord()
    {
        _hasRestoreRecord = false;
        _originalStyle = 0;
        _originalExStyle = 0;
        _originalParent = 0;
        _originalRect = default;
        _originalVisible = false;
    }

    /// <summary>attach 前置校验 / 嵌挂本体的失败收口：还原已改动的东西，进 Lost（R-1：不抛）。
    /// 会话留在 _session 上（State = Lost），供 Session 读取；下一次 attach / 解挂收走。</summary>
    void Fail(HostedWindowSession session, SessionBox box, HostLostReason reason)
    {
        if (HostInterop.IsWindow(session.GuestWindowHandle)) RestoreByRecord(session.GuestWindowHandle);
        ClearRestoreRecord();

        TransitionState(box, HostedWindowState.Lost);
        _view?.OnHostLost(new HostLostEventArgs(reason));
    }

    /// <summary>异步失联（窗口销毁 / 被抢挂 / 进程退出）的收口：只标记与上报，没有还原（见 Lost 语义）。</summary>
    void LoseSession(HostedWindowSession session, SessionBox box, HostLostReason reason)
    {
        if (!ReferenceEquals(_session, session)) return;
        _session = null;
        _sessionBox = null;
        ForeignWindowSessionRegistry.Release(session);

        TransitionState(box, HostedWindowState.Lost);
        _view?.OnHostLost(new HostLostEventArgs(reason));
    }

    void TransitionState(SessionBox box, HostedWindowState next)
    {
        var previous = box.State;
        box.State = next;
        _view?.OnSessionStateChanged(new HostedWindowStateChangedEventArgs(previous, next));
    }

    // —— 注册表的两路回调（已由 Session 的封送入口送回 UI 线程）——

    internal void OnSessionWinEvent(HostedWindowSession session, uint winEvent)
    {
        if (!ReferenceEquals(_session, session) || _sessionBox is not { State: HostedWindowState.Attached }) return;

        if (winEvent == HostInterop.EVENT_OBJECT_DESTROY)
        {
            LoseSession(session, _sessionBox, HostLostReason.GuestWindowClosed);
            return;
        }
        if (winEvent == HostInterop.EVENT_OBJECT_PARENTCHANGE
            && _control is { } control
            && HostInterop.GetAncestor(session.GuestWindowHandle, HostInterop.GA_PARENT) != control.Handle)
        {
            // 我们自己的 SetParent 也会触发一次 PARENTCHANGE —— 但那之后父窗口就是宿主，
            // 这里判不中，天然幂等；判得中就说明真的被别人抢挂了（R-2）。
            LoseSession(session, _sessionBox, HostLostReason.ReattachedElsewhere);
        }
    }

    internal void OnSessionProcessExited(HostedWindowSession session)
    {
        if (!ReferenceEquals(_session, session) || _sessionBox is not { State: HostedWindowState.Attached }) return;
        LoseSession(session, _sessionBox, HostLostReason.GuestProcessExited);
    }

    // —— 布局同步 ——

    static void MapSetFrame(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var control = viewHandler._control;
        if (control is null) return;

        int x = Dpi.ToDevice(control, rect.X);
        int y = Dpi.ToDevice(control, rect.Y);
        int w = Dpi.ToDevice(control, rect.Width);
        int h = Dpi.ToDevice(control, rect.Height);
        if (control.Location != new System.Drawing.Point(x, y)) control.Location = new System.Drawing.Point(x, y);
        if (control.Size != new System.Drawing.Size(w, h)) control.Size = new System.Drawing.Size(w, h);

        viewHandler.SyncGuestBounds();
    }

    void OnControlClientSizeChanged(object? sender, EventArgs e) => SyncGuestBounds();

    /// <summary>
    /// 把 guest 铺满宿主客户区。子窗口坐标是父客户区坐标（物理像素），宿主面板无边框，
    /// 客户区原点即控件原点。guest 自己的 DPI 适配是它的事（WM_DPICHANGED）。
    /// </summary>
    void SyncGuestBounds()
    {
        if (_session is not { } session || _sessionBox is not { State: HostedWindowState.Attached }) return;
        if (_control is not { } control || !control.IsHandleCreated) return;
        if (!HostInterop.IsWindow(session.GuestWindowHandle)) return;

        _ = HostInterop.MoveWindow(session.GuestWindowHandle, 0, 0,
            control.ClientSize.Width, control.ClientSize.Height, repaint: true);
    }

    // —— Chrome ——

    static void MapChrome(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView)
        => viewHandler.ApplyChrome(virtualView.Chrome);

    /// <summary>
    /// 外框处理落点。未嵌挂时无需动作（attach 时按当前值执行）；
    /// 已嵌挂时 Borderless 在现样式上再剥，RetainFrame 回到原始样式（保留 WS_CHILD 子态）。
    /// </summary>
    void ApplyChrome(HostedWindowChrome chrome)
    {
        if (_session is not { } session || _sessionBox is not { State: HostedWindowState.Attached }) return;
        if (!HostInterop.IsWindow(session.GuestWindowHandle)) return;

        var style = chrome == HostedWindowChrome.RetainFrame
            ? (_originalStyle & ~(nint)HostInterop.WS_POPUP) | (nint)HostInterop.WS_CHILD
            : StripFrame(User32Interop.GetWindowLongPtr(session.GuestWindowHandle, HostInterop.GWL_STYLE));
        _ = User32Interop.SetWindowLongPtr(session.GuestWindowHandle, HostInterop.GWL_STYLE, style);
        User32Interop.RefreshFrame(session.GuestWindowHandle);
    }

    /// <summary>Borderless 的样式换算：剥非客户区位、弹出态转子态。attach 与 Chrome 变更共用一份。</summary>
    static nint StripFrame(nint style)
        => ((style & ~(nint)HostInterop.FRAME_BITS) & ~(nint)HostInterop.WS_POPUP) | (nint)HostInterop.WS_CHILD;

    // —— 宿主控件的生命周期（R-3 的三个触发点）——

    void OnControlParentChanged(object? sender, EventArgs e)
    {
        // 控件脱出原生树（Parent == null）即解挂还原，防孤儿会话。
        // 重挂到新父级的过程只会以"非 null 的最终父级"到达这里，不会误触发。
        if (_control?.Parent is null && _sessionBox is { State: HostedWindowState.Attached })
            DetachCurrent();
    }

    void OnControlHandleDestroyed(object? sender, EventArgs e)
    {
        // HandleDestroyed 有两条来路：控件真被销毁 / WinForms RecreateHandle 的拆半。
        // 无论哪条都必须先把 guest 摘出来 —— Win32 销毁父窗口会**连带销毁子窗口**，
        // 而 guest 是别人进程的窗口，绝不能因宿主控件的生命周期陪葬。
        // RecreateHandle 之后不自动重嵌：guest 已还原为独立顶层窗口，应用可再 TryAttach。
        if (_sessionBox is { State: HostedWindowState.Attached })
            DetachCurrent();
    }
}
