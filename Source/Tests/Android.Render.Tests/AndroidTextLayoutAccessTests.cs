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
