using AppKit;
using CoreFoundation;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// AppKit 桥的全局指针监控：把 macOS 的"指针此刻在屏幕哪儿、按着什么键"接给 Core 的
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
/// <b>两条 AppKit 静态访问器</b>：
/// <list type="bullet">
/// <item><c>NSEvent.CurrentMouseLocation</c> —— 屏幕坐标（<b>左下原点</b>，与 Core 的
///       左上原点约定相反，本桥<b>不做</b>翻转 —— 事件通道那边的翻转发生在
///       <c>MxuiContainerView</c> 的坐标系里，全局读数没有"哪个视图"可以借，
///       所以如实报 AppKit 的原生坐标系，消费方按屏幕坐标理解即可）</item>
/// <item><c>NSEvent.CurrentPressedMouseButtons</c> —— 位域：bit0=Left, bit1=Right, bit2=Other（中键）</item>
/// </list>
/// 修饰键用 <c>NSEvent.CurrentModifierFlags</c>。
/// </para>
///
/// <para>
/// <b>坐标系已实测核对（2026-09-28，双屏 1512×982 + 3008×2005）</b>：
/// 同一瞬间配对读数显示 <c>NSEvent.CurrentMouseLocation</c> 与
/// <c>CGEvent.UnflippedLocation</c> <b>逐位相等</b>（两边都是 <c>(1200, 282)</c>）——
/// 所以这个读数就是<b>标准的 AppKit 全局坐标</b>，没有任何私有偏移，
/// 本桥"如实报、不翻转"的做法是对的。
/// </para>
///
/// <para>
/// 要转到 Core 的左上原点约定时，翻转量是<b>主屏</b>的高度 ——
/// 即 <c>NSScreen.Screens</c> 里 <c>Frame.Origin == (0, 0)</c> 那一块（本机 982），
/// <b>不是</b> <c>NSScreen.MainScreen</c> 的高度。后者是"当前接收键盘事件的窗口所在的那块屏"，
/// 本机实测指向那块外接屏（2005 高），拿它当翻转量会整体偏 1023。
/// 实测核对：<c>982 - 700(CG) = 282(AppKit)</c> 精确命中。
/// </para>
///
/// <para>
/// <b>⚠️ 这三个静态读数全部要求主线程 —— 这是一条被实机推翻后纠正过来的结论。</b>
/// 本文件原先的注释断言"它们是进程级的当前事件状态读数，不碰 UI 状态机，所以跨线程安全"，
/// 那是<b>错的</b>：.NET 的 macOS 绑定给这三个成员<b>逐个</b>都挂了
/// <c>NSApplication.EnsureUIThread()</c>，从非主线程访问一律抛
/// <c>AppKitThreadAccessException</c>：
/// <c>'AppKit Consistency error: you are calling a method that can only be invoked from the UI thread.'</c>
/// 实测三条全中（封送到主队列后三条全通，见 <c>PollCore</c> 的注释）。
/// </para>
///
/// <para>
/// <b>后果比"崩溃"更隐蔽</b>：本桥的采样器用 <c>System.Timers.Timer</c>，
/// 而它<b>会把 <c>Elapsed</c> 回调抛出的异常吞掉</b>
/// （实测：回调每秒抛 10 次异常，进程照样活着、stderr 一片空白）。
/// 于是"每秒炸 30 次"在应用侧表现为<b>读数永久冻结、<c>Changed</c> 永不触发</b>，
/// 只有挂着调试器时才看得到中断 —— 这正是这个缺陷当初能溜过验收的原因
/// （macOS 当时一直标为"待核"）。
/// </para>
///
/// <para>
/// 所以本桥的线程纪律写死为：<b>凡是要碰这三个读数，必须先确认自己在主线程上</b>。
/// 落地在两处 —— <see cref="Poll"/> / <see cref="IsPointerDown"/> 的封送
/// （<see cref="OnMainThread{T}"/>），以及采样器只投递不就地采样（<see cref="OnElapsed"/>）。
/// </para>
///
/// <para>
/// <b>命名注意</b>：.NET 10 macOS 绑定把 AppKit 的 <c>+mouseButtons</c> / <c>+modifierFlags</c>
/// 两个<b>类方法</b>按 CurrentX 约定重命名成了 <c>CurrentPressedMouseButtons</c> /
/// <c>CurrentModifierFlags</c>；而 <c>NSEvent.ModifierFlags</c> 是<b>实例</b>属性 ——
/// 这里没有 NSEvent 实例，必须用静态版。写错成实例属性会得到编译错误（算好事）。
/// </para>
///
/// <para>
/// <b>为什么选 <see cref="PointerMonitorMode.Poll"/> 而不是真全局事件源</b>：
/// AppKit 确实有 <c>AddGlobalMonitorForEventsMatchingMask</c>，而且<b>鼠标</b>事件
/// 不需要辅助功能授权（只有<b>键盘</b>事件才要）—— 所以技术上这条路走得通。
/// 没走它的理由是<b>与 Windows 桥保持一致</b>：三个桌面桥都停在轮询上，
/// 应用侧看到的 <see cref="IPointerMonitorProvider.Mode"/> 就是同一个答案，
/// 不会出现"同一个应用在 macOS 上更精确、在 Windows 上更粗糙"这种需要分平台调参的局面。
/// 真需要毫秒级精度时再按平台开这个开关，<see cref="PointerMonitorMode.GlobalEvent"/>
/// 这一档就是为它留的。
/// </para>
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    /// <summary>采样间隔（毫秒）。33ms ≈ 30Hz —— 与两个 Windows 桥同一档，理由见其注释。</summary>
    const int PollIntervalMs = 33;

    System.Timers.Timer? _timer;

    /// <summary>上一次上报过的快照。用来实现"只在真的变了的时候触发 Changed"。</summary>
    PointerState? _last;

    /// <summary>
    /// 主队列里是否已经排着一份待采样的任务（0/1）。用来把"主线程忙时堆积的定时器回调"
    /// 压成"最多一份" —— 见 <see cref="OnElapsed"/>。
    /// 用 <see cref="Interlocked"/> 而不是锁：它只表达"有没有"这一个位，
    /// 而读改写的时序正确性正是 Interlocked 的本职。
    /// </summary>
    int _samplePending;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public PointerMonitorMode Mode => PointerMonitorMode.Poll;

    /// <inheritdoc />
    public event EventHandler<PointerStateChangedEventArgs>? Changed;

    /// <summary>
    /// 读<b>此刻</b>的全局指针状态（屏幕坐标 + 当前按键 + 修饰键）。
    ///
    /// <para>
    /// 三个读数都是纯读数（不碰视图层级、不需要实例），所以<b>永不返回 null</b> ——
    /// 本平台确实读得出来，"读不出来"这个分支在 macOS 上不存在。
    /// </para>
    ///
    /// <para>
    /// <b>可在任意线程调用</b>：不在主线程时这里会把读数封送到主线程再取回
    /// （AppKit 要求，见类注释）。<b>封送会阻塞调用方</b> —— <see cref="Poll"/> 的契约
    /// 就是"同步给出此刻的读数"，没有异步版本可给；
    /// 与 <c>Mxui.GTK</c> 那份的 <c>Poll</c> 是同一条纪律、同一段理由。
    /// </para>
    ///
    /// <para>
    /// <see cref="PointerState.Source"/> 刻意不填 —— 由 Core 的
    /// <c>PointerMonitorService</c> 按通道统一盖戳。
    /// </para>
    /// </summary>
    public PointerState? Poll() => OnMainThread(PollCore);

    /// <summary>
    /// 真正的读数。<b>必须在主线程上跑</b> —— 三条调用路径
    ///（<see cref="Poll"/> 的直调分支、它的封送分支，以及 <see cref="Sample"/>）都已保证，
    /// 而这个方法体里的三个 <c>NSEvent</c> 静态读数各自都会检查主线程（见类注释）。
    /// </summary>
    PointerState? PollCore()
    {
        var pos = NSEvent.CurrentMouseLocation;
        return new PointerState
        {
            X = pos.X,
            Y = pos.Y,
            Buttons = NseventPointerMapping.MapMouseButtons((nint)NSEvent.CurrentPressedMouseButtons),
            Modifiers = NseventPointerMapping.MapModifiers(NSEvent.CurrentModifierFlags),
            DeviceType = PointerDeviceType.Mouse,
        };
    }

    /// <summary>
    /// 查某个按钮此刻是否按着 —— 直接对 <c>NSEvent.CurrentPressedMouseButtons</c>
    /// 的<b>位域</b>按位判断。
    ///
    /// <para>
    /// <b>刻意不走 <c>NseventPointerMapping.MapMouseButtons</c></b>：那个函数把多键同时按下
    /// 按优先级塌成一个代表值（见它的注释），拿塌过的结果去答"右键按着没"
    /// 会在左右键同时按下时给出错误的 <c>false</c>。
    /// 逐个位单独判断才是准确的答法 —— 这正是
    /// <see cref="IPointerMonitorProvider.IsPointerDown"/> 存在的理由。
    /// </para>
    ///
    /// <para>
    /// <b>位序</b>：bit0 = 左、bit1 = 右、bit2 = 中（Other）——
    /// 与 <c>NseventPointerMapping.MapMouseButtons</c> 用的是同一份位序，
    /// 两条路不会各说各话。
    /// </para>
    ///
    /// <para>
    /// <b>X1 / X2 答不出来</b>：<c>CurrentPressedMouseButtons</c> 只覆盖
    /// 左 / 右 / 中三个位，AppKit 的侧键要 <c>NSEvent.buttonNumber</c> 3/4 ——
    /// 那是<b>事件</b>里的字段，没有"当前按着哪些侧键"的静态读数。
    /// 所以这里对 X1/X2 恒 <c>false</c>：不是"没按"，而是<b>本平台问不出这个键</b>。
    /// 这与 <c>Poll</c> 的按键映射能覆盖的范围一致（那边也到 Middle 为止），
    /// 没有额外损失。
    /// </para>
    ///
    /// <para>
    /// <b>与 <see cref="Poll"/> 同一条线程纪律</b>：可在任意线程调用，
    /// 不在主线程时封送到主线程（<c>CurrentPressedMouseButtons</c> 同样要求主线程 ——
    /// 它不是"只有位置读数才有的毛病"，见类注释里的实测）。
    /// </para>
    /// </summary>
    public bool IsPointerDown(MouseButton button) => OnMainThread(() => IsPointerDownCore(button));

    /// <summary>
    /// 真正的读数。<b>必须在主线程上跑</b>（两条调用路径都已保证）。
    /// </summary>
    static bool IsPointerDownCore(MouseButton button)
    {
        var bits = (nint)NSEvent.CurrentPressedMouseButtons;
        return button switch
        {
            MouseButton.Left => (bits & 1) != 0,
            MouseButton.Right => (bits & 2) != 0,
            MouseButton.Middle => (bits & 4) != 0,
            // X1/X2：静态读数里没有这两位（见上面的说明）。
            // None：不是"一个按钮"。两者都恒 false，契约要求不抛。
            _ => false,
        };
    }

    /// <inheritdoc />
    public void StartWatching()
    {
        if (_timer is not null) return;

        _last = null;
        _timer = new System.Timers.Timer(PollIntervalMs) { AutoReset = true };
        _timer.Elapsed += OnElapsed;
        _timer.Start();
    }

    /// <inheritdoc />
    public void StopWatching()
    {
        var timer = _timer;
        if (timer is null) return;

        _timer = null;
        timer.Stop();
        timer.Elapsed -= OnElapsed;
        timer.Dispose();

        // 清掉比较基准：下次 StartWatching 时第一份快照必须被当成"变了"报出去。
        _last = null;
    }

    /// <summary>
    /// 定时器回调（<b>线程池线程</b>）—— 这里<b>不采样</b>，只把采样任务投递到主队列上。
    ///
    /// <para>
    /// <b>为什么不能就地采样</b>：三个 AppKit 静态读数都要求主线程（见类注释），
    /// 就地采样的下场是"每 33ms 在线程池线程上抛一次 <c>AppKitThreadAccessException</c>" ——
    /// 而 <c>System.Timers.Timer</c> 会把这些异常吞掉，于是应用侧看到的是
    /// <b>读数永久冻结</b>而不是报错。
    /// </para>
    ///
    /// <para>
    /// <b>为什么是"投递"而不是"封送"</b>：本方法里就地调 <see cref="Poll"/>
    ///（它内部会封送到主线程）同样能跑通，但那会让线程池线程每秒阻塞 30 次等主线程；
    /// 主线程一忙，<c>AutoReset = true</c> 的定时器还会并发重入，
    /// 于是线程池上堆起一串"都在等主线程"的回调。<b>投递 + 单份闸门</b>没有这个问题：
    /// 主线程忙时采样自然降频，而不是堆积。
    /// </para>
    ///
    /// <para>
    /// 附带好处：<see cref="Changed"/> 因此落在<b>主线程</b>上 —— 与
    /// <c>Mxui.WinForms</c>（消息泵）和 <c>Mxui.GTK</c>（GLib 主循环）那两份一致。
    /// 但接口契约仍按最坏情况
    /// 写"可能来自任意线程"，消费方<b>不要</b>依赖这一点。
    /// </para>
    /// </summary>
    void OnElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        // 闸门：主队列里已经排着一份就不再排 —— 主线程忙时自动降频，不堆积。
        // 不用锁是因为它只表达"有没有"，Interlocked 的读改写在任何线程上都够用。
        if (Interlocked.Exchange(ref _samplePending, 1) != 0) return;

        var timer = _timer;
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            Interlocked.Exchange(ref _samplePending, 0);

            // 排队的这段时间里可能已经 StopWatching、或换过一个定时器实例了；
            // 采样前认一下对象身份，免得"停掉之后还报一次"。
            if (timer is null || !ReferenceEquals(_timer, timer)) return;

            Sample();
        });
    }

    /// <summary>
    /// 采一次样，<b>只在真的变了的时候</b>上报。
    ///
    /// <para>
    /// <b>必须在主线程上跑</b> —— 它调的 <see cref="PollCore"/> 就是那条要求
    /// （见类注释）。当前的唯一调用方 <see cref="OnElapsed"/> 已保证这一点。
    /// </para>
    ///
    /// <para>
    /// <see cref="_last"/> 的比较基准只在主线程上读写（<c>StartWatching</c> /
    /// <c>StopWatching</c> 里那次置 <c>null</c> 是唯一的例外，且只是"让下一份快照
    /// 必然被当成变了"的意图声明，读到旧值最多多报一次，不会漏报）。
    /// </para>
    ///
    /// <para>
    /// <b>一条随之而来的行为变化</b>：<see cref="Changed"/> 的订阅者若抛异常，
    /// 现在会<b>冒到主队列上</b>（此前在定时器线程上，会被 <c>System.Timers.Timer</c> 吞掉）。
    /// 有意<b>不</b>加兜底 <c>try/catch</c>：这与 <c>Mxui.WinForms</c>（消息泵）
    /// 和 <c>Mxui.GTK</c>（GLib 主循环）那两份的后果一致 ——
    /// 订阅者炸掉就该炸得看得见，而不是把"采样静默停摆"伪装成正常。
    /// </para>
    /// </summary>
    void Sample()
    {
        var state = PollCore();
        if (state is null) return;

        // PointerState 是 record ⇒ == 是值相等。指针静止时恒为 true，不发事件 ——
        // 见 WinForms 那份的同一段注释（30Hz 的采样里绝大多数帧什么都没变）。
        if (state == _last) return;

        _last = state;
        Changed?.Invoke(this, new PointerStateChangedEventArgs(state));
    }

    /// <summary>
    /// 把一次 AppKit 静态读数封送到主线程执行；已在主线程则原地执行。
    ///
    /// <para>
    /// <b>为什么需要这层包装</b>：<see cref="Poll"/> 与 <see cref="IsPointerDown"/>
    /// 都是公开的同步 API，应用从任意线程调它们都是合法的 ——
    /// 而它们要读的三个 <c>NSEvent</c> 静态量都要求主线程（见类注释）。
    /// </para>
    ///
    /// <para>
    /// <b>两条封送路</b>，优先走前者：
    /// <list type="number">
    /// <item>应用的 <c>IMxuiDispatcher</c> —— 与 <c>Mxui.GTK</c> 那份的
    ///       <c>Poll</c> 完全同构，并且尊重应用可能换过的调度器实现。
    ///       macOS 的 <c>MxuiDispatcher.IsInvokeRequired</c> 用的判据也是
    ///       <c>NSThread.IsMain</c>，与这里同一份事实。</item>
    /// <item><c>DispatchQueue.MainQueue</c> —— 应用还没接上调度器时（例如桥被单独使用、
    ///       或 <c>Build()</c> 尚未跑完）的兜底。这条路不依赖任何应用接线，永远可用。</item>
    /// </list>
    /// 刻意<b>不</b>做"没有调度器就地跑"的兜底 —— 那正是本桥原先抛
    /// <c>AppKitThreadAccessException</c> 的写法（<c>Mxui.GTK</c> 那份的兜底之所以安全，
    /// 是因为 GDK 在"没接调度器"的场景下它自己也读不出来，直接返回 <c>null</c>；
    /// 而 AppKit 这里是"能读、但不许你在这个线程上读"，兜底跑一次就是抛一次）。
    /// </para>
    ///
    /// <para>
    /// <b>阻塞是刻意的</b>：两个 API 的契约都是"同步给答案"。若主线程根本没在跑主队列
    ///（<c>NSApplication.Main</c> 尚未起来），这个等待不会返回 —— 但那种状态下任何
    /// AppKit 调用本来都没有意义，属于调用方的时序错误，不是这里该吞掉的分支。
    /// </para>
    /// </summary>
    static T OnMainThread<T>(Func<T> read)
    {
        if (NSThread.IsMain) return read();

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        if (dispatcher is not null) return dispatcher.InvokeAsync(read).GetAwaiter().GetResult();

        T result = default!;
        DispatchQueue.MainQueue.DispatchSync(() => result = read());
        return result;
    }
}

