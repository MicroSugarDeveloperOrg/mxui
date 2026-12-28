using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>
/// 全局指针状态服务——统一捕获鼠标/触摸/笔/手势的当前状态快照。
///
/// <para>
/// <b>全局而非 per-window</b>：鼠标只有一个，按钮和修饰键不依赖窗口。
/// 全局单例，由应用上下文持有。
/// </para>
///
/// <para>
/// <b>两个来源、两条通道</b>（不是"好/坏两档"，见 <see cref="PointerSource"/>）：
/// <list type="bullet">
/// <item><b><see cref="UpdateFromPointerEvent"/></b>（全平台 8/8）：平台桥转发指针事件时调用，
/// 更新 X/Y/Buttons/Modifiers/DeviceType/PointerId。<see cref="PointerSource.Event"/> 通道 ——
/// <b>视图本地坐标</b>。</item>
/// <item><b><see cref="UpdateFromMonitor"/></b>（平台依赖）：应用级全局监控
///（<see cref="IMxuiApplication.PointerMonitor"/>）持续上报时调用。<see cref="PointerSource.Poll"/> 通道 ——
/// <b>屏幕 / 视口坐标</b>。平台做不到时这条通道一直是空的，事件通道照常工作。</item>
/// </list>
/// 手势（<see cref="UpdateFromGestureEvent"/>）全平台 8/8，与上面两条通道正交，
/// 合并在 <see cref="Current"/> 的返回值上。
/// </para>
///
/// <para>
/// <b>记忆 ≠ 合成</b>：缓存平台已报告的值是"记忆"（允许），
/// 不捏造平台没报的语义是"不补全"。记忆和全局监控都是转述。
/// </para>
///
/// <para>
/// <b><see cref="Current"/> 策略：取两条通道里<b>更新</b>的那一份</b>（按入站次序比较），
/// 都没有就返回 <c>null</c>（尚无任何数据）。应用通过
/// <see cref="PointerState.Source"/> 判断拿到的是哪种坐标。
/// </para>
///
/// <para>
/// ⚠️ <b>为什么按入站次序比而不是"全局优先"</b>：早先的写法是 <c>全局 ?? 事件</c>，
/// 那会让一份陈旧的全局快照<b>永久压住</b>后续的新事件 —— 实测症状是
/// "全局监控刚报过一次，之后点击的按键读数再也不更新了"。
/// 两条通道各自都有"什么时候说过话"的客观次序，按次序比就不会有这种单向遮蔽。
/// </para>
/// </summary>
public sealed class PointerStateService : IPointerStateProvider
{
    // 事件通道（视图本地坐标）来的快照，与它的入站序号。
    private PointerState? _fromEvents;
    private long _fromEventsAt;

    // 全局监控通道（屏幕坐标）来的快照，与它的入站序号。
    private PointerState? _fromMonitor;
    private long _fromMonitorAt;

    // 入站序号：只用来比"谁更晚到"，不是时钟。
    //
    // 刻意不用 Environment.TickCount —— Core 的 TFM 是 netstandard2.0，
    // TickCount64 在那里不存在，而 32 位的 TickCount 每 24.9 天回绕一次，
    // 回绕点上"后到的反而更小"，正是这个比较最怕的事。
    // 单调递增的计数器没有回绕问题，而且这里要的本来就只是偏序，不是真实时刻。
    private long _arrival;

    private GestureState? _gesture; // from gesture events, merged into the winner
    private readonly object _lock = new();

    /// <summary>
    /// 最佳已知状态：两条通道里更新的那一份（时间戳相同则全局优先），
    /// 都没有则 <c>null</c>。手势状态合并进返回值。
    /// </summary>
    public PointerState? Current
    {
        get
        {
            lock (_lock)
            {
                var state = Newer();
                if (state is null) return null;
                // Merge gesture into the returned state
                return state with { Gesture = _gesture };
            }
        }
    }

