using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingNativePopupContractTests
{
    private sealed class Host : IDrawingPopupSurfaceHost
    {
        public event EventHandler? GeometryChanged;
        public Surface? Last;
        public bool Fail;
        public IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed)
        { if (Fail) throw new InvalidOperationException("Injected popup creation failure."); return Last = new Surface(content,closed); }
        public void Move() => GeometryChanged?.Invoke(this,EventArgs.Empty);
    }
    private sealed class Surface(IDrawingContent content, Action closed) : IDrawingNativePopupSurface
    {
        public IDrawingContent Content = content;
        public Rect Anchor;
        public Size Size;
        public Rect? Region;
        public bool RestoreFocusAfterDismissal { get; private set; }
        public bool Disposed;
        public int Presents;
        public Action? Presenting;
        public void Present(Rect anchorBounds, Size size) => Present(anchorBounds, size, null);
        public void Present(Rect anchorBounds, Size size, Rect? region)
        { Presenting?.Invoke(); Anchor = anchorBounds; Size = size; Region = region; Presents++; Content.OnLoaded(); }
        public void Dismiss(bool restore = false) { RestoreFocusAfterDismissal = restore; closed(); }
        public void Dispose() { Disposed = true; Content.OnUnloaded(); }
    }
    private static (DrawingScene Scene,DrawingButton Anchor,DrawingFlyout Popup,Host Host) Create()
    {
        var scene = new DrawingScene(null);
        var anchor = new DrawingButton { Theme = null, Width = 100, Height = 40 };
        scene.Children.Add(anchor); scene.Arrange(new Rect(0,0,1100,700));
        anchor.Arrange(new Rect(980,640,100,40)); scene.OnLoaded();
        var host = new Host(); scene.SetPopupSurfaceHost(host);
        var popup = new DrawingFlyout { Theme = null, PresentationMode = DrawingPopupPresentationMode.Native,
            PlacementTarget = anchor, Width = 380, Content = new DrawingButton { Theme = null, Content = "Borrowed content",Height = 80 } };
        return (scene,anchor,popup,host);
    }
    [TestMethod]
    public void NativePopupEscapesSceneAndReopensBorrowedContent()
    {
        var (scene,anchor,popup,host) = Create();
        using (scene) using (popup)
        {
            popup.IsOpen = true;
            var first = host.Last!;
            Assert.AreEqual(new Rect(980,640,100,40),first.Anchor);
            Assert.AreEqual(380d,first.Size.Width);
            Assert.AreEqual(first.Size,popup.LayoutRect.Size,"The native scene must lay out the borrowed visual root, not only size its window.");
            Assert.AreNotSame(scene,DrawingTree.GetVisualRoot(popup));
            Assert.AreSame(anchor,popup.LogicalParent);
            scene.OnLostFocus(EventArgs.Empty); // Native child receiving focus must not close its owner.
            Assert.IsTrue(popup.IsOpen);
            host.Last!.Dismiss();
            Assert.IsFalse(popup.IsOpen); Assert.IsTrue(first.Disposed);
            Assert.IsNull(popup.VisualParent); Assert.IsNull(popup.LogicalParent);
            Assert.IsFalse(((DrawingElement)popup.Content!).IsDisposed);
            popup.IsOpen = true; Assert.AreNotSame(first,host.Last);
            scene.SetPopupSurfaceHost(null);
            Assert.IsFalse(popup.IsOpen); Assert.IsTrue(host.Last!.Disposed);
        }
    }
    [TestMethod]
    public void NativePopupCanBeLargerThanItsSourceDrawingView()
    {
        var (scene,anchor,popup,host) = Create();
        using (scene) using (popup)
        {
            scene.Arrange(new Rect(0,0,100,40)); anchor.Arrange(new Rect(0,0,100,40));
            popup.Height = 180; popup.IsOpen = true;
            Assert.AreEqual(new Size(380,180),host.Last!.Size);
            Assert.AreEqual(host.Last.Size,popup.LayoutRect.Size);
        }
    }
    [TestMethod]
    public void NativePopupResizesInTheAnchorPaneAndKeepsItsSurfaceAcrossPostureChanges()
    {
        TestAppContext.EnsureInitialized();
        var (scene, anchor, popup, host) = Create();
        using var window = new Window();
        using (scene) using (popup)
        {
            var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
            var bounds = new Rect(0, 0, 1100, 700);
            var vertical = new WindowLayoutFeature(new Rect(750, 0, 20, 700), WindowDivisionAxis.Vertical, true);
            var horizontal = new WindowLayoutFeature(new Rect(0, 310, 1100, 20), WindowDivisionAxis.Horizontal, true);
            scene.Window = window;
            scene.NativeContentOrigin = Point.Zero;
            popup.Height = 260;
            var full = new WindowEnvironmentSnapshot(bounds, bounds);
            environment.Publish(full);
            popup.IsOpen = true;
            var surface = host.Last!;
            Assert.IsNull(surface.Region);

            void Apply(WindowEnvironmentSnapshot snapshot, Rect target)
            {
                environment.Publish(snapshot);
                scene.Measure(1100, 700); scene.Arrange(bounds); scene.UpdateLayout();
                anchor.Arrange(target);
                host.Move();
                Assert.AreSame(surface, host.Last);
                Assert.IsTrue(popup.IsOpen);
            }
            Apply(full.WithLayoutFeatures([vertical]), new Rect(980, 120, 100, 40));
            Assert.AreEqual(new Rect(770, 0, 330, 700), surface.Region);
            Assert.IsTrue(surface.Size.Width <= 330);

            var keyboard = new Rect(0, 240, 1100, 460);
            var withKeyboard = new WindowEnvironmentSnapshot(bounds, bounds, inputPaneOcclusion: keyboard, isInputPaneVisible: true);
            Apply(withKeyboard.WithLayoutFeatures([horizontal]), new Rect(250, 150, 100, 40));
            Assert.AreEqual(new Rect(0, 0, 1100, 240), surface.Region);
            Assert.IsTrue(surface.Size.Height <= 240);
            Apply(full, new Rect(250, 150, 100, 40));
            Assert.IsNull(surface.Region);
            Assert.AreEqual(new Size(380, 260), surface.Size);
        }
    }

    [TestMethod]
    public void NativePopupPreservesTheSplitKeyboardGapAndRestoresItsUnconstrainedSize()
    {
        TestAppContext.EnsureInitialized();
        var (scene, anchor, popup, host) = Create();
        using var window = new Window();
        using (scene) using (popup)
        {
            var environment = new WindowLayoutFeatureContractTests.EnvironmentHandler(window);
            var bounds = new Rect(0, 0, 1100, 700);
            var content = new DrawingCanvas();
            scene.Children.Remove(anchor);
            content.Children.Add(anchor);
            DrawingCanvas.SetLeft(anchor, 465);
            DrawingCanvas.SetTop(anchor, 490);
            scene.Content = content;
            scene.Window = window;
            popup.Height = 260;
            scene.Measure(1100, 700);
            scene.Arrange(bounds);
            popup.IsOpen = true;
            var surface = host.Last!;

            void Apply(params Rect[] panes)
            {
                environment.Publish(new WindowEnvironmentSnapshot(bounds, bounds, isInputPaneVisible: panes.Length != 0)
                    .WithInputPaneOcclusions(panes));
                scene.HitTest(Point.Zero);
                Assert.AreSame(surface, host.Last);
                Assert.IsTrue(popup.IsOpen);
            }

            Apply(new Rect(0, 430, 385, 270), new Rect(645, 430, 455, 270));
            Assert.AreEqual(new Rect(385, 0, 260, 700), surface.Region);
            Assert.AreEqual(new Size(260, 260), surface.Size);

            Apply(new Rect(400, 300, 660, 400));
            Assert.AreEqual(new Rect(0, 0, 400, 700), surface.Region);
            Assert.AreEqual(new Size(380, 260), surface.Size);

            Apply();
            Assert.IsNull(surface.Region);
            Assert.AreEqual(new Size(380, 260), surface.Size);
        }
    }

    [TestMethod]
    public void NativeLightDismissRestoresTheAnchorUnlessAnotherControlHasFocus()
    {
        var (scene, anchor, popup, host) = Create();
        using (scene) using (popup)
        {
            var other = new DrawingButton { Theme = null, Width = 100, Height = 40 };
            scene.Children.Add(other);
            scene.OnGotFocus(EventArgs.Empty);
            anchor.Focus();
            popup.IsOpen = true;
            scene.OnLostFocus(EventArgs.Empty);
            host.Last!.Dismiss(restore: true);
            Assert.AreSame(anchor, scene.FocusedElement);

            popup.IsOpen = true;
            scene.OnGotFocus(EventArgs.Empty);
            other.Focus();
            Assert.AreSame(other, scene.FocusedElement);
            host.Last!.Dismiss(restore: true);
            Assert.AreSame(other, scene.FocusedElement);
        }
    }

    [TestMethod]
    public void NativePopupTracksGeometryAndTargetRemovalWithoutLeakingSubscriptions()
    {
        var (scene,anchor,popup,host) = Create();
        using (scene) using (popup)
        {
            popup.IsOpen = true;
            anchor.Arrange(new Rect(100,120,100,40)); host.Move();
            Assert.AreEqual(new Rect(100,120,100,40),host.Last!.Anchor);
            var old = host.Last;
            scene.Children.Remove(anchor);
            Assert.IsFalse(popup.IsOpen); Assert.IsTrue(old.Disposed);
            host.Move(); Assert.AreSame(old,host.Last);
        }
    }
    [TestMethod]
    public void NativeRequestWithoutHostAndCreationFailureRollbackWithoutFallback()
    {
        var (scene,_,popup,host) = Create();
        using (scene) using (popup)
        {
            scene.SetPopupSurfaceHost(null);
            Assert.ThrowsExactly<NotSupportedException>(() => popup.IsOpen = true);
            Assert.IsFalse(popup.IsOpen); Assert.IsNull(popup.VisualParent); Assert.IsNull(popup.LogicalParent);
            scene.SetPopupSurfaceHost(host); host.Fail = true;
            Assert.ThrowsExactly<InvalidOperationException>(() => popup.IsOpen = true);
            Assert.IsFalse(popup.IsOpen); Assert.IsNull(popup.VisualParent); Assert.IsNull(popup.LogicalParent);
            host.Fail = false; popup.IsOpen = true; Assert.IsTrue(popup.IsOpen);
        }
    }
    [TestMethod]
    public void SceneDefaultAndPresentationChangeRemainIndependent()
    {
        var (scene,_,popup,host) = Create();
        using (scene) using (popup)
        {
            popup.PresentationMode = DrawingPopupPresentationMode.Scene;
            popup.IsOpen = true;
            Assert.AreSame(scene,DrawingTree.GetVisualRoot(popup)); Assert.IsNull(host.Last);
            popup.PresentationMode = DrawingPopupPresentationMode.Native;
            Assert.IsFalse(popup.IsOpen); popup.IsOpen = true;
            Assert.IsNotNull(host.Last);
        }
    }
    [TestMethod]
    public void NativePopupDoesNotResizeFromItsOwnPaintAndSceneModeRemainsUsable()
    {
        var (scene,_,popup,host)=Create();
        using(scene)using(popup)
        {
            popup.MaxWidth=double.PositiveInfinity;
            var painting=false;var changed=false;
            popup.Template=new DrawingControlTemplate(_=>new PaintInvalidator(()=>
            {if(changed)return;changed=true;painting=true;try{popup.Width=420;popup.InvalidateMeasure();}finally{painting=false;}}));
            popup.IsOpen=true;var native=host.Last!;native.Presenting=()=>Assert.IsFalse(painting,"Native frame must not change from inside its own paint.");
            ((DrawingScene)native.Content).RenderToImage(TestSnapshots.Create(),new DrawingSnapshotOptions(native.Size));
            Assert.IsTrue(changed,"The invalidation must actually occur during popup painting.");
            host.Move();Assert.AreEqual(420d,native.Size.Width);
            popup.PresentationMode=DrawingPopupPresentationMode.Scene;Assert.IsFalse(popup.IsOpen);popup.IsOpen=true;
            Assert.AreSame(scene,DrawingTree.GetVisualRoot(popup));popup.Close(false);popup.IsOpen=true;Assert.IsTrue(popup.IsOpen);
        }
    }
    private sealed class PaintInvalidator(Action paint):DrawingControl
    {
        protected override Size MeasureOverride(Size available)=>new(300,100);
        protected override void OnDraw(IDrawingContext context)=>paint();
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void NativePopupLifecyclePerformanceAtNormalViewport()
    {
        var (scene,_,popup,host) = Create();
        using (scene) using (popup)
        {
            for (var i=0;i<80;i++) scene.Children.Add(new DrawingBorder { Theme=null,Width=160,Height=40 });
            scene.Measure(1100,700); scene.Arrange(new Rect(0,0,1100,700));
            for (var i=0;i<5;i++) { popup.IsOpen = true; popup.Close(false); }
            var elapsed = new double[100];
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i=0;i<elapsed.Length;i++)
            {
                var watch=Stopwatch.StartNew(); popup.IsOpen=true; host.Move(); popup.Close(false);
                elapsed[i]=watch.Elapsed.TotalMilliseconds;
                Assert.IsNull(popup.VisualParent); Assert.IsTrue(host.Last!.Disposed);
            }
            var bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Array.Sort(elapsed);
            Console.WriteLine($"NativePopup lifecycle microbenchmark: 1100x700 DIP, 80 siblings,100 cycles; P95={elapsed[94]:F3}ms, max={elapsed[^1]:F3}ms, allocated/cycle={bytes/100} bytes; excludes native paint.");
            Assert.IsLessThan(25d,elapsed[94],"Normal viewport lifecycle P95 budget is 25ms; native painting is a separate GUI check.");
            Assert.IsLessThan(1_000_000L,bytes/100,"Lifecycle allocation budget is 1MB per cycle.");
        }
    }
    [TestMethod]
    [DataRow(PopupPlacement.Bottom,20d,70d)]
    [DataRow(PopupPlacement.Top,20d,-20d)]
    [DataRow(PopupPlacement.Left,-60d,30d)]
    [DataRow(PopupPlacement.Right,120d,30d)]
    [DataRow(PopupPlacement.Relative,20d,30d)]
    [DataRow(PopupPlacement.Center,30d,25d)]
    public void SubViewAnchorPlacementUsesTargetLocalDip(PopupPlacement placement,double x,double y)
        => Assert.AreEqual(new Point(x,y),PopupAnchorPlacement.Place(new Rect(20,30,100,40),new Size(80,50),placement));
}
