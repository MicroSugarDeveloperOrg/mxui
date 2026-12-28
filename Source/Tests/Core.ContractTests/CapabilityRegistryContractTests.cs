using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 锁住<b>能力注册表</b>的三种情况语义（见 <see cref="ICapabilityRegistry"/> 的类注释）：
/// 注册过 → 返回宿主那一份；清单里有但没注册 → 返回兜底（<c>IsSupported=false</c>、安全值、不抛）；
/// 清单里没有 → <b>抛</b>。
///
/// <para>
/// 最后一条是这组测试的重点：<b>「不认识这个契约」是编程错误，「本平台没有这个能力」才是正常状态</b>。
/// 两者混成一个 <c>null</c> 返回值，等于把错误推迟到下一次 <c>NullReferenceException</c>。
/// </para>
///
/// <para>
/// 除"全局装/摘"那两条外，本文件都直接 <c>new CapabilityRegistry()</c> 用独立实例测 ——
/// 不碰 <c>SharedApplication</c> 上的全局状态，因此与其它测试文件无顺序耦合。
/// </para>
/// </summary>
[TestClass]
public class CapabilityRegistryContractTests
{
    /// <summary>刻意<b>没有</b>登记进契约清单的接口，用来走"清单外"那条路径。</summary>
    interface IUndeclaredCapability : ICapability { }

    sealed class FakeUndeclared : IUndeclaredCapability
    {
        public bool IsSupported => true;
    }

    sealed class FakeViewPresenters : IFileDialogPresenter, IMessageBoxPresenter
    {
        Task<FileDialogResult?> IFileDialogPresenter.ShowAsync(IVirtualView? owner)
            => Task.FromResult<FileDialogResult?>(null);

        Task<MessageBoxResult?> IMessageBoxPresenter.ShowAsync(IVirtualView? owner)
            => Task.FromResult<MessageBoxResult?>(null);
    }

    sealed class FakeTextMeasurer : IMeasureCapability<TextLayoutRequest>
    {
        public bool IsSupported => true;

        public Size Measure(TextLayoutRequest source) => new Size(123d, 45d);
    }

    static TextLayoutRequest Request() =>
        new TextLayoutRequest("x", new FontDescriptor(), Size.Infinite, TextLayoutWrapping.NoWrap);

    [TestMethod]
    public void 未注册时取回兜底实例_报不支持且返回安全值()
    {
        var registry = new CapabilityRegistry();
        var capability = registry.Get<IMeasureCapability<TextLayoutRequest>>();

        Assert.IsFalse(capability.IsSupported, "没注册 ⇒ IsSupported 为 false。");
        Assert.AreEqual(Size.Zero, capability.Measure(Request()), "没注册 ⇒ 返回零尺寸，不抛。");
    }

    [TestMethod]
    public void 注册后取回的是注册进去的那一个实例()
    {
        var registry = new CapabilityRegistry();
        var fake = new FakeTextMeasurer();

        registry.Register<IMeasureCapability<TextLayoutRequest>>(fake);

        var got = registry.Get<IMeasureCapability<TextLayoutRequest>>();
        Assert.IsTrue(ReferenceEquals(fake, got), "取回的是同一引用，而不是又包了一层的壳。");
        Assert.AreEqual(new Size(123d, 45d), got.Measure(Request()));
    }

