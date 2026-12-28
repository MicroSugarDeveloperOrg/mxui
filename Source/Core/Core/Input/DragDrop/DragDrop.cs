using System;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 拖拽（应用内 v1）的接线入口。两个扩展方法，各一行：
/// <list type="number">
/// <item><b>源侧</b>：<c>var src = view.EnableDragDropSource();</c> + 订阅
/// <see cref="DragSourceController.DragStarting"/>（在处理器里填 <see cref="DragData"/>）。
/// 按下 → 移动超过 <see cref="ThresholdDip"/> DIP ⇒ 起拖。</item>
/// <item><b>目标侧</b>：<c>var target = view.EnableDropTarget();</c> 然后订阅它的
/// Enter / Over / Leave / Drop（<see cref="DropController"/> 实现 <see cref="IDropTarget"/>）。</item>
/// </list>
///
/// <para>
/// <b>为什么是扩展方法而不是静态服务</b>：
/// 本类是无状态助手（仓库对 static 的唯一惯例），
/// 全部会话状态挂在视图自身（CWT 表，随视图回收）——
/// 没有全局单例、没有静态服务；OS 级拖放（v2）将走 <c>UseDragDrop&lt;T&gt;()</c> 的 Provider 通道。
/// </para>
///
/// <para>
/// <b>v1 = 应用内拖拽</b>（纯 Core 合成，8/8 平台）：依托"一视图一原生控件、按下视图在拖动期间
/// 持续收到 Moved"的原生捕获语义。落点解析用 <see cref="IHitTest"/> + 父链
/// <see cref="IView.LayoutRect"/> 平移 —— 同一窗口表面内成立。
/// </para>
/// </summary>
public static class DragDrop
{
    /// <summary>起拖阈值（DIP）。按下后位移超过它才触发 <see cref="IDragSource.DragStarting"/> ——
    /// Core 常量起步；未超阈值的按下/抬起走普通点击手势，互不干扰。</summary>
    internal const double ThresholdDip = 4.0;

    static readonly ConditionalWeakTable<View, DragSourceController> _sources = new();
    internal static readonly ConditionalWeakTable<View, DropController> _drops = new();

    /// <summary>把视图接通为拖拽源，返回控制器。幂等：重复调用返回同一控制器（不重复订阅）。
    /// 视图随后订阅 <see cref="DragSourceController.DragStarting"/> 填数据（订阅即 opt-in）。</summary>
    public static DragSourceController EnableDragDropSource(this PointerView view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (_sources.TryGetValue(view, out var existing)) return existing;
        var controller = new DragSourceController();
        _sources.Add(view, controller);
        new SourceSession(view, controller);   // 订阅视图自身的 Pressed/Moved/Released（事件引用保活）
        return controller;
    }

    static readonly ConditionalWeakTable<IView, SurfaceSession> _surfaces = new();

    // ————————————————— OS 级拖放的桥接入口（平台桥调用） —————————————————
    //
    // 平台桥把原生拖放事件翻译成【根视图本地坐标（DIP）】后从这里喂进来。
    // 坐标基准与 IScreenCoordinateMapper.ToLocal 的返回值一致 —— 桥直接把该值转交即可。
    // 目标解析与 Enter/Over/Leave/Drop 状态机同应用内拖拽共用一套控制器：
    // 应用侧 EnableDropTarget 的消费代码对"应用内拖来"还是"别的应用拖来"完全无感。
    //
    // v1 载荷只有文本；v1.1 增加 Files（文件）。
    // files 与 text 一样按"桥此刻拿得到什么就给什么"——多数桥 Drop 时才齐，悬停阶段可为 null。

