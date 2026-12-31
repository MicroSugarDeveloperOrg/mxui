using System.Collections.Concurrent;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod, DoNotParallelize]
    [DataRow("window")]
    [DataRow("wait")]
    [DataRow("reopen")]
    [DataRow("immediate")]
    [DataRow("focus")]
    [DataRow("scene")]
    [DataRow("dispose")]
    [DataRow("pair")]
    [DataRow("nested")]
    [DataRow("direct")]
    public void FrameCloseCompletesOutsideDrawing(string scenario)
    {
        var previous = MxuiApplication.SharedApplication;
        using var dispatcher = new CloseDispatcher();
        try
        {
            MxuiApplication.SharedApplication = null!;
            TestAppContext.EnsureInitialized().AttachDispatcherProvider(dispatcher);
            var host = new Host { Available = true };
            using var providers = TestAppContext.OverrideProvider(_ =>
            { var provider = new Provider(); provider.RegisterDrawingContentViews(() => host); return provider; });
            using var content = new FrameContent();
            using var view = new DrawingContentView(content);
            view.Arrange(new Rect(0, 0, 120, 36));
            using var scene = new DrawingScene();
            using var anchor = new DrawingButton();
            using var drawer = new DrawingDrawer { Extent = 240 };
            using var second = new DrawingDrawer { Extent = 180 };
            scene.Children.Add(anchor);
            using var styles = AntDesignStyles.Attach(scene);
            scene.Arrange(new Rect(0, 0, 800, 600));
            scene.OnLoaded();
            var events = new List<string>();
            var handler = new CloseHandler(events);
            var window = new Window { Handler = handler };
            drawer.Closed += (_, _) =>
            {
                events.Add(RenderSurfaceController.IsDrawingOnCurrentThread ? "in frame" : "closed");
                if (scenario == "window") window.Close();
                if (scenario == "nested")
                {
                    dispatcher.ProcessNextDuringWait = true;
                    ((IMxuiDispatcher)dispatcher).PushFrame(new DispatcherFrame());
                    events.Add("returned");
                }
                if (scenario == "wait") ((IMxuiDispatcher)dispatcher).PushFrame(new DispatcherFrame());
            };
            second.Closed += (_, _) => events.Add("second");
            void Animate()
            {
                scene.Animations.Tick(TimeSpan.FromMilliseconds(16));
                scene.Animations.Tick(TimeSpan.FromSeconds(1));
            }
            if (scenario != "direct")
            {
                Assert.IsTrue(drawer.Show(anchor));
                if (scenario is "pair" or "nested") Assert.IsTrue(second.Show(anchor));
                Animate();
                drawer.Close();
                if (scenario is "pair" or "nested") second.Close();
                Assert.IsTrue(drawer.IsClosing);
            }
            content.OnRender = () =>
            {
                using var guard = DispatcherProcessing.Disable();
                if (scenario == "direct") { window.Close(); window.Close(); }
                else Animate();
            };
            view.RecoveryController!.InvalidateVisual();
            host.EmitFrame();
            Assert.IsEmpty(events, string.Join(",", events));
            Assert.IsNull(view.LastRenderError);
            if (scenario != "direct")
            {
                Assert.IsTrue(drawer.IsClosing);
                Assert.AreEqual(0d, DrawingPresentation.GetOpacity(drawer));
                Assert.AreEqual(0d, scene.FindPopupBackdrop(drawer)!.MaskOpacity);
            }
            switch (scenario)
            {
                case "reopen": Assert.IsTrue(drawer.Show(anchor)); break;
                case "immediate": drawer.CloseImmediately(); break;
                case "focus": scene.OnLostFocus(EventArgs.Empty); break;
                case "scene": scene.Dispose(); break;
                case "dispose": drawer.Dispose(); break;
            }
            dispatcher.Drain();
            if (scenario == "reopen")
            {
                Assert.IsTrue(drawer.IsOpen);
                Assert.IsEmpty(events);
                drawer.CloseImmediately();
            }
            string[] expected = scenario switch
            {
                "direct" => ["window"],
                "window" => ["closed", "window"],
                "nested" => ["closed", "second", "returned"],
                "pair" => ["closed", "second"],
                _ => ["closed"]
            };
            CollectionAssert.AreEqual(expected, events);
            Assert.AreEqual(scenario is "wait" or "nested", dispatcher.Waited);
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }

    private sealed class CloseHandler(List<string> events) : IViewHandler
    {
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            if (command == nameof(IWindow.Close))
                events.Add(RenderSurfaceController.IsDrawingOnCurrentThread ? "in frame" : "window");
            return true;
        }
    }

    private sealed class CloseDispatcher : MxuiDispatcherBase, IDisposable
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _queue = new();
        internal bool Waited { get; private set; }
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) => _queue.Add(action);
        protected internal override bool CanPushFrame => true;
        internal bool ProcessNextDuringWait { get; set; }
        protected override void RunFrame(DispatcherFrame frame)
        {
            Waited = true;
            if (ProcessNextDuringWait && _queue.TryTake(out var next)) next();
            frame.Continue = false;
        }
        internal void Drain()
        {
            Assert.IsTrue(_queue.TryTake(out var callback, TimeSpan.FromSeconds(3)));
            callback!();
            while (_queue.TryTake(out callback)) callback();
        }
        public void Dispose() => _queue.Dispose();
    }
}
