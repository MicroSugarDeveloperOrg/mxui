using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public sealed partial class DrawingSubtreeSnapshotTests
{
    private sealed class SnapshotPreparedElement : DrawingElement, IDrawingRenderPreparation
    {
        internal int Prepares, Paints;
        internal bool Ready;
        internal Action? Preparing;
        public bool PrepareRender(IDrawingContext context) { Prepares++; Ready = true; Preparing?.Invoke(); return false; }
        protected override void OnDraw(IDrawingContext context)
        {
            Assert.IsTrue(Ready); Paints++; context.FillRectangle(new Rect(0, 0, 10, 10), Colors.Blue);
        }
        protected override void OnReleaseDrawingResources() { Ready = false; base.OnReleaseDrawingResources(); }
    }
    [TestMethod]
    public void GenericResourcesPrepareInBothSharedAndSelectedBackendSnapshotSessions()
    {
        foreach (var skia in new[] { false, true })
        {
            using var tree = new Fixture(skia: skia); using var part = new SnapshotPreparedElement();
            tree.Target.Children.Add(part); part.Arrange(new Rect(40, 20, 10, 10)); tree.Render();
            Assert.AreEqual(1, part.Prepares); Assert.AreEqual(1, part.Paints);
            using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
            Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.LastError?.ToString() ?? session.Reason);
            Assert.AreEqual(2, part.Prepares); Assert.AreEqual(2, part.Paints);
            tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, session.State);
            session.Dispose(); tree.Render(); Assert.AreEqual(3, part.Paints);
        }
    }
    [TestMethod]
    public void GenericPreparationInvalidationRevokesColdSnapshotPublication()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); using var part = new SnapshotPreparedElement();
        tree.Target.Children.Add(part); part.Arrange(new Rect(40, 20, 10, 10));
        part.Preparing = () => { part.Preparing = null; part.InvalidateMeasure(); };
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(1, part.Prepares); Assert.AreEqual(DrawingDecorationState.Shared, session.State);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Render(); Assert.IsTrue(part.Paints > 0);
    }
    [TestMethod]
    public void SnapshotPreparationChecksLiveOwnershipBeforeCallingQueuedParticipants()
    {
        using var tree = new Fixture(); using var first = new SnapshotPreparedElement(); using var removed = new SnapshotPreparedElement();
        tree.Target.Children.Add(first); tree.Target.Children.Add(removed);
        first.Arrange(new Rect(40, 20, 10, 10)); removed.Arrange(new Rect(40, 35, 10, 10));
        first.Preparing = () => { first.Preparing = null; tree.Target.Children.Remove(removed); };
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(0, removed.Prepares); Assert.AreEqual(0, removed.Paints);
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void SnapshotDetachAndReattachCannotContinueUsingTheRetiredAttachmentContext()
    {
        using var tree = new Fixture(); using var first = new SnapshotPreparedElement(); using var later = new SnapshotPreparedElement();
        tree.Target.Children.Add(first); tree.Target.Children.Add(later);
        first.Arrange(new Rect(40, 20, 10, 10)); later.Arrange(new Rect(40, 35, 10, 10));
        first.Preparing = () =>
        {
            first.Preparing = null; tree.Renderer.Detach();
            tree.Renderer.Attach(tree.Surface); tree.Renderer.Resize(tree.Surface.Info);
        };
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(0, later.Prepares); Assert.AreEqual(0, first.Paints);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.AreNotEqual(DrawingDecorationState.AwaitingPresentation, session.State);
        tree.Render(); Assert.IsTrue(first.Paints > 0); Assert.IsTrue(later.Paints > 0);
    }
}
