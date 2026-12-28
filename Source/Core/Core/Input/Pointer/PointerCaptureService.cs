using System;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 指针捕获服务（per-window 单例）。
///
/// <para>
/// <b>捕获语义</b>：按下不放拖出视图仍要收到 <see cref="IPointerTarget.PointerReleased"/>
/// —— 这是 Win32 <c>SetCapture</c> / Wasm <c>setPointerCapture</c> /
/// GTK <c>device.grab</c> 的统一语义。Core 在 Pressed 时记下捕获目标，
/// 之后所有 <see cref="IPointerTarget.PointerMoved"/> 路由给捕获目标，Released 时清。
/// </para>
///
/// <para>
/// <b>为什么捕获做在 Core 层</b>：八个平台的原生捕获 API 在<b>语义边界</b>上不一致
/// （Win32 是窗口级、Wasm 是元素级、GTK3 在 Wayland 下静默失效），让平台各自实现
/// 会出现"在 A 平台能拖出窗口，在 B 平台不能"的分裂。Core 层做一次统一捕获 ——
/// 平台只报 Pressed/Moved/Released 给最初命中的视图，Core 在 Pressed 时记下捕获目标，
/// 之后所有 Moved 路由给捕获目标，Released 时清。平台<b>不需要</b>调用原生 capture API。
/// </para>
///
/// <para>
/// <b>per-window 而不是全局单例</b>：捕获与窗口边界强相关（拖出窗口就该 release）；
/// 全局单例会跨窗口串扰 —— A 窗口捕获的指针被 B 窗口的 release 误清。
/// 挂在 <see cref="IWindow"/> 上，与 DPI / Display 信息同级。
/// </para>
///
/// <para>
/// <b>不做 HoverService</b>：8 平台的 hover 模型差异巨大（DOM mouseenter/leave 不冒泡、
/// AppKit 需 NSTrackingArea、iOS 无 hover），Core 不替它们"算 enter/leave 链"——
/// 那会变成第二个 Click 坐标补全的雷。<b>桥各自把 Entered/Exited 报出来，Core 只透传</b>。
/// </para>
///
/// <para>
/// <b>失效边界</b>：窗口卸载时必须 <see cref="Release"/> 全部捕获，挂在
/// <c>Window.Dispose</c> 里。否则捕获目标视图已被销毁但 Captured 仍指向它，
/// 下一次路由会 NullReferenceException。
/// </para>
///
/// <para>
/// <b>多指针捕获</b>：内部用 <c>Dictionary&lt;int, IPointerTarget&gt;</c> 存储，
/// 每个指针 id 独立捕获。`pointerId` 为 <c>null</c> 时走默认 key 0
/// （鼠标场景，单捕获）。触摸/笔场景传入平台原生 pointerId，多指各自独立捕获/释放，
/// 互不影响 —— 两根手指分别按在两个视图上，各自拖动，各自路由。
/// </para>
///
/// <para>
/// <b>规划：PointerStateService（全局输入状态服务，2026-09 修订）</b>：
/// <b>全局</b>而非 per-window——鼠标只有一个，按钮和修饰键不依赖窗口。
/// 统一捕获所有指针输入（鼠标/触摸/笔/手势）的当前快照，通过
/// <see cref="PointerDeviceType"/> 区分来源。本质回答"用户现在在做什么"。
/// </para>
/// <list type="bullet">
/// <item><b>记忆 ≠ 合成</b>：缓存平台已报告的值是"记忆"（允许），不捏造平台没报的
/// 语义是"不补全"（Click 合成才被禁止）。记忆和全局监控都是转述。</item>
/// <item><b>两条通道 + 手势</b>：①<c>UpdateFromPointerEvent</c>（全平台 8/8，
/// 指针事件更新位置/按钮/修饰键，来源戳 <see cref="PointerSource.Event"/>，
/// <b>视图本地坐标</b>）；②<c>UpdateFromGestureEvent</c>（全平台 8/8，
/// 手势事件更新 Gesture 字段）；③<c>UpdateFromMonitor</c>（平台依赖，
/// 应用级全局监控覆盖位置，来源戳 <see cref="PointerSource.Poll"/>，<b>屏幕坐标</b>）。
/// <c>Current</c> 取两条通道里<b>更新</b>的那一份。</item>
/// <item><b>统一 PointerState</b>：包含 X/Y/Buttons/Modifiers/DeviceType/PointerId/
/// Source/Gesture（可选）。手势活跃时 Gesture 非 null，
/// 含 Type(Pinch/Rotate/Pan/LongPress)/Phase/Scale/Rotation/DeltaX/DeltaY。</item>
/// <item><b>iOS 无鼠标也能用</b>：触摸事件更新位置（DeviceType=Touch），
/// UIGestureRecognizer 更新手势状态。Source=Event（事件通道）但数据完整——
/// "手指在 (120,80) 做 pinch，scale=1.5" 是有效回答。</item>
/// </list>
///
/// <para>
/// <b>规划：IPointerMonitorProvider（可选全局监控能力，2026-09 修订）</b>：
/// 应用级能力接口，挂在 <c>MxuiApplication.PointerMonitor</c> 上，
/// 由 <c>ApplicationBuilder.UsePointerMonitor&lt;T&gt;()</c> 注册 ——
/// 与 <c>IDisplayProvider</c> / <c>ISystemThemeProvider</c> 同一类"平台服务"通道。
/// 逐平台落地与理由（<b>能力差异是真实的，不是"谁还没写"</b>）：
/// <list type="bullet">
/// <item><b>WinForms / WinUI / macOS / GTK3</b>：<see cref="PointerMonitorMode.Poll"/> ——
/// 定时读托管属性 / Win32 查询 / AppKit 静态访问器 / GDK 查询（屏幕坐标）。
/// 刻意<b>不</b>用 <c>WH_MOUSE_LL</c> 这类低级钩子：杀软误判的代价大于精度收益。
/// GTK3 那份是<b>框架自持 P/Invoke</b>（绕开 GtkSharp 的 marshalling 缺陷），
/// 且 <c>Mode</c> 按会话算 —— Wayland 会话下报 <see cref="PointerMonitorMode.None"/>。</item>
/// <item><b>Wasm</b>：<see cref="PointerMonitorMode.GlobalEvent"/> ——
/// <c>document</c> 级监听（mousemove + pointerdown/pointerup），视口坐标。
/// 边界：仅<b>页面内</b>，浏览器沙箱之外不可达（"跨应用"在 Web 上不存在）。</item>
/// <item><b>GTK4 / Wayland</b>：<see cref="PointerMonitorMode.None"/> ——
/// 安全模型不允许客户端查询全局指针位置。</item>
/// <item><b>Android</b>：<see cref="PointerMonitorMode.None"/> ——
/// 系统不给普通应用读全局指针；应用窗口内的悬停事件仍走事件通道。</item>
/// <item><b>iOS</b>：<see cref="PointerMonitorMode.None"/> —— 无鼠标。</item>
/// </list>
/// 坐标空间：全局监控为屏幕 / 视口坐标，事件通道为视图本地坐标。
/// <see cref="PointerState.Source"/> 区分两者。
/// </para>
/// </summary>
public sealed class PointerCaptureService
{
    private readonly Dictionary<int, IPointerTarget> _captures = new();

