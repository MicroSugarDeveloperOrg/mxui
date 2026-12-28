using System;
using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.GTK.Hosting;

/// <summary>
/// <see cref="IForeignWindowHost"/> 的 GTK3 落地 —— <b>仅 Linux 的 X11 会话</b>会走到这里
/// （provider 按 <see cref="Gtk3X11Support.IsAvailable"/> 分派；Wayland / Windows / macOS
/// 的 GTK3 会话拿到的是降级 stub，因为 X11 协议之外没有可 reparent 的窗口）。
///
/// <para>
/// <b>机制</b>：平台元素是一个自带原生 GdkWindow 的 <see cref="DrawingArea"/>，
/// 嵌挂 = 用 <c>XReparentWindow</c> 把 guest 顶层窗口降级为它的 X 子窗口，摆位随
/// <c>SizeAllocated</c> 走 <c>XMoveResizeWindow</c>。这是窗口管理器"吞窗口"同款的
/// 协议级操作；<b>没有用 <c>Gtk.Socket</c></b> —— 那是为配合 XEmbed 协议的 plug 准备的
/// 状态机，raw reparent 用不到它，DrawingArea 的原生窗口就是全部所需。
/// </para>
///
/// <para>
/// <b>失联检测是轮询</b>（400ms，GLib.Timeout）：X 事件管道要接外来说明
/// （XSelectInput + GDK filter 的注册路径）不是 v1 该背的复杂度，而轮询在
/// A10 的 &lt;1s 判据之内。每拍用 X 错误陷阱查存活（窗口没了 → GuestWindowClosed）、
/// 查父窗口（被别人 reparent 走 → ReattachedElsewhere，R-2）。
/// </para>
///
/// <para>
/// <b>与 WinForms 实现的两处诚实差异</b>：① <see cref="HostedWindowSession.GuestProcessId"/>
/// 恒 0 —— X11 窗口的归属进程要读 <c>_NET_WM_PID</c> 属性，v1 不做，如实 0（平台给不出
/// 就报给不出）；② 会话的两个事件上报口传 no-op —— 失联经轮询<b>直送</b>状态机，
/// 不存在登记表封送那一跳。
/// </para>
///
/// <para>
/// ⚠️ <b>airspace 三禁止照旧成立</b>：嵌挂区是真实 X 窗口，GDK 绘制内容
/// 画不到它上面。焦点/键盘路由（A5）与 IME（A5）是 spike 项，本实现未处理。
/// </para>
/// </summary>
public sealed class ForeignWindowHostHandler : ViewHandler<IForeignWindowHost, PlatformView<Native.Gtk.DrawingArea>>, IForeignWindowHostPresenter
{
    public ForeignWindowHostHandler() : base(Mapper, CommandMapper) { }

    /// <summary>
    /// 属性映射。与 WinForms 实现同一条口径：键在本 handler 的 mapper 上，
    /// 不进全局 <c>ViewHandler.ViewMapper</c> 的锁定键空间。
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

    DrawingArea? _area;

