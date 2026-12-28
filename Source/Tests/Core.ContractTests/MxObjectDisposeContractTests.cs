using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="MxObject"/> 两条销毁路径的契约护栏：
/// <b>显式 <c>Dispose()</c>（disposing == true）</b>与
/// <b>终结器（disposing == false）</b>。
///
/// <para>
/// <b>为什么这件事值得单独钉住</b>：终结器跑在 GC 线程上，时机是"没人再引用这个对象了"，
/// 可能是应用已经关闭之后。在那条路径上碰托管 / 原生对象有三个独立的坏结局：
/// <list type="number">
/// <item><c>Handler.DisconnectHandler()</c> 会去拆平台原生控件（注销事件、销毁句柄）——
/// 在 GC 线程上做，等于与 UI 线程竞争原生句柄；</item>
/// <item><c>ClearAllBindings()</c> 会 <c>binding.Dispose()</c>，而那是<b>去退订源对象的事件</b> ——
/// 源往往是个长命 ViewModel / 单例服务，于是"回收一个死视图"变成了"并发改写活对象的状态"；</item>
/// <item>终结器里抛出的异常<b>没有调用方能接住</b>，会直接把进程带走（.NET 2.0 起的既定行为）——
/// 于是"GC 顺手清个对象"变成"进程随机崩溃"，且堆栈里只有终结器，极难定位。</item>
/// </list>
/// 所以这两件事只在 <c>disposing == true</c> 时做，终结器路径只做"归零 + 置标记"。
/// </para>
///
/// <para>
/// <b>怎么在测试里走终结器那条路</b>：不真去等 GC（时机不可控、也不可重复），
/// 而是让探针把 <c>protected</c> 的 <c>Dispose(bool)</c> 暴露出来，
/// 用 <c>Dispose(disposing: false)</c> <b>精确复现终结器所走的那条代码路径</b>。
/// 这与 <c>~MxObject()</c> 唯一的区别是调用者是谁 —— 而"调用者是谁"正是被测的变量。
/// </para>
///
/// <para>
/// <b>为什么要 <see cref="DoNotParallelizeAttribute"/></b>：探针要能被 <c>new</c> 出来，
/// 就必须让夹具的 HandlerProvider 解析到 Handler（<see cref="MxObject"/> 的构造函数强制要求）。
/// 而夹具依赖进程级单例 <see cref="MxuiApplication.SharedApplication"/>，
/// 会被 <c>WindowRegistryContractTests</c> 换成没有 Provider 的实例。见 <c>PopupContractTests</c> 同款说明。
/// </para>
/// </summary>
[TestClass]
[DoNotParallelize]
public class MxObjectDisposeContractTests
{
    // ========================================================================
    //  夹具
    // ========================================================================

    /// <summary>记录 <c>DisconnectHandler</c> 被调用了几次 —— 这是"有没有做原生拆卸"的探针。</summary>
    sealed class RecordingHandler : IViewHandler
    {
        public int DisconnectCalls { get; private set; }

        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;

        public void SetVirtualView(IVirtualView virtualView) => VirtualView = virtualView;
        public void UpdateValue(string property) { }
        public bool Invoke(string command, object? args = null) => true;

        public void DisconnectHandler() => DisconnectCalls++;
    }

    /// <summary>
    /// 记录 <c>Dispose()</c> 的假绑定 —— 用来观察 <c>ClearAllBindings()</c> 有没有被调用。
    ///
    /// <para>
    /// 用假绑定而不是真 <see cref="Binding"/>：真绑定推值要过
    /// <c>InvokeOnDispatcher</c>（依赖应用的 Dispatcher 是否要切线程）与源属性的反射查找，
    /// 那两条路都会给"绑定到底还在不在"这件事引入无关变量。
    /// 而 <c>ClearAllBindings</c> 对绑定只有"调 <c>Dispose</c>"这一个动作，假绑定足以如实反映。
    /// </para>
    /// </summary>
    sealed class ProbeBinding : BindingBase
    {
        public bool Disposed { get; private set; }

        // ★ Attach 与 ValidateTarget 在 BindingBase 上都是 internal virtual，且**默认实现直接抛**
        // NotSupportedException（"不支持通过 BindableObject.SetBinding 附加"）——
        // 那是给"只用于其它附加方式"的派生类留的默认。要让 SetBinding 走得通，两个都得覆写。
        // 本测试程序集由 Core 的 InternalsVisibleTo 授权（见 Core/AssemblyInfo.cs），故可覆写 internal 成员。
        internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty) { }

