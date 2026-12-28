using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Optional engine-free Viewport3D entry. A platform producer is injected, never selected by Core.</summary>
public sealed class GpuViewportSampleScenario : IRenderSampleScenario
{
    private readonly Func<IGpuSurfaceProducer>? _factory;
    private readonly Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? _decorate;
    private IGpuSurfaceProducer? _producer;
    private DrawingSurface? _viewport;
    private Window? _window;
    public GpuViewportSampleScenario(Func<IGpuSurfaceProducer>? factory = null,
        Func<IRenderSurfaceRenderer, IRenderSurfaceRenderer>? decorate = null)
    { _factory = factory; _decorate = decorate; }
    public IVirtualView CreateView()
    {
        if (_window is not null) throw new InvalidOperationException("Scenario already created.");
        var fallback = new DrawingRenderer((context, info, _) =>
        {
            context.FillRectangle(new Rect(info.LogicalSize), Color.FromRgb(24, 32, 48));
            if (context is ITextDrawingContext text) text.DrawText("GPU import unavailable: explicit 2D fallback, no 3D engine.", new Point(12, 16), Colors.White);
        });
        IRenderSurfaceRenderer renderer = _factory is null ? fallback : new GpuSurfaceRenderer(_producer = _factory(), fallback);
        var viewport = _viewport = new DrawingSurface { Height = 240,
            Renderer = _decorate is not null ? _decorate(renderer) : renderer };
        var redraw = new Button { Content = "重新生产并请求一帧 / Redraw", Height = 42 };
        redraw.Click += (_, _) => viewport.InvalidateVisual();
        var visibility = new Button { Content = "卸载 / 重挂表面", Height = 42 };
        var root = new StackPanel { Spacing = 12 };
        visibility.Click += (_, _) => { if (root.Children.Contains(viewport)) root.Children.Remove(viewport); else root.Children.Add(viewport); };
        root.Children.Add(redraw); root.Children.Add(visibility); root.Children.Add(viewport);
        return _window = new Window { Title = "Mxui GPU surface / Viewport3D interop (engine-free)", Width = 640, Height = 480, Content = root };
    }
    public void Dispose()
    {
{ { _producer?.Dispose(); _producer = null; _viewport = null; _window = null; } }
    }
}
