using System.Collections.Generic;

using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 指针输入层的<b>契约护栏</b>（2026-09 引入）。
///
/// <para>
/// 锁的核心命题与 <c>WindowInputContractTests</c> 同源 —— 不验证某个具体功能的正确性，
/// 而是钉住"以后改了不许踩的几条线"：
/// <list type="bullet">
/// <item><see cref="PointerEventArgs"/> 的字段缺省值必须是 <c>null</c> / <c>None</c>，
/// 不用 0 冒充"不知道"（"转述不补全"哲学的护栏）。</item>
/// <item><see cref="IPointerTarget.OnPointerPressed"/> 等六个方法对 <c>null</c> 容错，
/// 与 <see cref="IButton.OnClick"/> 同形（"绝不抛、能降级就降级"）。</item>
/// <item><see cref="PointerCaptureService"/> 的 Capture/Release 语义闭合。</item>
/// <item><see cref="IView.Cursor"/> 默认 <c>null</c>（"不干预"），<c>ViewHandler.MapCursor</c>
/// 把 <c>null</c> 收敛到 <see cref="CursorShape.Default"/> 再下发；handler 不实现
/// <see cref="ICursorSetter"/> 时静默返回（可降级能力，与 <c>MapBackground</c> 同命题）。</item>
/// </list>
/// </para>
/// </summary>
[TestClass]
public class PointerContractTests
{
    /// <summary>
    /// 每个测试方法前确保 TestAppContext 已初始化（与 MinMaxSizeContractTests 同模式）——
    /// MxObject 构造函数强制要求 ViewHandlerProvider 可用。
    /// </summary>
    [TestInitialize]
    public void Initialize()
    {
        TestAppContext.EnsureInitialized();
    }