    /// <summary>原生拖放进入根视图表面。桥在原生 DragEnter 里调用。</summary>
    public static void RouteSurfaceEnter(IView root, double x, double y, string? text = null,
        IReadOnlyList<DragFile>? files = null) => RouteSurfaceEnter(root, x, y, text, files, null);
    public static void RouteSurfaceEnter(IView root, double x, double y, string? text,
        IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        => GetSurfaceSession(root).Enter(root, x, y, text, files, data);

    /// <summary>原生拖放在根视图表面悬停/移动。桥在原生 DragOver 里调用。</summary>
    public static void RouteSurfaceOver(IView root, double x, double y, string? text = null,
        IReadOnlyList<DragFile>? files = null) => RouteSurfaceOver(root, x, y, text, files, null);
    public static void RouteSurfaceOver(IView root, double x, double y, string? text,
        IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        => GetSurfaceSession(root).Over(root, x, y, text, files, data);

    /// <summary>原生拖放离开根视图表面。桥在原生 DragLeave 里调用。</summary>
    public static void RouteSurfaceLeave(IView root)
        => GetSurfaceSession(root).Leave(root);

    /// <summary>原生拖放投放。桥在原生 DragDrop 里调用。</summary>
    public static void RouteSurfaceDrop(IView root, double x, double y, string? text = null,
        IReadOnlyList<DragFile>? files = null) => RouteSurfaceDrop(root, x, y, text, files, null);
    public static DragEffect RouteSurfaceDrop(IView root, double x, double y, string? text,
        IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        => GetSurfaceSession(root).Drop(root, x, y, text, files, data);

    /// <summary>For bridges that know the keys and what the source permits. The result is what to show while hovering, or what a drop did.</summary>
    internal static DragEffect RouteSurface(DragPhase phase, IView root, double x, double y, string? text, IReadOnlyList<DragFile>? files,
        DataTransferPackage? data, ModifierKeys modifiers, DragEffect allowedEffects)
        => GetSurfaceSession(root).Route(phase, root, x, y, SurfaceSession.BuildData(text, files, data), modifiers, allowedEffects);

    /// <summary>Reports to the target and then to each parent that takes part in drag and drop, until one handles the event.</summary>
    static void Raise(DragPhase phase, View? node, DropController? controller, DragEventArgs args)
    {
        while (node is not null && controller is not null)
        {
            args.MoveTo(node);
            switch (phase)
            {
                case DragPhase.Enter: controller.OnDragEnter(args); break;
                case DragPhase.Over: controller.OnDragOver(args); break;
                case DragPhase.Leave: controller.OnDragLeave(args); break;
                case DragPhase.Drop: controller.OnDrop(args); break;
            }
            if (args.Handled) return;
            controller = null;
            while (controller is null && (node = node!.Parent as View) is not null) controller = DragTargeting.ControllerOf(node);
        }
    }

    static SurfaceSession GetSurfaceSession(IView root)
    {
        if (_surfaces.TryGetValue(root, out var s)) return s;
        var session = new SurfaceSession();
        _surfaces.Add(root, session);
        return session;
    }

    /// <summary>把视图接通为拖放目标，返回控制器（实现 <see cref="IDropTarget"/>）。幂等。
    /// 初始 <see cref="IDropTarget.AllowDrop"/> 为 <c>true</c> —— 创建控制器本身就是接受声明。</summary>
    public static DropController EnableDropTarget(this View view)
    {
        if (view is null) throw new ArgumentNullException(nameof(view));
        if (_drops.TryGetValue(view, out var existing)) return existing;
        var controller = new DropController(view);
        _drops.Add(view, controller);
        return controller;
    }

    // ———————————————————————— 源侧会话 ————————————————————————

    internal sealed class SourceSession
    {
        readonly PointerView _view;
        readonly DragSourceController _source;

        bool _pressed;
        bool _dragging;
        ModifierKeys _modifiers;
        bool _aborted;          // 起拖被拒绝（未填数据 / Cancel）：本次按下的剩余移动全部忽略
        double _originX, _originY;
        DragData _data = new();
        View? _target;          // 当前命中目标
        DropController? _targetController;
        double _lastTargetX, _lastTargetY;

        internal SourceSession(PointerView view, DragSourceController source)
        {
            _view = view;
            _source = source;
            view.PointerPressed += OnPressed;
            view.PointerMoved += OnMoved;
            view.PointerReleased += OnReleased;
        }

        void OnPressed(object? sender, PointerEventArgs e)
        {
            _pressed = true;
            _aborted = false;
            _originX = e.X ?? 0;
            _originY = e.Y ?? 0;
        }

        void OnMoved(object? sender, PointerEventArgs e)
        {
            if (!_pressed || _aborted) return;
            _modifiers = e.Modifiers;
            var x = e.X ?? 0;
            var y = e.Y ?? 0;

            if (!_dragging)
            {
                var dx = x - _originX;
                var dy = y - _originY;
                if (dx * dx + dy * dy < ThresholdDip * ThresholdDip) return;

                var starting = new DragStartingEventArgs();
                _source.OnDragStarting(starting);
                if (starting.Cancel || starting.Data.IsEmpty)
                {
                    // 放弃起拖。不回滚 _pressed：等 Released 复位（期间的移动全部忽略）。
                    _aborted = true;
                    return;
                }
                _data = starting.Data;
                _dragging = true;
            }

            DragMove(x, y);
        }

        void OnReleased(object? sender, PointerEventArgs e)
        {
            var wasDragging = _dragging;
            _pressed = _dragging = _aborted = false;

            if (!wasDragging) return;
            _modifiers = e.Modifiers;

            // 松手那一刻重新解析一次目标（指针可能在最后一帧移动后还没收到 Moved）。
            var x = e.X ?? 0;
            var y = e.Y ?? 0;
            UpdateTarget(x, y);

            // 在目标上松手 = Drop；命中不到目标 = 会话取消（与 WPF 一致，不发 Leave）。
            var target = _target;
            var controller = _targetController;
            _target = null;
            _targetController = null;
            Raise(DragPhase.Drop, target, controller, Args(target));
        }

        DragEventArgs Args(View? target) => new(_data, _lastTargetX, _lastTargetY, target, _view, _modifiers, DragEffect.Copy | DragEffect.Move | DragEffect.Link);

        void DragMove(double x, double y)
        {
            UpdateTarget(x, y);

            // Over：每次移动都发（消费方在此回答 Effect 并做自身视觉）。
            Raise(DragPhase.Over, _target, _targetController, Args(_target));
        }

        /// <summary>命中 + 目标解析 + Enter/Leave 状态机。把坐标更新到目标本地系。</summary>
        void UpdateTarget(double x, double y)
        {
            var root = DragTargeting.FindRoot(_view);
            if (root is null) return;

            // 源本地 → 根本地：沿父链累加 LayoutRect 偏移（同一窗口表面内成立）。
            double rx = x, ry = y;
            for (IVirtualView? node = _view; node is not null; node = node.Parent)
                if (node is IView v)
                {
                    rx += v.LayoutRect.X;
                    ry += v.LayoutRect.Y;
                }

            // 根本地命中 → 目标解析（最近祖先含自身、AllowDrop 为 true）。
            var hit = (root as IHitTest)?.HitTest(rx, ry) as View;
            DragTargeting.ResolveTarget(hit, out var targetView, out var targetController);

            if (ReferenceEquals(targetView, _target))
            {
                if (targetView is not null)
                    DragTargeting.ToTargetLocal(targetView, rx, ry, out _lastTargetX, out _lastTargetY);
                return;
            }

            // 目标变化：先 Leave（用上一目标的坐标），再 Enter（新目标坐标）。
            Raise(DragPhase.Leave, _target, _targetController, Args(_target));

            _target = targetView;
            _targetController = targetController;
            if (targetView is not null)
            {
                DragTargeting.ToTargetLocal(targetView, rx, ry, out _lastTargetX, out _lastTargetY);
                Raise(DragPhase.Enter, targetView, targetController, Args(targetView));
            }
        }

    }

    /// <summary>把"直接实现 <see cref="IDropTarget"/> 的视图"适配成引擎内部的目标通道 ——
    /// 与 <see cref="DropController"/> 同一处理路径，引擎不关心目标是哪种形态。</summary>
    internal sealed class DirectDropController : DropController
    {
        readonly IDropTarget _direct;

        internal DirectDropController(IDropTarget direct)
            : base(direct as View ?? throw new ArgumentException("直接实现必须挂在视图上。"))
        {
            _direct = direct;
        }

        public override bool AllowDrop
        {
            get => _direct.AllowDrop;
            set => _direct.AllowDrop = value;
        }

        public override void OnDragEnter(DragEventArgs? e = null) => _direct.OnDragEnter(e);
        public override void OnDragOver(DragEventArgs? e = null) => _direct.OnDragOver(e);
        public override void OnDragLeave(DragEventArgs? e = null) => _direct.OnDragLeave(e);
        public override void OnDrop(DragEventArgs? e = null) => _direct.OnDrop(e);
    }

    /// <summary>
    /// 目标定位的单一真源：应用内会话（<see cref="SourceSession"/>）与 OS 级表面会话
    /// （<see cref="SurfaceSession"/>）共用 —— 两边的目标解析、坐标换算必须逐位一致，
    /// 否则"拖出去"和"拖进来"会命中不同的目标。
    /// </summary>
    internal static class DragTargeting
    {
        internal static DropController? ControllerOf(View view)
            => _drops.TryGetValue(view, out var controller) ? controller : view is IDropTarget direct ? new DirectDropController(direct) : null;

        /// <summary>从命中视图起沿 Parent 向上找最近一个可接拖放的视图。事件不冒泡：
        /// 找到即独占（祖先不再收到）。</summary>
        internal static void ResolveTarget(View? hit, out View? view, out DropController? controller)
        {
            for (var node = hit; node is not null; node = node.Parent as View)
            {
                if (DragDrop._drops.TryGetValue(node, out var c) && c.AllowDrop)
                {
                    view = node;
                    controller = c;
                    return;
                }
                if (node is IDropTarget { AllowDrop: true } direct)
                {
                    view = node;
                    controller = new DirectDropController(direct);
                    return;
                }
            }
            view = null;
            controller = null;
        }

        internal static View? FindRoot(View view)
        {
            View root = view;
            for (var node = view.Parent as View; node is not null; node = node.Parent as View)
                root = node;
            return root;
        }

        internal static void ToTargetLocal(View target, double rootX, double rootY, out double x, out double y)
        {
            x = rootX;
            y = rootY;
            for (IVirtualView? node = target; node is not null; node = node.Parent)
                if (node is IView v)
                {
                    x -= v.LayoutRect.X;
                    y -= v.LayoutRect.Y;
                }
        }
    }

    /// <summary>
    /// OS 级拖放的表面会话：平台桥把原生拖放事件翻译成根视图本地坐标后，
    /// 经 <c>DragDrop.RouteSurfaceEnter</c> 系列喂进来。目标解析与 Enter/Over/Leave/Drop
    /// 状态机和应用内拖拽<b>共用同一套控制器</b>（<c>EnableDropTarget</c> 注册的：
    /// 应用侧代码对两种来源完全无感）。
    /// </summary>
    internal sealed class SurfaceSession
    {
        View? _target;
        DropController? _controller;
        DragData _data = new();
        double _lastTargetX, _lastTargetY;
        ModifierKeys _modifiers;
        DragEffect _allowed = DragEffect.Copy;

        DragEventArgs Args(View? target) => new(_data, _lastTargetX, _lastTargetY, target, null, _modifiers, _allowed);

        internal DragEffect Route(DragPhase phase, IView root, double x, double y, DragData data, ModifierKeys modifiers, DragEffect allowed)
        {
            _modifiers = modifiers; _allowed = allowed; _data = data;
            if (phase == DragPhase.Leave) { Leave(root); return DragEffect.None; }
            if (phase == DragPhase.Drop) return DropCurrent(root, x, y) & allowed;
            var args = UpdateTarget(root, x, y, fireTransitions: true);
            if (phase == DragPhase.Over) Raise(DragPhase.Over, _target, _controller, args = Args(_target));
            if (_target is null) return DragEffect.None;
            if (args is null) return DragEffect.Copy & allowed;
            if ((args.Effect & allowed) != DragEffect.None) return args.Effect & allowed;
            // A target that only listens to Drop gives no answer while the pointer moves; it still gets the drop.
            return args.Handled || args.HasNoTarget ? DragEffect.None : DragEffect.Copy & allowed;
        }

        public void Enter(IView root, double x, double y, string? text, IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        {
            _data = BuildData(text, files, data);
            UpdateTarget(root, x, y, fireTransitions: true);
        }

        public void Over(IView root, double x, double y, string? text, IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        {
            _data = BuildData(text, files, data);
            UpdateTarget(root, x, y, fireTransitions: true);
            Raise(DragPhase.Over, _target, _controller, Args(_target));
        }

        public void Leave(IView root)
        {
            Raise(DragPhase.Leave, _target, _controller, Args(_target));
            _target = null;
            _controller = null;
            _data = new();
        }

        public DragEffect Drop(IView root, double x, double y, string? text, IReadOnlyList<DragFile>? files, DataTransferPackage? data)
        {
            _data = BuildData(text, files, data);
            return DropCurrent(root, x, y);
        }

        DragEffect DropCurrent(IView root, double x, double y)
        {
            UpdateTarget(root, x, y, fireTransitions: true);
            var target = _target;
            var controller = _controller;
            _target = null;
            _controller = null;
            var args = Args(target);
            _data = new(); // Consumers own the event snapshot; the window keeps no retired payload.
            Raise(DragPhase.Drop, target, controller, args);
            return args.Effect;
        }

        internal static DragData BuildData(string? text, IReadOnlyList<DragFile>? files, DataTransferPackage? data) => new()
        {
            Data = data is null ? DataTransferPackage.Empty.WithText(text) :
                text is not null && !data.Contains(DataTransferPackage.Text) ? data.WithText(text) : data,
            Files = files ?? Array.Empty<DragFile>(),
        };

        DragEventArgs? UpdateTarget(IView root, double x, double y, bool fireTransitions)
        {
            var hit = (root as IHitTest)?.HitTest(x, y) as View;
            DragTargeting.ResolveTarget(hit, out var targetView, out var targetController);

            if (ReferenceEquals(targetView, _target))
            {
                if (targetView is not null)
                    DragTargeting.ToTargetLocal(targetView, x, y, out _lastTargetX, out _lastTargetY);
                return null;
            }

            if (!fireTransitions)
            {
                _target = targetView;
                _controller = targetController;
                if (targetView is not null)
                    DragTargeting.ToTargetLocal(targetView, x, y, out _lastTargetX, out _lastTargetY);
                return null;
            }

            Raise(DragPhase.Leave, _target, _controller, Args(_target));

            _target = targetView;
            _controller = targetController;
            if (targetView is not null)
            {
                DragTargeting.ToTargetLocal(targetView, x, y, out _lastTargetX, out _lastTargetY);
                var entered = Args(targetView);
                Raise(DragPhase.Enter, targetView, targetController, entered);
                return entered;
            }
            return null;
        }
    }
}

/// <summary>
/// <c>DragDrop.EnableDragDropSource(view)</c> 返回的拖拽源控制器：实现 <see cref="IDragSource"/>。
/// 应用订阅 <see cref="DragStarting"/> 填数据；引擎经 <see cref="OnDragStarting"/> 触发。
/// </summary>
public class DragSourceController : IDragSource
{
    /// <inheritdoc />
    public event EventHandler<DragStartingEventArgs>? DragStarting;

    /// <inheritdoc />
    public void OnDragStarting(DragStartingEventArgs? e = null) =>
        DragStarting?.Invoke(this, e ?? new DragStartingEventArgs());
}

/// <summary>
/// <c>DragDrop.EnableDropTarget(view)</c> 返回的拖放目标控制器：实现 <see cref="IDropTarget"/>，
/// 把四个事件转发给订阅方。参数可空容错与 <see cref="PointerView"/> 同形 —— <b>绝不抛</b>。
/// </summary>
public class DropController : IDropTarget
{
    readonly View _view;

    internal DropController(View view) => _view = view;

    /// <inheritdoc />
    public virtual bool AllowDrop { get; set; } = true;

    /// <inheritdoc />
    public event EventHandler<DragEventArgs>? DragEnter;
    /// <inheritdoc />
    public event EventHandler<DragEventArgs>? DragOver;
    /// <inheritdoc />
    public event EventHandler<DragEventArgs>? DragLeave;
    /// <inheritdoc />
    public event EventHandler<DragEventArgs>? Drop;

    /// <inheritdoc />
    public virtual void OnDragEnter(DragEventArgs? e = null) =>
        DragEnter?.Invoke(_view, e ?? new DragEventArgs(new DragData(), 0, 0));
    /// <inheritdoc />
    public virtual void OnDragOver(DragEventArgs? e = null) =>
        DragOver?.Invoke(_view, e ?? new DragEventArgs(new DragData(), 0, 0));
    /// <inheritdoc />
    public virtual void OnDragLeave(DragEventArgs? e = null) =>
        DragLeave?.Invoke(_view, e ?? new DragEventArgs(new DragData(), 0, 0));
    /// <inheritdoc />
    public virtual void OnDrop(DragEventArgs? e = null) =>
        Drop?.Invoke(_view, e ?? new DragEventArgs(new DragData(), 0, 0));
}
