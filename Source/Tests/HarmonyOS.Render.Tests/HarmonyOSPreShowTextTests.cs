using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass]
public sealed class HarmonyOSPreShowTextTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class Handlers : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }

    private sealed class Window : IDisposable { public void Dispose() { } }

    private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
        new TextLayoutMetrics(new Size(request.Text.Length * 8, 18), [new TextLineMetrics(0, request.Text.Length, 0, 0, request.Text.Length * 8, 18, 14, false)]))
    {
        internal bool Released { get; private set; }
        protected override void DisposeCore() => Released = true;
    }

    // The contracts of the first measure are internal to the rendering library.
    private static object? Feature(IRenderSurface surface, string name)
    {
        var contract = typeof(IRenderSurface).Assembly.GetType($"{typeof(IRenderSurface).Namespace}.{name}", throwOnError: true)!;
        return typeof(IRenderSurface).GetMethod(nameof(IRenderSurface.GetFeature))!.MakeGenericMethod(contract).Invoke(surface, null);
    }
    private static object? PreShow(IRenderSurface surface) => Feature(surface, "IRenderSurfacePreShowTextLayoutFeature");

    private readonly List<Layout> _shaped = [];

    private (OhosRenderSurfaceHost Native, IRenderSurfaceHost Host) Create(bool gles)
    {
        var native = new OhosRenderSurfaceHost(0, _ => new Window(), _ => { }, () => { })
        {
            PreShowText = new OhosPreShowText(request => { var layout = new Layout(request); _shaped.Add(layout); return layout; }),
        };
        return (native, gles ? new OhosOpenGlesRenderSurfaceHost(native, null) : native.EnableSoftware(new OhosWindowBuffer()));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void TextCanBeMeasuredBeforeTheSystemCreatesTheSurface(bool gles)
    {
        var (native, host) = Create(gles);
        var early = (IRenderSurfaceTextLayoutFeature)PreShow(host.Surface)!;
        Assert.AreSame(native.PreShowText, early);
        Assert.IsNotNull(early.GetType().GetInterface("IRenderSurfaceTransientPreShowTextLayoutFeature"), "The first frame has another font collection.");
        Assert.IsNull(Feature(host.Surface, "IRenderSurfacePreRealizeTextLayoutFeature"));
        Assert.IsNotNull(((ITextLayoutProvider)early).GetFontCoverage());
        using (var layout = early.CreateTextLayout(new TextLayoutRequest("Hi"))) Assert.AreEqual(18d, layout!.Metrics.Size.Height);

        native.OnSurfaceCreated(42, 800, 600, 2);
        Assert.AreSame(host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>(), PreShow(host.Surface),
            "With a surface, the layouts are those of the first frame.");

        native.OnSurfaceDestroyed();
        Assert.AreSame(early, PreShow(host.Surface));
        host.Dispose();
        Assert.IsNull(PreShow(host.Surface));
    }

    [TestMethod]
    public void ASurfaceWithoutDrawingHasNoTextToMeasure()
    {
        using var host = new OhosRenderSurfaceHost();
        Assert.IsNull(PreShow(host));
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DrawnTextWithoutASizeHasItsHeightInAScrollingPageBeforeTheFirstFrame(bool gles)
    {
        var (native, host) = Create(gles);
        var handlers = new Handlers();
        handlers.RegisterDrawingContentViews(() => host);
        _ = ApplicationBuilder.UseMxuiApp<App>().UseHarmonyOS().UseViewHandler(() => handlers).Build();
        using var label = new DrawingTextBlock { Text = "Measured inside a scrolling page" };
        using var scene = new DrawingScene { AnimationsEnabled = false, Content = label };
        using var view = new DrawingContentView(scene);
        Assert.IsNotNull(view.Handler);
        using var page = new StackPanel();
        page.Children.Add(view);

        page.Measure(400, double.PositiveInfinity);

        Assert.IsFalse(native.IsAvailable);
        Assert.AreEqual(18d, view.DesiredSize.Height, "The view would get no surface, and so no first frame.");
        Assert.AreNotEqual(0, _shaped.Count);
        Assert.IsTrue(_shaped.All(x => x.Released), "The first frame shapes its own text.");
        int count = _shaped.Count;
        page.Measure(400, double.PositiveInfinity);
        Assert.AreEqual(count, _shaped.Count);
    }
}
