using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>DrawingNativeViewHost: native content inside a drawing tree.</summary>
[TestClass]
public class DrawingNativeViewHostContractTests
{
    private sealed class Overlay(IView owner) : IDrawingNativeOverlayHost
    {
        public IView OwnerView { get; } = owner;
        public readonly List<Slot> Slots = new();
        public INativeOverlaySlot CreateSlot() { var slot = new Slot(); Slots.Add(slot); return slot; }
    }

    private sealed class Slot : INativeOverlaySlot
    {
        public object? Mounted; public bool Fill, Disposed, Visible;
        public int Updates, Order = -1;
        public Rect Bounds, Clip;
        // Test platform views are strings; anything else is a foreign platform object.
        public bool Mount(object platformView, bool fill) { if (platformView is not string) return false; Mounted = platformView; Fill = fill; return true; }
        public void Unmount() => Mounted = null;
        public void Update(Rect bounds, Rect clip, bool visible) { Bounds = bounds; Clip = clip; Visible = visible; Updates++; }
        public void SetOrder(int order) => Order = order;
        public void Dispose() { Mounted = null; Disposed = true; }
    }

    private sealed class FactoryHost : DrawingNativeViewHost
    {
        public int Created, Destroyed;
        public object? Last;
        protected override object? CreateNativeViewCore() => Last = "native-" + ++Created;
        protected override void DestroyNativeViewCore(object nativeView) { Destroyed++; Assert.AreSame(Last, nativeView); }
    }

    // The test handler provider maps IPanel to a no-op handler; Panel stands in for native views.
    private static Panel NativeLeaf(double width, double height) => new() { Width = width, Height = height };

    private static (DrawingScene Scene, Overlay Overlay) CreateScene()
    {
        TestAppContext.EnsureInitialized();
        var scene = new DrawingScene(null);
        scene.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded();
        var overlay = new Overlay(new Panel());
        scene.SetNativeOverlayHost(overlay);
        return (scene, overlay);
    }

    [TestMethod]
    public void FactoryViewMountsWithSceneAndIsDestroyedOnDetach()
    {
        var (scene, overlay) = CreateScene();
        using (scene)
        {
            var host = new FactoryHost { Width = 120, Height = 40 };
            scene.Children.Add(host);
            Assert.AreEqual(1, host.Created);
            var slot = overlay.Slots.Single();
            Assert.AreEqual("native-1", slot.Mounted);
            Assert.IsTrue(slot.Fill, "Factory views fill their slot.");
            Assert.IsTrue(host.IsNativeMounted);
            Assert.AreSame<object>(overlay.OwnerView, ((IVirtualView)host).Parent, "The native parent chain continues at the owning DrawingContentView.");
            Assert.IsNull(((IVirtualView)host).Handler);

            scene.Children.Remove(host);
            Assert.AreEqual(1, host.Destroyed);
            Assert.IsTrue(slot.Disposed);
            Assert.IsFalse(host.IsNativeMounted);
            Assert.IsNull(((IVirtualView)host).Parent);

            scene.Children.Add(host);
            Assert.AreEqual(2, host.Created, "A removed host can be mounted again.");
            scene.SetNativeOverlayHost(null);
            Assert.AreEqual(2, host.Destroyed, "Losing the surface overlay unmounts symmetrically.");
            Assert.IsFalse(host.IsNativeMounted);
            scene.SetNativeOverlayHost(overlay);
            Assert.AreEqual(3, host.Created, "A new overlay remounts registered hosts.");
        }
    }

    [TestMethod]
    public void GeometryFollowsLayoutAncestorClipAndVisibility()
    {
        var (scene, overlay) = CreateScene();
        using (scene)
        {
            var container = new DrawingPanel { ClipToBounds = true };
            var host = new FactoryHost();
            scene.Children.Add(container); container.Children.Add(host);
            container.Arrange(new Rect(50, 60, 100, 50));
            host.Arrange(new Rect(20, 10, 120, 40));
            scene.SyncNativeHosts();
            var slot = overlay.Slots.Single();
            Assert.AreEqual(new Rect(70, 70, 120, 40), slot.Bounds);
            Assert.AreEqual(new Rect(70, 70, 80, 40), slot.Clip, "The visible part is clipped by the ancestor.");
            Assert.IsTrue(slot.Visible);
            Assert.AreEqual(0, slot.Order);

            var updates = slot.Updates;
            scene.SyncNativeHosts();
            Assert.AreEqual(updates, slot.Updates, "Unchanged geometry is not pushed to the platform again.");

            container.IsVisible = false;
            scene.SyncNativeHosts();
            Assert.IsFalse(slot.Visible, "A collapsed ancestor hides the native view without unmounting it.");
            Assert.IsTrue(host.IsNativeMounted);

            container.IsVisible = true; container.Arrange(new Rect(300, 260, 100, 50));
            scene.SyncNativeHosts();
            Assert.AreEqual(new Rect(320, 270, 80, 30), slot.Clip, "The scene bounds clip the slot too.");
        }
    }

