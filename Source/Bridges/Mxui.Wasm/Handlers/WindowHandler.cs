using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

public partial class WindowHandler : ViewHandler<IWindow, PlatformView<JSObject>>, IWindowHandler, IBackgroundSetter, IClipBoundsSetter, IScreenCoordinateMapper
{
    // 视口尺寸变化 → 客户区回写。句柄和委托都要成对保存：
    // 句柄用于 Off(handle) 摘监听；委托必须自己持有 —— 交给 JS 的只是封送代理，
    // C# 侧的 Action 若被回收，回调就变成悬空引用。
    int _resizeHandle;
    Action? _onViewportResize;

    // 键盘（B 通道）：window 级 keydown/keyup → Core 路由。句柄与委托成对持有，
    // 理由同 _onViewportResize（封送代理不保证相同引用，句柄式移除需要活着的 C# 对象）。
    int _keydownHandle;
    int _keyupHandle;
    Action? _onKeyDown;
    Action? _onKeyUp;
    int _preeditKeydownHandle, _preeditKeyupHandle;
    Action? _onPreeditKeyDown, _onPreeditKeyUp;

    // 拖放（接收侧；v1 = 文本，v1.1 = +文件）：句柄与委托成对持有，理由同 _onViewportResize。
    int _dragEnterHandle;
    int _dragOverHandle;
    int _dragLeaveHandle;
    int _dropHandle;
    Action? _onDragEnter;
    Action? _onDragOver;
    Action? _onDragLeave;
    Action? _onDropDrop;
    long _dataDropVersion;


