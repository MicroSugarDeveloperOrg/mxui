using System.Collections.Concurrent;

using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    // A native window resized from LayoutUpdated re-arranges its DrawingContentView
    // inside that surface's own frame callback. Hosts reject layout while drawing
    // (WinUI/GTK/AppKit/UIKit/Android), so the handler must defer the allocation.
    [TestMethod, DoNotParallelize]
    public void FrameRequestedInsideTheSurfaceFrameIsAppliedAfterTheNativeCallback()
    {
        var previousApplication = MxuiApplication.SharedApplication;
        using var dispatcher = new FrameQueueDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);
            var drawing = false; var applied = new List<Rect>();
            var host = new Host { Available = true };
            host.NormalizeFrame = rect =>
            {
                if (drawing) throw new InvalidOperationException("Layout cannot change during drawing.");
                applied.Add(rect);
                return new RenderSurfaceInfo(rect.Size, (int)rect.Width, (int)rect.Height, 1, 0);
            };
            using var providers = TestAppContext.OverrideProvider(_ =>
            { var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider; });
            using var content = new FrameContent();
            using var view = new DrawingContentView(content);
            view.Arrange(new Rect(0, 0, 120, 36));
            CollectionAssert.AreEqual(new[] { new Rect(0, 0, 120, 36) }, applied, "Outside drawing the frame is synchronous.");

            void Frame() { drawing = true; try { host.EmitFrame(); } finally { drawing = false; } }
            content.OnRender = () => { view.Arrange(new Rect(0, 0, 160, 60)); view.Arrange(new Rect(0, 0, 200, 80)); };
            view.RecoveryController!.InvalidateVisual(); Frame();
            Assert.AreEqual(1, content.Renders);
            Assert.IsNull(view.LastRenderError, "A frame requested during drawing must not fail the surface.");
            Assert.HasCount(1, applied, "The host must not be resized inside its drawing callback.");
            dispatcher.RunNext();
            CollectionAssert.AreEqual(new[] { new Rect(0, 0, 120, 36), new Rect(0, 0, 200, 80) }, applied,
                "Only the latest allocation is applied, once, after the callback returns.");
            Assert.AreEqual(new Size(200, 80), content.LayoutRect.Size);

            // A newer synchronous allocation supersedes a deferred one.
            content.OnRender = () => view.Arrange(new Rect(0, 0, 300, 90));
            view.RecoveryController!.InvalidateVisual(); Frame();
            content.OnRender = null;
            view.Arrange(new Rect(0, 0, 320, 100));
            dispatcher.RunNext();
            CollectionAssert.AreEqual(new[] { new Rect(0, 0, 120, 36), new Rect(0, 0, 200, 80), new Rect(0, 0, 320, 100) }, applied);
            Assert.IsNull(view.LastRenderError);
        }
        finally { MxuiApplication.SharedApplication = previousApplication; }
    }

    private sealed class FrameContent : DrawingElement, IDrawingContent
    {
        public Action? OnRender;
        public int Renders;
        public IRenderSurfaceRenderer CreateRenderer() => new Renderer(this);
        public IDisposable AcquirePresentation() => new Presentation();
        private sealed class Presentation : IDisposable { public void Dispose() { } }
        private sealed class Renderer(FrameContent owner) : IRenderSurfaceRenderer
        {
            public void Attach(IRenderSurface surface) { }
            public void Resize(RenderSurfaceInfo info) { }
            public void Render(RenderFrame frame) { owner.Renders++; owner.OnRender?.Invoke(); }
            public void Detach() { }
        }
    }

    private sealed class FrameQueueDispatcher : MxuiDispatcherBase, IDisposable
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _callbacks = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _uiThread;
        protected override void Post(Action action) => _callbacks.Add(action);
        public void RunNext()
        {
            Assert.IsTrue(_callbacks.TryTake(out var callback, TimeSpan.FromSeconds(3)));
            callback!();
        }
        public void Dispose() => _callbacks.Dispose();
    }
}
