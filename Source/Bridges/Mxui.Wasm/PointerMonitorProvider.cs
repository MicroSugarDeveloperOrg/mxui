using System.Text.Json;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// Wasm 桥的全局指针监控：把浏览器 <c>document</c> 级的指针事件流接给 Core 的
/// <see cref="IMxuiApplication.PointerMonitor"/>。
///
/// <para>
/// 由应用启动时注册：<c>.UsePointerMonitor&lt;PointerMonitorProvider&gt;()</c>，之后从
/// <c>MxuiApplication.SharedApplication.PointerMonitor</c> 取用。
/// <b>漏写这一句的后果是 <see cref="IPointerMonitorProvider.IsSupported"/> 为 <c>false</c>、
/// <see cref="Poll"/> 恒为 <c>null</c></b> —— 不会崩，但应用会以为这个平台监控不了指针。
/// </para>
///
/// <para>
/// <b>为什么这个桥是 <see cref="PointerMonitorMode.GlobalEvent"/> 而不是轮询</b>：
/// 浏览器<b>没有"同步读当前鼠标位置"的 API</b>（<c>MouseEvent</c> 只在回调里存在，
/// 出了回调即被回收），所以"定时去问"这条路在 Web 上根本不存在 —— 只能挂监听、
/// 让事件推过来。这与桌面三桥的处境正好相反（那边有同步读数、只能靠钩子拿事件流）。
/// 于是 Wasm 成了唯一一个"天然的事件源、零钩子、零杀软风险"的落地 ——
/// <see cref="PointerMonitorMode.GlobalEvent"/> 这一档存在的意义就在这里。
/// </para>
///
/// <para>
/// ⚠️ <b>能力边界要如实说清</b>：这个"全局"指的是<b>页面内全局</b> ——
/// <c>document</c> 覆盖整个页面，包括任何 DOM 元素之上；但浏览器沙箱之外
/// （别的标签页、别的应用）一概不可达。所谓"跨应用"在 Web 上不存在这个概念，
/// 所以这个桥的覆盖面实际与"应用窗口内"等价 —— 与 iOS / Android / Wayland
/// 的降级结果相同，只是<b>原因</b>不同（那是做不到，这是没有那个世界）。
/// </para>
///
/// <para>
/// <b>事件语义</b>：JS 侧挂三类监听 —— <c>mousemove</c>（位置，rAF 节流）+
/// <c>pointerdown</c> / <c>pointerup</c>（按钮态，<b>同步</b>）。
/// 后两者的同步性是必须的：只挂 <c>mousemove</c> 会漏掉"点击但未移动"——
/// 按钮态停在旧值，读数不更新（这正是 Sample.Wasm 的 SystemInfoWindow
/// 探测区曾经报的那个缺陷）。详见 <c>mxui.js</c> 里 <c>_recordPolledMouse</c> 的注释。
/// </para>
///
/// <para>
/// <b>生命周期</b>：<see cref="StartWatching"/> 才挂监听、<see cref="StopWatching"/> 摘掉 ——
/// 与桌面三桥的"起停定时器"同一条纪律。所以"页面一加载就在跑全局监听"不再是默认行为，
/// 而是应用显式订阅 / 显式 <c>StartWatching</c> 之后才有的事。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <summary>
    /// 必须保持委托引用：传给 JS 的 Action 如果没有 C# 侧强引用，
    /// GC 回收后 JS <c>callback()</c> 变空操作，全局指针状态静默失效。
    ///
    /// <para>
    /// 在构造函数里赋值而不是字段初始化器：字段初始化器不能引用实例成员
    ///（<see cref="OnState"/> 要用 <see cref="Changed"/>），编译器会报 CS0236。
    /// </para>
    /// </summary>
    readonly Action _onState;

    public PointerMonitorProvider() => _onState = OnState;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public PointerMonitorMode Mode => PointerMonitorMode.GlobalEvent;

    /// <inheritdoc />
    public event EventHandler<PointerStateChangedEventArgs>? Changed;

    /// <summary>
    /// 读<b>最近一次</b>被监听缓存下来的指针状态。
    ///
    /// <para>
    /// ⚠️ <b>语义与桌面三桥不同，这是本平台的结构性事实</b>：桌面那份是"此刻向 OS 现问"，
    /// 这里是"回头读 JS 侧最近一次事件的缓存"。浏览器不给同步读数，没得选 ——
    /// 所以 <c>Poll()</c> 与 <see cref="Changed"/> 携带的是<b>同一份</b>数据。
    /// 指针一直没动过时，这份缓存可能已经躺了很久。
    /// </para>
    ///
    /// <para>
    /// 未启动监控 / 尚未收到任何事件时返回 <c>null</c>（JS 侧返回空串）。
    /// </para>
    /// </summary>
    public PointerState? Poll()
    {
        var json = DomApiInterop.GetPolledPointerState();
        if (string.IsNullOrEmpty(json)) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return new PointerState
            {
                X = root.GetProperty("clientX").GetDouble(),
                Y = root.GetProperty("clientY").GetDouble(),
                Buttons = MapButtons(root.GetProperty("buttons").GetInt32()),
                Modifiers = MapModifiers(root),
                DeviceType = PointerDeviceType.Mouse,
            };
        }
        catch
        {
            // 绝不抛：与 PanelHandler.TryParsePointerArgs 同立场 ——
            // JS 侧的 JSON 形状变了是本桥的缺陷，但不该让"读一次指针"把应用炸掉。
            return null;
        }
    }

    /// <summary>
    /// 查某个按钮此刻是否按着 —— 读 JS 侧缓存的 <c>MouseEvent.buttons</c> <b>位域</b>。
    ///
    /// <para>
    /// <b>刻意不走 <see cref="MapButtons"/></b>：那个函数把多键同时按下
    /// 按优先级塌成一个代表值（见它的注释），拿塌过的结果去答"右键按着没"
    /// 会在左右键同时按下时给出错误的 <c>false</c>。
    /// <c>MouseEvent.buttons</c> 本身就是完整位域，逐个位单独判断才是准确的答法 ——
    /// 这正是 <see cref="IPointerMonitorProvider.IsPointerDown"/> 存在的理由。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>没 <c>StartWatching</c> 过就恒 <c>false</c></b>：
    /// 本桥是 <see cref="PointerMonitorMode.GlobalEvent"/>，浏览器没有同步读鼠标的 API，
    /// 这份位域来自 JS 侧监听器的缓存。这与 <see cref="Poll"/> 在同一个前提上
    /// （那边没监听时返回 <c>null</c>）—— 是同一个结构性事实的两种表现，
    /// 不是本方法多出来的限制。
    /// </para>
    ///
    /// <para>
    /// <b>位序</b>：bit0=左, bit1=右, bit2=中, bit3=X1, bit4=X2 ——
    /// DOM 规范的定义，与 <see cref="MapButtons"/> 用的是同一份位序。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button)
    {
        var json = DomApiInterop.GetPolledPointerState();
        if (string.IsNullOrEmpty(json)) return false;

        int bits;
        try
        {
            using var doc = JsonDocument.Parse(json);
            bits = doc.RootElement.GetProperty("buttons").GetInt32();
        }
        catch
        {
            // 与 Poll 同立场：JS 侧 JSON 形状变了是本桥的缺陷，但不该把应用炸掉。
            return false;
        }

        return button switch
        {
            MouseButton.Left => (bits & 1) != 0,
            MouseButton.Right => (bits & 2) != 0,
            MouseButton.Middle => (bits & 4) != 0,
            MouseButton.X1 => (bits & 8) != 0,
            MouseButton.X2 => (bits & 16) != 0,
            // None 不是"一个按钮"，问它恒 false（契约要求不抛）。
            _ => false,
        };
    }

    /// <inheritdoc />
    public void StartWatching()
    {
        // JS 侧自己幂等（重复调用只更新 callback），所以这里不必再存一个 _watching 位 ——
        // 多一个"两边都要维护的开关"就多一处可能不一致的地方。
        DomApiInterop.StartGlobalMousePolling(_onState);
    }

    /// <inheritdoc />
    public void StopWatching() => DomApiInterop.StopGlobalMousePolling();

    /// <summary>
    /// JS 侧全局指针状态回调：把缓存的鼠标状态（位置 + 按键 + 修饰键）转成快照发出去。
    ///
    /// <para>
    /// <b>触发时机</b>：<c>mousemove</c>（rAF 节流）与 <c>pointerdown</c> / <c>pointerup</c>
    /// （同步）。JS 侧只在真的有事件时回调，所以这里天然满足
    /// <see cref="IPointerMonitorProvider.Changed"/> 的"只在真的变了的时候触发"约定，
    /// 不需要像轮询模式那样再比一次快照。
    /// </para>
    ///
    /// <para>
    /// <b>线程</b>：.NET WASM 是单线程模型，回调在浏览器事件循环里同步执行 ——
    /// 也就是说这个事件<b>总在 UI 线程上</b>。但契约层面统一写成"可能来自任意线程"
    ///（消费方按最坏情况写代码总不会错），所以这里的注释只作说明，不改契约。
    /// </para>
    /// </summary>
    void OnState()
    {
        var state = Poll();
        if (state is null) return;
        Changed?.Invoke(this, new PointerStateChangedEventArgs(state));
    }

    /// <summary>
    /// DOM <c>MouseEvent.buttons</c> 位域 → <see cref="MouseButton"/>：
    /// bit0=Left, bit1=Right, bit2=Middle, bit3=X1, bit4=X2。
    /// 多键同时按下时按优先级返回一个代表值 —— 与 <c>PointerEventArgs.Button</c>（单值）对齐。
    /// </summary>
    static MouseButton MapButtons(int buttons)
    {
        if ((buttons & 1) != 0) return MouseButton.Left;
        if ((buttons & 2) != 0) return MouseButton.Right;
        if ((buttons & 4) != 0) return MouseButton.Middle;
        if ((buttons & 8) != 0) return MouseButton.X1;
        if ((buttons & 16) != 0) return MouseButton.X2;
        return MouseButton.None;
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
}
