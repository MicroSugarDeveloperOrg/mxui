using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Real GDI+/Skia offscreen frame timings, not visible-window or device latency.</summary>

public partial class DrawingGalleryPerformanceTests
{
    public TestContext TestContext { get; set; } = null!;

    private sealed class Surface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _owner = new();
        public int Sessions;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw()
        {
            Sessions++;
            return new WinFormsDrawingSession(graphics, info, _owner, () => { });
        }
    }
}
