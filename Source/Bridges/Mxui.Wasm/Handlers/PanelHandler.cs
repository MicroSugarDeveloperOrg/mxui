using System;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// 容器的 Wasm 实现。
///
/// 创建一个绝对定位的 div 作为容器，子视图按顺序 append 进去。
/// 子视图自身也是 position:absolute（见 ButtonHandler），
/// Core 布局通过 SetFrame 命令把 left/top/width/height 同步给每个子视图。
///
/// <para>
/// 容器 div 必须是 <c>absolute</c> 而不是 <c>relative</c>：
/// <c>relative</c> 的元素仍在文档流中，多个同级容器会依次纵向排开，
/// 而不是各自落在父容器给的坐标上 —— 表现为"子元素以窗口而不是画布为参考系"。
/// 另外容器在 Core 里同样是"别人的子视图"（Canvas 嵌在 Grid 格子里等），
/// 所以 SetFrame 要像 WinForms / Android 那样同时设置位置与尺寸。
/// </para>
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<JSObject>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, ICursorSetter, IPointerLocker
{
    private readonly ViewListeners _listeners = new();

    public PanelHandler() : base(PanelMapper, PanelCommandMapper) 
    {
        _onPointerDown = OnPointerDown;
        _onPointerMove = OnPointerMove;
        _onPointerUp = OnPointerUp;
        _onPointerEnter = OnPointerEnter;
        _onPointerLeave = OnPointerLeave;
        _onWheel = OnWheel;
        _onGestureChange = OnGestureChange;
        _onPointerLockChanged = OnPointerLockChanged;
    }

    /// <summary>
    /// 最近一次下发的 <see cref="IView.ClipToBounds"/>。初值 <c>null</c> = "还没应用过"。
    ///
    /// <para>
    /// 这里用可空是<b>一致性</b>考虑而不是必需：Wasm 的原生默认值（本桥建 div 时写入的
    /// <c>overflow:hidden</c>）恰好就在 <c>true</c> 那一侧，所以就算字段初值写成 <c>true</c>
    /// 也不会影响行为。但八桥用同一种写法能防止"照抄到原生默认值相反的那四个桥"时踩坑 ——
    /// 详见 iOS / macOS / WinUI / GTK4 的实现。
    /// </para>
    /// </summary>
    bool? _clipToBounds;

    // 最近一次下发的光标。Wasm 用 CSS cursor，空串 = 移除内联值（交还平台决定）。
    CursorShape? _cursor;

    // 指针事件订阅句柄（句柄式 API，Off 时按句柄精确移除）。
    int _pointerDownHandle;
    int _pointerMoveHandle;
    int _pointerUpHandle;
    int _pointerEnterHandle;
    int _pointerLeaveHandle;
    int _wheelHandle;

    // pointerlockchange 订阅句柄（document 级事件，句柄式 API）。
    int _pointerLockChangeHandle;

    // gesturechange 订阅句柄（元素级事件，与 _pointerDownHandle 同模式）。
    int _gestureChangeHandle;

    // 手势事件目标：由 ConnectHandler 从 virtualView 转型而来。
    // Wasm 的 platform view 是裸 JSObject（DOM div），不是自定义子类，
    // 所以这个字段挂在 handler 上而非 view 上（与 macOS 的 MxuiContainerView.Owner 同义）。
    IGestureTarget? _gestureOwner;

    // ⚠️ 必须保持委托引用：传给 JS 的 Action 如果没有 C# 侧强引用，
    // GC 回收后 JS callback() 变空操作，所有指针事件静默失效。
    readonly Action _onPointerDown;
    readonly Action _onPointerMove;
    readonly Action _onPointerUp;
    readonly Action _onPointerEnter;
    readonly Action _onPointerLeave;
    readonly Action _onWheel;
    readonly Action _onGestureChange;
    readonly Action _onPointerLockChanged;


    // PointerLockChanged 事件后端。IsPointerLocked 不缓存 —— 浏览器可单方面退出锁
    //（Esc / Tab 切走），状态来源是 DomApiInterop.IsPointerLocked() 的现读。
    EventHandler? _pointerLockChanged;


    /// <summary>
    /// <see cref="IView.ClipToBounds"/> 的 Wasm 落地：容器的内联 <c>overflow</c>。
    ///
    /// <para>
    /// <b>本平台双向都支持</b>：<c>true</c> → <c>hidden</c>、<c>false</c> → <c>visible</c>。
    /// </para>
    ///
    /// <para>
    /// <b>本能力落地前桥里是写死的</b>：<c>CreatePlatformElement</c> 无条件写
    /// <c>overflow:hidden</c>。那处现在保留（它表达"div 出生时的状态与默认值一致"），
    /// 但从此以后每一次真实变更都走本方法 —— 也就是这个原生属性现在<b>有两个写入方</b>，
    /// 一个是"出生时的一次"，一个是"受控的变更"。两处写的是同一个值域、同一个单位
    /// （都是 CSS 关键字字符串），所以不存在"谁后写谁生效"的单位错位风险；
    /// 但**以后要往这里加任何 overflow 相关的样式，必须只加在本方法里**。
    /// 同一个原生属性多个写入方是这座仓库踩过的坑（见 GTK3 的 ButtonHandler：
    /// <c>WidthRequest</c> 被属性映射与命令映射各写一次、单位不一致，实测排布错位）。
    /// </para>
    /// </summary>
    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;

        if (PlatformView?.View is { } div)
            DomApiInterop.SetStyle(div, "overflow", clipToBounds ? "hidden" : "visible");
    }

    /// <summary>
    /// <see cref="IView.Cursor"/> 的 Wasm 落地：写 div 的内联 <c>cursor</c>。
    ///
    /// <para>
    /// <b>本平台支持全部 <see cref="CursorShape"/> 成员</b>：CSS <c>cursor</c> 关键字
    /// 覆盖所有枚举值，且更宽。认不出的值降级为 <c>default</c>（见 <c>MapCursor</c>）。
    /// </para>
    ///
    /// <para>
    /// <b><see cref="CursorShape.Default"/> 的语义</b>：传空串给 <see cref="DomApiInterop.SetCursor"/>，
    /// 移除内联 cursor，交还样式表 / 平台决定（输入框可能是 text，按钮是 default）。
    /// </para>
    /// </summary>
    void ICursorSetter.SetCursor(CursorShape shape)
    {
        if (_cursor == shape) return;
        _cursor = shape;

        if (PlatformView?.View is not { } div) return;
        DomApiInterop.SetCursor(div, CursorShapeToCss(shape));
    }

    /// <summary>把 <see cref="CursorShape"/> 映射成 CSS <c>cursor</c> 关键字。</summary>
    internal static string CursorShapeToCss(CursorShape shape) => shape switch
    {
        CursorShape.Default => string.Empty, // 空串 = 移除内联 cursor，交还平台
        CursorShape.Arrow => "default",
        CursorShape.IBeam => "text",
        CursorShape.Wait => "wait",
        CursorShape.Cross => "crosshair",
        CursorShape.SizeUpDown => "ns-resize",
        CursorShape.SizeLeftRight => "ew-resize",
        CursorShape.SizeNorthWestSouthEast => "nwse-resize",
        CursorShape.SizeNorthEastSouthWest => "nesw-resize",
        CursorShape.SizeAll => "move",
        CursorShape.No => "not-allowed",
        CursorShape.Hand => "pointer",
        CursorShape.Help => "help",
        CursorShape.UpArrow => "n-resize",
        CursorShape.None => "none",
        _ => string.Empty,
    };

    // 最近一次下发的填充。留着它是因为渐变需要尺寸才能生成 CSS ——
    // 属性变更与布局完成是两个时刻，属性先到、尺寸后到，所以必须能"等尺寸来了再算一次"。
    Brush? _background;

    // 最近一次下发的边框。与 _background 同理：边框的圆角与描边也是写内联样式的，
    // 尺寸变化时需要重算（渐变边框虽然不支持，但圆角是常量、与尺寸无关，
    // 留着这三个值主要是为了让"背景与边框一起应用"这件事有个共同来源）。
    Thickness _borderThickness = Thickness.Zero;
    Brush? _borderBrush;
    CornerRadius _cornerRadius = CornerRadius.Zero;

    // 最近一次 SetFrame 给出的自身尺寸。零值 = 还没布局。
    Size _boxSize;

    // 上一次真正写进 DOM 的那一组内联样式（五条，见 BackgroundStyles 的
    // BackgroundCss.CacheKey）的合并串。SetFrame 每次尺寸变化都会走到重算逻辑，
    // 而这个值没变就说明没必要再碰 DOM。
    string? _appliedBackground;

    // 上一次真正写进 DOM 的边框样式（border-width / border-style / border-color 与
    // border-radius 四条）的合并串。理由同上。
    string? _appliedBorder;

    /// <summary>
    /// <see cref="IView.Background"/> 的 Wasm 落地：写 div 的内联样式。
    ///
    /// 复用 <c>DomApiInterop.SetBackgroundColor</c> / <c>SetStyle</c> ——
    /// 窗口那边也在用同一套入口，因为客户端这边 DOM 元素的背景本来就是同一件事。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>background-color</c>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <c>background-image: linear-gradient(...)</c>
    /// （CSS 里渐变属于"图像"，不是"颜色"）。</item>
    /// <item><see cref="ImageBrush"/> —— <c>background-image: url(…)</c> 加
    /// <c>background-size</c> / <c>-position</c> / <c>-repeat</c> 三条附属属性。
    /// <b><see cref="ImageSource.Path"/> 在本平台的语义是"站点相对 URL 或 http(s) URL"</b> ——
    /// 浏览器里 <c>file://</c> 被同源策略挡住，与桌面平台的直觉不同。
    /// <c>Bytes</c> / <c>Stream</c> 也支持（阶段四补上）：浏览器里没有文件系统可落，
    /// 只能内联成 <c>data:</c> URI —— base64 的字母表不含 CSS <c>url("…")</c> 的保留字符，
    /// 所以不需要额外转义。</item>
    /// <item>其余形态 —— <b>降级为不干预</b>，五条内联样式全部清空，
    /// 让 CSS 里可能存在的规则（主题类）重新生效。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>渐变为什么在这里还要挂 SetFrame</b>：CSS 的 <c>linear-gradient</c> 收的是"角度 + 沿途比例"，
    /// 而角度取决于盒子的宽高比 —— 同一个 <c>(0,0) → (1,1)</c> 在方盒与扁盒上是两个角度。
    /// 所以尺寸一变就得重算一次（见 <see cref="MapSetFrame"/>）。
    /// 收进来的角度由 <see cref="LinearGradientProjection"/> 统一算好，
    /// 这里只负责拼字符串 —— 几何不在 Bridge 里重复实现一遍。
    /// </para>
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        _background = brush;
        ApplyBackground();
    }

    /// <summary>
    /// <see cref="IBorder"/> 的 Wasm 落地：写 div 的 <c>border-width</c> / <c>border-style</c> /
    /// <c>border-color</c> / <c>border-radius</c> 内联样式。
    ///
    /// <para>
    /// <b>本平台支持哪些形态</b>：
    /// <list type="bullet">
    /// <item><see cref="SolidColorBrush"/> —— <c>border-width</c>（四值）+ <c>border-style</c>
    /// （<c>solid</c>）+ <c>border-color</c>。⚠️ 不能写 <c>border</c> 简写：它只收一个宽度，
    /// 四值串是非法值、会被浏览器<b>整条静默丢弃</b>（2026-09-18 实测踩坑），理由见
    /// <see cref="BackgroundStyles.ResolveBorder"/>。</item>
    /// <item><see cref="LinearGradientBrush"/> —— <b>降级为不画边框</b>。
    /// 原因见 <see cref="BackgroundStyles.ResolveBorder"/>：CSS 的渐变描边要用
    /// <c>border-image</c>，而它会覆盖 <c>border-radius</c>，两者无法同时成立。
    /// 本框架选择保住圆角。</item>
    /// <item><see cref="ImageBrush"/> —— <b>降级为不画边框</b>：贴图描边在 CSS 与原生
    /// 九条路里都没有对应语义（与径向渐变描边同类），本框架统一不做。</item>
    /// <item>圆角 —— <c>border-radius</c>，四值（左上/右上/右下/左下），与
    /// <see cref="CornerRadius"/> 的顺序一致。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>必须同时写 <c>box-sizing: border-box</c></b>（在
    /// <see cref="CreatePlatformElement"/> 里设一次即可）：CSS 默认按 <c>content-box</c>
    /// 解释宽高，边框会往<b>外</b>长。而 Core 的布局已经把边框算进外框了
    /// （见 <c>Border.ContentInset</c>），不修正就会出现"设了 2px 边框，元素实际大了 4px，
    /// 与兄弟元素重叠"。这与 GTK 侧的处理相同。
    /// </para>
    /// </summary>
    void IBorderSetter.SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        _borderThickness = thickness;
        _borderBrush = brush;
        _cornerRadius = cornerRadius;
        ApplyBorder();
    }

    /// <summary>
    /// 按当前边框值重写内联样式。内容与上次相同时整段跳过。
    /// </summary>
    void ApplyBorder()
    {
        if (PlatformView?.View is not { } div) return;

        BackgroundStyles.ResolveBorder(
            _borderBrush, _borderThickness, _cornerRadius,
            out var borderWidth, out var borderStyle, out var borderColor, out var radius);

        // ⚠️ 不能写 border 简写：它只收一个宽度，四值串是非法值、会被浏览器整条丢弃
        // （症状正是"radius 在、border 无"，见 ResolveBorder 的说明）。
        // 三条子属性成组写 —— 与 background-* 五条成组是同一条理由。
        var cacheKey = borderWidth + "|" + borderStyle + "|" + borderColor + "|" + radius;
        if (cacheKey == _appliedBorder) return;
        _appliedBorder = cacheKey;

        // 空字符串 = 移除该条内联样式，让 CSS 规则（主题类）重新生效 —— 与背景那五条同义。
        DomApiInterop.SetStyle(div, "border-width", borderWidth);
        DomApiInterop.SetStyle(div, "border-style", borderStyle);
        DomApiInterop.SetStyle(div, "border-color", borderColor);
        DomApiInterop.SetStyle(div, "border-radius", radius);
    }

    /// <summary>
    /// 按当前填充 / 自身尺寸重新生成内联样式并写进 DOM。内容与上次相同时整段跳过。
    /// </summary>
    void ApplyBackground()
    {
        if (PlatformView?.View is not { } div) return;

        // 五条都要写：CSS 里 background-* 各条是<b>独立</b>属性，只改其中几条会让
        // 上一次留下的其余几条继续生效（渐变底下叠着旧底色；
        // 或贴图换成纯色后 background-size 还留着，下次再设贴图时缩放突然不对）。
        var background = BackgroundStyles.Resolve(_background, _boxSize);

        if (background.CacheKey == _appliedBackground) return;
        _appliedBackground = background.CacheKey;

        DomApiInterop.SetStyle(div, "background-image", background.Image);
        DomApiInterop.SetBackgroundColor(div, background.Color);
        DomApiInterop.SetStyle(div, "background-size", background.Size);
        DomApiInterop.SetStyle(div, "background-position", background.Position);
        DomApiInterop.SetStyle(div, "background-repeat", background.Repeat);
    }

    /// <summary>
    /// 容器的属性映射。<see cref="IBorder"/> 的三个键注册在这里而非全局 <c>ViewMapper</c>
    /// —— 边框只对容器有意义（理由见 WinForms 同名成员的注释）。
    /// </summary>
    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper = new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper)
    {
        [nameof(IView.Width)] = MapWidth,
        [nameof(IView.Height)] = MapHeight,
        [nameof(IBorder.BorderThickness)] = MapBorder,
        [nameof(IBorder.BorderBrush)] = MapBorder,
        [nameof(IBorder.CornerRadius)] = MapBorder,
    };

    /// <summary>
    /// 把当前三个边框值一次性转交给平台侧。从 <c>virtualView</c> 重新取值的原因
    /// 见 GTK 同名成员 —— 三个键共用本函数，任意一个变化都要拿到"这一刻"的三个值。
    /// </summary>
    static void MapBorder(IPanelHandler viewHandler, IPanel virtualView)
    {
        if (viewHandler is not IBorderSetter setter) return;
        if (virtualView is not IBorder border) return;
        setter.SetBorder(border.BorderThickness, border.BorderBrush, border.CornerRadius);
    }

    public static ICommandMapper<IPanel, IPanelHandler> PanelCommandMapper = new CommandMapper<IPanel, IPanelHandler>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.Add] = MapAdd,
        [LayoutCommands.Insert] = MapAdd,
        [LayoutCommands.Remove] = MapRemove,
        [LayoutCommands.Clear] = MapClear,
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var div = DomApiInterop.CreateElement("div");
        // absolute 而非 relative：容器位置完全由父容器的 SetFrame 决定，
        // 不参与文档流，同级容器不会互相挤开。
        DomApiInterop.SetStyle(div, "position", "absolute");
        // overflow 的**初始**值：与 IView.ClipToBounds 的默认值（true）一致。
        // 之后每一次真实变更都走 IClipBoundsSetter.SetClipToBounds —— 那才是这个原生属性的
        // 受控写入点，别在别处再写一遍（理由见该方法的注释）。
        DomApiInterop.SetStyle(div, "overflow", "hidden");
        // box-sizing: border-box —— 不设的话边框会往<b>外</b>长，而 Core 的布局
        // 已经把边框算进外框了（见 IBorderSetter.SetBorder 的说明）。
        DomApiInterop.SetStyle(div, "box-sizing", "border-box");
        return new PlatformView<JSObject>(div, nint.Zero, div.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<JSObject> platformView)
    {
        if (platformView.View is not { } div) return;

        // 指针事件：DOM pointerdown/move/up/enter/leave/wheel → VirtualView.OnPointerXxx。
        // Wasm 的 PointerEvent 已统一鼠标/触摸/笔三类设备，pointerType 字段区分。
        _pointerDownHandle = _listeners.OnPointerEvent(div, "pointerdown", _onPointerDown);
        _pointerMoveHandle = _listeners.OnPointerEvent(div, "pointermove", _onPointerMove);
        _pointerUpHandle = _listeners.OnPointerEvent(div, "pointerup", _onPointerUp);
        _pointerEnterHandle = _listeners.OnPointerEvent(div, "pointerenter", _onPointerEnter);
        _pointerLeaveHandle = _listeners.OnPointerEvent(div, "pointerleave", _onPointerLeave);
        _wheelHandle = _listeners.OnPointerEvent(div, "wheel", _onWheel);

        // 手势事件目标：Safari trackpad 双指 pinch/rotate 经 gesturechange 上报 ——
        // 与指针事件同模式（句柄式订阅 + JS 侧缓存最近一次事件数据 + C# 回调内 JSON 现读）。
        _gestureOwner = virtualView as IGestureTarget;
        _gestureChangeHandle = _listeners.OnGestureEvent(div, "gesturechange", _onGestureChange);

        // pointerlockchange 是 document 级事件（不冒泡），与窗口级事件一样挂全局。
        // 回调不带值：新状态由 IsPointerLocked 现读 —— 与 watchThemeChanges 同立场。
        _pointerLockChangeHandle = _listeners.OnPointerLockChange(_onPointerLockChanged);
    }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<JSObject> platformView)
    {
        // 缓存随 DOM 节点一起作废 —— 下次连接会新建一个 div，
        // 若还认为"已经应用过"，新节点上就不会再写背景与边框。
        _appliedBackground = null;
        _appliedBorder = null;
        _borderBrush = null;
        _borderThickness = Thickness.Zero;
        _cornerRadius = CornerRadius.Zero;
        // 裁剪开关一并归零：下次连接会新建一个 div（出生时 overflow = hidden），
        // 若还留着上一轮的 false，"值没变"的判断会在新节点上错误地早退、不写 overflow。
        _clipToBounds = null;
        if (platformView.View is { } view) DomApiInterop.ClearChildren(view);

        // 取消指针事件订阅
        if (_pointerDownHandle != 0) { _listeners.Off(_pointerDownHandle); _pointerDownHandle = 0; }
        if (_pointerMoveHandle != 0) { _listeners.Off(_pointerMoveHandle); _pointerMoveHandle = 0; }
        if (_pointerUpHandle != 0) { _listeners.Off(_pointerUpHandle); _pointerUpHandle = 0; }
        if (_pointerEnterHandle != 0) { _listeners.Off(_pointerEnterHandle); _pointerEnterHandle = 0; }
        if (_pointerLeaveHandle != 0) { _listeners.Off(_pointerLeaveHandle); _pointerLeaveHandle = 0; }
        if (_wheelHandle != 0) { _listeners.Off(_wheelHandle); _wheelHandle = 0; }
        if (_pointerLockChangeHandle != 0) { _listeners.Off(_pointerLockChangeHandle); _pointerLockChangeHandle = 0; }
        if (_gestureChangeHandle != 0) { _listeners.Off(_gestureChangeHandle); _gestureChangeHandle = 0; }
        _gestureOwner = null;
        _pointerLockChanged = null;


        _cursor = null;
    }

    // ---- IPointerLocker ----
    //
    // 浏览器 Pointer Lock API 的桥接出口。Lock 成功后续鼠标事件仍派发到该视图，
    // 光标隐藏、不再受视口约束 —— 用于 FPS 视角、绘图笔刷追踪这类"只要增量"的交互。
    // IsPointerLocked 读 document.pointerLockElement，浏览器可单方面退出锁
    //（Esc / Tab 切走），所以不缓存。

    event EventHandler? IPointerLocker.PointerLockChanged
    {
        add => _pointerLockChanged += value;
        remove => _pointerLockChanged -= value;
    }

    /// <summary>
    /// 请求锁定指针到 document.body。失败（无用户手势 / 平台拒绝）静默返回 ——
    /// 与 IPointerLocker 契约一致（绝不抛）。
    /// </summary>
    void IPointerLocker.LockPointer() => DomApiInterop.RequestPointerLock();

    /// <summary>退出指针锁定。未锁时调也是无操作。绝不抛。</summary>
    void IPointerLocker.UnlockPointer() => DomApiInterop.ExitPointerLock();

    /// <summary>
    /// 指针当前是否被锁定。读 document.pointerLockElement —— 不缓存，
    /// 浏览器可单方面退出锁。
    /// </summary>
    bool IPointerLocker.IsPointerLocked => DomApiInterop.IsPointerLocked();

    /// <summary>pointerlockchange 回调：fire 事件，让订阅方回头读 IsPointerLocked。</summary>
    void OnPointerLockChanged() => _pointerLockChanged?.Invoke(this, EventArgs.Empty);

    // ---- 手势事件处理 ----
    //
    // Safari on macOS 的 gesturechange 事件同时携带 scale 与 rotation：
    //   scale —— 双指距离比（1.0 起始，>1 放大，<1 缩小）
    //   rotation —— 旋转角度（度，0 起始）
    // 同一原生事件被转述为 OnPinch + OnRotate 两次调用 —— 与 Android 的
    // ScaleGestureDetector.OnScale → OnPinch 是同一种"平台已合成、Core 透传"模式。
    // Chrome / Firefox 无 gesturechange 事件 —— 通道静默不报，与 IGestureTarget
    // "平台不支持就永不触发"契约一致。⚠️ 不在 JS 侧从 touch 合成 pinch/rotate。

    void OnGestureChange()
    {
        if (_gestureOwner is null) return;
        if (!TryParseGestureArgs(DomApiInterop.GetLastGestureData(), out var scale, out var rotation, out var x, out var y)) return;

        // 同步缓存到全局 PointerStateService —— 与指针事件同立场：
        // 平台已报告的状态是"记忆"（允许），不捏造是"不补全"。
        // Safari 的 gesturechange 不区分 phase（始终是 Changed），start/end 由
        // gesturestart/gestureend 上报 —— 本桥未订阅那两个事件，故这里只记 Changed。
        if (scale.HasValue)
            MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
                GestureType.Pinch, GesturePhase.Changed, scale: scale, deltaX: x, deltaY: y);
        if (rotation.HasValue)
            MxuiApplication.SharedApplication.PointerState.UpdateFromGestureEvent(
                GestureType.Rotate, GesturePhase.Changed, rotation: rotation, deltaX: x, deltaY: y);

        // 同一 gesturechange 拆成两次上报：Scale 进 OnPinch、Rotation 进 OnRotate。
        // 字段取舍遵循 GestureEventArgs 契约：Scale 仅 Pinch 填、Rotation 仅 Rotate 填。
        // NativeEvent 留 null —— JS 事件对象在回调结束后即被回收，持有跨调用的
        // 引用不可靠（与 PointerEventArgs.NativeEvent 在 Wasm 上同立场）。
        _gestureOwner.OnPinch(new GestureEventArgs
        {
            Scale = scale,
            X = x,
            Y = y,
        });
        _gestureOwner.OnRotate(new GestureEventArgs
        {
            Rotation = rotation,
            X = x,
            Y = y,
        });
    }

    /// <summary>
    /// 解析 JS 侧 onGestureEvent 传来的 JSON。解析失败返回 false（不抛，与"绝不抛"契约一致）。
    /// </summary>
    static bool TryParseGestureArgs(string json, out double? scale, out double? rotation, out double? x, out double? y)
    {
        scale = null; rotation = null; x = null; y = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            scale = GetOptionalDouble(root, "scale");
            rotation = GetOptionalDouble(root, "rotation");
            x = GetOptionalDouble(root, "x");
            y = GetOptionalDouble(root, "y");
            return true;
        }
        catch
        {
            return false;
        }
    }

    static void MapWidth(IPanelHandler viewHandler, IPanel virtualView)
    {
        var view = viewHandler.PlatformView?.View;
        if (view is null || virtualView is null) return;
        var w = $"{virtualView.Width}px";
        if (DomApiInterop.GetStyle(view, "width") != w) DomApiInterop.SetStyle(view, "width", w);
    }

    static void MapHeight(IPanelHandler viewHandler, IPanel virtualView)
    {
        var view = viewHandler.PlatformView?.View;
        if (view is null || virtualView is null) return;
        var h = $"{virtualView.Height}px";
        if (DomApiInterop.GetStyle(view, "height") != h) DomApiInterop.SetStyle(view, "height", h);
    }

    /// <summary>
    /// 挂载子视图，并落到 Core 指定的位置。
    ///
    /// <para>
    /// DOM 节点是有序的，且这些元素都是 <c>position:absolute</c> ——
    /// <b>DOM 里靠后的画在上面</b>，与 Core 的 <c>Children</c> 顺序一致。
    /// 所以直接用 <c>insertBefore(child, 参照物)</c> 插到正确位置，
    /// 而不是"一律 append 再用 z-index 补救"（那会引入第二个真相来源）。
    /// </para>
    ///
    /// <para>
    /// 参照物取 Core 的 <c>virtualView.Children[index + 1]</c> 对应的 DOM 节点。
    /// 若该位置没有下一个兄弟（说明是追加到末尾），或参照节点还没上 DOM，
    /// 就传 <c>null</c> —— 等价于 appendChild，这正好是"追加到末尾"的语义。
    /// </para>
    /// </summary>
    static void MapAdd(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;
        if (change.Child.Handler?.PlatformView?.View is not JSObject child) return;

        // index < 0 表示"追加到末尾"，直接 append，省掉一次查兄弟。
        if (change.Index < 0)
        {
            DomApiInterop.AppendChild(panel, child);
            return;
        }

        JSObject? reference = null;
        var siblings = virtualView.Children;
        if (change.Index < siblings.Count - 1
            && siblings[change.Index + 1].Handler?.PlatformView?.View is JSObject next)
        {
            reference = next;
        }

        DomApiInterop.InsertBefore(panel, child, reference);
    }

    static void MapRemove(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;
        if (change.Child.Handler?.PlatformView?.View is not JSObject child) return;

        DomApiInterop.RemoveChild(panel, child);
    }

    static void MapClear(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        var panel = viewHandler.PlatformView?.View;
        if (panel is null) return;
        DomApiInterop.ClearChildren(panel);
    }

    static void MapSetFrame(IPanelHandler viewHandler, IPanel virtualView, object? args)
    {
        if (args is not Rect rect) return;
        var view = viewHandler.PlatformView?.View;
        if (view is null) return;

        // 位置和尺寸都要落 —— rect 是「相对父容器」的坐标，与 WinForms 的
        // panel.Location、Android 的 LayoutParams.LeftMargin 同源。
        var left = $"{rect.X}px";
        var top = $"{rect.Y}px";
        var w = $"{rect.Width}px";
        var h = $"{rect.Height}px";
        if (DomApiInterop.GetStyle(view, "left") != left) DomApiInterop.SetStyle(view, "left", left);
        if (DomApiInterop.GetStyle(view, "top") != top) DomApiInterop.SetStyle(view, "top", top);
        if (DomApiInterop.GetStyle(view, "width") != w) DomApiInterop.SetStyle(view, "width", w);
        if (DomApiInterop.GetStyle(view, "height") != h) DomApiInterop.SetStyle(view, "height", h);

        // 记录自身尺寸并让背景重算一次。渐变的"角度"取决于盒子的宽高比
        // （同一个 (0,0)→(1,1) 在方盒和扁盒上是两个角度），而 Core 只在槽位真的
        // 变了的时候才发 SetFrame（见 View.Arrange 的短路），所以这里不会变成热路径。
        // 纯色与"尺寸未变"的情况都会被 ApplyBackground 里的缓存整段跳过。
        if (viewHandler is PanelHandler panel)
        {
            panel._boxSize = new Size(rect.Width, rect.Height);
            panel.ApplyBackground();
        }
    }

    // ---- 指针事件处理 ----
    //
    // DOM pointer 事件 → PointerEventArgs → VirtualView.OnPointerXxx。
    // 坐标用 offsetX/Y（相对目标元素，CSS px = 逻辑像素），正好是 Core 需要的"视图相对 DIP"。
    // pointerType 映射到 PointerDeviceType。

    void OnPointerDown()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.Pressed, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerPressed(args);
    }

    void OnPointerMove()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.Moved, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerMoved(args);
    }

    void OnPointerUp()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.Released, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerReleased(args);
    }

    void OnPointerEnter()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.Entered, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerEntered(args);
    }

    void OnPointerLeave()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.Exited, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerExited(args);
    }

    void OnWheel()
    {
        if (VirtualView is not IPointerTarget pv) return;
        if (!TryParsePointerArgs(DomApiInterop.GetLastPointerData(), PointerPhase.WheelChanged, out var args)) return;
        MxuiApplication.SharedApplication.PointerState.UpdateFromPointerEvent(args);
        pv.OnPointerWheelChanged(args);
    }

    /// <summary>
    /// 解析 JS 侧 onPointerEvent 传来的 JSON，构造 <see cref="PointerEventArgs"/>。
    /// 解析失败返回 false（不抛，与"绝不抛"契约一致）。
    /// </summary>
    static bool TryParsePointerArgs(string json, PointerPhase phase, out PointerEventArgs args)
    {
        args = null!;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var device = MapPointerType(root.GetProperty("pointerType").GetString() ?? string.Empty);
            var button = MapButton(root.GetProperty("button").GetInt32(), phase);

            // 物理字段按设备类型取舍。浏览器对 mouse 上报 pressure=0.5 是撒谎，对部分
            // 触摸设备上报 pressure=0 表示“无压感信息”——遵循 PointerEventArgs 的“不冒充”
            // 契约：mouse 一律留 null；touch 仅 pressure>0 时填压感并填接触面；pen 填压感/倾斜/旋转。
            double? pressure = null, contactWidth = null, contactHeight = null;
            double? tiltX = null, tiltY = null, twist = null;
            switch (device)
            {
                case PointerDeviceType.Touch:
                    pressure = GetOptionalPositive(root, "pressure");
                    contactWidth = GetOptionalDouble(root, "width");
                    contactHeight = GetOptionalDouble(root, "height");
                    break;
                case PointerDeviceType.Pen:
                    pressure = GetOptionalDouble(root, "pressure");
                    tiltX = GetOptionalDouble(root, "tiltX");
                    tiltY = GetOptionalDouble(root, "tiltY");
                    twist = GetOptionalDouble(root, "twist");
                    break;
                // Mouse / Unknown: 物理字段全部保持 null。
            }

            args = new PointerEventArgs(phase, device)
            {
                Button = button,
                Modifiers = MapModifiers(root),
                X = root.GetProperty("x").GetDouble(),
                Y = root.GetProperty("y").GetDouble(),
                IsPreciseWheel = phase == PointerPhase.WheelChanged && root.TryGetProperty("isPreciseWheel", out var precise) && precise.GetBoolean(),
                DeltaX = -GetOptionalDouble(root, "deltaX"), DeltaY = -GetOptionalDouble(root, "deltaY"),
                PointerId = root.GetProperty("pointerId").GetInt32(),
                Pressure = pressure,
                ContactWidth = contactWidth,
                ContactHeight = contactHeight,
                TiltX = tiltX,
                TiltY = tiltY,
                Twist = twist,
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    static PointerDeviceType MapPointerType(string type) => type switch
    {
        "mouse" => PointerDeviceType.Mouse,
        "touch" => PointerDeviceType.Touch,
        "pen" => PointerDeviceType.Pen,
        _ => PointerDeviceType.Unknown,
    };

    /// <summary>
    /// DOM button 编码：0=左, 1=中, 2=右, 3=X1, 4=X2。
    /// Moved/Entered/Exited/WheelChanged 阶段 button 为 -1 或无意义 → None。
    /// </summary>
    static MouseButton MapButton(int domButton, PointerPhase phase)
    {
        if (phase is PointerPhase.Moved or PointerPhase.Entered or PointerPhase.Exited or PointerPhase.WheelChanged)
            return MouseButton.None;
        return domButton switch
        {
            0 => MouseButton.Left,
            1 => MouseButton.Middle,
            2 => MouseButton.Right,
            3 => MouseButton.X1,
            4 => MouseButton.X2,
            _ => MouseButton.None,
        };
    }

    static ModifierKeys MapModifiers(JsonElement root)
    {
        var mods = ModifierKeys.None;
        if (root.GetProperty("ctrlKey").GetBoolean()) mods |= ModifierKeys.Ctrl;
        if (root.GetProperty("shiftKey").GetBoolean()) mods |= ModifierKeys.Shift;
        if (root.GetProperty("altKey").GetBoolean()) mods |= ModifierKeys.Alt;
        if (root.GetProperty("metaKey").GetBoolean()) mods |= ModifierKeys.Cmd;
        return mods;
    }

    /// <summary>
    /// 读可选 double 字段；缺失或非数返回 null（不抛，与“绝不抛”契约一致）。
    /// </summary>
    static double? GetOptionalDouble(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var el)) return null;
        if (el.ValueKind != JsonValueKind.Number) return null;
        return el.GetDouble();
    }

    /// <summary>
    /// 读可选 double 字段，仅在 &gt; 0 时返回；缺失/非数/&lt;=0 返回 null。
    /// 用于压感这类“0 表示无信息”的字段，避免用 0 冒充。
    /// </summary>
    static double? GetOptionalPositive(JsonElement root, string name)
    {
        var v = GetOptionalDouble(root, name);
        return v is > 0 ? v : null;
    }
}