    public WindowHandler() : base(WindowMapper, WindowCommandMapper) { }
    EnvironmentObservation? _environmentObservation;
    sealed class EnvironmentObservation : IDisposable
    {
        int _handle;
        Action? _callback;
        internal EnvironmentObservation(Action callback)
        { _callback = callback; _handle = DomApiInterop.WatchWindowEnvironment(callback); }
        public void Dispose()
        {
            var handle = _handle; _handle = 0;
            try { if (handle != 0) DomApiInterop.UnwatchWindowEnvironment(handle); }
            finally { _callback = null; }
        }
    }
    static void MapWindowEnvironment(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not WindowEnvironmentRequest request || h.PlatformView?.View is not { } body) return;
        var handler = (WindowHandler)h;
        if (request.Invalidated is { } invalidated)
        {
            handler._environmentObservation?.Dispose();
            var observation = new EnvironmentObservation(invalidated);
            handler._environmentObservation = observation; request.Observation = observation;
        }
        var values = DomApiInterop.GetWindowEnvironment();
        if (values.Length < 2) { request.SetResult(WindowEnvironmentSnapshot.Unknown); return; }
        var bounds = new Rect(0, 0, values[0], values[1]);
        var rect = DomApiInterop.GetViewportRect(handler._clientBody ?? body);
        Rect? content = rect.Length == 4 ? new Rect(rect[0], rect[1], rect[2], rect[3]) : null;
        Rect? visible = values.Length == 6 ? new Rect(values[2], values[3], values[4], values[5]) : null;
        var keyboard = DomApiInterop.GetWindowInputPane();
        Rect? inputPane = keyboard is [var paneX, var paneY, var paneWidth, var paneHeight] ? new Rect(paneX, paneY, paneWidth, paneHeight) : null;
        var snapshot = new WindowEnvironmentSnapshot(bounds, content, visibleBounds: visible,
            inputPaneOcclusion: inputPane, isInputPaneVisible: inputPane.HasValue ? true : null);
        var division = DomApiInterop.GetWindowViewportDivision();
        if (division is [1 or 2, var x, var y, var width, var height, var state])
        {
            var axis = division[0] == 1 ? WindowDivisionAxis.Vertical : WindowDivisionAxis.Horizontal;
            var occluding = axis == WindowDivisionAxis.Vertical ? width > 0 : height > 0;
            WindowFoldPosture? posture = state switch { 1 => WindowFoldPosture.Flat, 2 => WindowFoldPosture.HalfOpened, _ => null };
            snapshot = snapshot.WithLayoutFeatures([new(new Rect(x, y, width, height), axis, occluding, posture)]);
        }
        else if (division is [0]) snapshot = snapshot.WithLayoutFeatures([]);
        request.SetResult(snapshot);
    }

    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Wasm 落地：<b>两个方向都是无操作</b>。
    ///
    /// <para>
    /// Wasm 的"窗口"是<b>整页容器</b>：内容溢出它只是把页面撑长/撑宽，
    /// 与"窗口把内容裁在自己的边界内"这个语义对不上 —— 所以 <c>false</c> 不构成可配置项。
    /// <c>true</c> 是既成事实（浏览器视口本来就在裁）。
    /// </para>
    ///
    /// <para>
    /// <b>声明本接口只为把结论写成有据可查的</b>：与 <see cref="PanelHandler"/> 在 WinForms / GTK3 上的
    /// "如实声明 + 如实降级"同一姿态。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        // 两个方向都无事可做：整页容器溢出只是撑长页面，不构成"窗口裁剪"的可配置项。
    }

    // ————————————— OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件） —————————————

    /// <summary>读 JS 缓存的拖放状态并换算成根视图本地坐标。
    /// 返回 <c>null</c> = 无状态 / 表面未就绪（调用方直接返回，不喂路由）。</summary>
    (IView View, double X, double Y, string? Text, int FileCount, DataTransferPackage? Data, ModifierKeys Keys, DragEffect Allowed)? ReadSurfaceState()
    {
        var window = VirtualView;
        if (window is null) return null;
        var json = DomDragDropInterop.GetDropState();
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            var root = document.RootElement;
            var local = ScreenToLocal(root.GetProperty("x").GetDouble(), root.GetProperty("y").GetDouble());
            if (local is null) return null;
            string? text = null;
            if (root.TryGetProperty("text", out var textEl) && textEl.ValueKind == System.Text.Json.JsonValueKind.String)
                text = textEl.GetString();
            // fileCount 只有 drop 那份状态带（dragenter/over/leave 没有这个键）—— 缺省 0，
            // 于是那几个阶段与"这次没带文件"落成同一件事。
            var fileCount = root.TryGetProperty("fileCount", out var countEl)
                && countEl.ValueKind == System.Text.Json.JsonValueKind.Number
                    ? countEl.GetInt32()
                    : 0;
            return (window, local.Value.X, local.Value.Y, text, fileCount, root.TryGetProperty("data", out var transfer) ? ClipboardPlatform.DecodeTransferData(transfer.GetRawText()) : null,
                (ModifierKeys)root.GetProperty("modifiers").GetInt32(), (DragEffect)root.GetProperty("allowed").GetInt32());
        }
        catch (System.Text.Json.JsonException)
        {
            return null;   // 状态串损坏：当作没有状态（不抛，与全局"绝不抛"一致）
        }
    }

    void OnDragEnter() => Hover(DragPhase.Enter);
    void OnDragOver() => Hover(DragPhase.Over);

    void Hover(DragPhase phase)
    {
        if (ReadSurfaceState() is not { } s) return;
        DomDragDropInterop.SetDropEffect((int)DragDrop.RouteSurface(phase, s.View, s.X, s.Y, s.Text, null, null, s.Keys, s.Allowed));
    }

    void OnDragLeave()
    {
        if (VirtualView is not { } window) return;
        var s = ReadSurfaceState();
        DragDrop.RouteSurface(DragPhase.Leave, window, 0, 0, null, null, null, s?.Keys ?? ModifierKeys.None, s?.Allowed ?? DragEffect.Copy);
    }

    /// <summary>
    /// Drop 只取得文件元数据和 Blob 引用。业务先 Retain 批次，授权后异步按块读取；
    /// 此回调结束即释放原始句柄，下一次 Drop 不会替换业务已保留的 Blob。
    /// </summary>
    void OnDropDrop()
    {
        var version = ++_dataDropVersion;
        if (ReadSurfaceState() is not { } s) return;
        try
        {
            using var collection = s.FileCount > 0 ? WasmFileImports.CaptureDrop() : null;
            using var imports = collection is null ? null : WasmFileImports.Create(collection);
            IReadOnlyList<DragFile>? files = imports?.Files.Select(file => new DragFile(file)).ToArray();
            if (version != _dataDropVersion || !ReferenceEquals(VirtualView, s.View)) return;
            DomDragDropInterop.SetDropEffect((int)DragDrop.RouteSurface(DragPhase.Drop, s.View, s.X, s.Y, s.Text, files, s.Data, s.Keys, s.Allowed));
        }
        catch { /* Reject invalid native input without throwing through the JS callback. */ }
    }


    /// <summary>
    /// <see cref="IScreenCoordinateMapper"/> 的 Wasm 落地：把指针监控报出的<b>视口坐标</b>
    /// 换算成窗口根元素（<c>body</c>）的本地坐标。
    ///
    /// <para>
    /// <b>一次减法，没有别的</b>：本桥的"屏幕坐标"与"视图本地坐标"本来就是同一个空间的两种原点 ——
    /// <see cref="PointerMonitorProvider.Poll"/> 报的是 <c>MouseEvent.clientX/clientY</c>
    /// （视口坐标，CSS px），而 <see cref="IView.LayoutRect"/> 也是 CSS px，
    /// 所以这里<b>既不需要 DPI 换算，也不需要 Y 翻转</b>
    /// （与四个桌面桥形成鲜明对比：那边每一条都要处理"物理 vs 逻辑"或"左下 vs 左上"）。
    /// 要做的只是减掉根元素自己的视口原点。
    /// </para>
    ///
    /// <para>
    /// <b>为什么还要去问一次 <c>getBoundingClientRect</c>，而不是直接返回入参</b>：
    /// 在当前的 <see cref="CreatePlatformElement"/> 设定下（<c>body</c> 被显式清成
    /// <c>margin:0 / padding:0 / position:relative</c>），那个原点<b>恒为 (0,0)</b>，
    /// 于是本方法在今天的实际行为就是恒等变换。但那是个<b>巧合而非契约</b> ——
    /// 一旦有人把应用嵌进一层 wrapper、或给 body 加了边框，
    /// "恒等"就会静默地错掉一整个偏移量。问一次 rect 的代价是一次 JS 调用，
    /// 换掉一整类静默错误，划算。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 本桥的结构性前提：<c>Poll()</c> 是事件缓存，不是同步读数</b>。
    /// <see cref="PointerMonitorMode.GlobalEvent"/> 意味着浏览器只在事件回调里才有坐标，
    /// 所以没 <c>StartWatching</c> 过（或页面上从未有过鼠标移动）时
    /// <c>Poll()</c> 恒 <c>null</c>，<c>PointerPosition.GetCurrentPosition()</c> 在上游就返回
    /// <c>null</c>，走不到这里。这是该模式的结构性事实，不是缺陷。
    /// </para>
    ///
    /// <para>
    /// 根元素取不到（未装配）或 JS 侧判为"不是元素"时返回 <c>null</c> ——
    /// 不抛、不用 (0,0) 冒充。
    /// </para>
    /// </summary>
    public Point? ScreenToLocal(double screenX, double screenY)
    {
        if (PlatformView?.View is not JSObject root) return null;

        var rect = DomApiInterop.GetViewportRect(root);

        // 空数组 = JS 侧判"拿不到"（见 DomApiInterop.GetViewportRect 的说明）。
        // 长度也要判：正常是四项，少一项说明契约被改了，宁可返回 null 也不要越界。
        if (rect is null || rect.Length < 2) return null;

        return new Point(screenX - rect[0], screenY - rect[1]);
    }

    public static IPropertyMapper<IWindow, IWindowHandler> WindowMapper = new PropertyMapper<IWindow, IWindowHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IWindow.TitleBarContent)] = MapClientTitleBar,
        [nameof(IWindowTitleBarVisibility.TitleBarVisibility)] = MapClientTitleBar,
        [nameof(IWindow.RequestedTitleBarHeight)] = MapClientTitleBar,
        [nameof(IWindow.TitleBarLayoutMode)] = MapClientTitleBar,
        [nameof(IWindow.IsFullScreen)] = MapClientTitleBar,
        [nameof(IWindow.Title)] = MapTitle,
        [nameof(IWindow.Content)] = MapContent,
        [nameof(IWindow.X)] = MapX,
        [nameof(IWindow.Y)] = MapY,
        [nameof(IWindow.Width)] = MapWidth,
        [nameof(IWindow.Height)] = MapHeight,
        // P0
        [nameof(IWindow.WindowState)] = MapWindowState,
        [nameof(IWindow.TopMost)] = MapTopMost,
        [nameof(IWindow.ShowInTaskbar)] = MapShowInTaskbar,
        [nameof(IWindow.Icon)] = MapIcon,
        [nameof(IWindow.MinWidth)] = MapMinSize,
        [nameof(IWindow.MinHeight)] = MapMinSize,
        [nameof(IWindow.MaxWidth)] = MapMaxSize,
        [nameof(IWindow.MaxHeight)] = MapMaxSize,
        // P1
        [nameof(IWindow.ResizeMode)] = MapResizeMode,
        [nameof(IWindow.WindowStyle)] = MapWindowStyle,
        [nameof(IWindow.Opacity)] = MapOpacity,
        [nameof(IWindow.StartPosition)] = MapStartPosition,
        // P2 Core
        [nameof(IWindow.ControlBox)] = MapControlBox,
        [nameof(IWindow.MaximizeBox)] = MapMaximizeBox,
        [nameof(IWindow.MinimizeBox)] = MapMinimizeBox,
        // 背景已收敛到 IView.Background，由全局 ViewMapper 分发，不再在这里注册。
        [nameof(IWindow.Backdrop)] = MapBackdrop,
        // 桌面挂件骨架 ①：输入命中
        [nameof(IWindow.IsInputTransparent)] = MapInputTransparent,
        // 窗口形状 ①：圆角（CSS border-radius，命中测试自动跟随）
        [nameof(IWindow.CornerRadius)] = MapCornerRadius,
        // 窗口形状 ②：自由形状（clip-path 任意并集轮廓，命中跟随；Region 档位首桥）
        [nameof(IWindow.Shape)] = MapShape,
    };

    public static ICommandMapper<IWindow, IWindowHandler> WindowCommandMapper = new CommandMapper<IWindow, IWindowHandler>(ViewHandler.ViewCommandMapper)
    {
        [nameof(IWindow.GetDisplayDensity)] = MapGetDisplayDensity,
        // 屏幕：只剩这一条跟窗口有关 —— 枚举 / 点查询 / 变化通知都是操作系统级能力，
        // 挂在 MxuiApplication.SharedApplication.Displays 上（由 DisplayProvider 注册），
        // 不经这条通道。落地细节见 Displays.cs。
        [nameof(IWindow.GetCurrentDisplay)] = MapGetCurrentDisplay,
        [WindowEnvironmentRequest.Command] = MapWindowEnvironment,
        [nameof(IWindow.Activate)] = MapActivate,
        [nameof(IWindow.Close)] = MapClose,
        [nameof(IWindow.Show)] = MapShow,
        [nameof(IWindow.Hide)] = MapHide,
        [WindowCapabilitiesRequest.Command] = MapWindowCapabilities,
        [nameof(IWindow.IsTitleBarCustomSupported)] = MapIsTitleBarCustomSupported,
        [nameof(IWindow.IsBackdropSupported)] = MapIsBackdropSupported,
        [nameof(IWindow.IsShapeSupported)] = MapIsShapeSupported,
    };

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var body = WasmContext.MainWindowElement ?? DomApiInterop.Body;

        // 浏览器给 body 的默认是 8px 外边距：内容会整体偏出视口、并撑出滚动条。
        // 窗口根元素必须铺满整个视口，所以先清掉外边距/内边距并禁止滚动
        // （内容本就由布局按客户区尺寸摆放，不需要浏览器再滚一次）。
        DomApiInterop.SetStyle(body, "margin", "0");
        DomApiInterop.SetStyle(body, "padding", "0");
        DomApiInterop.SetStyle(body, "overflow", "hidden");

        // body 必须成为"定位包含块（containing block）"。
        //
        // 所有容器 div（PanelHandler 创建的）都是 position:absolute，它们的 left/top 是
        // 相对最近的 positioned 祖先解析的。body 默认是 position:static（不算 positioned），
        // 于是根容器会一路往上找、最终以「初始包含块」（≈ 视口）为基准 —— 恰好也能铺满，
        // 但那是个巧合而不是契约：一旦有人在 body 外面套了层 wrapper，定位就全错。
        // 显式声明 relative，把契约写死在这里。
        DomApiInterop.SetStyle(body, "position", "relative");

        return new PlatformView<JSObject>(body, nint.Zero, () => { });
    }

    protected override void ConnectHandler(IWindow virtualView, PlatformView<JSObject> platformView)
    {
        // 浏览器没有"窗口尺寸变化"这个平台概念，视口 resize 是唯一来源。
        // 走 onWindow 的句柄式 API 而不是 addEventListener：C# 委托每次封送出的
        // 代理引用不保证相同，removeEventListener 摘不掉（见 mxui.js 里 _listeners 的注释）。
        _onViewportResize = OnViewportResize;
        _resizeHandle = DomApiInterop.OnWindow("resize", _onViewportResize);

        // 键盘路由（B 通道）：挂 window 而不是 body —— 键盘事件不经过任何 DOM 元素，
        // 直接派发给窗口 Core 侧，由 Window.OnKeyDown 完成焦点视图 → 冒泡 → 窗口级。
        // preventDefault 由路由结果（KeyEventArgs.Handled）决定，见 OnKeyDown。
        _onKeyDown = OnKeyDown;
        _onKeyUp = OnKeyUp;
        _keydownHandle = DomApiInterop.OnKeyboardEvent("keydown", _onKeyDown);
        _keyupHandle = DomApiInterop.OnKeyboardEvent("keyup", _onKeyUp);
        _onPreeditKeyDown = () => OnPreeditKey(true);
        _onPreeditKeyUp = () => OnPreeditKey(false);
        _preeditKeydownHandle = DomApiInterop.OnKeyboardEvent("keydown", _onPreeditKeyDown, capturePreedit: true);
        _preeditKeyupHandle = DomApiInterop.OnKeyboardEvent("keyup", _onPreeditKeyUp, capturePreedit: true);

        // resize 只报"变化"，首帧的初始尺寸得自己取一次。
        UpdateClientSize();

        // OS 级拖放（接收侧；v1 = 文本，v1.1 = +文件）：宿主注册了 UseDragDrop 才接线 ——
        // 未注册完全不碰（应用内拖拽是纯 Core 合成，不经过这里）。
        // 拖放事件从命中元素一路冒泡到 window：window 级一次注册覆盖全页，
        // 状态由 JS 侧缓存（mxui.js 的 _dropState），回调里取回后交给 ScreenToLocal + RouteSurface*。
        if (MxuiApplication.IsInitialized && MxuiApplication.SharedApplication.DragDrop.IsSupported)
        {
            DomDragDropInterop.StartDropWatching();
            _onDragEnter = OnDragEnter;
            _onDragOver = OnDragOver;
            _onDragLeave = OnDragLeave;
            _onDropDrop = OnDropDrop;
            _dragEnterHandle = DomApiInterop.OnWindow("dragenter", _onDragEnter);
            _dragOverHandle = DomApiInterop.OnWindow("dragover", _onDragOver);
            _dragLeaveHandle = DomApiInterop.OnWindow("dragleave", _onDragLeave);
            _dropHandle = DomApiInterop.OnWindow("drop", _onDropDrop);
        }
    }

    protected override void DisconnectHandler(IWindow virtualView, PlatformView<JSObject> platformView)
    {
        ReleaseClientTitleBar();
        _dataDropVersion++;
        var observation = _environmentObservation; _environmentObservation = null;
        try { observation?.Dispose(); } catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
        if (_resizeHandle != 0)
        {
            DomApiInterop.Off(_resizeHandle);
            _resizeHandle = 0;
        }
        _onViewportResize = null;

        if (_keydownHandle != 0)
        {
            DomApiInterop.Off(_keydownHandle);
            _keydownHandle = 0;
        }
        if (_keyupHandle != 0)
        {
            DomApiInterop.Off(_keyupHandle);
            _keyupHandle = 0;
        }
        _onKeyDown = null;
        _onKeyUp = null;
        if (_preeditKeydownHandle != 0) DomApiInterop.Off(_preeditKeydownHandle);
        if (_preeditKeyupHandle != 0) DomApiInterop.Off(_preeditKeyupHandle);
        _preeditKeydownHandle = _preeditKeyupHandle = 0;
        _onPreeditKeyDown = _onPreeditKeyUp = null;

        if (_dragEnterHandle != 0) { DomApiInterop.Off(_dragEnterHandle); _dragEnterHandle = 0; }
        if (_dragOverHandle != 0) { DomApiInterop.Off(_dragOverHandle); _dragOverHandle = 0; }
        if (_dragLeaveHandle != 0) { DomApiInterop.Off(_dragLeaveHandle); _dragLeaveHandle = 0; }
        if (_dropHandle != 0) { DomApiInterop.Off(_dropHandle); _dropHandle = 0; }
        _onDragEnter = null;
        _onDragOver = null;
        _onDragLeave = null;
        _onDropDrop = null;
    }

    /// <summary>
    /// 视口尺寸变化 → 回写客户区。Core 侧 <c>Window.OnBindablePropertyValueChanged</c>
    /// 一见 ClientWidth / ClientHeight 变化就 <c>InvalidateMeasure()</c>，整棵树重新布局 ——
    /// 这是"浏览器窗口拉伸后内容跟着动"的唯一入口。
    /// </summary>
    void OnViewportResize() => UpdateClientSize();

    /// <summary>
    /// window keydown → Core 路由。路由结束读 <see cref="KeyEventArgs.Handled"/>：
    /// 为真就 <c>preventDefault()</c>（拦 Ctrl+S 存网页、空格滚动、F5 刷新这类浏览器默认行为）。
    /// </summary>
    private void OnPreeditKey(bool isDown)
    {
        if (base.VirtualView is not IWindow { FocusedView: ITextInputPreeditTarget target }) return;
        if (!WasmKeyMap.TryParse(DomApiInterop.GetLastKeyboardData(), out var key, out var mods,
            out var repeat, out var composing, out var handled) || handled) return;
        var args = new KeyEventArgs(key, mods, repeat) { IsComposing = composing };
        // This is only the application-owned preedit, never ordinary editor KeyDown.
        // Unhandled keys retain browser editing; native IME retains its own sequence.
        target.ProcessPreeditKey(args, isDown);
        if (args.Handled) DomApiInterop.PreventLastKeyboardDefault();
    }
    void OnKeyDown()
    {
        if (base.VirtualView is not IWindow w) return;
        if (!WasmKeyMap.TryParse(DomApiInterop.GetLastKeyboardData(), out var key, out var mods, out var repeat, out var composing, out var handled))
            return;

        if (handled || composing) return;
        var e = new KeyEventArgs(key, mods, repeat);
        w.OnKeyDown(e);
        if (e.Handled) DomApiInterop.PreventLastKeyboardDefault();
    }

    /// <summary>window keyup → Core 路由。keyup 不需要 preventDefault（浏览器没有默认 keyup 行为）。</summary>
    void OnKeyUp()
    {
        if (base.VirtualView is not IWindow w) return;
        if (!WasmKeyMap.TryParse(DomApiInterop.GetLastKeyboardData(), out var key, out var mods, out var repeat, out var composing, out var handled))
            return;

        if (handled || composing) return;
        w.OnKeyUp(new KeyEventArgs(key, mods, repeat));
    }

    /// <summary>
    /// 从视口尺寸回写客户区。用 documentElement 的 client 尺寸而不是 body 的：
    /// body 是内容宿主，它的尺寸是布局的<b>输出</b>，拿它当输入会自己驱动自己。
    ///
    /// <para>
    /// <b>回写的值不是裸视口，而是"视口钳进 [Min, Max]"</b>：窗口的最小 / 最大尺寸在本平台
    /// 没有"用户拖不动"来实现，只能在这里保证不变量 —— 布局永远拿不到一个越界的客户区。
    /// 详见 <see cref="ApplySizeConstraints"/>。
    /// </para>
    /// </summary>
    void UpdateClientSize()
    {
        // 走 base.VirtualView：泛型 ViewHandler 的 VirtualView 在未装配时是抛异常而非返回 null。
        if (base.VirtualView is not IWindow v) return;

        int width = DomApiInterop.GetViewportWidth();
        int height = DomApiInterop.GetViewportHeight();
        if (width <= 0 || height <= 0) return;

        // 客户区必须落在 [Min, Max] 内 —— 与 Core 的 View.ClampAxis 同一条规则、同一个顺序
        //（上限先收、下限后放）。桌面平台靠"用户拖不小"来保证这条不变量；
        // 浏览器没有那个机制，只能在这里钳：装不下时给一个更大的客户区 + 放开页面滚动
        //（见 ApplySizeConstraints），而不是把一个越界尺寸交给布局去压扁。
        width = (int)Math.Round(ClampAxis(width, v.MinWidth, v.MaxWidth));
        height = (int)Math.Round(ClampAxis(height, v.MinHeight, v.MaxHeight));

        var windowHeight = height;
        using (WindowLayout.BeginUpdate(v))
        {
            height = (int)Math.Max(0, height - LayoutClientTitleBar(v, width, height));
            if (width != (int)v.ClientWidth) v.ClientWidth = width;
            if (height != (int)v.ClientHeight) v.ClientHeight = height;
        }
        v.InvalidateWindowEnvironment();

        v.OnSizeChanged();

        // 窗口表面的尺寸跟视口走。CSS 的 linear-gradient 收的是"角度 + 沿途比例"，
        // 而角度取决于盒子的宽高比 —— 同一个 (0,0)→(1,1) 在方视口与扁视口上是两个角度。
        // 尺寸一变就得重算一次（内容没变时 ApplyWindowFill 内部会整段跳过）。
        _boxSize = new Size(width, windowHeight);
        ApplyWindowFill();

        // 自由形状是相对坐标，按旧尺寸投出的 clip-path 在新尺寸上是错的 ——
        // 与渐变同一条路重放。没设 Shape 时它负责把 clip-path 清回默认
        // （_appliedClip 缓存挡住重复写 DOM）。
        ApplyWindowClip();
    }

    /// <summary>
    /// 单轴钳制（任一侧为 0 = 该侧不设）。Core 侧那份在 <c>View.ClampAxis</c>，
    /// 两处的顺序必须一致（上限先收、下限后放），否则"平台给的客户区"与"布局算的结果"会打架。
    /// </summary>
    static double ClampAxis(double value, double minLength, double maxLength)
    {
        if (maxLength > 0d && maxLength < value) value = maxLength;
        if (minLength > 0d && minLength > value) value = minLength;
        return value;
    }

    // —— 基础属性映射 ——
    static void MapTitle(IWindowHandler h, IWindow v)
    {
        if (v is null) return;
        var title = v.Title ?? string.Empty;
        if (DomApiInterop.GetDocumentTitle() != title)
            DomApiInterop.SetDocumentTitle(title);
        if (h is WindowHandler handler && handler._clientTitleLabel is not null) DomApiInterop.SetText(handler._clientTitleLabel, title);
    }

    static void MapContent(IWindowHandler h, IWindow v)
    {
        if (v is null || h is null) return;
        var w = h.PlatformView?.View;
        if (w is null) return;
        if (h is WindowHandler handler) { handler.AttachClientContent(v); handler.UpdateClientSize(); }
    }

    static void MapX(IWindowHandler h, IWindow v) { }
    static void MapY(IWindowHandler h, IWindow v) { }
    static void MapWidth(IWindowHandler h, IWindow v) { }
    static void MapHeight(IWindowHandler h, IWindow v) { }

    static void MapGetDisplayDensity(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not DisplayDensityRequest r) return;
        r.TrySetResult(DomApiInterop.DevicePixelRatio);
    }

    /// <summary>
    /// 本窗口所在的那块屏。只有一块屏，所以实现上不看窗口（浏览器也没有"某个元素在
    /// 哪块屏"这种查询），但语义仍是这个能力的窗口侧那一半。
    ///
    /// <para>
    /// <b>允许"没有"</b>（<c>TrySetResult</c>）：浏览器不给 <c>screen</c> 尺寸时
    /// <c>Displays.Current()</c> 返回 <c>null</c>，那是正常状态不是缺陷。
    /// </para>
    /// </summary>
    static void MapGetCurrentDisplay(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not CurrentDisplayRequest r) return;
        r.TrySetResult(Displays.Current());
    }

    // —— P0 状态属性 ——
    static void MapWindowState(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        switch (v.WindowState)
        {
            case WindowState.Maximized:
                DomApiInterop.RequestFullscreen(w);
                break;
            case WindowState.Normal:
            case WindowState.Minimized:
                DomApiInterop.ExitFullscreen();
                break;
        }
    }

    static void MapTopMost(IWindowHandler h, IWindow v) { }
    static void MapShowInTaskbar(IWindowHandler h, IWindow v) { }
    // 浏览器里没有"窗口图标"这个语义：标签页图标是站点级 favicon（由 index.html 的
    // <link rel="icon"> 决定），窗口对象无法控制。保持空实现 —— 不是漏实现。
    static void MapIcon(IWindowHandler h, IWindow v) { }
    static void MapMinSize(IWindowHandler h, IWindow v) => ApplySizeConstraints(h, v);
    static void MapMaxSize(IWindowHandler h, IWindow v) => ApplySizeConstraints(h, v);

    /// <summary>
    /// 窗口的最小 / 最大尺寸 → body 的 CSS <c>min-*</c> / <c>max-*</c>，
    /// 并让页面在装不下时可以滚。
    ///
    /// <para>
    /// <b>四个键共用一个出口</b>（与 GTK3 的 <c>MapGeometry</c> 同因）：Core 是"改一个属性
    /// 发一次通知"，而这里要写的是一组互相约束的样式 —— 分四个方法写，改一个键时
    /// 另三条不会被重写，中间态就会留在 DOM 上。
    /// </para>
    ///
    /// <para>
    /// <b>浏览器里没有"用户拖不小"这件事</b> —— 所谓窗口就是视口，尺寸由用户与浏览器决定。
    /// 于是本平台把它翻译成"这段界面需要的最小空间"：
    /// body 声明 <c>min-*</c>，<see cref="UpdateClientSize"/> 把回写给 Core 的客户区
    /// <b>钳进 <c>[Min, Max]</c></b> —— 规则与 Core 的 <c>View.ClampAxis</c> 逐字对应，
    /// 因为这条约束的本质是"平台不得把一个越界尺寸交给布局"：
    /// 桌面平台靠"用户拖不小"保证它，浏览器没有那个机制，只能在这里钳。
    /// 视口装不下时内容不再被压扁，而是页面可滚 —— 这才是"我至少要这么高"的诚实表达。
    /// </para>
    ///
    /// <para>
    /// <b>为什么必须一并动 <c>overflow</c></b>：<see cref="CreatePlatformElement"/> 给 body
    /// 钉了 <c>overflow:hidden</c>（那一条的前提是"内容按客户区摆放、不需要浏览器再滚一次"），
    /// 而 CSS 规定 <b>body 的 overflow 会传播到视口</b> —— 于是视口也滚不动，
    /// 声明 <c>min-height</c> 之后超出的部分会彻底不可达，等于写了一条死样式。
    /// 所以"声明了下限"就把滚动权交回去；没声明时写回出生状态，行为与从前逐位一致。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 从本方法起，body 的 <c>overflow</c> 有了<b>两个写入方</b>
    ///（<see cref="CreatePlatformElement"/> 的出生状态 + 这里，值与语义一致）。
    /// 以后要再加 overflow 相关样式，只能加在这两处之一，别在别处顺手写。
    /// </para>
    /// </summary>
    static void ApplySizeConstraints(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } body || v is null) return;

        DomApiInterop.SetStyle(body, "min-width", CssLength(v.MinWidth));
        DomApiInterop.SetStyle(body, "min-height", CssLength(v.MinHeight));
        DomApiInterop.SetStyle(body, "max-width", CssLength(v.MaxWidth));
        DomApiInterop.SetStyle(body, "max-height", CssLength(v.MaxHeight));

        // 只有下限会"装不下"（上限永远满足得了），所以只有它需要放开滚动。
        bool declaredMinimum = v.MinWidth > 0d || v.MinHeight > 0d;
        DomApiInterop.SetStyle(body, "overflow", declaredMinimum ? "auto" : "hidden");

        // 钳制结果可能变，但视口没变 ⇒ 常规的 resize 回调不会来，得自己重报一次客户区。
        handler.UpdateClientSize();
    }

    /// <summary>
    /// 逻辑像素 → CSS 长度。<b><c>0</c> 表示"不设"</b>（与 Core 的口径一致），写空串让这条
    /// 声明消失、回到样式表默认 —— 与 <see cref="MapCornerRadius"/> 里"半径 0 写空串"同一个道理：
    /// "我不干预"和"我明确要 0"是两件事。
    /// </summary>
    static string CssLength(double value) =>
        value > 0d
            ? value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "px"
            : "";

    static void MapResizeMode(IWindowHandler h, IWindow v) { }
    static void MapWindowStyle(IWindowHandler h, IWindow v) { }

    static void MapOpacity(IWindowHandler h, IWindow v)
    {
        var w = h?.PlatformView?.View;
        if (w is null || v is null) return;
        var op = v.Opacity;
        if (op < 0) op = 0;
        if (op > 1) op = 1;
        var cssValue = $"{op:F6}";
        if (DomApiInterop.GetOpacity(w) != cssValue)
            DomApiInterop.SetOpacity(w, cssValue);
    }

    static void MapStartPosition(IWindowHandler h, IWindow v) { }
    static void MapControlBox(IWindowHandler h, IWindow v) { }
    static void MapMaximizeBox(IWindowHandler h, IWindow v) { }
    static void MapMinimizeBox(IWindowHandler h, IWindow v) { }

    // —— 命令映射 ——
    static void MapActivate(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is not null) DomApiInterop.FocusElement(w);
    }

    static void MapClose(IWindowHandler h, IWindow v, object? _)
    {
        v?.OnClosed(EventArgs.Empty);
    }

    static void MapShow(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        DomApiInterop.SetDisplay(w, "");
        v?.OnShown(EventArgs.Empty);
    }

    static void MapHide(IWindowHandler h, IWindow v, object? _)
    {
        var w = h?.PlatformView?.View;
        if (w is null) return;
        DomApiInterop.SetDisplay(w, "none");
        v?.OnHidden(EventArgs.Empty);
    }

    // —— 窗口表面：Background（填充语义）与 Backdrop（合成语义）的唯一出口 ——
    //
    // 背景已收敛到 IView.Background，由框架侧 ViewMapper 统一分发，这里实现能力接口即可。
    // Backdrop 仍是窗口专属的"材质"意图，单独保留映射。
    //
    // 本平台支持哪些形态：
    //   SolidColorBrush      → background-color
    //   LinearGradientBrush  → background-image: linear-gradient(...)
    //   其余                 → 降级为不干预
    //
    // 解析与两条样式成对写入的规则见 BackgroundStyles —— 容器与窗口共用同一份。
    // 窗口这边额外的只有一件事：还要看 Backdrop（容器没有材质概念）。

    /// <summary>
    /// 框架最近一次下发的填充。<c>null</c> = 不干预。
    /// 缓存它是因为 Backdrop 变更时也要重算窗口表面，需要回读这个值。
    /// </summary>
    Brush? _background;

    // 窗口表面的尺寸（= 视口）。渐变的角度依赖宽高比，必须有尺寸才能算。
    // 与客户区尺寸分开存：客户区回写会触发整棵树重排，而这个值只服务于一次 CSS 重算。
    Size _boxSize;

    // 上一次真正写进 DOM 的那一对内联样式（图像 + 底色）的合并串。
    // 视口 resize 每次都会走到重算逻辑，而这个值没变就说明没必要再碰 DOM。
    string? _appliedBackground;

    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyWindowFill();
    }

    /// <summary>
    /// 窗口表面的唯一出口 —— 显式填充与窗口材质在这里汇合。
    ///
    /// <para>
    /// <b>为什么合并成一个出口</b>：这两件事最终都只回答同一个问题
    /// 「窗口表面要不要画底色、画什么」。分成两处写会互相覆盖 ——
    /// 典型坏情况是先设了渐变、随后设 <c>Backdrop = Transparent</c> 时把渐变抹掉。
    /// </para>
    ///
    /// <para>
    /// <b>优先级</b>与另外七个平台保持一致：显式 <see cref="IView.Background"/>
    /// 压过 <see cref="IWindow.Backdrop"/> 的透明意图。
    /// 注意 <c>_background is null</c> 这个前置条件：用户显式设过填充时，
    /// 哪怕那份填充本平台画不出来，也不能掉头去执行材质的透明意图 ——
    /// 否则"我明确要一个填充"会被悄悄翻译成"窗口透明"，那是两件完全不同的事。
    /// </para>
    /// </summary>
    void ApplyWindowFill()
    {
        if (PlatformView?.View is not { } body) return;

        var background = BackgroundStyles.Resolve(_background, _boxSize);

        if (_background is null && VirtualView?.Backdrop == WindowBackdropKind.Transparent)
        {
            // "我明确要透明"（而不是"我不管"），所以这里是字符串而不是空串。
            // 只换颜色这一条 —— 不能把其余几条一起清掉，那会把贴图/渐变抹掉。
            background = background.WithColor("transparent");
        }

        if (background.CacheKey == _appliedBackground) return;
        _appliedBackground = background.CacheKey;

        // 五条一起写：background-* 各条是独立属性，只改其中几条会让上一次
        // 留下的其余几条继续生效（理由详见 BackgroundStyles 的类注释）。
        DomApiInterop.SetStyle(body, "background-image", background.Image);
        DomApiInterop.SetBackgroundColor(body, background.Color);
        DomApiInterop.SetStyle(body, "background-size", background.Size);
        DomApiInterop.SetStyle(body, "background-position", background.Position);
        DomApiInterop.SetStyle(body, "background-repeat", background.Repeat);
    }

    static void MapBackdrop(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null) handler.ApplyWindowFill();
    }

    static void MapIsBackdropSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not BackdropSupportRequest q) return;
        bool supported = q.Kind switch
        {
            WindowBackdropKind.None => true,
            WindowBackdropKind.Solid => true,
            WindowBackdropKind.Transparent => true,
            _ => false
        };
        q.TrySetResult(supported);
    }

    // —— 输入命中（桌面挂件骨架 ①）——

    /// <summary>
    /// 点击穿透：落到 CSS 的 <c>pointer-events</c> 上，是本平台最干净的实现。
    ///
    /// <para>
    /// <b>Wasm 的"窗口"其实是 <c>document.body</c></b>（见本 Handler 顶部），
    /// 所以这里是给 body 写样式 —— 效果等同于整页不吃指针事件。
    /// </para>
    ///
    /// <para>
    /// <b>必须显式写回 <c>auto</c> 而不能留空串</b>：留空串等于"删掉这条声明"，
    /// 于是页面会落回样式表里的默认值；显式写 <c>auto</c> 才表示"明确要恢复接收事件"。
    /// 这与 <see cref="ApplyWindowFill"/> 里"transparent 是字符串而不是空串"是同一个道理 ——
    /// "我不干预"和"我明确要某个值"必须区分开。
    /// </para>
    /// </summary>
    static void MapInputTransparent(IWindowHandler h, IWindow v)
    {
        if (h?.PlatformView?.View is not { } body || v is null) return;
        DomApiInterop.SetStyle(body, "pointer-events", v.IsInputTransparent ? "none" : "auto");
    }

    // —— 窗口形状（异形窗口 ①：圆角）——

    /// <summary>
    /// 圆角 → CSS <c>border-radius</c>。本平台是各桥接里最省事的一个：
    /// <b>命中测试自动跟随圆角</b>（CSS 圆角把盒子的命中区域一并裁掉），
    /// 不需要像 GTK3 那样另设输入 region、也不像 macOS layer 裁剪那样只裁视觉。
    ///
    /// <para>
    /// <b>子内容为什么会被一起裁</b>：容器 div 都是 position:absolute，其包含块是
    /// body（CreatePlatformElement 里显式设过 position:relative）；而 body 还开着
    /// overflow:hidden —— border-radius 会改变 overflow 裁剪的形状，所以子元素
    /// 逃不出圆角。这是 CSS 的标准行为，不依赖任何额外样式。
    /// </para>
    ///
    /// <para>
    /// <b>半径 0 时写空串而不是 "0px"</b>：空串是"删掉这条声明、回到样式表默认"，
    /// 与"明确要方角"在这里等价（默认就是方角），且不留一条多余的行内样式。
    /// </para>
    /// </summary>
    static void MapCornerRadius(IWindowHandler h, IWindow v)
    {
        if (h?.PlatformView?.View is not { } body || v is null) return;
        var r = v.CornerRadius;
        if (r < 0) r = 0;
        var css = r > 0 ? $"{r:0.###}px" : "";
        if (DomApiInterop.GetStyle(body, "border-radius") != css)
            DomApiInterop.SetStyle(body, "border-radius", css);
    }

    static void MapIsShapeSupported(IWindowHandler h, IWindow v, object? args)
    {
        if (args is not ShapeSupportRequest q) return;
        q.TrySetResult(q.Kind switch
        {
            // border-radius 全浏览器可用，半径精确，命中跟随。
            WindowShapeKind.RoundedCorners => true,
            // Region 档位：clip-path 的 path() 是任意轮廓（含命中裁剪），
            // 浏览器支持面（Chromium 88+ / Firefox 97+ / Safari 13.1+）对本框架
            // 的目标浏览器足够 —— 本平台是 Region 的首个落地桥接。
            WindowShapeKind.Region => true,
            _ => false,
        });
    }

    // —— 自由形状（异形窗口 ②：任意并集轮廓）——

    // 上一次真正写进 DOM 的 clip-path 串。MapShape 与 resize 重放（ApplyWindowClip）
    // 两个入口共用：值没变就不再碰 DOM —— 与 _appliedBackground 同一套路。
    string? _appliedClip;

    /// <summary>
    /// 自由形状 → CSS <c>clip-path: path(...)</c>。
    ///
    /// <para>
    /// <b>并集怎么翻译</b>：每个基本形状是一个 SVG 子路径，多个子路径拼进同一个
    /// path 串，按 nonzero 填充规则自然并集（重叠部分只画一次）。绕向一致性由
    /// Core 保证 —— <see cref="WindowShapePolygon"/> 构造时已把多边形规范为顺时针，
    /// 矩形与椭圆弧这里也按顺时针生成，反向子路径互相抵消的坑不存在。
    /// </para>
    ///
    /// <para>
    /// <b>相对坐标在这里落成像素</b>：path() 的坐标是 border-box 像素，而 Core 的
    /// WindowShape 是相对坐标 —— 按当时客户区尺寸（<see cref="_boxSize"/>）投影。
    /// 尺寸一变投影就过期，所以 <see cref="UpdateClientSize"/> 的 resize 路径会重放
    /// （与渐变随宽高比重算同一条路）。尺寸未知（<see cref="_boxSize"/> 为 0，装配早期）
    /// 时跳过，等首次 UpdateClientSize。
    /// </para>
    ///
    /// <para>
    /// <b>命中跟随是免费的</b>：clip-path 连元素命中区域一起裁 —— 轮廓外的点击
    /// 直接落到下层元素/页面，不需要像 GTK3 那样另设输入 region。
    /// </para>
    ///
    /// <para>
    /// <b>与 border-radius 的关系</b>：两者都在 body 上，同时设置时 clip-path 赢
    /// （CSS 的 clip-path 覆盖 overflow/border-radius 的可见裁剪）。语义上两者
    /// 正交（圆角是矩形轮廓圆化，Shape 是任意并集），同时用通常意味着应用侧该
    /// 把圆角并进 Shape 了。
    /// </para>
    /// </summary>
    static void MapShape(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler && v is not null)
            handler.ApplyWindowClip();
    }

    void ApplyWindowClip()
    {
        if (PlatformView?.View is not { } body) return;
        if (base.VirtualView is not IWindow v) return;

        // 尺寸未知时不裁：裁了会把窗口裁没。首次 UpdateClientSize（ConnectHandler
        // 必经）会带着真实尺寸重放一次。
        if (_boxSize.Width <= 0 || _boxSize.Height <= 0) return;

        var css = v.Shape is { } shape ? BuildClipPath(shape, _boxSize) : "";
        if (css == _appliedClip) return;
        _appliedClip = css;

        // null/空 = 删掉声明恢复默认矩形；非空 = "我明确要这个轮廓"。
        DomApiInterop.SetStyle(body, "clip-path", css);
    }

    /// <summary>
    /// 把并集形状编译为一条 SVG path 串（子路径间用空格分隔）。
    /// 数字用固定格式 + InvariantCulture —— path 数据不能带区域化的小数逗号。
    /// </summary>
    static string BuildClipPath(WindowShape shape, Size box)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var primitive in shape.Primitives)
        {
            switch (primitive)
            {
                case WindowShapeRectangle rect:
                    AppendRect(sb, rect.Bounds, box);
                    break;

                case WindowShapeEllipse ellipse:
                    AppendEllipse(sb, ellipse, box);
                    break;

                case WindowShapePolygon polygon:
                    AppendPolygon(sb, polygon.Points, box);
                    break;
            }
        }
        return $"path(\"{sb}\")";
    }

    // 相对坐标 → border-box 像素。全部出口走这两个函数，投影规则只有一份。
    static double Px(double relative, double span) => relative * span;

    static string N(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    static void AppendRect(System.Text.StringBuilder sb, Rect bounds, Size box)
    {
        double x0 = Px(bounds.X, box.Width), y0 = Px(bounds.Y, box.Height);
        double x1 = Px(bounds.Right, box.Width), y1 = Px(bounds.Bottom, box.Height);

        // 顺时针（与椭圆弧、规范化后的多边形同向 —— nonzero 并集的前提）。
        sb.Append($"M{N(x0)} {N(y0)}L{N(x1)} {N(y0)}L{N(x1)} {N(y1)}L{N(x0)} {N(y1)}Z");
    }

    static void AppendEllipse(System.Text.StringBuilder sb, WindowShapeEllipse ellipse, Size box)
    {
        double cx = Px(ellipse.Center.X, box.Width), cy = Px(ellipse.Center.Y, box.Height);
        double rx = Px(ellipse.RadiusX, box.Width), ry = Px(ellipse.RadiusY, box.Height);
        if (rx <= 0 || ry <= 0) return;   // 退化椭圆裁不出面积，跳过（不失败 —— 并集里其余形状仍有效）

        // 两段 180° 圆弧拼整圆，sweep=1 即顺时针（与 AppendRect 同向）。
        sb.Append($"M{N(cx - rx)} {N(cy)}A{N(rx)} {N(ry)} 0 1 1 {N(cx + rx)} {N(cy)}A{N(rx)} {N(ry)} 0 1 1 {N(cx - rx)} {N(cy)}Z");
    }

    static void AppendPolygon(System.Text.StringBuilder sb, IReadOnlyList<Point> points, Size box)
    {
        // Core 构造时已规范为顺时针（鞋带判号），这里按原序直译即可。
        for (int i = 0; i < points.Count; i++)
        {
            double x = Px(points[i].X, box.Width), y = Px(points[i].Y, box.Height);
            sb.Append(i == 0 ? $"M{N(x)} {N(y)}" : $"L{N(x)} {N(y)}");
        }
        sb.Append('Z');
    }

}
