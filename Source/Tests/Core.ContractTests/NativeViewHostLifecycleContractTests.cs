using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// <see cref="NativeViewHost"/>（① 同进程原生视图托管）的<b>生命周期契约</b>回归护栏。
///
/// <para>
/// 驱动形状与标准 <c>NativeControlHost</c> 模式一致：桥 handler 在
/// <c>ConnectHandler</c> 调 <see cref="INativeViewHost.AttachNativeControl"/>
///（内部跑子类 <c>CreateNativeViewCore</c> 工厂钩子）、在 <c>DisconnectHandler</c> 调
/// <see cref="INativeViewHost.DetachNativeControl"/>（内部跑 <c>DestroyNativeViewCore</c>
/// 销毁钩子）。锁的命题有四条：
/// <list type="bullet">
/// <item><b>Attach 幂等</b>：重复 Attach 返回同一视图，工厂钩子恰好跑一次；</item>
/// <item><b>Detach 对称</b>：以当前视图调销毁钩子恰好一次，并清引用；</item>
/// <item><b>重建</b>：Detach 后再 Attach 会重新创建（handler 销毁重建平台视图的
/// 对称生命周期，标准 detach/re-attach 生命周期）；</item>
/// <item><b>工厂返回 null = 空占位</b>：不抛、不炸，布局面照常参与
///（与 ② ForeignWindowHost 的 R-1"绝不抛"同一姿态）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>桥侧挂载（Add/填充同步）是各桥 handler 的实现义务</b>，Core 测试看不见 ——
/// 与 ForegroundGateContractTests 的"review 项而非测试项"同一分工。
/// </para>
/// </summary>
[TestClass]
public class NativeViewHostLifecycleContractTests
{
    /// <summary>探测视图：可当任何桥的"合法原生视图"使用的最小对象。</summary>
    sealed class ProbeNativeView;

    /// <summary>计数子类：记录工厂/销毁的调用次数与结果。</summary>
    sealed class CountingHost : NativeViewHost
    {
        public int CreatedCount { get; private set; }
        public int DestroyedCount { get; private set; }
        public object? LastDestroyed { get; private set; }

        /// <summary>null = 工厂答不出（空占位形态）；非 null = 每次创建<b>新</b>实例
        ///（真实工厂的语义就是"每次造一个新的"，重建用例依赖这一点）。</summary>
        public bool FactorySucceeds { get; set; } = true;

        protected override object? CreateNativeViewCore()
        {
            CreatedCount++;
            return FactorySucceeds ? new ProbeNativeView() : null;
        }

        protected override void DestroyNativeViewCore(object nativeView)
        {
            DestroyedCount++;
            LastDestroyed = nativeView;
        }
    }

    // —— 1. Attach 幂等 ——

    [TestMethod]
    public void Attach必须幂等_工厂只跑一次()
    {
        TestAppContext.EnsureInitialized();
        var host = new CountingHost();

        var first = host.AttachNativeControl();
        var second = host.AttachNativeControl();

        Assert.AreSame(first, second, "重复 Attach 必须返回同一视图。");
        Assert.AreSame(first, host.NativeView);
        Assert.AreEqual(1, host.CreatedCount, "工厂钩子恰好跑一次 —— 幂等由宿主保证，不是由桥保证。");
        Assert.AreEqual(0, host.DestroyedCount);
    }

    // —— 2. Detach 对称 ——

    [TestMethod]
    public void Detach必须以当前视图调Destroy恰好一次()
    {
        TestAppContext.EnsureInitialized();
        var host = new CountingHost();
        var view = host.AttachNativeControl();

        host.DetachNativeControl();

        Assert.AreEqual(1, host.DestroyedCount);
        Assert.AreSame(view, host.LastDestroyed,
            "销毁钩子收到的必须是它自己创建的那一份。");
        Assert.IsNull(host.NativeView, "释放后引用必须清掉 —— 别让已死的视图被桥再挂一次。");
    }

    [TestMethod]
    public void Detach后Attach会重新创建()
    {
        TestAppContext.EnsureInitialized();
        var host = new CountingHost();

        var first = host.AttachNativeControl();
        host.DetachNativeControl();
        var second = host.AttachNativeControl();

        Assert.AreNotSame(first, second,
            "handler 销毁重建平台视图后，宿主必须能重新创建 —— 这是随 Connect/Disconnect 的对称生命周期。");
        Assert.AreEqual(2, host.CreatedCount);
        Assert.AreEqual(1, host.DestroyedCount);
    }

    [TestMethod]
    public void Attach与Detach的重复调用必须安全()
    {
        TestAppContext.EnsureInitialized();
        var host = new CountingHost();

        host.AttachNativeControl();
        host.DetachNativeControl();
        host.DetachNativeControl(); // 幂等：第二次是无操作
        host.AttachNativeControl();

        Assert.AreEqual(1, host.DestroyedCount, "重复 Detach 不得重复销毁。");
        Assert.AreEqual(2, host.CreatedCount);
    }

    // —— 3. 工厂返回 null = 空占位 ——

    [TestMethod]
    public void 工厂返回null必须降级为空占位且不抛()
    {
        TestAppContext.EnsureInitialized();
        var host = new CountingHost { FactorySucceeds = false };

        var view = host.AttachNativeControl();

        Assert.IsNull(view, "null = 本类没有可托管视图，宿主降级为空占位。");
        Assert.IsNull(host.NativeView);
        // 关键断言是"不抛" —— 映射链绝不抛（R-1 同一姿态）。
    }

    // —— 4. TestAppContext 可解析（provider 分支护栏） ——

    [TestMethod]
    public void 测试夹具必须能解析INativeViewHost的handler()
    {
        // NoopHandler 分支的存在性护栏：缺了它所有 new 子类 的测试都会炸。
        TestAppContext.EnsureInitialized();
        var host = new CountingHost();
        Assert.IsNotNull(host.Handler, "INativeViewHost 必须能从测试 Provider 解析出 Handler。");
    }
}