    private const int DefaultPointerKey = 0;

    /// <summary>
    /// 默认指针（鼠标）的捕获目标。无捕获时为 <c>null</c>。
    ///
    /// <para>
    /// 多指针场景用 <see cref="GetCaptured"/> 查询指定指针的捕获。
    /// </para>
    /// </summary>
    public IPointerTarget? Captured => _captures.TryGetValue(DefaultPointerKey, out var d) ? d : null;

    /// <summary>
    /// 当前活跃的捕获数量。<c>0</c> = 无捕获，<c>1</c> = 单指针（鼠标），
    /// <c>&gt;1</c> = 多指针（触摸/笔）。
    /// </summary>
    public int CaptureCount => _captures.Count;

    /// <summary>
    /// 查询指定指针 id 的捕获目标。无捕获为 <c>null</c>。
    /// `pointerId` 为 <c>null</c> 时查默认指针（鼠标）。
    /// </summary>
    /// <param name="pointerId">指针 id。<c>null</c> 表示默认指针（鼠标）。</param>
    public IPointerTarget? GetCaptured(int? pointerId)
        => _captures.TryGetValue(pointerId ?? DefaultPointerKey, out var c) ? c : null;

    /// <summary>
    /// 捕获指针到指定视图。之后所有 <see cref="IPointerTarget.OnPointerMoved"/>
    /// 调用应路由到 <paramref name="target"/>，直到 <see cref="Release"/>。
    ///
    /// <para>
    /// `pointerId` 为 <c>null</c> 时捕获默认指针（鼠标场景）；
    /// 非 null 时捕获指定指针（触摸/笔的多点场景）。同一 pointerId 再次
    /// <see cref="Capture"/> 会覆盖旧捕获 —— 与 Win32 <c>SetCapture</c> 同形
    /// （一个指针只能被一个视图同时捕获）。
    /// </para>
    /// </summary>
    /// <param name="target">捕获目标。</param>
    /// <param name="pointerId">指针 id。<c>null</c> 表示默认指针（鼠标）。</param>
    public void Capture(IPointerTarget target, int? pointerId = null)
    {
        _captures[pointerId ?? DefaultPointerKey] = target;
    }

    /// <summary>
    /// 释放指定指针的捕获。之后 <see cref="IPointerTarget.OnPointerMoved"/>
    /// 路由回到事件命中的视图。
    ///
    /// <para>
    /// `pointerId` 为 <c>null</c> 时释放<b>全部</b>捕获
    /// （与单指针旧行为兼容）；非 null 时只释放匹配的那一条。
    /// </para>
    /// </summary>
    /// <param name="pointerId">指针 id。<c>null</c> 释放全部。</param>
    public void Release(int? pointerId = null)
    {
        if (pointerId is null)
            _captures.Clear();
        else
            _captures.Remove(pointerId.Value);
    }

    /// <summary>
    /// 释放全部捕获。等价于 <see cref="Release"/>(null)。
    /// 用于窗口卸载时的显式清理。
    /// </summary>
    public void ReleaseAll() => _captures.Clear();
}
