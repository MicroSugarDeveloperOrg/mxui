using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSDragSourceTests
{
    private sealed class Source : ISystemDragSource
    {
        internal DataTransferPackage Data = DataTransferPackage.Empty.WithText("hello");
        internal readonly List<(Point Point, ModifierKeys? Modifiers)> Prepared = [];
        internal readonly List<(DragEffect Effect, bool Canceled)> Completed = [];
        internal ModifierKeys Required = ModifierKeys.Ctrl;
        internal int StartedCount;
        public SystemDragRequest? PrepareSystemDrag(Point position, ModifierKeys? modifiers)
        {
            Prepared.Add((position, modifiers));
            return modifiers is { } actual && actual != Required ? null : new SystemDragRequest(Data);
        }
        public void SystemDragStarted(SystemDragRequest request) => StartedCount++;
        public void SystemDragCompleted(SystemDragRequest request, DragEffect effect, bool canceled) => Completed.Add((effect, canceled));
    }

    private sealed class Backend : IOhosDragBackend
    {
        internal bool Accept = true;
        internal readonly List<Action<bool>> Running = [];
        public bool Start(nint node, int pointerId, SystemDragRequest request, ClipboardImage preview, Action<bool> completed)
        {
            if (Accept) Running.Add(completed);
            return Accept;
        }
    }

    private sealed class Timers
    {
        internal Action? Pending;
        internal IDisposable Schedule(Action action, TimeSpan delay)
        {
            Assert.AreEqual(OhosDragSource.LongPress, delay);
            Pending = action;
            return new Lease(() => Pending = null);
        }
        private sealed class Lease(Action end) : IDisposable { public void Dispose() => end(); }
    }

    private sealed class Target : IPointerTarget
    {
        internal readonly List<string> Events = [];
        public event EventHandler<PointerEventArgs>? PointerPressed { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerMoved { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerReleased { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerEntered { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerExited { add { } remove { } }
        public event EventHandler<PointerEventArgs>? PointerWheelChanged { add { } remove { } }
        public void OnPointerPressed(PointerEventArgs? e = null) => Events.Add("down");
        public void OnPointerMoved(PointerEventArgs? e = null) => Events.Add("move");
        public void OnPointerReleased(PointerEventArgs? e = null) => Events.Add("up");
        public void OnPointerCancelled(PointerEventArgs? e = null) => Events.Add("cancel");
        public void OnPointerEntered(PointerEventArgs? e = null) => Events.Add("enter");
        public void OnPointerExited(PointerEventArgs? e = null) => Events.Add("exit");
        public void OnPointerWheelChanged(PointerEventArgs? e = null) => Events.Add("wheel");
    }

    private readonly Source _source = new();
    private readonly Backend _backend = new();
    private readonly Timers _timers = new();
    private readonly Target _target = new();
    private readonly OhosSurfaceInput _input = new();
    private OhosArkUINode _node = null!;
    private OhosDragSource _drag = null!;
    private IDisposable _binding = null!;

    private sealed class App : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    [TestInitialize]
    public void Start()
    {
        _ = ApplicationBuilder.UseMxuiApp<App>().UseHarmonyOS()
            .UseViewHandler(() => new HarmonyOSInputContractTests.TestViewHandlerProvider()).Build();
        _node = new OhosArkUINode(OhosArkUINodeType.Stack);
        _drag = new OhosDragSource(_node, _source, _backend, _timers.Schedule) { RenderPreview = _ => new ClipboardImage(1, 1, new byte[4]) };
        _input.FindDragSource = () => OhosDragSource.TryGet(_node, out var found) ? found : null;
        _binding = _input.BindInput(new HarmonyOSInputContractTests.TestView(), _target);
    }

    [TestCleanup]
    public void Stop() { _binding.Dispose(); _drag.Dispose(); _node.Dispose(); }

    private void Send(OhosTouchEventType type, double x, double y, OhosTouchToolType tool = OhosTouchToolType.Finger, int id = 0,
        ModifierKeys modifiers = ModifierKeys.None) =>
        _input.DispatchRawPointer(new(type, tool, id, x * 2, y * 2, 2,
            Button: tool == OhosTouchToolType.Mouse ? MouseButton.Left : MouseButton.None, Modifiers: modifiers));

    [TestMethod]
    public void LongPressStartsOneDragAndTakesTheContactFromTheScene()
    {
        Send(OhosTouchEventType.Down, 30, 40);
        Send(OhosTouchEventType.Move, 34, 42);
        _timers.Pending!();
        Assert.AreEqual((new Point(30, 40), (ModifierKeys?)null), _source.Prepared.Single());
        Assert.IsTrue(_drag.IsActive);
        CollectionAssert.AreEqual(new[] { "down", "move", "cancel" }, _target.Events);

        Send(OhosTouchEventType.Move, 90, 90);
        Send(OhosTouchEventType.Up, 90, 90);
        Assert.AreEqual(3, _target.Events.Count, "The system owns the contact during the drag.");

        _backend.Running[0](true);
        _backend.Running[0](false);
        CollectionAssert.AreEqual(new[] { (DragEffect.Copy, false) }, _source.Completed);
        Send(OhosTouchEventType.Down, 1, 1);
        Assert.AreEqual("down", _target.Events[^1]);
    }

    [TestMethod]
    public void ScrollPinchAndReleaseDoNotStartADrag()
    {
        Send(OhosTouchEventType.Down, 10, 10);
        Send(OhosTouchEventType.Move, 10, 30);
        Assert.IsNull(_timers.Pending);
        Send(OhosTouchEventType.Up, 10, 30);
        Send(OhosTouchEventType.Down, 10, 10);
        Send(OhosTouchEventType.Down, 50, 50, id: 1);
        Assert.IsNull(_timers.Pending);
        Send(OhosTouchEventType.Up, 50, 50, id: 1);
        Send(OhosTouchEventType.Up, 10, 10);
        Send(OhosTouchEventType.Down, 10, 10);
        var late = _timers.Pending!;
        Send(OhosTouchEventType.Up, 10, 10);
        late();
        Assert.AreEqual(0, _source.Prepared.Count);
    }

    [TestMethod]
    public void MouseDragNeedsTheConfiguredModifiers()
    {
        Send(OhosTouchEventType.Down, 10, 10, OhosTouchToolType.Mouse);
        Assert.IsNull(_timers.Pending);
        Send(OhosTouchEventType.Move, 20, 10, OhosTouchToolType.Mouse);
        Assert.AreEqual("move", _target.Events[^1]);
        Send(OhosTouchEventType.Up, 20, 10, OhosTouchToolType.Mouse);
        Assert.AreEqual(0, _backend.Running.Count);

        Send(OhosTouchEventType.Down, 10, 10, OhosTouchToolType.Mouse, modifiers: ModifierKeys.Ctrl);
        Send(OhosTouchEventType.Move, 20, 10, OhosTouchToolType.Mouse, modifiers: ModifierKeys.Ctrl);
        Assert.AreEqual((1, new Point(10, 10)), (_backend.Running.Count, _source.Prepared[^1].Point));
    }

    [TestMethod]
    public void RefusedAndUnsupportedDragsReturnTheContact()
    {
        _backend.Accept = false;
        Send(OhosTouchEventType.Down, 10, 10);
        _timers.Pending!();
        CollectionAssert.AreEqual(new[] { (DragEffect.None, true) }, _source.Completed);
        Send(OhosTouchEventType.Up, 10, 10);
        CollectionAssert.AreEqual(new[] { "down", "up" }, _target.Events);

        _source.Data = DataTransferPackage.Empty.WithBytes("application/x-test", [1]);
        Send(OhosTouchEventType.Down, 10, 10);
        _timers.Pending!();
        Assert.AreEqual(1, _source.StartedCount, "Data without a system type never reaches the system.");
        Assert.IsFalse(_drag.IsActive);
    }

    [TestMethod]
    public void DisposalIgnoresTheLateSystemReport()
    {
        Send(OhosTouchEventType.Down, 10, 10);
        _timers.Pending!();
        _drag.Dispose();
        _backend.Running[0](true);
        CollectionAssert.AreEqual(new[] { (DragEffect.None, true) }, _source.Completed);
        Assert.IsFalse(OhosDragSource.TryGet(_node, out _));
    }

    [TestMethod]
    public void PreviewPixelsArePremultiplied() => CollectionAssert.AreEqual(
        new byte[] { 100, 50, 0, 128, 9, 8, 7, 255, 0, 0, 0, 0 },
        NativeOhosDragBackend.Premultiply([200, 100, 0, 128, 9, 8, 7, 255, 1, 2, 3, 0]));
}
