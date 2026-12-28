using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingPendingStyleLifetimeTests
{
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void QueuedRefreshDoesNotKeepDetachedOrDisposedTargetAliveWithoutAnotherFrame(bool dispose)
    {
        using var scene = new DrawingScene(null);
        var weak = Retire(scene, dispose);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(weak.IsAlive); GC.KeepAlive(scene);
        scene.Animations.Tick(TimeSpan.Zero); // An empty, still-live queue remains usable.
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference Retire(DrawingScene scene, bool dispose)
    {
        var target = new DrawingTextBlock { Text = "Queued old node" }; scene.Children.Add(target);
        var cascade = DrawingStyleCascade.For(target);
        scene.Animations.QueueStyleRefresh(cascade, target); scene.Animations.QueueStyleRefresh(cascade, target);
        if (dispose) target.Dispose(); scene.Children.Remove(target);
        return new(target);
    }

    [TestMethod]
    public void UnmountedAncestorRemovalAlsoReleasesQueuedDescendants()
    {
        using var scene = new DrawingScene(null);
        var weak = RetireAncestor(scene);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(weak.IsAlive); GC.KeepAlive(scene);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference RetireAncestor(DrawingScene scene)
    {
        var first = new DrawingPanel(); var second = new DrawingPanel(); var target = new DrawingTextBlock();
        scene.Children.Add(first); scene.Children.Add(second); first.Children.Add(target);
        scene.Animations.QueueStyleRefresh(DrawingStyleCascade.For(target), target);
        first.Children.Remove(target); second.Children.Add(target);
        scene.Animations.QueueStyleRefresh(DrawingStyleCascade.For(target), target);
        scene.Children.Remove(second); scene.Children.Remove(first);
        return new(target);
    }
}
