extern alias GalleryFeature;

using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using GalleryFeature::MicroSugar.Mxui.GallerySample;
using GalleryFeature::MicroSugar.Mxui.GallerySample.ViewModels;

namespace MicroSugar.Mxui.ContractTests;


public sealed partial class DrawingGalleryDamageContractTests
{
    private class DamageSurfaceHost : IRenderSurfaceHost, IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceDamageHost,
        ITextLayoutContext, IPathClipDrawingContext, IRoundedRectangleDrawingContext, IRoundedRectangleClipDrawingContext, IOpacityLayerDrawingContext
    {
        public readonly SurfaceContext Surface = new();
        private bool _requested;
        private sealed class RetainedTarget : IRenderSurfaceContinuationFeature { }
        private static readonly RetainedTarget Retained = new();
        public bool CanSkipPaint { get; set; }
        public int DrawingSessions { get; private set; }
        public bool HasPendingFrame => _requested;
        public Rect? LastDamage { get; private set; }
        public Rect? RenderedDamage { get; private set; }
        public IRenderSurface RenderSurface => this;
        public IRenderSurface HostSurface => this;
        IRenderSurface IRenderSurfaceHost.Surface => this;
        public IPlatformView PlatformView { get; } = new DummyPlatformView();
        public bool IsAvailable => true;
        public bool IsVisible => true;
        public RenderSurfaceInfo Info { get; set; } = new(new(1280, 800), 1280, 800, 1, 1);
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame;
        public void SetFrame(Rect rect) { }
        public void Dispose() { }
        public void RequestFrame() => _requested = true;
        public void CancelFrame() => _requested = false;
        public void SetDamage(Rect? logicalBounds) => LastDamage = logicalBounds;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
            => typeof(T) == typeof(IRenderSurfaceContinuationFeature) ? (CanSkipPaint ? Retained as T : null) : this as T;
        public IDrawingSession BeginDraw() { DrawingSessions++; RenderedDamage = LastDamage; Surface.DrawCount = 0; return new Session(Surface); }
        public void RenderPending(RenderSurfaceController controller)
        {
            if (_requested)
            {
                _requested = false;
                Frame?.Invoke(this, new RenderSurfaceFrameEventArgs(TimeSpan.FromMilliseconds(16), "test"));
            }
        }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => Surface.DrawCount++;
        public IDrawingState Save() => Surface;
        public IDrawingState PushOpacity(double opacity) => Surface;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners) => true;
        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush) { Surface.DrawCount++; return true; }
        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width) { Surface.DrawCount++; return true; }
        public void FillRectangle(Rect bounds, Color color) => Surface.DrawCount++;
        public void FillEllipse(Rect bounds, Color color) => Surface.DrawCount++;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => Surface.DrawCount++;
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => Surface.DrawCount++;
        public void DrawLine(Point start, Point end, Color color, double width = 1) => Surface.DrawCount++;

        private sealed class Session(SurfaceContext ctx) : IDrawingSession { public IDrawingContext Context => ctx; public void Dispose() { } }
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new(new(Math.Min(request.Constraint.Width, request.Text.Length * 8), Math.Min(request.Constraint.Height, 18)), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
        private sealed class DummyPlatformView : IPlatformView
        {
            public bool IsDisposed => false;
            public nint Handle => 0;
            public object? View => null;
            public void Dispose() { }
        }
    }

    private sealed class SurfaceContext : IDrawingContext, IDrawingState,
        ITextLayoutContext, IPathClipDrawingContext, IRoundedRectangleDrawingContext, IRoundedRectangleClipDrawingContext, IOpacityLayerDrawingContext
    {
        public int DrawCount;
        public IDrawingState Save() => this;
        public void Dispose() { }
        public TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) => DrawCount++;
        public IDrawingState PushOpacity(double opacity) => this;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners) => true;
        public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush) { DrawCount++; return true; }
        public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width) { DrawCount++; return true; }
        public void FillRectangle(Rect bounds, Color color) => DrawCount++;
        public void FillEllipse(Rect bounds, Color color) => DrawCount++;
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) => DrawCount++;
        public void StrokePath(IDrawingPath path, Color color, double width = 1) => DrawCount++;
        public void DrawLine(Point start, Point end, Color color, double width = 1) => DrawCount++;
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new(new(Math.Min(request.Constraint.Width, request.Text.Length * 8), Math.Min(request.Constraint.Height, 18)), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }
}