    /// <summary>
    /// 本服务是否已经收到过<b>全局监控通道</b>的快照
    ///（即"跨应用持续监控"这一项在本平台确实兑现了）。
    ///
    /// <para>
    /// 与 <c>PointerMonitor.Mode</c> 的区别：那一位说"平台理论上能不能"，
    /// 这一位说"实际有没有收到过数据" —— 平台声明了 Poll 模式却因为某种原因
    /// 一直读不到值时，两者会不一致，而这个不一致本身是有用的诊断信号。
    /// </para>
    /// </summary>
    public bool HasGlobalReading
    {
        get { lock (_lock) return _fromMonitor is not null; }
    }

    /// <summary>
    /// 全平台：平台桥转发指针事件时调用。更新事件通道缓存（<see cref="PointerSource.Event"/>）。
    /// </summary>
    public void UpdateFromPointerEvent(PointerEventArgs e)
    {
        if (e is null) return;
        lock (_lock)
        {
            _fromEvents = new PointerState
            {
                X = e.X,
                Y = e.Y,
                Buttons = e.Button,
                Modifiers = e.Modifiers,
                DeviceType = e.Device,
                PointerId = e.PointerId,
                Source = PointerSource.Event,
                Gesture = _gesture
            };
            _fromEventsAt = ++_arrival;
        }
    }

    /// <summary>
    /// 全平台：手势事件更新 Gesture 字段。
    /// 手势 Ended/Cancelled 时清空。
    /// </summary>
    public void UpdateFromGestureEvent(GestureType type, GesturePhase phase,
        double? scale = null, double? rotation = null,
        double? deltaX = null, double? deltaY = null)
    {
        lock (_lock)
        {
            if (phase is GesturePhase.Ended or GesturePhase.Cancelled)
            {
                _gesture = null;
            }
            else
            {
                _gesture = new GestureState
                {
                    Type = type,
                    Phase = phase,
                    Scale = scale,
                    Rotation = rotation,
                    DeltaX = deltaX,
                    DeltaY = deltaY
                };
            }
        }
    }

    /// <summary>
    /// 全局监控通道：<see cref="IMxuiApplication.PointerMonitor"/> 上报的快照写进事件通道之外的
    /// 那一份缓存，来源戳由本方法统一盖成 <see cref="PointerSource.Poll"/>。
    ///
    /// <para>
    /// <b>由 <c>PointerMonitorService</c> 调用，不由桥接层直接调</b>：
    /// 桥接层只跟 <see cref="IPointerMonitorProvider"/> 打交道，
    /// 两边的接线（谁把 <c>Changed</c> 喂给谁）在 Core 里做一次就够 ——
    /// 各桥重复一遍只会多出八处可能漏写的地方。
    /// </para>
    ///
    /// <para>
    /// <b>返回落库后的那一份</b>（已盖戳、已并入手势）：调用方把它分发给订阅者，
    /// 于是"订阅者拿到的"与"随后读 <see cref="Current"/> 得到的"是同一个 Source ——
    /// 同一份快照在两条出口上报出不同的来源，是最容易让消费方踩坑的一类不一致。
    /// </para>
    /// </summary>
    internal PointerState? UpdateFromMonitor(PointerState? polled)
    {
        if (polled is null) return null;

        // 用一个局部量返回，而不是回头读字段 —— 字段是 `PointerState?`，
        // 编译器证明不了"刚赋过非 null"，直接 return 字段会报 CS8603。
        PointerState stamped;
        lock (_lock)
        {
            stamped = polled with { Source = PointerSource.Poll, Gesture = _gesture };
            _fromMonitor = stamped;
            _fromMonitorAt = ++_arrival;
        }
        return stamped;
    }

    /// <summary>
    /// 两条通道里更新的那一份。必须在 <see cref="_lock"/> 内调用。
    /// 序号相同时全局优先 —— 同一个入站序号上两条都到（实际不可能，防御性写法），
    /// 全局那份是"系统当前值"，事件那份是"派发给某个视图时的值"，前者覆盖面更大。
    /// </summary>
    private PointerState? Newer()
    {
        if (_fromMonitor is null) return _fromEvents;
        if (_fromEvents is null) return _fromMonitor;
        return _fromMonitorAt >= _fromEventsAt ? _fromMonitor : _fromEvents;
    }
}