    /// <summary>只实现 <see cref="IViewHandler"/>，用来验证属性通知。不实现 ICursorSetter。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public List<string> PropertyUpdates { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
    }

    /// <summary>实现 <see cref="ICursorSetter"/>，记录 SetCursor 调用。</summary>
    sealed class RecordingCursorSetter : IViewHandler, ICursorSetter
    {
        public List<CursorShape> CursorCalls { get; } = new();
        public List<string> PropertyUpdates { get; } = new();
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) => PropertyUpdates.Add(property);
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null) => true;
        public void SetCursor(CursorShape shape) => CursorCalls.Add(shape);
    }

    /// <summary>可实例化的 <see cref="PointerView"/> 测试桩。</summary>
    sealed class TestPointerView : PointerView { }

    // —— 1. PointerEventArgs 缺省值 ——

    [TestMethod]
    public void PointerEventArgs缺省值必须全部为null或None()
    {
        // 只传必填的 phase 和 device，其余走默认值。
        var args = new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown);

        Assert.AreEqual(MouseButton.None, args.Button,
            "Button 默认 None —— 平台不填 ≠ 默认 0，None 是合法的'无按键'。");
        Assert.AreEqual(ModifierKeys.None, args.Modifiers,
            "Modifiers 默认 None —— 平台拿不到就报 None，不猜。");
        Assert.IsNull(args.X, "X 默认 null —— 不用 0 冒充'不知道'。");
        Assert.IsNull(args.Y, "Y 默认 null。");
        Assert.IsNull(args.DeltaX, "DeltaX 默认 null。");
        Assert.IsNull(args.DeltaY, "DeltaY 默认 null。");
        Assert.IsNull(args.PointerId, "PointerId 默认 null —— 单指针平台不填。");
        Assert.IsNull(args.Timestamp, "Timestamp 默认 null —— 拿不到就报 null，不用 0。");
        Assert.IsNull(args.Pressure, "Pressure 默认 null —— 鼠标无压感，不用 1.0 冒充。");
        Assert.IsNull(args.ContactWidth, "ContactWidth 默认 null —— 鼠标是点，无接触面。");
        Assert.IsNull(args.ContactHeight, "ContactHeight 默认 null。");
        Assert.IsNull(args.TiltX, "TiltX 默认 null —— 仅笔平台填。");
        Assert.IsNull(args.TiltY, "TiltY 默认 null。");
        Assert.IsNull(args.Twist, "Twist 默认 null —— 仅笔平台填。");
        Assert.IsNull(args.NativeEvent, "NativeEvent 默认 null。");
    }

    // —— 2. OnPointerXxx(null) 不抛、事件拿到非 null args ——

    [TestMethod]
    public void OnPointerPressed传null不抛且事件拿到非null参数()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerPressed += (_, e) => received = e;

        view.OnPointerPressed(null);

        Assert.IsNotNull(received, "事件订阅方应收到非 null 参数（与 IButton.OnClick 同形）。");
        Assert.AreEqual(PointerPhase.Pressed, received!.Phase);
        Assert.AreEqual(PointerDeviceType.Unknown, received.Device);
    }

    [TestMethod]
    public void OnPointerMoved传null不抛且phase为Moved()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerMoved += (_, e) => received = e;

        view.OnPointerMoved(null);

        Assert.IsNotNull(received);
        Assert.AreEqual(PointerPhase.Moved, received!.Phase);
    }

    [TestMethod]
    public void OnPointerReleased传null不抛且phase为Released()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerReleased += (_, e) => received = e;

        view.OnPointerReleased(null);

        Assert.IsNotNull(received);
        Assert.AreEqual(PointerPhase.Released, received!.Phase);
    }

    [TestMethod]
    public void OnPointerEntered传null不抛且phase为Entered()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerEntered += (_, e) => received = e;

        view.OnPointerEntered(null);

        Assert.IsNotNull(received);
        Assert.AreEqual(PointerPhase.Entered, received!.Phase);
    }

    [TestMethod]
    public void OnPointerExited传null不抛且phase为Exited()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerExited += (_, e) => received = e;

        view.OnPointerExited(null);

        Assert.IsNotNull(received);
        Assert.AreEqual(PointerPhase.Exited, received!.Phase);
    }

    [TestMethod]
    public void OnPointerWheelChanged传null不抛且phase为WheelChanged()
    {
        var view = new TestPointerView();
        PointerEventArgs? received = null;
        view.PointerWheelChanged += (_, e) => received = e;

        view.OnPointerWheelChanged(null);

        Assert.IsNotNull(received);
        Assert.AreEqual(PointerPhase.WheelChanged, received!.Phase);
    }

    [TestMethod]
    public void 无订阅时OnPointerXxx不抛()
    {
        // 没有订阅方时，OnXxx 应静默通过（与 IButton.OnClick 同契约）。
        var view = new TestPointerView();
        view.OnPointerPressed(null);
        view.OnPointerMoved(null);
        view.OnPointerReleased(null);
        view.OnPointerEntered(null);
        view.OnPointerExited(null);
        view.OnPointerWheelChanged(null);
        // 到这里没抛就是通过
    }

    // —— 3. PointerCaptureService ——

    [TestMethod]
    public void Capture后Captured必须是目标()
    {
        var svc = new PointerCaptureService();
        var target = new TestPointerView();

        svc.Capture(target);

        Assert.AreSame(target, svc.Captured, "Capture 后 Captured 应指向目标。");
    }

    [TestMethod]
    public void Release后Captured必须为null()
    {
        var svc = new PointerCaptureService();
        svc.Capture(new TestPointerView());

        svc.Release();

        Assert.IsNull(svc.Captured, "Release 后 Captured 必须清空。");
    }

    [TestMethod]
    public void 新Capture覆盖旧Capture()
    {
        // 与 Win32 SetCapture 同形：鼠标只能被一个视图同时捕获。
        var svc = new PointerCaptureService();
        var t1 = new TestPointerView();
        var t2 = new TestPointerView();
        svc.Capture(t1);

        svc.Capture(t2);

        Assert.AreSame(t2, svc.Captured, "新 Capture 应覆盖旧 Capture。");
    }

    [TestMethod]
    public void 默认状态Captured为null()
    {
        var svc = new PointerCaptureService();
        Assert.IsNull(svc.Captured, "初始状态无捕获。");
    }

    // —— 3b. PointerCaptureService 多指针捕获 ——

    [TestMethod]
    public void 多指针各自独立捕获()
    {
        var svc = new PointerCaptureService();
        var t0 = new TestPointerView();
        var t1 = new TestPointerView();
        var t2 = new TestPointerView();

        svc.Capture(t0);              // 默认指针（鼠标）
        svc.Capture(t1, pointerId: 1); // 触摸手指 1
        svc.Capture(t2, pointerId: 2); // 触摸手指 2

        Assert.AreSame(t0, svc.Captured, "默认指针捕获目标。");
        Assert.AreSame(t1, svc.GetCaptured(1), "指针 1 的捕获目标。");
        Assert.AreSame(t2, svc.GetCaptured(2), "指针 2 的捕获目标。");
        Assert.AreEqual(3, svc.CaptureCount, "三个指针各自捕获。");
    }

    [TestMethod]
    public void Release指定pointerId只清那一条()
    {
        var svc = new PointerCaptureService();
        var t1 = new TestPointerView();
        var t2 = new TestPointerView();
        svc.Capture(t1, pointerId: 1);
        svc.Capture(t2, pointerId: 2);

        svc.Release(pointerId: 1);

        Assert.IsNull(svc.GetCaptured(1), "指针 1 已释放。");
        Assert.AreSame(t2, svc.GetCaptured(2), "指针 2 仍被捕获。");
        Assert.AreEqual(1, svc.CaptureCount, "只剩一个捕获。");
    }

    [TestMethod]
    public void Release无参清空全部()
    {
        var svc = new PointerCaptureService();
        svc.Capture(new TestPointerView());
        svc.Capture(new TestPointerView(), pointerId: 1);

        svc.Release();

        Assert.AreEqual(0, svc.CaptureCount, "Release() 清空全部。");
        Assert.IsNull(svc.Captured, "默认捕获也清空。");
    }

    [TestMethod]
    public void GetCaptured_null查默认指针()
    {
        var svc = new PointerCaptureService();
        var target = new TestPointerView();
        svc.Capture(target);

        Assert.AreSame(target, svc.GetCaptured(null), "GetCaptured(null) 等价于 Captured。");
    }

    [TestMethod]
    public void 同一pointerId再次Capture覆盖旧目标()
    {
        var svc = new PointerCaptureService();
        var t1 = new TestPointerView();
        var t2 = new TestPointerView();
        svc.Capture(t1, pointerId: 5);

        svc.Capture(t2, pointerId: 5);

        Assert.AreSame(t2, svc.GetCaptured(5), "同一 pointerId 新 Capture 覆盖旧目标。");
        Assert.AreEqual(1, svc.CaptureCount, "覆盖不是新增。");
    }

    [TestMethod]
    public void ReleaseAll清空全部()
    {
        var svc = new PointerCaptureService();
        svc.Capture(new TestPointerView());
        svc.Capture(new TestPointerView(), pointerId: 1);

        svc.ReleaseAll();

        Assert.AreEqual(0, svc.CaptureCount);
    }

    // —— 4. IView.Cursor 与 MapCursor ——

    [TestMethod]
    public void Cursor默认值必须是null()
    {
        var view = new TestPointerView();
        Assert.IsNull(view.Cursor,
            "Cursor 默认 null = '不干预'，与 Background 同立场。");
    }

    [TestMethod]
    public void 设Cursor必须通知平台()
    {
        var view = new TestPointerView();
        var handler = new RecordingHandler();
        handler.SetVirtualView(view);
        view.Handler = handler;

        view.Cursor = CursorShape.Hand;

        CollectionAssert.Contains(handler.PropertyUpdates, nameof(IView.Cursor),
            "改了 Cursor 必须通知平台 —— 否则平台侧的光标不会更新。");
    }

    [TestMethod]
    public void 重复设相同Cursor不产生多余通知()
    {
        var view = new TestPointerView();
        var handler = new RecordingHandler();
        handler.SetVirtualView(view);
        view.Handler = handler;

        view.Cursor = CursorShape.Hand;
        int afterFirst = handler.PropertyUpdates.Count(p => p == nameof(IView.Cursor));

        view.Cursor = CursorShape.Hand;
        view.Cursor = CursorShape.Hand;

        int afterRepeat = handler.PropertyUpdates.Count(p => p == nameof(IView.Cursor));
        Assert.AreEqual(afterFirst, afterRepeat,
            "值没变就不该再通知 —— BindableObject 的相等短路接管。");
    }

    [TestMethod]
    public void MapCursor_不实现ICursorSetter时静默返回()
    {
        // handler 不实现 ICursorSetter（iOS / Android 平台的真实情况）。
        var view = new TestPointerView();
        var handler = new RecordingHandler();
        handler.SetVirtualView(view);

        // 通过 ViewMapper 直接调用 MapCursor —— 不应抛异常。
        ViewHandler.ViewMapper.UpdateProperty(handler, view, nameof(IView.Cursor));

        // 静默降级，CursorCalls 为空（RecordingHandler 没有 CursorCalls，这里只验证不抛）。
    }

    [TestMethod]
    public void MapCursor_null收敛到Default()
    {
        var view = new TestPointerView();
        var setter = new RecordingCursorSetter();
        setter.SetVirtualView(view);

        // Cursor 默认 null，通过 ViewMapper 触发 MapCursor。
        ViewHandler.ViewMapper.UpdateProperty(setter, view, nameof(IView.Cursor));

        Assert.AreEqual(1, setter.CursorCalls.Count,
            "MapCursor 应被调用一次。");
        Assert.AreEqual(CursorShape.Default, setter.CursorCalls[0],
            "null Cursor 应收敛到 Default 再下发 —— ICursorSetter 拿到的一定是非空枚举值。");
    }

    [TestMethod]
    public void MapCursor_显式设值原样下发()
    {
        var view = new TestPointerView();
        var setter = new RecordingCursorSetter();
        setter.SetVirtualView(view);
        view.Cursor = CursorShape.IBeam;

        setter.CursorCalls.Clear(); // 清掉初始化时的调用

        // 再次触发 MapCursor
        ViewHandler.ViewMapper.UpdateProperty(setter, view, nameof(IView.Cursor));

        Assert.AreEqual(1, setter.CursorCalls.Count);
        Assert.AreEqual(CursorShape.IBeam, setter.CursorCalls[0],
            "显式设的 Cursor 值应原样下发到 ICursorSetter。");
    }

    // —— 5. ViewMapper 键空间（与 MapperContractTests 互为补充） ——

    [TestMethod]
    public void ViewMapper必须包含Cursor键()
    {
        // 与 MapperContractTests.ViewMapper_键空间必须保持最小 互为补充：
        // 那条锁"恰好这三个键"，这条锁"Cursor 必须在里面"。
        var keys = ViewHandler.ViewMapper.GetKeys();
        CollectionAssert.Contains(keys.ToList(), nameof(IView.Cursor),
            "Cursor 必须注册在 ViewMapper 上游 —— 否则八平台 handler 装配时不会执行光标映射。");
    }

    // —— 6. PointerStateService（两条通道） ——

    [TestMethod]
    public void PointerStateService_Current_Null_When_No_Updates()
    {
        var svc = new PointerStateService();
        Assert.IsNull(svc.Current);
        Assert.IsFalse(svc.HasGlobalReading);
    }

    [TestMethod]
    public void PointerStateService_UpdateFromPointerEvent_SetsEventSource()
    {
        var svc = new PointerStateService();
        svc.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse)
        {
            X = 100, Y = 200,
            Button = MouseButton.Left,
            Modifiers = ModifierKeys.Shift,
            PointerId = 0
        });
        var state = svc.Current;
        Assert.IsNotNull(state);
        Assert.AreEqual(100.0, state!.X);
        Assert.AreEqual(200.0, state.Y);
        Assert.AreEqual(MouseButton.Left, state.Buttons);
        Assert.AreEqual(ModifierKeys.Shift, state.Modifiers);
        Assert.AreEqual(PointerDeviceType.Mouse, state.DeviceType);
        Assert.AreEqual(PointerSource.Event, state.Source);
        Assert.IsNull(state.Gesture);
        // 事件通道不算"全局读数" —— 这一位只认 UpdateFromMonitor 那条路。
        Assert.IsFalse(svc.HasGlobalReading);
    }

    /// <summary>
    /// 全局监控通道盖 <see cref="PointerSource.Poll"/> 戳，且被算作"已收到全局读数"。
    ///
    /// <para>
    /// 盖戳由服务做（不是桥接层填）—— 桥接层只提供 X/Y/Buttons/Modifiers，
    /// 于是"忘了填 Source"这种错在类型层面就不可能出现。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PointerStateService_UpdateFromMonitor_StampsPollSource()
    {
        var svc = new PointerStateService();
        svc.UpdateFromMonitor(new PointerState
        {
            X = 300, Y = 400,
            Buttons = MouseButton.Right,
            // 刻意填成 Event：服务必须把它改写成 Poll（通道是服务知道的事实，不是桥接层声明的）。
            Source = PointerSource.Event,
        });

        var state = svc.Current;
        Assert.IsNotNull(state);
        Assert.AreEqual(300.0, state!.X);
        Assert.AreEqual(MouseButton.Right, state.Buttons);
        Assert.AreEqual(PointerSource.Poll, state.Source);
        Assert.IsTrue(svc.HasGlobalReading);
    }

    /// <summary>
    /// 两条通道按<b>入站次序</b>取更新的那一份 —— 这是旧版 <c>全局 ?? 事件</c> 的修正。
    ///
    /// <para>
    /// 旧写法里一份陈旧的全局快照会<b>永久压住</b>后续的新事件，实测症状是
    /// "全局监控刚报过一次，之后点击的按键读数再也不更新了"。
    /// 这条测试把两个方向都钉住：后到的全局赢、后到的事件也赢。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PointerStateService_Current_TakesNewerOfTheTwoChannels()
    {
        var svc = new PointerStateService();

        // ① 事件先到、全局后到 ⇒ 全局赢（覆盖更广的那份更新）。
        svc.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 1, Y = 1 });
        svc.UpdateFromMonitor(new PointerState { X = 2, Y = 2, Buttons = MouseButton.Left });
        Assert.AreEqual(PointerSource.Poll, svc.Current!.Source);
        Assert.AreEqual(2.0, svc.Current!.X);

        // ② 全局之后又来事件 ⇒ 事件赢（旧版在这里会错：仍报全局那份陈旧值）。
        svc.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Mouse)
        {
            X = 3, Y = 3, Button = MouseButton.Right,
        });
        var state = svc.Current!;
        Assert.AreEqual(PointerSource.Event, state.Source);
        Assert.AreEqual(3.0, state.X);
        Assert.AreEqual(MouseButton.Right, state.Buttons);
    }

    [TestMethod]
    public void PointerStateService_Gesture_Merged_IntoCurrent()
    {
        var svc = new PointerStateService();
        svc.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown) { X = 50, Y = 60 });
        svc.UpdateFromGestureEvent(GestureType.Pinch, GesturePhase.Changed, scale: 1.5);
        var state = svc.Current;
        Assert.IsNotNull(state);
        Assert.IsNotNull(state!.Gesture);
        Assert.AreEqual(GestureType.Pinch, state.Gesture!.Type);
        Assert.AreEqual(1.5, state.Gesture!.Scale);
    }

    [TestMethod]
    public void PointerStateService_Gesture_Cleared_OnEnded()
    {
        var svc = new PointerStateService();
        svc.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown) { X = 50, Y = 60 });
        svc.UpdateFromGestureEvent(GestureType.Pinch, GesturePhase.Changed, scale: 1.5);
        svc.UpdateFromGestureEvent(GestureType.Pinch, GesturePhase.Ended);
        var state = svc.Current;
        Assert.IsNotNull(state);
        Assert.IsNull(state!.Gesture);
    }

    // —— 7. PointerMonitorService（应用级全局监控） ——
    //
    // 这几条锁的是"Core 侧怎么调度桥接层"——正是 ThemeService / DisplayService 那套
    // 已经立过的规矩，指针监控只是第四条同类通道。所以测试形状也照抄 ThemeChangeContractTests。

    [TestMethod]
    public void PointerMonitorService_NoProvider_IsUnsupportedAndDegraded()
    {
        var svc = new PointerMonitorService(new PointerStateService());

        Assert.IsFalse(svc.IsSupported);
        Assert.AreEqual(PointerMonitorMode.None, svc.Mode);
        // 没接上平台时必须"不抛"，只是什么都给不出。
        Assert.IsNull(svc.Poll());
    }

    [TestMethod]
    public void PointerMonitorService_Attach_ReportsProviderMode()
    {
        var svc = new PointerMonitorService(new PointerStateService());
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);

        svc.Attach(provider);
        Assert.IsTrue(svc.IsSupported);
        Assert.AreEqual(PointerMonitorMode.Poll, svc.Mode);

        // 摘掉之后回到兜底姿态。
        svc.Attach(null);
        Assert.IsFalse(svc.IsSupported);
        Assert.AreEqual(PointerMonitorMode.None, svc.Mode);
    }

    /// <summary>
    /// <b>订阅即开始监控</b>：Core 按订阅者数量 0↔1 驱动 StartWatching / StopWatching。
    /// 这是"应用不需要自己管监听器生命周期"那条承诺的护栏。
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_SubscribingDrivesWatching()
    {
        var svc = new PointerMonitorService(new PointerStateService());
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);
        svc.Attach(provider);

        EventHandler<PointerStateChangedEventArgs> handler = (_, _) => { };
        svc.Changed += handler;
        Assert.AreEqual(1, provider.StartCount, "第一个订阅者出现应让桥接层开始监控。");
        Assert.AreEqual(0, provider.StopCount);

        svc.Changed -= handler;
        Assert.AreEqual(1, provider.StopCount, "最后一个订阅者退订应让桥接层停掉监控。");
    }

    /// <summary>
    /// <b>显式 StartWatching 是与"订阅者数量"独立的第二条理由</b> ——
    /// 没有订阅者时也要能开起来，这正是"应用 opt-in"那条路。
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_ExplicitStartWatching_WithoutSubscribers()
    {
        var svc = new PointerMonitorService(new PointerStateService());
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);
        svc.Attach(provider);

        svc.StartWatching();
        Assert.AreEqual(1, provider.StartCount);

        svc.StopWatching();
        Assert.AreEqual(1, provider.StopCount);
    }

    /// <summary>
    /// 桥接层推上来的变化要<b>先落进 PointerStateService、再分发给订阅者</b> ——
    /// 顺序很要紧：订阅者回调里立刻读 <c>Current</c> 就该看到新值。
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_ProviderChanged_FeedsStateThenSubscribers()
    {
        var state = new PointerStateService();
        var svc = new PointerMonitorService(state);
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);
        svc.Attach(provider);

        PointerState? seenBySubscriber = null;
        PointerState? seenInArgs = null;
        svc.Changed += (_, e) => { seenBySubscriber = state.Current; seenInArgs = e.State; };

        provider.Raise(new PointerState { X = 7, Y = 8, Buttons = MouseButton.Middle });

        Assert.IsNotNull(seenBySubscriber, "订阅者应收到通知。");
        Assert.AreEqual(7.0, seenBySubscriber!.X);
        Assert.AreEqual(PointerSource.Poll, seenBySubscriber.Source);

        // 事件参数里那份也要带上盖好的戳 —— 否则同一份快照在"事件参数"与"Current"
        // 两条出口上会报出不同的 Source，消费方得写两句不同的话去解释同一个东西。
        Assert.IsNotNull(seenInArgs);
        Assert.AreEqual(PointerSource.Poll, seenInArgs!.Source);
    }

    /// <summary>
    /// <c>Poll()</c> 是"消费方主动要一份快照"，要落进 PointerStateService，
    /// 但<b>不</b>该当成"平台发现变化了"去叫醒订阅者 —— 两件事的语义不同。
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_Poll_FeedsStateWithoutRaisingChanged()
    {
        var state = new PointerStateService();
        var svc = new PointerMonitorService(state);
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll) { PollResult = new PointerState { X = 11, Y = 12 } };
        svc.Attach(provider);

        var notified = 0;
        svc.Changed += (_, _) => notified++;

        var sampled = svc.Poll();

        Assert.IsNotNull(sampled);
        Assert.AreEqual(11.0, sampled!.X);
        Assert.AreEqual(11.0, state.Current!.X, "Poll 拿到的快照应喂给 PointerStateService。");
        Assert.AreEqual(0, notified, "Poll 不该触发 Changed。");
    }

    /// <summary>
    /// 平台读不出来（<see cref="PointerMonitorMode.None"/> 的降级实现、
    /// 或 WinUI 上 GetCursorPos 失败）时 <c>Poll()</c> 返回 <c>null</c>，
    /// 服务<b>不</b>该把 null 塞进 PointerStateService（那会把已有读数抹掉）。
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_Poll_NullResult_LeavesStateUntouched()
    {
        var state = new PointerStateService();
        var svc = new PointerMonitorService(state);
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.None) { PollResult = null };
        svc.Attach(provider);

        state.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown) { X = 42, Y = 43 });

        Assert.IsNull(svc.Poll());
        Assert.IsNotNull(state.Current);
        Assert.AreEqual(42.0, state.Current!.X);
    }

    /// <summary>
    /// <b><see cref="IPointerMonitorProvider.IsPointerDown"/> 必须能同时报出多个键按着</b> ——
    /// 这是它存在的全部理由，也是本条护栏要钉住的东西。
    ///
    /// <para>
    /// <see cref="PointerState.Buttons"/> 是<b>单值</b>，各桥的 <c>MapButtons</c> 把
    /// "多键同时按下"按优先级塌成一个代表值（Left &gt; Right &gt; Middle &gt; X1 &gt; X2）。
    /// 于是左右键同时按下时 <c>Poll().Buttons</c> 只能报出 Left，
    /// 拿它推 <c>IsPointerDown(Right)</c> 会得到一个错误的 <c>false</c>。
    /// </para>
    ///
    /// <para>
    /// 所以<b>别把 <c>IsPointerDown</c> "优化"成从 <c>Poll().Buttons</c> 派生</b> ——
    /// 那会静默地把"两个键都按着"答成"只按了一个"。本条测试会在那一刻失败。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_IsPointerDown_ReportsMultipleButtonsAtOnce()
    {
        var svc = new PointerMonitorService(new PointerStateService());
        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);
        svc.Attach(provider);

        // 左右键同时按着。
        provider.DownButtons.Add(MouseButton.Left);
        provider.DownButtons.Add(MouseButton.Right);

        Assert.IsTrue(svc.IsPointerDown(MouseButton.Left));
        Assert.IsTrue(svc.IsPointerDown(MouseButton.Right));
        Assert.IsFalse(svc.IsPointerDown(MouseButton.Middle));

        // 对照组：单值的 Poll().Buttons 表达不了"两个键都按着" —— 只能报一个代表值。
        provider.PollResult = new PointerState { X = 1, Y = 2, Buttons = MouseButton.Left };
        Assert.AreEqual(MouseButton.Left, svc.Poll()!.Buttons);
    }

    /// <summary>
    /// 没接上平台实现时 <c>IsPointerDown</c> 恒 <c>false</c> 且<b>不抛</b> ——
    /// 与 <see cref="KeyboardService.IsKeyDown"/> 的兜底逐条同形。
    ///
    /// <para>
    /// 另外钉住一条：<b>查询不落库</b>。它不像 <see cref="PointerMonitorService.Poll"/>
    /// 那样把结果喂给 <see cref="PointerStateService"/> ——
    /// 那会往状态服务里塞一份"只有 Buttons、位置留空"的残废快照，把好数据抹掉。
    /// </para>
    /// </summary>
    [TestMethod]
    public void PointerMonitorService_IsPointerDown_NoProviderOrNoneButton_IsFalseAndDoesNotFeedState()
    {
        var state = new PointerStateService();
        var svc = new PointerMonitorService(state);

        // 没接上平台：如实报 false，不抛。
        Assert.IsFalse(svc.IsPointerDown(MouseButton.Left));

        var provider = new FakePointerMonitorProvider(PointerMonitorMode.Poll);
        svc.Attach(provider);
        provider.DownButtons.Add(MouseButton.Left);

        // None 不是"一个按钮"，问它恒 false（契约要求不抛）。
        Assert.IsFalse(svc.IsPointerDown(MouseButton.None));

        // 查询不落库：状态服务里原有的读数、以及它的来源戳，都不受影响。
        state.UpdateFromPointerEvent(new PointerEventArgs(PointerPhase.Moved, PointerDeviceType.Unknown) { X = 7, Y = 8 });
        Assert.IsTrue(svc.IsPointerDown(MouseButton.Left));
        Assert.AreEqual(7.0, state.Current!.X);
        Assert.AreEqual(PointerSource.Event, state.Current!.Source);
    }

    /// <summary>
    /// 假桥：只记"被调度了几次"与"被推了什么"，不含任何平台代码。
    /// 与 <c>ThemeChangeContractTests</c> 里的同名角色同一用途。
    /// </summary>
    sealed class FakePointerMonitorProvider : IPointerMonitorProvider
    {
        readonly PointerMonitorMode _mode;

        public FakePointerMonitorProvider(PointerMonitorMode mode) => _mode = mode;

        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        /// <summary>下一次 <see cref="Poll"/> 要返回什么。null = 模拟"本平台读不出来"。</summary>
        public PointerState? PollResult { get; set; }

        /// <summary>
        /// 此刻"按着"的按钮集合。
        ///
        /// <para>
        /// <b>刻意用集合而不是复用 <see cref="PollResult"/> 的 Buttons</b>：
        /// <see cref="PointerState.Buttons"/> 是单值，表达不了"左右键同时按着"，
        /// 而那正是 <see cref="IPointerMonitorProvider.IsPointerDown"/> 与
        /// <c>Poll</c> 的区别所在。假桥必须能演出这个场景，否则那条护栏测不到东西。
        /// </para>
        ///
        /// <para>默认空集 = "一个都没按"，也等于"本平台查不出来"（两者都报 false）。</para>
        /// </summary>
        public HashSet<MouseButton> DownButtons { get; } = new();

        public bool IsSupported => true;
        public PointerMonitorMode Mode => _mode;

        public PointerState? Poll() => PollResult;

        /// <summary>
        /// 与真实桥同一条语义：<see cref="MouseButton.None"/> 不是"一个按钮"，恒 false。
        /// 按位判断（集合包含）而不是拿 <see cref="PollResult"/> 去比 ——
        /// 后者会把"多键同时按下"答错，正是本方法要避开的那件事。
        /// </summary>
        public bool IsPointerDown(MouseButton button)
            => button != MouseButton.None && DownButtons.Contains(button);

        public void StartWatching() => StartCount++;
        public void StopWatching() => StopCount++;

        public event EventHandler<PointerStateChangedEventArgs>? Changed;

        /// <summary>模拟桥接层发现指针变化。</summary>
        public void Raise(PointerState s) => Changed?.Invoke(this, new PointerStateChangedEventArgs(s));
    }
}
