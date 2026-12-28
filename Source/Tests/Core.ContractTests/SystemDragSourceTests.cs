using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class SystemDragSourceTests
{
    private sealed class Source : ISystemDragSource
    {
        public int Started, Finished; public bool Canceled; public DragEffect Effect;
        public Action? Starting; public bool Refuse;
        public SystemDragRequest? PrepareSystemDrag(Point point, ModifierKeys? modifiers) => Refuse ? null : new(DataTransferPackage.Empty.WithText("copy"));
        public void SystemDragStarted(SystemDragRequest request) { Started++; Starting?.Invoke(); }
        public void SystemDragCompleted(SystemDragRequest request, DragEffect effect, bool canceled) { Finished++; Canceled = canceled; Effect = effect; }
    }
    private sealed class Platform : IPlatformView { public nint Handle => 1; public object? View => this; public bool IsDisposed { get; private set; } public void Dispose() => IsDisposed = true; }
    private sealed class Provider : IDragDropProvider, ISystemDragSourceProvider
    {
        public bool IsSupported => true; public bool IsDragSourceSupported => true; public int Binds;
        public IDisposable BindDragSource(IPlatformView view, ISystemDragSource source) { Binds++; return new SystemDragSourceSession(source); }
    }
    [TestMethod]
    public void NativeSessionCompletesExactlyOnceAndNeverTurnsCopyIntoMove()
    {
        var source = new Source(); using var session = new SystemDragSourceSession(source);
        source.Refuse = true; Assert.IsFalse(session.Prepare(new(), null)); Assert.IsNull(session.Request); source.Refuse = false;
        Assert.IsFalse(session.Start()); Assert.IsTrue(session.Prepare(new(1, 2), ModifierKeys.Alt)); var request = session.Request;
        Assert.IsTrue(session.Start()); Assert.IsFalse(session.Prepare(new(3, 4), ModifierKeys.Alt));
        session.Complete(DragEffect.Copy); session.Complete(DragEffect.Copy); session.Dispose();
        Assert.AreEqual(1, source.Started); Assert.AreEqual(1, source.Finished); Assert.AreEqual(DragEffect.Copy, source.Effect); Assert.IsFalse(source.Canceled); Assert.IsNull(session.Request);
        Assert.IsFalse(session.Prepare(new(), null)); Assert.IsNotNull(request);
    }
    [TestMethod]
    public void DisposalReentryAndThrowingStartRetireTheSnapshotOnce()
    {
        foreach (var throws in new[] { false, true })
        {
            var source = new Source(); using var session = new SystemDragSourceSession(source);
            source.Starting = () => { if (throws) throw new InvalidOperationException("callback"); session.Dispose(); };
            Assert.IsTrue(session.Prepare(new(), null)); Assert.IsFalse(session.Start());
            Assert.AreEqual(1, source.Finished); Assert.IsTrue(source.Canceled); Assert.IsNull(session.Request); Assert.IsFalse(session.IsActive);
        }
    }
    [TestMethod]
    public void ApplicationFacadeForwardsOptionalNativeSourcesAndDoesNotInventSupport()
    {
        var facade = new DragDropService(); Assert.IsFalse(facade.CanStartSystemDrag());
        var provider = new Provider(); facade.Attach(provider); using var view = new Platform(); using var binding = facade.BindDragSource(view, new Source());
        Assert.IsNotNull(binding); Assert.AreEqual(1, provider.Binds); facade.Attach(null); Assert.IsFalse(facade.CanStartSystemDrag());
    }
    [TestMethod]
    public void PreviewOwnsPixelsBoundsAllocationAndDoesNotSplitSurrogatePairs()
    {
        var bytes = new byte[] { 1, 2, 3, 255 }; var preview = new SystemDragPreview(new string('a', 119) + "😀rest", image: new(1, 1, bytes));
        bytes[0] = 9; var copy = preview.GetImage()!; copy.Rgba32[0] = 8;
        Assert.AreEqual((byte)1, preview.GetImage()!.Rgba32[0]); Assert.IsFalse(char.IsHighSurrogate(preview.Label[^2]));
        Assert.ThrowsExactly<ArgumentException>(() => new SystemDragPreview("large", image: new(1025, 1, new byte[4100])));
        Assert.ThrowsExactly<ArgumentException>(() => new SystemDragRequest(DataTransferPackage.Empty));
    }
    private sealed class Editor : IDisposable
    {
        public readonly DrawingScene Scene = new() { SelectionDragModifiers = ModifierKeys.Alt };
        public readonly DrawingTextBox Box = new() { Width = 400, Height = 120, RichText = RichTextDocument.FromText("copy", new(Color: Colors.Blue)) };
        public Editor()
        { Scene.Children.Add(Box); Scene.Arrange(new(0, 0, 400, 120)); Box.Arrange(new(0, 0, 400, 120)); Scene.OnLoaded(); Scene.OnGotFocus(EventArgs.Empty); Box.Focus(); Box.Selection = new(0, 4); }
        public void Dispose() { Box.Dispose(); Scene.Dispose(); }
    }
    [TestMethod]
    public void RichSelectionCrossesSceneBoundaryAndNativeCompletionPreservesSource()
    {
        using var source = new Editor(); using var target = new Editor(); target.Box.Selection = new(0, 4);
        using var session = new SystemDragSourceSession(source.Scene); var finished = 0; source.Scene.SystemDragFinished += (_, _) => finished++;
        Assert.IsTrue(session.Prepare(new(10, 10), ModifierKeys.Alt)); var request = session.Request!; Assert.IsTrue(request.Data.Contains(DataTransferPackage.Html));
        Assert.IsTrue(session.Start()); Assert.IsTrue(source.Scene.IsSystemDragging);
        Assert.IsTrue(target.Scene.DropData(request.Data, new(10, 10)));
        session.Complete(DragEffect.Copy); session.Complete(DragEffect.Copy);
        Assert.AreEqual("copy", source.Box.Text); Assert.AreEqual(1, finished); Assert.IsFalse(source.Scene.IsSystemDragging); Assert.AreEqual(Colors.Blue, target.Box.RichText!.StyleAt(0).Color);
    }
    [TestMethod]
    public void ExplicitGestureAndExportPermissionAreRecheckedBeforeStart()
    {
        using var source = new Editor(); Assert.IsNull(source.Scene.PrepareSystemDrag(new(10, 10), ModifierKeys.None));
        using var session = new SystemDragSourceSession(source.Scene); Assert.IsTrue(session.Prepare(new(10, 10), ModifierKeys.Alt));
        source.Scene.SystemDragEnabled = false; Assert.IsFalse(session.Start()); source.Scene.SystemDragEnabled = true;
        Assert.IsTrue(session.Prepare(new(10, 10), ModifierKeys.Alt));
        source.Box.RichText = null; source.Box.IsPassword = true;
        Assert.IsFalse(session.Start()); Assert.IsFalse(source.Scene.IsSystemDragging);
        Assert.IsNull(source.Scene.PrepareSystemDrag(new(10, 10), null));
    }
    [TestMethod]
    public void TouchLongPressUsesTouchDownSelectionAndCancellationRetiresIt()
    {
        using var source = new Editor();
        source.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = 10, Y = 10, PointerId = 3 });
        source.Box.Selection = new(2, 0);
        Assert.AreEqual("copy", source.Scene.PrepareSystemDrag(new(10, 10), null)!.Data.GetText());
        source.Scene.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = 3 });
        Assert.IsNull(source.Scene.PrepareSystemDrag(new(10, 10), null));
    }
    [TestMethod]
    public void ThirdPartyPreviewThemeAndFactoryDoNotChangePayloadOrLeaveVisuals()
    {
        using var editor = new Editor();
        editor.Scene.Resources[typeof(DrawingDragPreview)] = new DrawingControlTheme(typeof(DrawingDragPreview), new DrawingStyleSheet(new[] {
            new DrawingStyleRule(DrawingStyleSelector.Any, new[] { new DrawingStyleSetter(DrawingElement.BackgroundProperty, new SolidColorBrush(Colors.Red)), new DrawingStyleSetter(DrawingContentControl.ForegroundProperty, new SolidColorBrush(Colors.Blue)) }) }));
        var request = editor.Scene.PrepareSystemDrag(new(10, 10), ModifierKeys.Alt)!;
        Assert.AreEqual(Colors.Red, request.Preview.Background); Assert.AreEqual(Colors.Blue, request.Preview.Foreground); Assert.AreEqual(1, editor.Scene.Children.Count);
        DrawingDragPreview? shown = null; editor.Scene.DragPreviewFactory = (_, _) => shown = new DrawingDragPreview { Content = "custom", Width = 140, Height = 40 };
        editor.Scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = 10, Y = 10, Button = MouseButton.Left, Modifiers = ModifierKeys.Alt });
        editor.Scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 30, Y = 30 });
        Assert.IsNotNull(shown); Assert.IsFalse(shown.IsHitTestVisible); editor.Scene.OnKeyDown(new(Key.Escape));
        Assert.IsTrue(shown.IsDisposed); Assert.AreEqual(1, editor.Scene.Children.Count); Assert.AreEqual("copy", editor.Box.Text);
    }
}
