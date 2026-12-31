using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// JS DOM 互操作封装：通过 JSImport 调用 mxui-dom.js 中的函数，
/// 所有 WASM Handler 通过此类操作 DOM 元素。
/// .NET 8+ 使用 JSImport 模式（非 .NET 7 的 JSObject.CallMethod）。
/// </summary>
public static partial class DomApiInterop
{
    [JSImport("selectTextRange", __mxui)]
    internal static partial void SelectTextRange(JSObject editor, int start, int end, bool backward);
    [JSImport("onTextEdit", __mxui)]
    internal static partial int OnTextEdit(JSObject editor, [JSMarshalAs<JSType.Function<JSType.String, JSType.String, JSType.Number, JSType.String>>] Func<string, string, int, string> convert,
        [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> commit);
    [JSImport("editText", __mxui)]
    internal static partial int EditText(JSObject editor, string command, string value, bool query);
    [JSImport("getTextSelection", __mxui)]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    public static partial double[] GetTextSelection(JSObject element);
    [JSImport("setTextSelection", __mxui)]
    public static partial void SetTextSelection(JSObject element, int start, int end);
    [JSImport("softKeyboardCapabilities", __mxui)]
    public static partial int SoftKeyboardCapabilities();
    [JSImport("setSoftKeyboardVisible", __mxui)]
    public static partial int SetSoftKeyboardVisible(JSObject element, bool visible);
    [JSImport("getSystemLanguage", __mxui)]
    public static partial string GetSystemLanguage();
    [JSImport("watchSystemLanguage", __mxui)]
    public static partial int WatchSystemLanguage([JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("unwatchSystemLanguage", __mxui)]
    public static partial void UnwatchSystemLanguage(int handle);

    const string __mxui = "mxui";

    [JSImport("notifyApplicationReady", __mxui)]
    public static partial void NotifyApplicationReady();

    // —— 元素创建与操作 ——
    [JSImport("createElement", __mxui)]
    public static partial JSObject CreateElement(string tag);

    [JSImport("setStyle", __mxui)]
    public static partial void SetStyle(JSObject element, string property, string value);

    [JSImport("getStyle", __mxui)]
    public static partial string GetStyle(JSObject element, string property);

    [JSImport("setText", __mxui)]
    public static partial void SetText(JSObject element, string text);

    [JSImport("getText", __mxui)]
    public static partial string GetText(JSObject element);

    [JSImport("appendChild", __mxui)]
    public static partial void AppendChild(JSObject parent, JSObject child);

    /// <summary>
    /// 把 <paramref name="child"/> 插到 <paramref name="reference"/> 之前。
    ///
    /// <para>
    /// <paramref name="reference"/> 传 <c>null</c> 等价于 <see cref="AppendChild"/> ——
    /// 这是 DOM 的语义，正好用来承载"Core 的 index 指向末尾"那种情况。
    /// </para>
    ///
    /// <para>
    /// 顺序即绘制层次：这些元素都是 <c>position:absolute</c>，DOM 里靠后的画在上面。
    /// 所以不能用"一律 append 再靠 z-index 补救" —— 那会引入第二个真相来源。
    /// 详见 <see cref="LayoutCommands.Insert"/> 的契约说明。
    /// </para>
    /// </summary>
    [JSImport("insertBefore", __mxui)]
    public static partial void InsertBefore(JSObject parent, JSObject child, JSObject? reference);

    [JSImport("removeChild", __mxui)]
    public static partial void RemoveChild(JSObject parent, JSObject child);

    [JSImport("clearChildren", __mxui)]
    public static partial void ClearChildren(JSObject element);

    // —— 属性操作 ——
    [JSImport("setAttribute", __mxui)]
    public static partial void SetAttribute(JSObject element, string name, string value);

    [JSImport("getAttribute", __mxui)]
    public static partial string GetAttribute(JSObject element, string name);

    /// <summary>
    /// 属性是否存在。判"布尔属性在不在"<b>必须</b>用本函数，不能用
    /// <see cref="GetAttribute"/> 的返回值去比 <c>null</c>。
    ///
    /// <para>
    /// <b>为什么</b>：本桥的 getter 有一条统一约定 —— "永远返回字符串，缺失给空串"
    /// （见 mxui.js 的类型契约注释）。于是 <see cref="GetAttribute"/> 在属性不存在时
    /// 返回 <c>""</c> 而不是 <c>null</c>，C# 侧写
    /// <c>GetAttribute(...) is null</c> 恒为 <c>false</c>、
    /// <c>is not null</c> 恒为 <c>true</c> —— 两个判断都永远走同一边，看起来有分支其实没有。
    /// </para>
    ///
    /// <para>
    /// <b>这不是洁癖</b>：<c>disabled=""</c>（属性存在、值为空串）是禁用；
    /// 属性整个不存在才是启用。把"有没有"与"值是什么"混在一起，
    /// 症状正是"设了禁用却依然能点" —— 而代码里那两个 <c>null</c> 判断<b>读起来完全正确</b>，
    /// 是最难查的一类。DOM 自己就把这两件事分成了 <c>getAttribute</c> 与
    /// <c>hasAttribute</c> 两个 API，本桥照搬这个区分。
    /// </para>
    /// </summary>
    [JSImport("hasAttribute", __mxui)]
    public static partial bool HasAttribute(JSObject element, string name);

    [JSImport("removeAttribute", __mxui)]
    public static partial void RemoveAttribute(JSObject element, string name);

    [JSImport("setProperty", __mxui)]
    public static partial void SetProperty(JSObject element, string prop, string val);

    [JSImport("getProperty", __mxui)]
    public static partial string GetProperty(JSObject element, string prop);

    // —— document / body ——
    [JSImport("getBody", __mxui)]
    public static partial JSObject GetBody();

    [JSImport("getDocumentTitle", __mxui)]
    public static partial string GetDocumentTitle();

    [JSImport("setDocumentTitle", __mxui)]
    public static partial void SetDocumentTitle(string title);

    // —— 设备信息 ——
    [JSImport("getDevicePixelRatio", __mxui)]
    public static partial double GetDevicePixelRatio();

    /// <summary>
    /// 屏幕度量（四次取值合成一次调用，省掉三趟互操作往返）：
    /// <c>[0]=width [1]=height [2]=availWidth [3]=availHeight</c>，单位 CSS px。
    /// 取不到（无 <c>screen</c> 对象）时四个都是 <c>0</c> —— 那是"报不出"，由
    /// <see cref="Displays"/> 判成"无屏幕"而不是当成"一块 0×0 的屏"。
    /// </summary>
    [JSImport("getScreenMetrics", __mxui)]
    public static partial double[] GetScreenMetrics();

    /// <summary>
    /// 开始观测屏幕变化（见 mxui.js 里的实现注释：靠 <c>matchMedia</c> 的
    /// <c>resolution</c> 查询捕捉 devicePixelRatio 变化）。
    /// 回调可能被调用多次，每次之后都会自动重新武装。
    /// </summary>
    [JSImport("watchScreenChanges", __mxui)]
    public static partial void WatchScreenChanges([JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>停止观测（与 <see cref="WatchScreenChanges"/> 成对）。未开始时调用也安全。</summary>
    [JSImport("stopScreenChanges", __mxui)]
    public static partial void StopScreenChanges();

    // —— 系统主题（prefers-color-scheme）——

    /// <summary>
    /// 读浏览器当前的颜色方案偏好：<c>"dark"</c> / <c>"light"</c>；
    /// <c>""</c> 表示读不出来（运行时没有 <c>matchMedia</c>），由
    /// <see cref="SystemThemeProvider"/> 映射成 <c>null</c>。
    /// <b>空串不是浅色</b> —— 这条通道要区分"没设置"与"读不出来"。
    /// </summary>
    [JSImport("getSystemTheme", __mxui)]
    public static partial string GetSystemTheme();

    /// <summary>
    /// 开始观测系统主题变化（同一 <c>prefers-color-scheme</c> 媒体查询的 <c>change</c> 事件）。
    /// 回调不带值：变化后的主题由 C# 侧回头调 <see cref="GetSystemTheme"/> 现读。
    /// </summary>
    [JSImport("watchThemeChanges", __mxui)]
    public static partial void WatchThemeChanges([JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>停止观测（与 <see cref="WatchThemeChanges"/> 成对）。未开始时调用也安全。</summary>
    [JSImport("stopThemeChanges", __mxui)]
    public static partial void StopThemeChanges();

    /// <summary>Own only the document's color-scheme declaration, not user foreground/background values.</summary>
    [JSImport("beginApplicationColorScheme", __mxui)]
    public static partial int BeginApplicationColorScheme(string scheme);
    [JSImport("setApplicationColorScheme", __mxui)]
    public static partial void SetApplicationColorScheme(int lease, string scheme);
    [JSImport("endApplicationColorScheme", __mxui)]
    public static partial void EndApplicationColorScheme(int lease);

    // —— 视口（WASM 的"窗口客户区"）——
    // 取自 documentElement 而非 body：body 是内容宿主，尺寸是布局输出，不能反过来当输入。
    [JSImport("getViewportWidth", __mxui)]
    public static partial int GetViewportWidth();

    [JSImport("getViewportHeight", __mxui)]
    public static partial int GetViewportHeight();

    [JSImport("getWindowEnvironment", __mxui)]
    public static partial double[] GetWindowEnvironment();
    [JSImport("getWindowViewportDivision", __mxui)]
    internal static partial double[] GetWindowViewportDivision();
    [JSImport("getWindowInputPane", __mxui)]
    internal static partial double[] GetWindowInputPane();
    [JSImport("watchWindowEnvironment", __mxui)]
    public static partial int WatchWindowEnvironment([JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("unwatchWindowEnvironment", __mxui)]
    public static partial void UnwatchWindowEnvironment(int handle);

    /// <summary>
    /// 读元素在<b>视口坐标</b>下的矩形 <c>[left, top, width, height]</c>（CSS px = 逻辑像素）。
    ///
    /// <para>
    /// 与 <c>PopupGeometry.GetAnchorRect</c> 的区别<b>只在原点</b>：那个是文档坐标
    ///（视口坐标 + 滚动量，浮层定位要的），这个是裸 <c>getBoundingClientRect</c>。
    /// 全局指针监控缓存的 <c>clientX/clientY</c> 是视口坐标，
    /// 而 <see cref="IScreenCoordinateMapper"/> 的契约是"入参坐标系 = <c>Poll()</c> 报出的那个"，
    /// 所以换算必须用这一份。
    /// </para>
    ///
    /// <para>
    /// <b>返回空数组表示拿不到</b>（元素为 null / 不是元素），不是 <c>[0,0,0,0]</c> ——
    /// 后者在"元素正好贴着视口左上角"时是<b>合法答案</b>，两种情形不能混。
    /// </para>
    /// </summary>
    [JSImport("getViewportRect", __mxui)]
    public static partial double[] GetViewportRect(JSObject element);

    // —— 全屏 ——
    [JSImport("requestFullscreen", __mxui)]
    public static partial void RequestFullscreen(JSObject element);

    [JSImport("exitFullscreen", __mxui)]
    public static partial void ExitFullscreen();

    // —— 显示控制 ——
    [JSImport("setDisplay", __mxui)]
    public static partial void SetDisplay(JSObject element, string value);

    [JSImport("getDisplay", __mxui)]
    public static partial string GetDisplay(JSObject element);

    [JSImport("focusElement", __mxui)]
    public static partial void FocusElement(JSObject element);

    // —— 透明度 / 背景 ——
    [JSImport("setOpacity", __mxui)]
    public static partial void SetOpacity(JSObject element, string value);

    [JSImport("getOpacity", __mxui)]
    public static partial string GetOpacity(JSObject element);

    [JSImport("setBackgroundColor", __mxui)]
    public static partial void SetBackgroundColor(JSObject element, string color);

    /// <summary>
    /// 文本测量（TextBlock 的自然尺寸通道）：量一段文字排版的实际尺寸，
    /// 返回 <c>[width, height]</c>，单位 CSS px（= 逻辑像素）。
    /// 实现见 mxui.js 的 <c>measureTextBlock</c> —— 用隐藏的真实 div 量，
    /// 与 TextBlockHandler 的渲染同引擎同源；<c>offsetWidth/Height</c> 读取
    /// 会强制同步排版，所以整条调用链是同步的。
    /// 返回数组而不是 out 参数：JSImport 源生成器不支持 out/ref 形参
    /// （与 <see cref="GetScreenMetrics"/> 同一条约定）。
    /// </summary>
    /// <param name="text">要量的文字。</param>
    /// <param name="fontCss">完整 font 简写；空串 = 浏览器默认字体（与 handler"默认实例不写字体"同义）。</param>
    /// <param name="wrap">true = pre-wrap（折行），false = pre（单行）。</param>
    /// <param name="maxWidth">折行约束宽（CSS px）；非折行或无约束传 <see cref="double.PositiveInfinity"/>（JS 侧 isFinite 判掉）。</param>
    /// <param name="lineHeightCss">line-height 值（如 "20px"）；空串 = normal。</param>
    [JSImport("measureTextBlock", __mxui)]
    public static partial double[] MeasureTextBlock(string text, string fontCss,
        [MarshalAs(UnmanagedType.I1)] bool wrap, double maxWidth, string lineHeightCss);

    /// <summary>
    /// 量一个按钮的内容尺寸。实现见 mxui.js 的 <c>measureButton</c> —— 在常驻隐藏宿主里
    /// 复用一个<b>离场</b> <c>&lt;button&gt;</c>，复制传入元素的文本与<b>非几何</b>内联样式后
    /// 读 <c>offsetWidth/Height</c>。
    ///
    /// <para>
    /// <b>为什么不量元素自己</b>：本桥把 <c>left</c> / <c>top</c> / <c>width</c> / <c>height</c>
    /// 写进元素内联样式，量它只会把"上一步布局给的框"回声成"内容想要的尺寸"。
    /// </para>
    ///
    /// <para>
    /// 返回数组而不是 out 参数 —— 与 <see cref="MeasureTextBlock"/> 同一条约定
    /// （JSImport 源生成器不支持 out/ref 形参）。返回值单位是 CSS 像素（即框架的逻辑像素）。
    /// </para>
    /// </summary>
    /// <param name="element">活跃的按钮元素（只借它的文本与非几何内联样式）。</param>
    [JSImport("measureButton", __mxui)]
    public static partial double[] MeasureButton(JSObject element);

    // —— 事件监听（Action 需 JSMarshalAs 标注封送方式）——
    [JSImport("addEventListener", __mxui)]
    public static partial void AddEventListener(JSObject element, string eventType, [JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("removeEventListener", __mxui)]
    public static partial void RemoveEventListener(JSObject element, string eventType, [JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("on", __mxui)]
    public static partial int On(JSObject el, string type, [JSMarshalAs<JSType.Function>] Action callback);

    // window 级事件（resize / beforeunload 只能挂在 window 上，挂 body 不触发）。
    // 同样返回句柄，用 Off(handle) 移除。
    [JSImport("onWindow", __mxui)]
    public static partial int OnWindow(string type, [JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>One non-persisted pagehide callback. Cached documents keep their application alive.</summary>
    [JSImport("onDocumentDiscard", __mxui)]
    public static partial int OnDocumentDiscard([JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("watchApplicationState", __mxui)]
    public static partial int WatchApplicationState([JSMarshalAs<JSType.Function>] Action callback);

    [JSImport("getApplicationState", __mxui)]
    public static partial string GetApplicationState(int handle);

    [JSImport("unwatchApplicationState", __mxui)]
    public static partial void UnwatchApplicationState(int handle);

    [JSImport("watchSystemUiPreferences", __mxui)]
    public static partial int WatchSystemUiPreferences([JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("getSystemUiPreferences", __mxui)]
    public static partial string GetSystemUiPreferences(int handle);
    [JSImport("unwatchSystemUiPreferences", __mxui)]
    public static partial void UnwatchSystemUiPreferences(int handle);

    [JSImport("off", __mxui)]
    public static partial void Off(int handle);

    /// <summary>
    /// 订阅指针事件（pointerdown/move/up/enter/leave/wheel）。
    /// 回调无参；事件数据（offsetX/Y、button、modifier keys、delta 等）由
    /// <see cref="GetLastPointerData"/> 在回调内同步读取（JS 单线程保证安全）。
    /// 返回句柄，用 <see cref="Off"/> 移除。
    /// </summary>
    [JSImport("onPointerEvent", __mxui)]
    public static partial int OnPointerEvent(JSObject el, string type, [JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>取最近一次指针事件的 JSON 数据（在 onPointerEvent 回调内调用）。</summary>
    [JSImport("getLastPointerData", __mxui)]
    public static partial string GetLastPointerData();

    // —— 全局鼠标监听（PointerMonitorProvider 的 Wasm 落地）——
    // 浏览器没有"读当前鼠标位置/按键"的同步 API，只能挂 document 级监听持续缓存最新值，
    // C# 侧的 Poll() 回头读这份缓存。与 onPointerEvent 的区别：
    // 那是 per-element、事件触发的；这是 document 级、由应用订阅后才挂上的。
    //
    // 监听三类事件：mousemove（位置，rAF 节流）+ pointerdown/pointerup（按钮态，同步）。
    // 只挂 mousemove 会漏掉"点击但未移动"——按钮态停在旧值，读数不更新。
    // 起停由 PointerMonitorProvider.StartWatching / StopWatching 驱动（不是启动即常开）。

    /// <summary>
    /// 启动 document 级全局鼠标监听（mousemove + pointerdown/pointerup）。幂等 —— 重复调用安全。
    /// 在 capture 阶段监听，确保不会被元素的 stopPropagation 拦掉，且按钮态先于元素事件落库。
    /// </summary>
    [JSImport("startGlobalMousePolling", __mxui)]
    public static partial void StartGlobalMousePolling([JSMarshalAs<JSType.Function>] Action? callback);

    /// <summary>停止全局鼠标监听。幂等。</summary>
    [JSImport("stopGlobalMousePolling", __mxui)]
    public static partial void StopGlobalMousePolling();

    /// <summary>
    /// 取最近一次鼠标事件缓存的鼠标状态（JSON 字符串）。
    /// 未启动监听 / 尚未收到事件时返回空串 —— 由调用方判 null。
    /// 字段：<c>clientX/clientY</c>（视口坐标）、<c>buttons</c>（位域）、
    /// <c>ctrlKey/shiftKey/altKey/metaKey</c>。
    /// </summary>
    [JSImport("getPolledPointerState", __mxui)]
    public static partial string GetPolledPointerState();

    /// <summary>设置元素的 CSS cursor。shape 为空串时移除内联 cursor（交还平台决定）。</summary>
    [JSImport("setCursor", __mxui)]
    public static partial void SetCursor(JSObject element, string shape);

    // —— 指针锁定（Pointer Lock API）——
    // 浏览器原生 API：requestPointerLock / exitPointerLock / pointerLockElement。
    // 用于 FPS 视角、绘图笔刷追踪等"光标隐藏 + 纯增量移动"场景。
    // 不传元素参数：锁定到 document.body —— Wasm 应用整页就是宿主，没有更小的"画布"概念。

    /// <summary>
    /// 请求锁定指针到 <c>document.body</c>。失败（无用户手势 / 平台拒绝）静默返回，
    /// 不抛 —— 与 <see cref="IPointerLocker"/> 契约一致。
    /// </summary>
    [JSImport("requestPointerLock", __mxui)]
    public static partial void RequestPointerLock();

    /// <summary>退出指针锁定。未锁时调也安全。绝不抛。</summary>
    [JSImport("exitPointerLock", __mxui)]
    public static partial void ExitPointerLock();

    /// <summary>
    /// 指针当前是否被锁定。读 <c>document.pointerLockElement</c>，
    /// 浏览器单方面退出锁（Esc / Tab 切走）时立即变 false。
    /// </summary>
    [JSImport("isPointerLocked", __mxui)]
    [return: JSMarshalAs<JSType.Boolean>]
    public static partial bool IsPointerLocked();

    /// <summary>
    /// 订阅 document 的 <c>pointerlockchange</c> 事件。回调不带值 ——
    /// 新状态由 C# 侧回头调 <see cref="IsPointerLocked"/> 现读，
    /// 与 <see cref="WatchThemeChanges"/> 同立场（避免"事件参数"与"权威读"两个真相来源）。
    /// 返回句柄，用 <see cref="Off"/> 移除。
    /// </summary>
    [JSImport("onPointerLockChange", __mxui)]
    public static partial int OnPointerLockChange([JSMarshalAs<JSType.Function>] Action callback);

    // —— 手势事件（Safari trackpad 的 gesturestart/change/end）——
    // Safari on macOS 对触控板双指 pinch/rotate 上报原生 gesture 事件，提供
    // event.scale 与 event.rotation。其它浏览器（Chrome/Firefox/Win）无此事件，
    // 手势通道静默不报 —— 与 IGestureTarget "平台不支持就永不触发"契约一致。
    // ⚠️ 不在 JS 侧从 touch 事件合成 pinch/rotate —— 那是"补全"，违反"转述不补全"。

    /// <summary>
    /// 订阅元素的手势事件（gesturestart / gesturechange / gestureend）。
    /// 与 <see cref="OnPointerEvent"/> 同模式：回调无参，事件数据由
    /// <see cref="GetLastGestureData"/> 在回调内同步读取（JS 单线程保证安全）。
    /// </summary>
    [JSImport("onGestureEvent", __mxui)]
    public static partial int OnGestureEvent(JSObject el, string type, [JSMarshalAs<JSType.Function>] Action callback);

    /// <summary>取最近一次手势事件的 JSON 数据（在 onGestureEvent 回调内调用）。</summary>
    [JSImport("getLastGestureData", __mxui)]
    public static partial string GetLastGestureData();

    // —— 键盘（window 级 keydown / keyup / blur）——
    //
    // 与指针 / 手势同一模式：回调无参，载荷 JSON 进缓存，C# 在回调内同步读取
    // （JS 单线程保证"回调执行期间缓存必然属于本次事件"）。preventDefault 不由 JS
    // 自动调 —— 吃不吃事件由 Core 路由的 KeyEventArgs.Handled 决定，C# 在回调内
    // 调 PreventLastKeyboardDefault() 对缓存的事件对象补刀（回调同步，对象还活着）。

    /// <summary>订阅 window 级键盘事件（"keydown" / "keyup"）。返回句柄，用 <see cref="Off"/> 移除。</summary>
    [JSImport("onKeyboardEvent", __mxui)]
    public static partial int OnKeyboardEvent(string type, [JSMarshalAs<JSType.Function>] Action callback);
    /// <summary>Capture an accessibility editor's application-preedit keys before its native editing handler.</summary>
    [JSImport("onKeyboardEvent", __mxui)]
    public static partial int OnKeyboardEvent(string type, [JSMarshalAs<JSType.Function>] Action callback, bool capturePreedit);

    /// <summary>取最近一次键盘事件的 JSON 数据（在 OnKeyboardEvent 回调内调用）。</summary>
    [JSImport("getLastKeyboardData", __mxui)]
    public static partial string GetLastKeyboardData();

    /// <summary>
    /// 对缓存的上一次键盘事件调 <c>preventDefault()</c>。在 OnKeyboardEvent 回调内、
    /// 路由结束且 <see cref="KeyEventArgs.Handled"/> 为真时调用。
    /// </summary>
    [JSImport("preventLastKeyboardDefault", __mxui)]
    public static partial void PreventLastKeyboardDefault();

    /// <summary>页面失焦时清空键盘缓存（按住的键不会再收到 keyup，不清会卡死状态跟踪）。</summary>
    [JSImport("clearKeyboardState", __mxui)]
    public static partial void ClearKeyboardState();

    // —— 文件对话框（<input type="file">）——
    //
    // 与其余各桥最大的不同：浏览器没有"对话框对象"这个可长期持有的东西 ——
    // 承载它的是一个 <input type="file"> 元素，而该元素**每次选取后必须重建**
    // （同一个元素再点不会触发 change）。
    // 所以这五个入口里，前两个负责"造/扔元素"，pickFile 负责"点开并等结果"，
    // readFileAsBase64 负责"事后取内容"，triggerDownload 是 Save 形态的降级路径。

    /// <summary>建一个隐藏的 <c>&lt;input type="file"&gt;</c> 并挂到 body 上。</summary>
    [JSImport("createFileInput", __mxui)]
    public static partial JSObject CreateFileInput();

    /// <summary>把元素从文档里摘掉。<b>不代表它交出的 <c>File</c> 就不能读了</b> —— 那由 JS 侧自己的登记表保证。</summary>
    [JSImport("removeFileInput", __mxui)]
    public static partial void RemoveFileInput(JSObject input);

    /// <summary>
    /// 点开选择器，等用户在系统/浏览器界面里操作完。
    /// 回调收到的是一段 JSON（见 mxui.js 里 <c>pickFile</c> 的注释），
    /// <c>{"status":"canceled"}</c> 表示用户取消 —— 那是正常答案，不是失败。
    ///
    /// <para>⚠️ <b>带参数的委托必须把参数类型也写进 <c>JSType.Function&lt;&gt;</c></b>：
    /// 光写 <c>[JSMarshalAs&lt;JSType.Function&gt;]</c> 只覆盖**无参**委托，
    /// 换成 <c>Action&lt;string&gt;</c> 会报 <c>SYSLIB1072</c>（"Type Action&lt;string&gt; is not
    /// supported by source-generated JavaScript interop"），
    /// 并**连带**吐出一段引用 <c>JSMarshalerType.None</c> 的生成代码错误 ——
    /// 于是同一个根因在输出里出现好几条，真因反而被淹没。</para>
    /// </summary>
    [JSImport("pickFile", __mxui)]
    public static partial void PickFile(JSObject input, [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> callback);

    /// <summary>
    /// 按 <c>pickFile</c> 给出的 id 取回该文件的<b>全部内容</b>（base64）。
    /// 拿不到（id 不存在 / 读失败）时回调空串。
    /// </summary>
    [JSImport("readFileAsBase64", __mxui)]
    public static partial void ReadFileAsBase64(int id, [JSMarshalAs<JSType.Function<JSType.String>>] Action<string> callback);

    /// <summary>旧版显式空文件下载助手（兼容保留）；FileDialog Save 已改用分块真实内容提交。</summary>
    [JSImport("triggerDownload", __mxui)]
    [return: JSMarshalAs<JSType.Boolean>]
    public static partial bool TriggerDownload(string name, string mimeType);

    [JSImport("beginDownload", __mxui)]
    public static partial int BeginDownload(string name, string mimeType);

    [JSImport("appendDownload", __mxui)]
    public static partial void AppendDownload(int id,
        [JSMarshalAs<JSType.Array<JSType.Number>>] byte[] bytes, int count);

    [JSImport("commitDownload", __mxui)]
    public static partial bool CommitDownload(int id);

    [JSImport("abortDownload", __mxui)]
    public static partial void AbortDownload(int id);

    // —— 消息框（window.alert / window.confirm）——
    // 两个都是**同步阻塞**的（阻塞整个标签页），所以调用方拿到返回值时用户已经操作完了。
    // 文案 / 按钮字 / 图标全由浏览器自绘，见 mxui.js 里那一节的说明。

    /// <summary>
    /// <c>window.alert</c>：一个确定键，<b>没有返回值</b>。
    /// 它只可能是"一键确定"这一档（<c>MessageBoxButtons.Ok</c>）。
    ///
    /// <para>
    /// ⚠️ 它<b>没有</b> "用户有没有真的看到"这个信号 —— 沙箱 iframe 里浏览器会静默忽略
    /// （见 mxui.js 的说明），本方法无从分辨。<b>刻意不加返回值</b>：
    /// 加一个恒为 <c>true</c> 的 bool 只会让人以为那里有信息。
    /// </para>
    /// </summary>
    [JSImport("showAlert", __mxui)]
    public static partial void ShowAlert(string message);

    /// <summary>
    /// <c>window.confirm</c>：确定/取消两键，<c>true</c> / <c>false</c>。
    /// 两个键在契约里的语义由调用方按槽位翻（见 <c>MessageBoxCallPlan</c>）——
    /// 浏览器画在按钮上的字（通常是"确定 / 取消"）与语义无关。
    /// </summary>
    [JSImport("showConfirm", __mxui)]
    [return: JSMarshalAs<JSType.Boolean>]
    public static partial bool ShowConfirm(string message);

    // —— iframe（WebView）专用操作已迁至 Mxui.Wasm.WebView 子桥的 WebViewDomInterop（独立模块 mxui-webview） ——

    /// <summary>devicePixelRatio 作为 float</summary>
    public static float DevicePixelRatio => (float)GetDevicePixelRatio();

    /// <summary>body 元素</summary>
    public static JSObject Body => GetBody();
}
