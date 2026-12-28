using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using Panel = System.Windows.Forms.Panel;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.DrawControls;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class DrawingSceneMountTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ReplacingThemedContentKeepsNativeMountAndClosesFlyoutBeforeDisposal(bool skia) => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var scene = new DrawingScene(null);
        using var page = new DrawingStack();
        using var list = new DrawingListBox { ItemsSource = Enumerable.Range(0, 100).ToArray(), Height = 96 };
        using var flyout = new DrawingFlyout { Content = "popup" };
        using var button = new DrawingButton { Content = "open", Height = 40, Flyout = flyout };
        page.Children.Add(list); page.Children.Add(button); scene.Children.Add(page);
        using var styles = AntDesignStyles.Attach(scene);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 240, 400),
            DrawingScenePlacement.Region, renderer => skia ? renderer.UseSecondEngine() : renderer);
        page.Arrange(new Rect(0, 0, 240, 400));
        var surface = container.Controls[0];
        list.ScrollIntoView(99);
        Assert.IsTrue(flyout.ShowAt(button));
        var closed = false;
        flyout.Closed += (_, _) => { Assert.IsFalse(button.IsDisposed); closed = true; };
        scene.OnLostFocus(EventArgs.Empty);
        Assert.IsTrue(closed); Assert.IsFalse(flyout.IsOpen);
        list.Dispose(); button.Dispose(); page.Dispose();
        using var replacement = new DrawingButton { Content = "replacement" };
        scene.Children.Add(replacement); replacement.Arrange(new Rect(0, 0, 200, 40));
        Assert.AreEqual(1, container.Controls.Count); Assert.AreSame(surface, container.Controls[0]);
        scene.OnGotFocus(EventArgs.Empty); Assert.AreSame(replacement, scene.FocusedElement);
        container.Dispose(); scene.OnLostFocus(EventArgs.Empty); scene.InvalidateVisual();
        mount.Dispose();
        Assert.IsFalse(scene.IsDisposed);
    });

    [TestMethod]
    public void DirectMountMapsDrawingCursorAndResetsOnExit() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var scene = new DrawingScene();
        using var button = new DrawingButton { Cursor = MicroSugar.Mxui.Input.CursorShape.Hand };
        button.Arrange(new Rect(0, 0, 60, 30)); scene.Children.Add(button);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 100, 40));
        scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { X = 10, Y = 10 });
        Assert.AreEqual(Cursors.Hand, container.Controls[0].Cursor);
        button.Cursor = MicroSugar.Mxui.Input.CursorShape.IBeam;
        Assert.AreEqual(Cursors.IBeam, container.Controls[0].Cursor);
        button.Cursor = (MicroSugar.Mxui.Input.CursorShape)999;
        Assert.AreEqual(Cursors.Default, container.Controls[0].Cursor);
        scene.OnPointerExited(); Assert.AreEqual(Cursors.Default, container.Controls[0].Cursor);
    });

    [TestMethod]
    public void DirectMountLifecycleIgnoresVisibilityButTracksParentAndDisposal() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var content = new CustomContent();
        var loads = 0; var unloads = 0;
        content.Loaded += (_, _) => loads++; content.Unloaded += (_, _) => unloads++;
        using var mount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 80, 40));
        Assert.AreEqual(1, loads);
        var surface = container.Controls[0];
        surface.Visible = false; surface.Visible = true;
        Assert.AreEqual(1, loads); Assert.AreEqual(0, unloads);
        container.Controls.Remove(surface); Assert.AreEqual(1, unloads);
        container.Controls.Add(surface); Assert.AreEqual(2, loads);
        mount.Dispose(); Assert.AreEqual(2, unloads);
        Assert.IsFalse(content.IsDisposed);
    });

    [TestMethod]
    public void DirectMountAdaptiveViewportTracksAllocationAndTemporaryRemoval() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var content = new CustomContent();
        using var mount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 1280, 800));
        Assert.AreEqual(1280d, Adaptive.GetViewportWidth(content));
        mount.SetBounds(new Rect(0, 0, 390, 844)); Assert.AreEqual(390d, Adaptive.GetViewportWidth(content));
        var surface = container.Controls[0]; container.Controls.Remove(surface);
        Assert.IsNull(Adaptive.GetViewportWidth(content));
        mount.SetBounds(new Rect(0, 0, 844, 390)); Assert.IsNull(Adaptive.GetViewportWidth(content));
        container.Controls.Add(surface); Assert.AreEqual(844d, Adaptive.GetViewportWidth(content),
            "Reattaching the same surface restores its latest actual allocation.");
        mount.Dispose(); Assert.IsNull(Adaptive.GetViewportWidth(content));
        using var remount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 1024, 768));
        Assert.AreEqual(1024d, Adaptive.GetViewportWidth(content), "A new mount uses its own first supplied bounds.");
        Adaptive.SetViewportWidth(content, 700); remount.SetBounds(new Rect(0, 0, 390, 844));
        Assert.AreEqual(700d, Adaptive.GetViewportWidth(content));
        remount.Dispose(); Assert.AreEqual(700d, Adaptive.GetViewportWidth(content));
        content.ClearValue(Adaptive.ViewportWidthProperty); Assert.IsNull(Adaptive.GetViewportWidth(content));
    });

    private sealed class CustomContent : DrawingElement, MicroSugar.Mxui.Rendering.IDrawingContent
    {
        public bool Presented;
        public MicroSugar.Mxui.Rendering.IRenderSurfaceRenderer CreateRenderer() => new Renderer();
        public IDisposable AcquirePresentation()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(CustomContent));
            if (Presented) throw new InvalidOperationException("Already presented.");
            Presented = true; return new Lease(this);
        }
        private sealed class Lease(CustomContent content) : IDisposable
        {
            private bool _disposed;
            public void Dispose() { if (_disposed) return; _disposed = true; content.Presented = false; }
        }
        private sealed class Renderer : MicroSugar.Mxui.Rendering.IRenderSurfaceRenderer
        {
            public void Attach(MicroSugar.Mxui.Rendering.IRenderSurface surface) { }
            public void Resize(MicroSugar.Mxui.Rendering.RenderSurfaceInfo info) { }
            public void Render(MicroSugar.Mxui.Rendering.RenderFrame frame) { }
            public void Detach() { }
        }
    }

    [TestMethod]
    public void DirectMountAcceptsCustomContentAndReleasesItsPresentation() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var content = new CustomContent();
        using var mount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 80, 40));
        Assert.IsTrue(content.Presented);
        Assert.AreEqual(1, container.Controls.Count);
        Assert.AreEqual(80d, content.LayoutRect.Width);
        mount.Dispose();
        Assert.IsFalse(content.Presented); Assert.IsFalse(content.IsDisposed);
        using var remount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 80, 40));
        content.Dispose();
        Assert.IsFalse(content.Presented); Assert.AreEqual(0, container.Controls.Count);
    });

    [TestMethod]
    public void DirectMountCanDecorateItsRenderer() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var content = new CustomContent();
        var calls = 0;
        using var mount = new WinFormsDrawingSceneMount(container, content, new Rect(0, 0, 80, 40),
            DrawingScenePlacement.Region, renderer => { calls++; return renderer; });
        Assert.AreEqual(1, calls);
        Assert.IsTrue(content.Presented);
    });

    [TestMethod]
    public void MountAndSurfaceHostBelongToTheSamePlatformAssembly()
    {
        Assert.AreSame(typeof(MicroSugar.Mxui.WinForms.Rendering.WinFormsRenderSurfaceHost).Assembly,
            typeof(WinFormsDrawingSceneMount).Assembly);
        Assert.AreSame(typeof(WinFormsDrawingSceneMount).Assembly, typeof(DrawingScenePlacement).Assembly);
        Assert.IsFalse(typeof(WinFormsDrawingSceneMount).Assembly.GetReferencedAssemblies().Any(a => a.Name == "Mxui.DrawControls"));
        Assert.AreEqual(typeof(MicroSugar.Mxui.Rendering.IDrawingContent),
            typeof(WinFormsDrawingSceneMount).GetConstructors().Single(ctor => ctor.GetParameters().Length == 4)
                .GetParameters()[1].ParameterType);
    }

    [TestMethod]
    public void DirectMountUsesOneNativeChildForMultipleButtonsAndNoMxuiApplication() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel();
        using var scene = new DrawingScene(); using var a = new DrawingButton(); using var b = new DrawingButton();
        scene.Children.Add(a); scene.Children.Add(b);
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 200, 100));
        Assert.AreEqual(1, container.Controls.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.AcquirePresentation());
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 100, 100)));
        Assert.AreEqual(1, container.Controls.Count);
        mount.Dispose(); Assert.AreEqual(0, container.Controls.Count);
        Assert.IsFalse(scene.IsDisposed); Assert.IsFalse(a.IsDisposed);
        using var remount = new WinFormsDrawingSceneMount(container, scene, new Rect(0, 0, 200, 100));
        scene.Dispose(); Assert.AreEqual(0, container.Controls.Count);
    });
    [TestMethod]
    public void OverlayIsFrontmostAndDisposingContainerReleasesPresentation() => Sta(() =>
    {
        using var container = new System.Windows.Forms.Panel(); using var native = new System.Windows.Forms.Panel(); container.Controls.Add(native);
        using var scene = new DrawingScene();
        using var mount = new WinFormsDrawingSceneMount(container, scene, new Rect(10, 20, 100, 40), DrawingScenePlacement.Overlay);
        Assert.AreEqual(2, container.Controls.Count);
        Assert.AreNotSame(native, container.Controls[0]);
        container.Dispose(); Assert.IsFalse(scene.IsDisposed);
        using var lease = scene.AcquirePresentation();
    });
    private static void Sta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception e) { failure = e; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
