using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class TextLayoutAccessTests
{
    private static readonly DrawingSnapshotOptions Options = new(new Size(200, 80), 1.5, 1.5);

    private sealed class LegacyLayout() : TextLayout(new TextLayoutRequest("ab"), new TextLayoutMetrics(Size.Zero, Array.Empty<TextLineMetrics>()))
    {
        protected override void DisposeCore() { }
    }

    private sealed class CaptureOnlyBackend(IDrawingSnapshotFeature inner) : IDrawingSnapshotFeature
    {
        public DrawingImage Capture(RenderSurfaceInfo info, Action<IDrawingContext> painter) => inner.Capture(info, painter);
    }

    [TestMethod]
    public void LayoutWithoutScopeIsCurrentUntilDisposed()
    {
        var layout = new LegacyLayout();
        Assert.IsTrue(layout.IsCurrent);
        layout.Dispose();
        Assert.IsFalse(layout.IsCurrent);
    }

    [TestMethod]
    public void OffscreenRenderKeepsItsBackendForLaterText()
    {
        using var scene = new DrawingScene();
#if SNAPSHOT_GDI
        var probe = new TextLayoutAccessContract.Probe { ReportsCoverage = false };
#else
        var probe = new TextLayoutAccessContract.Probe();
#endif
        scene.Children.Add(probe);
        Assert.IsFalse(scene.TryGetTextLayoutProvider(out _));

        scene.RenderToImage(TestSnapshots.Create(), Options);
        CollectionAssert.Contains(probe.Checked, "draw");
        probe.VerifyProvider(scene, "after capture");

        using var layout = TextLayoutAccessContract.CreateLayout(scene);
        Assert.IsTrue(layout.TryGetGeometry(out var geometry));
        scene.RenderToImage(TestSnapshots.Create(), Options);
        Assert.IsFalse(layout.IsCurrent, "A capture never accepts a detached layout, so cached ones must be created again.");
        Assert.ThrowsExactly<InvalidOperationException>(() => geometry!.HitTestTextRange(0, 1));
        probe.VerifyProvider(scene, "after second capture");
    }

    [TestMethod]
    public void DetachedBackendCanBeSelectedReplacedAndCleared()
    {
        using var scene = new DrawingScene();
        var backend = TestSnapshots.Create();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scene.SetDetachedTextBackend(backend, 0));
        scene.SetDetachedTextBackend(backend, 2);
        Assert.IsTrue(scene.TryGetTextLayoutProvider(out var provider));
        Assert.IsTrue(scene.TryGetTextLayoutProvider(out var same));
        Assert.AreSame(provider, same);
        using var layout = provider!.CreateTextLayout(TextLayoutAccessContract.Request);
        scene.SetDetachedTextBackend(backend, 2);
        Assert.IsTrue(layout.IsCurrent, "Selecting the same backend and scale changes nothing.");
        scene.SetDetachedTextBackend(backend, 1);
        Assert.IsFalse(layout.IsCurrent);
        Assert.ThrowsExactly<InvalidOperationException>(() => provider.CreateTextLayout(TextLayoutAccessContract.Request));
        scene.SetDetachedTextBackend(null);
        Assert.IsFalse(scene.TryGetTextLayoutProvider(out _));
        scene.SetDetachedTextBackend(new CaptureOnlyBackend(backend));
        Assert.IsFalse(scene.TryGetTextLayoutProvider(out _));
        scene.Dispose();
        Assert.IsFalse(scene.TryGetTextLayoutProvider(out _));
        Assert.ThrowsExactly<ObjectDisposedException>(() => scene.SetDetachedTextBackend(backend));
    }

    [TestMethod]
    public void ContextProviderClosesWhenPaintingEnds()
    {
        using var scene = new DrawingScene();
        var painter = new Painter();
        scene.Children.Add(painter);
        scene.RenderToImage(TestSnapshots.Create(), Options);
        Assert.IsNotNull(painter.Provider);
        Assert.ThrowsExactly<InvalidOperationException>(() => painter.Provider.CreateTextLayout(TextLayoutAccessContract.Request));
        Assert.ThrowsExactly<InvalidOperationException>(() => painter.Provider.CreateTextFormatter(TextLayoutAccessContract.Request));
    }

    private sealed class Painter : DrawingElement
    {
        internal ITextLayoutProvider? Provider;
        protected override void OnDraw(IDrawingContext context)
        {
            Assert.IsTrue(TextLayoutAccessContract.SceneOf(this)!.TryGetTextLayoutProvider(out Provider));
            using var formatter = Provider!.CreateTextFormatter(TextLayoutAccessContract.Request);
            using var line = formatter.FormatLine(0, 200);
            line!.Draw((ITextLayoutContext)context, Point.Zero);
        }
    }

    [TestMethod]
    public void SelectableTextAnswersHitTestsAfterOffscreenRender()
    {
        using var scene = new DrawingScene();
        var text = new DrawingSelectableTextBlock { Text = "Mxui text", Foreground = Colors.Black };
        scene.Children.Add(text);
        scene.RenderToImage(TestSnapshots.Create(), Options);
        Assert.IsTrue(text.TryGetTextRangeBounds(0, 4, out var bounds));
        Assert.IsTrue(bounds.Any(rect => rect.Width > 0));
        Assert.IsTrue(text.TryHitTestPoint(new Point(bounds[0].X + 1, bounds[0].Y + 1), out var hit));
        Assert.IsTrue(hit.IsInside);
        Assert.IsTrue(text.TryGetCaretBounds(new(4), out var caret));
        Assert.IsTrue(caret.X > 0);
        // The queries must not leave a detached layout behind for the next capture.
        scene.RenderToImage(TestSnapshots.Create(), Options);
    }
}