    protected override PlatformView<Native.Gtk.DrawingArea> CreatePlatformElement()
    {
        // DrawingArea 在 GTK3 里自带 GdkWindow（原生 X 子窗口），这正是嵌挂所需的全部。
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.DrawingArea();
        var area = native;
        return new GtkPlatformView<Native.Gtk.DrawingArea>(native);
    }

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<Native.Gtk.DrawingArea> platformView)
    {
        _view = virtualView;
        _area = platformView.Peer<DrawingArea>();

        if (_area is { } area)
            _allocation = new(area.Handle, OnSizeAllocated);
    }

    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<Native.Gtk.DrawingArea> platformView)
    {
        // R-3：会话归属宿主视图 —— handler 拆卸时解挂还原，孤儿会话在结构上不可能存在。
        DetachCurrent();

        if (_area is { } area)
        {
            _allocation?.Disconnect(area.Handle);
            _realizedHandler?.Disconnect(area.Handle);
        }
        _allocation = _realizedHandler = null;
        _area = null;
        _view = null;
    }

    IForeignWindowHost? _view;

    // —— attach / detach 状态机 ——

    HostedWindowSession? _session;
    SessionBox? _sessionBox;
    IntPtr _pendingGuest;          // 已请求、但等容器 realize 后才能真正嵌挂的 guest

    /// <summary>当前会话；<c>null</c> = 未嵌挂。供 <see cref="IForeignWindowHostPresenter.Session"/> 读。</summary>
    public HostedWindowSession? Session => _session;

    /// <summary>权威状态在实现桥这边，会话（Core 侧只读类型）经构造闭包投影 —— 每会话一个盒子，
    /// 失联的旧会话冻结在自己的盒子里（与 WinForms 实现同一结构）。
    /// GTK3 没有 Pid 位：X11 窗口的归属进程要读 _NET_WM_PID，v1 不做，GuestProcessId 如实恒 0
    ///（会话构造时 processIdReader 传 () =&gt; 0）。</summary>
    sealed class SessionBox
    {
        public HostedWindowState State;
    }

    // 还原记录（R-4 的依据）。
    IntPtr _originalParent;
    int _originalX, _originalY, _originalWidth, _originalHeight;
    bool _originalViewable;
    bool _hasRestoreRecord;
    IntPtr _display;
    IntPtr _containerXid;

    // 失联轮询（GLib 源 ID；0 = 没在轮询）。
    uint _pollSource;

    /// <summary>轮询周期（毫秒）。A10 的失联探测判据是 &lt;1s，取一半留余量。</summary>
    const uint PollIntervalMs = 400;

    /// <summary>
    /// 属性通道入口。GTK 的时序与 WinForms 不同：映射发生时控件多半<b>还没 realize</b>
    /// （没有原生窗口可嵌），所以这里先记账，realize 后由 <see cref="TryAttachNow"/> 兑现。
    /// </summary>
    internal void SetGuestHandle(IntPtr hwnd)
    {
        if (_session is { } current && _sessionBox is { } box)
        {
            // 幂等：Attached 态重复设置同一窗口直接返回（R-2）；Lost 会话收走腾位。
            if (box.State == HostedWindowState.Attached && current.GuestWindowHandle == hwnd)
            {
                _pendingGuest = IntPtr.Zero;
                return;
            }
            DetachCore(current, box, restore: box.State == HostedWindowState.Attached);
        }

        _pendingGuest = hwnd;
        if (hwnd != IntPtr.Zero) TryAttachNow();
    }

    /// <inheritdoc cref="IForeignWindowHostPresenter.RetryAttach" />
    public void RetryAttach() => SetGuestHandle(_view?.GuestWindowHandle ?? IntPtr.Zero);

    /// <summary><see cref="HostedWindowSession.Detach"/> 的落点。</summary>
    internal void DetachSession(HostedWindowSession session)
    {
        if (!ReferenceEquals(_session, session) || _sessionBox is not { } box) return;
        DetachCore(session, box, restore: box.State == HostedWindowState.Attached);
    }

    /// <summary>生命周期触发的解挂（handler 拆卸 / 待挂取消）。</summary>
    internal void DetachCurrent()
    {
        if (_session is not { } session || _sessionBox is not { } box) return;
        DetachCore(session, box, restore: box.State == HostedWindowState.Attached);
    }

    void TryAttachNow()
    {
        var hwnd = _pendingGuest;
        if (hwnd == IntPtr.Zero || _area is null) return;

        var gdkWindow = Gtk3X11Support.WidgetGetWindow(_area.Handle);
        if (gdkWindow == IntPtr.Zero)
        {
            // 还没 realize：等原生窗口出现再兑现（只挂一次 Realized，兑现或解挂后即摘）。
            if (_realizedHandler is null)
            {
                _realizedHandler = new(_area.Handle, "realize", TryAttachNow);
            }
            return;
        }
        if (_realizedHandler is not null)
        {
            _realizedHandler.Disconnect(_area.Handle);
            _realizedHandler = null;
        }

        AttachCore(hwnd, gdkWindow);
    }

    Native.Gdk.WidgetSignal? _realizedHandler, _allocation;

    void AttachCore(IntPtr hwnd, IntPtr gdkWindow)
    {
        var view = _view;
        var area = _area!;

        var box = new SessionBox { State = HostedWindowState.Attaching };
        HostedWindowSession session = null!;   // 闭包要引用它自己 —— 先声明后赋值
        session = new HostedWindowSession(
            hwnd,
            stateReader: () => box.State,
            processIdReader: () => 0u,   // X11 窗口的归属进程要读 _NET_WM_PID 属性，v1 不做，如实 0
            detach: () => DetachSession(session),
            // 失联在 GTK3 走轮询直送状态机，不经登记表封送 —— 这两个上报口如实为 no-op。
            winEventSink: _ => { },
            processExitedSink: () => { });
        _session = session;
        _sessionBox = box;
        TransitionState(box, HostedWindowState.Attaching);

        _display = Gtk3X11Support.X11DisplayGetXdisplay(Gtk3X11Support.WidgetGetDisplay(area.Handle));
        _containerXid = Gtk3X11Support.X11WindowGetXid(gdkWindow);

        // —— 前置校验 + 记录原始状态（R-4 的还原依据）。X 错误一律包陷阱（见 Gtk3X11Support）。——
        var attributes = new Gtk3X11Support.XWindowAttributes();
        var err = Gtk3X11Support.Trap(() =>
            _ = Gtk3X11Support.GetWindowAttributes(_display, hwnd, ref attributes));
        if (err != 0)
        {
            Fail(session, box, HostLostReason.GuestWindowInvalid);   // BadWindow：窗口已不存在
            return;
        }

        _ = Gtk3X11Support.QueryTree(_display, hwnd, out _, out var originalParent, out var children, out _);
        Gtk3X11Support.Free(children);   // 本特性只用 root/parent，子窗口列表拿到即放
        _originalParent = originalParent;
        _originalX = attributes.X;
        _originalY = attributes.Y;
        _originalWidth = attributes.Width;
        _originalHeight = attributes.Height;
        _originalViewable = attributes.MapState.ToInt32() == Gtk3X11Support.IsViewable;
        _hasRestoreRecord = true;

        // —— 嵌挂本体：降级为容器子窗口，铺满并放出来。——
        err = Gtk3X11Support.Trap(() =>
        {
            Gtk3X11Support.ReparentWindow(_display, hwnd, _containerXid, 0, 0);
            Gtk3X11Support.MoveResizeWindow(_display, hwnd, 0, 0,
                (uint)Native.Abi.gtk_widget_get_allocated_width(area.Handle), (uint)Native.Abi.gtk_widget_get_allocated_height(area.Handle));
            if (_originalViewable) Gtk3X11Support.MapWindow(_display, hwnd);
        });
        if (err != 0)
        {
            RestoreByRecord(hwnd);
            Fail(session, box, HostLostReason.GuestWindowInvalid);
            return;
        }

        TransitionState(box, HostedWindowState.Attached);
        StartPolling(session, box);
    }

    void DetachCore(HostedWindowSession session, SessionBox box, bool restore)
    {
        if (ReferenceEquals(_session, session))
        {
            _session = null;
            _sessionBox = null;
        }
        StopPolling();

        var previous = box.State;
        if (restore && _hasRestoreRecord) RestoreByRecord(session.GuestWindowHandle);
        ClearRestoreRecord();

        if (previous != HostedWindowState.Detached) TransitionState(box, HostedWindowState.Detached);
    }

    /// <summary>按还原记录把 guest 放回原位（R-4：尽力 —— 每步都包陷阱，失败静默走完）。</summary>
    void RestoreByRecord(IntPtr hwnd)
    {
        if (!_hasRestoreRecord || _display == IntPtr.Zero) return;

        // 先摘父子再谈位置：顺序与 WinForms 实现同一条约定。
        _ = Gtk3X11Support.Trap(() =>
        {
            Gtk3X11Support.ReparentWindow(_display, hwnd, _originalParent, _originalX, _originalY);
            Gtk3X11Support.MoveResizeWindow(_display, hwnd, _originalX, _originalY,
                (uint)_originalWidth, (uint)_originalHeight);
            if (_originalViewable) Gtk3X11Support.MapWindow(_display, hwnd);
        });
    }

    void ClearRestoreRecord()
    {
        _hasRestoreRecord = false;
        _originalParent = IntPtr.Zero;
        _originalX = _originalY = _originalWidth = _originalHeight = 0;
        _originalViewable = false;
        _display = IntPtr.Zero;
        _containerXid = IntPtr.Zero;
    }

    /// <summary>attach 失败收口：还原已改动的东西，进 Lost（R-1：不抛）。会话留在 _session 供读取。</summary>
    void Fail(HostedWindowSession session, SessionBox box, HostLostReason reason)
    {
        if (_hasRestoreRecord) RestoreByRecord(session.GuestWindowHandle);
        ClearRestoreRecord();

        TransitionState(box, HostedWindowState.Lost);
        _view?.OnHostLost(new HostLostEventArgs(reason));
    }

    /// <summary>异步失联的收口：只标记与上报，没有还原（Lost 语义，与 WinForms 实现一致）。</summary>
    void LoseSession(HostedWindowSession session, SessionBox box, HostLostReason reason)
    {
        if (!ReferenceEquals(_session, session)) return;
        _session = null;
        _sessionBox = null;
        StopPolling();

        TransitionState(box, HostedWindowState.Lost);
        _view?.OnHostLost(new HostLostEventArgs(reason));
    }

    void TransitionState(SessionBox box, HostedWindowState next)
    {
        var previous = box.State;
        box.State = next;
        _view?.OnSessionStateChanged(new HostedWindowStateChangedEventArgs(previous, next));
    }

    // —— 失联轮询 ——

    void StartPolling(HostedWindowSession session, SessionBox box)
    {
        StopPolling();
        _pollSource = Native.MainLoop.Timeout(PollIntervalMs, () =>
        {
            // 会话已被收走（解挂/新挂）→ 轮询失效，摘源。
            if (!ReferenceEquals(_session, session) || _sessionBox != box)
            {
                _pollSource = 0;
                return false;
            }

            // out 变量要提到 lambda 外：Free(parent 判定用的 children) 在 Trap 之后执行。
            IntPtr parent = IntPtr.Zero, children = IntPtr.Zero;
            var err = Gtk3X11Support.Trap(() =>
                _ = Gtk3X11Support.QueryTree(_display, session.GuestWindowHandle,
                    out _, out parent, out children, out _));
            Gtk3X11Support.Free(children);

            if (err != 0)
            {
                // X 错误 = 窗口已经不在（QueryTree 对无效窗口必然报 BadWindow）。
                LoseSession(session, box, HostLostReason.GuestWindowClosed);
                _pollSource = 0;
                return false;
            }
            // 父窗口不再是本容器 = 被别的客户端 reparent 走了（R-2）。
            if (parent != _containerXid)
            {
                LoseSession(session, box, HostLostReason.ReattachedElsewhere);
                _pollSource = 0;
                return false;
            }
            return true;   // 继续轮询
        });
    }

    void StopPolling()
    {
        if (_pollSource != 0)
        {
            Native.MainLoop.Remove(_pollSource);
            _pollSource = 0;
        }
    }

    // —— 布局同步 ——

    static void MapGuestWindowHandle(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView)
        => viewHandler.SetGuestHandle(virtualView.GuestWindowHandle);

    static void MapSetFrame(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView, object? args)
    {
        if (args is not Rect frame) return;
        var area = viewHandler._area;
        if (area is null) return;

        // 与 PanelHandler 同一条路：GTK 的子视图不能把位置写在自己身上，
        // 位置由父容器（IGtkFrameHost）接纳 —— 不做父容器类型判断，只问父能不能收帧。
        GtkFrameHosts.From(GtkPeers.Parent(area))?.SetChildFrame(area, frame);
    }

    void OnSizeAllocated(IntPtr allocation)
    {
        if (_sessionBox is not { State: HostedWindowState.Attached }) return;
        if (_area is null) return;

        var gdkWindow = Gtk3X11Support.WidgetGetWindow(_area.Handle);
        if (gdkWindow == IntPtr.Zero) return;

        // Allocation 是 GTK 逻辑像素；X 摆位要物理像素（scale factor 来自容器自己的窗口）。
        var scale = Gtk3X11Support.WindowGetScaleFactor(gdkWindow);
        int width = System.Runtime.InteropServices.Marshal.ReadInt32(allocation, 2 * sizeof(int));
        int height = System.Runtime.InteropServices.Marshal.ReadInt32(allocation, 3 * sizeof(int));
        _ = Gtk3X11Support.Trap(() =>
            Gtk3X11Support.MoveResizeWindow(_display, _session!.GuestWindowHandle, 0, 0,
                (uint)(width * scale), (uint)(height * scale)));
    }

    // —— Chrome ——

    static void MapChrome(ForeignWindowHostHandler viewHandler, IForeignWindowHost virtualView)
    {
        // X11 的"外框"是窗口管理器的装饰（_MOTIF_WM_HINTS / _NET_WM_STATE），
        // reparent 进容器后 WM 装饰本来就不参与 —— Borderless 天然成立。
        // RetainFrame 在本通道没有落地位：装饰属于 WM，不跟着窗口走，如实无操作。
        // 这与 WinForms 的样式剥除是两套物理，语义按各自的契约处理。
    }
}
