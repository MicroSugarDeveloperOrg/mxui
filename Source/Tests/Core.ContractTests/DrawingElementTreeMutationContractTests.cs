using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 锁定"生命周期回调可以改树"这条契约 —— 也就是 <c>Notify</c> 必须跑在
/// <c>DrawingTree.BeginMutation()/EndMutation()</c> **区间之外**。
///
/// <para>
/// 背景（2026-09-22 探针复现）：修复前 <c>Notify</c> 在区间**内**执行，而它跑的是用户回调
/// （<c>OnLoaded</c> / <c>OnUnloaded</c> / <c>OnAncestryChanged</c>）。回调里改树是正当用法，
/// 最典型的一条是"元素在 <c>Loaded</c> 里 <c>Dispose()</c> 自己"：
/// <c>DrawingElement.OnDispose</c> 会 <c>container.Children.Clear()</c>，
/// 同时本集合还订阅了该元素的 <c>Disposed</c> 事件去把它从 <c>Children</c> 里摘掉 ——
/// 两条路都要能进 <c>BeginMutation</c>。
/// </para>
/// <para>
/// 修复前的表现是"**异常安全被破坏**"：嵌套 <c>BeginMutation</c> 抛
/// <c>InvalidOperationException</c>，而 <c>base.InsertItem</c> 早已提交 ⇒
/// 调用方看到异常、树却已经改了；更糟的是"元素 Dispose 时自动摘除"这条框架自带的兜底
/// 也一起被挡住 ⇒ 已 Dispose 的元素**滞留在 <c>Children</c> 里**。
/// （注意：不是资源泄漏 —— <c>ReleaseDrawingResources</c> 在 <c>Dispose</c> 的 finally 里照跑；
/// 也不会崩绘制 —— <c>DrawingScene.Paint</c> 有 <c>IsDisposed</c> 守卫。）
/// </para>
/// </summary>
[TestClass]
public class DrawingElementTreeMutationContractTests
{
    /// <summary>在 <c>Loaded</c> 回调里 Dispose 自己 —— 必须是容器，才会走到 <c>Children.Clear()</c>。</summary>
    private sealed class SelfDisposingContainer : DrawingPanel
    {
        public SelfDisposingContainer() => Loaded += (_, _) => Dispose();
    }

    private sealed class QuietContainer : DrawingPanel { }

    [TestMethod]
    public void ChildMayDisposeItselfFromLoadedCallback()
    {
        var root = new DrawingPanel();
        root.OnLoaded();                       // 让 root.Children 进入 loaded 态（Notify 才会调 OnLoaded）
        var child = new SelfDisposingContainer();

        root.Children.Add(child);              // 修复前：这里抛 InvalidOperationException

        Assert.IsTrue(child.IsDisposed, "回调里的 Dispose 应当已经生效");
        Assert.IsFalse(root.Children.Contains(child),
            "已 Dispose 的元素必须被自动摘掉 —— 滞留在 Children 里就是「抛了异常、树却改了」的状态不一致");
        Assert.AreEqual(0, root.Children.Count);
    }

    [TestMethod]
    public void RemovingAChildFromALifecycleCallbackIsAllowed()
    {
        var root = new DrawingPanel();
        root.OnLoaded();
        var sibling = new QuietContainer();
        root.Children.Add(sibling);

        // 从"被加入者"的 OnAncestryChanged 里改树 —— 同样是回调期内改树。
        var mover = new QuietContainer();
        mover.Loaded += (_, _) => root.Children.Remove(sibling);
        root.Children.Add(mover);

        Assert.IsFalse(root.Children.Contains(sibling), "回调里 Remove 别的子元素必须生效");
        Assert.IsTrue(root.Children.Contains(mover));
    }

    [TestMethod]
    public void QuietChildIsAddedNormally()
    {
        var root = new DrawingPanel();
        root.OnLoaded();
        var child = new QuietContainer();

        root.Children.Add(child);

        Assert.AreEqual(1, root.Children.Count, "对照：普通加入不应受影响");
        Assert.IsTrue(root.Children.Contains(child));
    }
}
