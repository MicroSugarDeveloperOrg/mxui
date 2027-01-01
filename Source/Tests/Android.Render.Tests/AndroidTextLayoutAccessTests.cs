#if ANDROID
using global::Android.Views;
using global::Android.Widget;
using MicroSugar.Mxui.Android;
using MicroSugar.Mxui.Android.Rendering;
using MicroSugar.Mxui.Android.Rendering.OpenGLES;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

// Run in an active MxuiActivity. The native frame clock must keep pumping during the test.
[TestClass]
public sealed class AndroidTextLayoutAccessTests
{
    [TestMethod]
    public Task SoftwareTextAccess() => OnUiThread(() => VerifyMounted(false));

    [TestMethod]
    public Task GlesTextAccess() => OnUiThread(() => VerifyMounted(true));

    [TestMethod]
    public Task SnapshotTextAccess() => OnUiThread(() =>
    {
        using var scene = new DrawingScene(null);
        var probe = new TextLayoutAccessContract.Probe();
        scene.Children.Add(probe);
        var backend = new AndroidDrawingSnapshotBackend();
        try
        {
            scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(200, 80), 1, 1));
            CollectionAssert.Contains(probe.Checked, "draw");
            probe.VerifyProvider(scene, "after capture");
            using var layout = TextLayoutAccessContract.CreateLayout(scene);
            scene.RenderToImage(backend, new DrawingSnapshotOptions(new Size(200, 80), 2, 2));
            Assert.IsFalse(layout.IsCurrent);
        }
        finally { probe.Kept?.Dispose(); }
        return Task.CompletedTask;
    });

    [TestMethod]
    public Task DuplicateEditorRequestKeepsTheServedConnectionUntilFocusChanges() => OnUiThread(() =>
    {
        var activity = AndroidContext.CurrentActivity!;
        using var host = new AndroidRenderSurfaceHost(activity, enableDrawing: true);
        var input = host.GetFeature<IRenderSurfaceTextInputFeature>()!;
        var view = ((global::Android.Views.ViewGroup)host.PlatformView.View!).GetChildAt(0)!;
        int count = 0;
        using var binding = input.BindTextInput(_ => count++, _ => { });
        var caret = new Rect(2, 2, 1, 20);
        input.SetCaretBounds(caret);
        using var firstInfo = new global::Android.Views.InputMethods.EditorInfo();
        using var nextInfo = new global::Android.Views.InputMethods.EditorInfo();
        using var first = view.OnCreateInputConnection(firstInfo)!;
        using var next = view.OnCreateInputConnection(nextInfo)!;
        using var value = new Java.Lang.String("中");
        // Android may ask twice but keep serving the first connection.
        Assert.IsTrue(first.CommitText(value, 1));
        Assert.AreEqual(1, count);
        input.SetCaretBounds(null);
        input.SetCaretBounds(caret);
        Assert.IsFalse(first.CommitText(value, 1));
        Assert.IsFalse(next.CommitText(value, 1));
        Assert.AreEqual(1, count);
        return Task.CompletedTask;
    });

    [TestMethod]
    public Task TrimmedLineWidthIncludesEllipsisForLtrAndRtl() => OnUiThread(() =>
    {
        var backend = new AndroidDrawingSnapshotBackend();
        backend.Capture(new RenderSurfaceInfo(new Size(240, 80), 240, 80, 1, 1, 1), context =>
        {
            var textContext = (ITextLayoutContext)context;
            var font = new MicroSugar.Mxui.Typography.FontDescriptor(null, 16);
            using var ellipsis = textContext.CreateTextLayout(new TextLayoutRequest("…", font));
            var ellipsisWidth = ellipsis.Metrics.Lines.Single().Width;
            Assert.IsTrue(ellipsisWidth > 4, $"Expected positive ellipsis width; got {ellipsisWidth}.");

            foreach (var wrapping in new[] { TextLayoutWrapping.NoWrap, TextLayoutWrapping.Wrap })
            foreach (var (text, direction, width) in new[]
            {
                ("this-is-a-very-long-filename.pdf", TextLayoutDirection.LeftToRight, 110d),
                ("مرحبا بالعالم هذا نص طويل للاختبار", TextLayoutDirection.RightToLeft, 110d)
            })
            {
                using var trimmed = textContext.CreateTextLayout(new TextLayoutRequest(text, font,
                    new Size(width, 40), wrapping, TextLayoutAlignment.Start,
                    TextLayoutTrimming.CharacterEllipsis, direction, maxLines: 1));
                var line = trimmed.Metrics.Lines.Single();
                Assert.IsTrue(line.IsTrimmed, $"Expected trimmed line for {wrapping}/{direction}.");
                Assert.IsTrue(line.TextLength > 0 && line.TextLength < text.Length,
                    $"Expected partial visible prefix for {wrapping}/{direction}; len={line.TextLength}.");

                var visiblePrefix = text.Substring(line.TextStart, line.TextLength);
                using var visibleOnly = textContext.CreateTextLayout(new TextLayoutRequest(visiblePrefix, font, direction: direction));
                var visibleWidth = visibleOnly.Metrics.Lines.Single().Width;
                Assert.IsTrue(line.Width > visibleWidth + ellipsisWidth * 0.5,
                    $"{wrapping}/{direction} trimmed line width ({line.Width:F2}) must include ellipsis (~{ellipsisWidth:F2}) beyond visible text ({visibleWidth:F2}).");

                var decorations = TextDecorationGeometry.GetBoundsWithBaseline(textContext, trimmed, 0, text.Length);
                Assert.AreEqual(1, decorations.Count, $"{wrapping}/{direction} must produce one decoration box.");
                Assert.AreEqual(visibleWidth, decorations[0].Bounds.Width, 0.05,
                    $"{wrapping}/{direction} decoration width must match visible characters only, excluding ellipsis.");
                if (direction == TextLayoutDirection.RightToLeft)
                {
                    Assert.AreEqual(line.Left + line.Width, decorations[0].Bounds.Right, 0.05);
                    Assert.IsTrue(decorations[0].Bounds.Left > line.Left + ellipsisWidth * 0.5);
                }
                else
                {
                    Assert.AreEqual(line.Left, decorations[0].Bounds.Left, 0.05);
                    Assert.IsTrue(decorations[0].Bounds.Right < line.Left + line.Width - ellipsisWidth * 0.5);
                }
            }
        });
        return Task.CompletedTask;
    });

    private static Task OnUiThread(Func<Task> test)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var activity = AndroidContext.CurrentActivity ?? throw new InvalidOperationException("Missing MxuiActivity.");
        activity.RunOnUiThread(async () =>
        {
            try { await test(); completion.SetResult(); }
            catch (Exception error) { completion.SetException(error); }
        });
        return completion.Task;
    }

    private static async Task VerifyMounted(bool gles)
    {
        var activity = AndroidContext.CurrentActivity!;
        using IRenderSurfaceHost host = gles
            ? new AndroidOpenGlesRenderSurfaceHost(activity)
            : new AndroidRenderSurfaceHost(activity, enableDrawing: true);
        using var scene = new DrawingScene(null);
        var probe = new TextLayoutAccessContract.Probe();
        scene.Children.Add(probe);
        scene.SizeChanged += (_, _) => { probe.Measure(120, 40); probe.Arrange(new Rect(0, 0, 120, 40)); };
        using var controller = new RenderSurfaceController(host);
        var renderer = scene.CreateRenderer();
        controller.Renderer = gles ? renderer.UseGpu2DRender() : renderer;
        var view = (global::Android.Views.View)host.PlatformView.View!;
        using var container = new FrameLayout(activity);
        activity.AddContentView(container, new ViewGroup.LayoutParams(-1, -1));
        try
        {
            scene.OnLoaded();
            container.AddView(view);
            await AwaitDraw();
            probe.VerifyProvider(scene, "idle");
            using var idle = TextLayoutAccessContract.CreateLayout(scene);
            Assert.IsTrue(probe.Kept!.IsCurrent);
            probe.Checked.Clear();
            using var callback = scene.RequestAnimationFrame(_ =>
            {
                probe.VerifyProvider(scene, "animation frame");
                probe.Stage = "frame measure";
                probe.InvalidateMeasure();
            });
            probe.InvalidateVisual();
            await AwaitDraw();
            CollectionAssert.IsSubsetOf(new[] { "animation frame", "frame measure", "draw" }, probe.Checked);
            Assert.IsTrue(idle.IsCurrent);

            var generation = host.Surface.Info.Generation;
            container.RemoveView(view);
            probe.Checked.Clear();
            container.AddView(view);
            await AwaitDraw();
            Assert.AreNotEqual(generation, host.Surface.Info.Generation);
            Assert.IsFalse(idle.IsCurrent);
            Assert.ThrowsExactly<InvalidOperationException>(() => idle.TryGetGeometry(out _));
            Assert.IsTrue(probe.Kept!.IsCurrent);
        }
        finally
        {
            container.RemoveView(view);
            (container.Parent as ViewGroup)?.RemoveView(container);
            probe.Kept?.Dispose();
        }

        async Task AwaitDraw()
        {
            controller.InvalidateVisual();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (!probe.Checked.Contains("draw"))
            {
                Assert.IsNull(controller.LastError, controller.LastError?.ToString());
                await Task.Delay(16, deadline.Token);
            }
        }
    }
}
#endif