    [TestMethod]
    public void NativeContentJoinsLayoutAndSurvivesUnmount()
    {
        var (scene, overlay) = CreateScene();
        using (scene)
        {
            var leaf = NativeLeaf(80, 30);
            var host = new DrawingNativeViewHost { Content = leaf };
            Assert.AreSame(host, leaf.Parent);
            scene.Children.Add(host);
            Assert.AreEqual(1, overlay.Slots.Count);
            Assert.IsNull(overlay.Slots[0].Mounted, "Content without a platform view leaves an empty placeholder.");

            host.Measure(500, 500);
            Assert.AreEqual(new Size(80, 30), host.DesiredSize);
            leaf.Width = 100;
            host.Measure(500, 500);
            Assert.AreEqual(new Size(100, 30), host.DesiredSize, "Native invalidation bubbles into drawing layout.");

            scene.Children.Remove(host);
            Assert.AreSame(host, leaf.Parent, "Temporary removal keeps the hosted content.");
            Assert.IsFalse(leaf.IsDisposed);

            var replacement = NativeLeaf(10, 10);
            host.Content = replacement;
            Assert.IsNull(leaf.Parent, "Replaced content is released, not disposed.");
            Assert.IsFalse(leaf.IsDisposed);
            // Bindable validation rejects the value silently: a native view cannot have two hosts.
            using (var second = new DrawingNativeViewHost { Content = replacement })
            {
                Assert.IsNull(second.Content);
                Assert.AreSame(host, replacement.Parent);
            }

            host.Dispose();
            Assert.IsTrue(replacement.IsDisposed, "Permanent destruction of the host disposes its content.");
            leaf.Dispose();
        }
    }

    private sealed class PopupSurfaces : IDrawingPopupSurfaceHost
    {
        public event EventHandler? GeometryChanged { add { } remove { } }
        public int Created;
        public IDrawingPopupSurface CreatePopup(IDrawingContent content, IDrawingPopupPresentation popup, Action closed) { Created++; return new PopupSurface(content); }
    }

    private sealed class PopupSurface(IDrawingContent content) : IDrawingPopupSurface
    {
        public void Present(Rect anchorBounds, Size size) => content.OnLoaded();
        public void Dispose() => content.OnUnloaded();
    }

    [TestMethod]
    public void ScenePopupsSwitchToNativeWhileNativeViewsAreMounted()
    {
        var (scene, _) = CreateScene();
        using (scene)
        {
            var surfaces = new PopupSurfaces(); scene.SetPopupSurfaceHost(surfaces);
            var anchor = new DrawingButton { Theme = null, Width = 100, Height = 40 };
            scene.Children.Add(anchor); anchor.Arrange(new Rect(10, 10, 100, 40));
            using var popup = new DrawingFlyout { Theme = null, PlacementTarget = anchor, Width = 200, Content = new DrawingButton { Theme = null, Height = 40 } };
            Assert.AreEqual(DrawingPopupPresentationMode.Scene, popup.PresentationMode);

            popup.IsOpen = true; popup.IsOpen = false;
            Assert.AreEqual(0, surfaces.Created, "Without native views a Scene popup stays in the scene.");

            var host = new FactoryHost { Width = 50, Height = 50 };
            scene.Children.Add(host);
            popup.IsOpen = true;
            Assert.AreEqual(1, surfaces.Created, "A Scene popup uses native presentation so it is not hidden under native views.");
            Assert.AreNotSame(scene, DrawingTree.GetVisualRoot(popup));
            Assert.AreEqual(DrawingPopupPresentationMode.Scene, popup.PresentationMode, "The requested mode is unchanged.");
            popup.IsOpen = false;

            scene.Children.Remove(host);
            popup.IsOpen = true;
            Assert.AreEqual(1, surfaces.Created, "Without mounted native views Scene popups return to the scene.");
            popup.IsOpen = false;
        }
    }
}