/// <summary>
/// <c>NSEvent</c> → Mxui 值对象的映射。
///
/// <para>
/// <b>为什么单独抽出来</b>：这份映射原来在 <c>PanelHandler</c> 与 <c>MxuiContainerView</c>
/// 里各有一份 <c>MapModifiers</c>（后者的注释还写着"与前者同源，免得漂移"——
/// 而"两份同源的代码"正是漂移的起点）。指针监控搬出 Handler 之后，
/// 需要这份映射的变成了三处，索性收成一处：谁要谁调。
/// </para>
///
/// <para>
/// 顺带的好处：<see cref="PointerState"/> 的全局通道与事件通道从此<b>共用同一套位域解释</b>，
/// 不会出现"事件报 Ctrl、轮询报 Shift"这种同一时刻两个读数打架的事。
/// </para>
/// </summary>
internal static class NseventPointerMapping
{
    /// <summary>
    /// 把 <c>NSEvent.CurrentPressedMouseButtons</c> 的位域映射到 <see cref="MouseButton"/>。
    /// 位定义（Apple 文档）：bit 0 = Left, bit 1 = Right, bit 2 = Other（中键）。
    /// 同时按下多个键时按优先级返回一个代表值（Left > Right > Middle）——
    /// 与 <c>PointerEventArgs.Button</c>（单值）的语义对齐。
    /// </summary>
    public static MouseButton MapMouseButtons(nint mouseButtons)
    {
        // mouseButtons 是位域，多键同时按下时全部置位。
        // 这里用优先级返回一个：与 PointerEventArgs.Button（单值）的语义对齐。
        if ((mouseButtons & 1) != 0) return MouseButton.Left;
        if ((mouseButtons & 2) != 0) return MouseButton.Right;
        if ((mouseButtons & 4) != 0) return MouseButton.Middle;
        return MouseButton.None;
    }

    /// <summary>
    /// 把 <see cref="NSEventModifierMask"/> 映射到 <see cref="ModifierKeys"/>。
    /// </summary>
    public static ModifierKeys MapModifiers(NSEventModifierMask flags)
    {
        var mods = ModifierKeys.None;
        if ((flags & NSEventModifierMask.ControlKeyMask) != 0) mods |= ModifierKeys.Ctrl;
        if ((flags & NSEventModifierMask.ShiftKeyMask) != 0) mods |= ModifierKeys.Shift;
        if ((flags & NSEventModifierMask.AlternateKeyMask) != 0) mods |= ModifierKeys.Alt;
        if ((flags & NSEventModifierMask.CommandKeyMask) != 0) mods |= ModifierKeys.Cmd;
        return mods;
    }
}