    /// <summary>清单外的契约：取会抛 —— 这是"问错了"，不是"平台没有"。</summary>
    [TestMethod]
    public void 取清单外的契约会抛()
    {
        var registry = new CapabilityRegistry();
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Get<IUndeclaredCapability>());
    }

    /// <summary>清单外的契约：注册也抛 —— 装配错误在注册那一刻就报出来。</summary>
    [TestMethod]
    public void 注册清单外的契约当场抛()
    {
        var registry = new CapabilityRegistry();
        Assert.ThrowsExactly<InvalidOperationException>(
            () => registry.Register<IUndeclaredCapability>(new FakeUndeclared()));
    }

    [TestMethod]
    public void DialogPresenterDiagnosticsPointToThePublicControlsWithoutRegisteringThem()
    {
        var registry = new CapabilityRegistry();
        var presenters = new FakeViewPresenters();
        StringAssert.Contains(
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register<IFileDialogPresenter>(presenters)).Message,
            "OpenFileDialog.ShowAsync");
        StringAssert.Contains(
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.Register<IMessageBoxPresenter>(presenters)).Message,
            "MessageBox.ShowAsync");
        StringAssert.Contains(
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.Get<IFileDialogPresenter>()).Message,
            "OpenFileDialog.IsSupported");
        StringAssert.Contains(
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.Get<IMessageBoxPresenter>()).Message,
            "MessageBox.IsSupported");
        Assert.IsFalse(registry.TryGet<IFileDialogPresenter>(out _));
        Assert.IsFalse(registry.TryGet<IMessageBoxPresenter>(out _));
    }

    [TestMethod]
    public void 注册null会抛()
    {
        var registry = new CapabilityRegistry();
        Assert.ThrowsExactly<ArgumentNullException>(
            () => registry.Register<IMeasureCapability<TextLayoutRequest>>(null));
    }

    [TestMethod]
    public void TryGet对清单外的契约返回false而不抛()
    {
        var registry = new CapabilityRegistry();

        Assert.IsFalse(registry.TryGet<IUndeclaredCapability>(out var undeclared));
        Assert.IsNull(undeclared);

        Assert.IsTrue(registry.TryGet<IMeasureCapability<TextLayoutRequest>>(out var known));
        Assert.IsNotNull(known, "注册过或兜底都算「在清单里」，TryGet 应为 true。");
    }

    /// <summary>
    /// 文本与图片两个测量契约都必须在清单里 —— 防止有人从 <c>CapabilityDefaults</c> 里删掉一条
    /// 而没人发现（控件那边只会表现为"尺寸永远为 0"）。
    /// </summary>
    [TestMethod]
    public void 两个测量契约都在清单里()
    {
        var registry = new CapabilityRegistry();

        Assert.IsFalse(registry.Get<IMeasureCapability<TextLayoutRequest>>().IsSupported);
        Assert.IsFalse(registry.Get<IMeasureCapability<ImageSource>>().IsSupported);
    }

    /// <summary>
    /// 全局装 / 摘走一遍：验证测试缝（<c>TestAppContext.InstallTextMeasurer</c>）与
    /// 控件降级链是连着的 —— 摘掉之后 <c>TextBlock</c> 的固有尺寸回到 0。
    /// </summary>
    [TestMethod]
    public void 通过测试缝装上再摘下_控件降级链跟着变()
    {
        TestAppContext.InstallTextMeasurer(new FakeTextMeasurer());
        try
        {
            Assert.IsTrue(
                MxuiApplication.SharedApplication.Capabilities
                    .Get<IMeasureCapability<TextLayoutRequest>>().IsSupported);

            var text = new TextBlock { Text = "你好" };
            text.Measure(200d, 200d);
            Assert.AreEqual(123d, text.DesiredSize.Width, 1e-9, "装上的假实现应当被控件用到。");
        }
        finally
        {
            TestAppContext.InstallTextMeasurer(null);
        }

        Assert.IsFalse(
            MxuiApplication.SharedApplication.Capabilities
                .Get<IMeasureCapability<TextLayoutRequest>>().IsSupported,
            "摘下后必须回到兜底（IsSupported=false），否则会污染同进程的其它测试。");
    }

    /// <summary>
    /// <b>装配通道的正面用例</b>：经 <c>UseCapability</c> 注册的实现，必须在 <c>Build()</c>
    /// 之后出现在应用的注册表里。光"编译得过"证明不了这条 ——
    /// 八个示例的启动代码只能证明它编译得过。
    /// </summary>
    [TestMethod]
    public void 经_ApplicationBuilder_注册的能力会到达应用()
    {
        var previous = MxuiApplication.SharedApplication;

        try
        {
            var app = TestAppContext.CreateBuilder()
                .UseCapability<IMeasureCapability<TextLayoutRequest>, FakeTextMeasurer>()
                .Build();

            Assert.IsTrue(
                app.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>() is FakeTextMeasurer,
                "UseCapability 注册的实现必须经 Build() 到达应用的注册表。");
        }
        finally
        {
            // Build() 会把结果赋给进程级单例，用完还回去。
            MxuiApplication.SharedApplication = previous;
        }
    }

    /// <summary>
    /// <b>装配期校验</b>：注册清单外的契约要在 <c>Build()</c> 里当场抛 ——
    /// 而不是留到运行期变成"查不到"。这条断言就是"契约集封闭"的执行点。
    /// </summary>
    [TestMethod]
    public void 装配期注册清单外的契约会抛()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            TestAppContext.CreateBuilder()
                .UseCapability<IUndeclaredCapability, FakeUndeclared>()
                .Build());
    }
}
