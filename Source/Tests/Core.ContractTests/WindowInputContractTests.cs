using System.Collections.Generic;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 窗口<b>输入命中</b>的契约护栏（桌面挂件骨架的第 ① 块能力）。
///
/// <para>
/// 锁的核心命题：<b><see cref="IWindow.IsInputTransparent"/> 与视觉属性严格正交</b>。
/// 这是本属性最容易被破坏的地方 —— 一个看起来无害的"顺手联动"
/// （比如设了透明材质就顺带不吃点击）会让"视觉意图"悄悄翻译成"输入意图"。
/// WinForms 上 <c>AllowTransparency</c> 那个"整窗全透"的事故，
/// 根源正是某处把语义开关当成了平台能力开关。这里用测试把这条边界钉死。
/// </para>
///
/// <para>
/// 各平台是否真能穿透（以及 GTK3 在 Wayland 下静默失效这类平台限制）
/// 不属于本文件的范围 —— 那是平台能力，靠注释与实机验证保证。
/// 本文件只保证 Core 层的<b>语义</b>没错。
/// </para>
/// </summary>
[TestClass]
public class WindowInputContractTests
{
    /// <summary>记录属性通知的假 Handler —— 只关心"通知了什么"，不关心画了什么。</summary>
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

    sealed class Fixture
    {
        public Window Window { get; }
        public RecordingHandler Handler { get; }

        public Fixture()
        {
            Window = new Window();
            Handler = new RecordingHandler();
            Handler.SetVirtualView(Window);
            Window.Handler = Handler;
        }
    }

    // —— 1. 默认值 ——

    [TestMethod]
    public void IsInputTransparent默认必须是false()
    {
        var f = new Fixture();
        Assert.IsFalse(f.Window.IsInputTransparent,
            "默认必须接收输入 —— 穿透是显式opt-in的能力，不能默认打开，否则普通窗口会莫名点不到。");
    }

    // —— 2. 变更必须通知到平台 ——

    [TestMethod]
    public void 设置IsInputTransparent必须通知平台()
    {
        var f = new Fixture();
        f.Window.IsInputTransparent = true;

        CollectionAssert.Contains(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.IsInputTransparent),
            "改了穿透却没通知平台，平台侧的样式位就不会更新。");
    }

    [TestMethod]
    public void 从true改回false也必须通知()
    {
        var f = new Fixture();
        f.Window.IsInputTransparent = true;
        int afterOn = f.Handler.PropertyUpdates.Count;

        f.Window.IsInputTransparent = false;

        Assert.IsTrue(f.Handler.PropertyUpdates.Count > afterOn,
            "关掉穿透同样是一次真实变更，必须通知 —— 否则窗口会永久卡在穿透状态。");
        Assert.IsFalse(f.Window.IsInputTransparent);
    }

    // —— 3. 正交性护栏（本文件最重要的一组）——

    [TestMethod]
    public void 改穿透不得牵动视觉属性()
    {
        var f = new Fixture();
        f.Window.IsInputTransparent = true;

        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Backdrop),
            "穿透是命中测试，材质是视觉 —— 改穿透绝不能反过来改 Backdrop。");
        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.Opacity),
            "同理，绝不能牵动 Opacity（它背后是分层窗口与 alpha，牵动它就有整窗全透的风险）。");
    }

    [TestMethod]
    public void 改视觉属性也不得牵动穿透()
    {
        var f = new Fixture();
        f.Window.Opacity = 0.5d;
        f.Window.Backdrop = WindowBackdropKind.Transparent;

        CollectionAssert.DoesNotContain(f.Handler.PropertyUpdates.ToArray(),
            nameof(IWindow.IsInputTransparent),
            "反向同样成立：设半透明或透明材质，都不能顺手把窗口变成不吃输入。");
        Assert.IsFalse(f.Window.IsInputTransparent, "值本身也不能被别的操作改掉。");
    }

    [TestMethod]
    public void 穿透与置顶可以任意组合且互不干扰()
    {
        var f = new Fixture();
        f.Window.TopMost = true;
        f.Window.IsInputTransparent = true;

        Assert.IsTrue(f.Window.TopMost);
        Assert.IsTrue(f.Window.IsInputTransparent,
            "置顶 + 不吃输入正是桌面挂件的典型组合，两者必须能共存。");

        f.Window.TopMost = false;
        Assert.IsTrue(f.Window.IsInputTransparent, "关掉置顶不该影响穿透。");
    }

    // —— 4. 幂等 ——

    [TestMethod]
    public void 重复设相同值不产生多余通知()
    {
        var f = new Fixture();
        f.Window.IsInputTransparent = true;
        int afterFirst = f.Handler.PropertyUpdates.Count(
            p => p == nameof(IWindow.IsInputTransparent));

        f.Window.IsInputTransparent = true;
        f.Window.IsInputTransparent = true;

        int afterRepeat = f.Handler.PropertyUpdates.Count(
            p => p == nameof(IWindow.IsInputTransparent));
        Assert.AreEqual(afterFirst, afterRepeat,
            "值没变就不该再通知 —— 否则平台侧每次都要无谓地重写样式位。");
    }
}