        internal override void Attach(BindableObject target, BindableProperty targetProperty) { }

        public override void Dispose() => Disposed = true;
    }

    /// <summary>
    /// 探针：继承 <see cref="Border"/> 是为了让夹具的 HandlerProvider 能解析出 Handler
    /// （<see cref="MxObject"/> 的构造函数强制要求解析成功，否则 <c>new</c> 就抛）。
    ///
    /// <para>
    /// 整条继承链上（Border / Panel / View）只有 <c>View</c> 覆写了 <c>OnDispose</c>，
    /// 且是空实现，<b>没有</b>任何一层覆写 <c>Dispose(bool)</c> ——
    /// 所以这里的探针测到的正是 <see cref="MxObject"/> 的实现，中间没有别的实现挡着。
    /// </para>
    /// </summary>
    sealed class DisposeProbe : Border
    {
        public static readonly BindableProperty<DisposeProbe, bool> ProbeFlagProperty =
            BindableProperty<DisposeProbe, bool>.Create(nameof(ProbeFlag), defaultValue: false);

        public bool ProbeFlag
        {
            get => GetValue(ProbeFlagProperty);
            set => SetValue(ProbeFlagProperty, value);
        }

        /// <summary>每次 <c>OnDispose</c> 收到的 <c>disposing</c> 实参，按调用顺序。</summary>
        public List<bool> OnDisposeFlags { get; } = new();

        /// <summary>置 true 后 <c>OnDispose</c> 抛异常 —— 用来测"清理失败时，剩下的活儿还做不做"。</summary>
        public bool ThrowOnDispose { get; set; }

        protected override void OnDispose(bool disposing)
        {
            OnDisposeFlags.Add(disposing);
            if (ThrowOnDispose) throw new InvalidOperationException("探针：OnDispose 故意抛出");
        }

        /// <summary>精确复现终结器所走的那条路径：<c>Dispose(disposing: false)</c>。</summary>
        public void SimulateFinalizer() => Dispose(disposing: false);
    }

    static (DisposeProbe Probe, RecordingHandler Handler) CreateProbe()
    {
        TestAppContext.EnsureInitialized();

        var probe = new DisposeProbe();
        var handler = new RecordingHandler();
        handler.SetVirtualView(probe);
        probe.Handler = handler;
        return (probe, handler);
    }

    // ========================================================================
    //  显式销毁：该做的都要做
    // ========================================================================

    [TestMethod]
    public void 显式Dispose必须断开Handler()
    {
        var (probe, handler) = CreateProbe();

        probe.Dispose();

        Assert.AreEqual(1, handler.DisconnectCalls,
            "显式销毁（用户 / UI 线程那条路）必须断开 Handler —— 否则原生控件永远不释放。");
    }

    [TestMethod]
    public void 显式Dispose必须解开绑定()
    {
        var (probe, _) = CreateProbe();
        var binding = new ProbeBinding();
        probe.SetBinding(DisposeProbe.ProbeFlagProperty, binding);

        probe.Dispose();

        Assert.IsTrue(binding.Disposed,
            "显式销毁必须解开绑定 —— 否则绑定会替源对象一直持有这个已经死掉的视图。");
    }

    // ========================================================================
    //  终结器路径：什么都不许碰
    // ========================================================================

    [TestMethod]
    public void 终结器路径绝不断开Handler()
    {
        var (probe, handler) = CreateProbe();

        probe.SimulateFinalizer();

        Assert.AreEqual(0, handler.DisconnectCalls,
            "★ 终结器在 GC 线程上跑，绝不能去拆原生控件 —— 那会与 UI 线程竞争句柄，" +
            "且发生在应用可能已经关闭之后。这里非 0 就是本测试要挡住的回归。");
    }

    [TestMethod]
    public void 终结器路径绝不解开绑定()
    {
        var (probe, _) = CreateProbe();
        var binding = new ProbeBinding();
        probe.SetBinding(DisposeProbe.ProbeFlagProperty, binding);

        probe.SimulateFinalizer();

        Assert.IsFalse(binding.Disposed,
            "★ 终结器路径不得解开绑定：binding.Dispose() 会去退订源对象的事件，" +
            "而源往往比这个死视图活得久 —— 等于在 GC 线程上并发改写一个活对象的状态。");
    }

    // ========================================================================
    //  标记与幂等
    // ========================================================================

    [TestMethod]
    public void disposing标志必须原样传给OnDispose()
    {
        var explicitProbe = CreateProbe().Probe;
        explicitProbe.Dispose();
        CollectionAssert.AreEqual(new[] { true }, explicitProbe.OnDisposeFlags,
            "显式销毁必须以 disposing == true 调 OnDispose —— 派生类（TrayIcon 的菜单、DrawingContentView 的 Handler）靠这个标志决定做不做拆卸。");

        var finalizerProbe = CreateProbe().Probe;
        finalizerProbe.SimulateFinalizer();
        CollectionAssert.AreEqual(new[] { false }, finalizerProbe.OnDisposeFlags,
            "终结器路径必须以 disposing == false 调 OnDispose。");
    }

    [TestMethod]
    public void 重复Dispose只清理一次()
    {
        var (probe, handler) = CreateProbe();

        probe.Dispose();
        probe.Dispose();

        Assert.AreEqual(1, handler.DisconnectCalls, "重复 Dispose 必须是幂等的。");
        CollectionAssert.AreEqual(new[] { true }, probe.OnDisposeFlags, "OnDispose 也只该走一次。");
    }

    // ========================================================================
    //  OnDispose 抛异常：剩下的清理必须照做完（2026-09-22 修）
    //
    //  旧写法把 `_disposed = true` 放在**最后**，于是 OnDispose 一抛就会：
    //  ① 跳过 ClearAllBindings() 与 DisconnectHandler()（绑定与原生控件泄漏）；
    //  ② 让第二次 Dispose() 重入 OnDispose；
    //  ③ 连 GC.SuppressFinalize 也被跳过 ⇒ OnDispose 在 GC 线程上被第二次调用。
    //  下面四条把这三条各自钉住。
    // ========================================================================

    [TestMethod]
    public void OnDispose抛出时仍必须断开Handler()
    {
        var (probe, handler) = CreateProbe();
        probe.ThrowOnDispose = true;

        Assert.ThrowsExactly<InvalidOperationException>(() => probe.Dispose());

        Assert.AreEqual(1, handler.DisconnectCalls,
            "★ OnDispose 抛出**不得**让原生拆卸被跳过 —— 否则那个原生控件永远不释放。");
    }

    [TestMethod]
    public void OnDispose抛出时仍必须解开绑定()
    {
        var (probe, _) = CreateProbe();
        var binding = new ProbeBinding();
        probe.SetBinding(DisposeProbe.ProbeFlagProperty, binding);
        probe.ThrowOnDispose = true;

        Assert.ThrowsExactly<InvalidOperationException>(() => probe.Dispose());

        Assert.IsTrue(binding.Disposed,
            "★ OnDispose 抛出**不得**让绑定被跳过 —— 否则绑定会替源对象一直持有这个已经死掉的视图。");
    }

    [TestMethod]
    public void OnDispose抛出后不得重复清理()
    {
        var (probe, handler) = CreateProbe();
        probe.ThrowOnDispose = true;

        Assert.ThrowsExactly<InvalidOperationException>(() => probe.Dispose());
        probe.Dispose(); // 第二次：_disposed 已先置位，必须直接早退

        Assert.AreEqual(1, handler.DisconnectCalls, "第二次 Dispose 不该再断一次 Handler。");
        CollectionAssert.AreEqual(new[] { true }, probe.OnDisposeFlags,
            "★ OnDispose 只该走一次 —— 旧写法在它抛异常之后会重入，清理逻辑被跑第二遍。");
    }

    [TestMethod]
    public void 终结器路径OnDispose抛出不得冒泡()
    {
        var (probe, _) = CreateProbe();
        probe.ThrowOnDispose = true;

        // 终结器线程上抛出的异常没有调用方能接住，会直接把进程带走（.NET 2.0 起）——
        // 所以那条路径必须吞掉。本测试若红了，真机上就是"进程随机崩溃、堆栈里只有终结器"。
        probe.SimulateFinalizer();

        CollectionAssert.AreEqual(new[] { false }, probe.OnDisposeFlags);
    }
}
