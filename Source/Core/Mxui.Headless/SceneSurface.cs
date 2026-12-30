using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Headless;

// Layout-only frames need no rasterizer. Explicit capture uses the caller's real backend.
internal sealed class SceneSurface(RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature, IRenderSurfaceDamageFeature
{
    public bool IsAvailable => true;
    public RenderSurfaceInfo Info { get; set; } = info;
    private readonly LayoutContext _context =
        MxuiApplication.SharedApplication?.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>() is ITextLayoutProvider text
            ? new TextContext(text) : new LayoutContext();
    public Rect? Damage { get; set; }
    public void SetDamage(Rect? logicalBounds) => Damage = logicalBounds;
    public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
    public IDrawingSession BeginDraw() => _context;

    private sealed class TextContext(ITextLayoutProvider provider) : LayoutContext, IMultilineTextGeometryContext
    {
        private static ITextGeometry Geometry(TextLayout layout) =>
            layout.TryGetGeometry(out var geometry) && geometry != null ? geometry :
                throw new NotSupportedException("The configured provider did not supply text geometry.");
        public override TextLayout CreateTextLayout(TextLayoutRequest request) => provider.CreateTextLayout(request);
        public Rect GetCaretBounds(TextLayout layout, int index) => GetCaretBounds(layout, new TextCaretPosition(index));
        public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) => Geometry(layout).HitTestTextPosition(position);
        public TextHitTestResult HitTestText(TextLayout layout, Point point) => Geometry(layout).HitTestPoint(point);
        public int HitTestTextPosition(TextLayout layout, Point point) => HitTestText(layout, point).Position.TextPosition;
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) =>
            Geometry(layout).HitTestTextRange(start, length);
    }

    private class LayoutContext : IDrawingSession, IDrawingContext, IDrawingState, ITextLayoutContext, IImageSamplingDrawingContext,
        IRasterEffectLayerDrawingContext, IColorFilterLayerDrawingContext, IBlendLayerDrawingContext, IPixelEffectLayerDrawingContext,
        IBrushDrawingContext, IStyledStrokeDrawingContext, ITextStrokeDrawingContext,
        IPathClipDrawingContext, IRoundedRectangleClipDrawingContext, IOpacityLayerDrawingContext
    {
        public IDrawingContext Context => this;
        public IDrawingState Save() => this;
        public void Dispose() { }
        public IDrawingState PushOpacity(double opacity) => this;
        public void ConcatTransform(DrawingTransform transform) { }
        public void ClipRectangle(Rect bounds) { }
        public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public bool TryClipRoundedRectangle(Rect bounds, CornerRadius corners) => true;
        public void FillRectangle(Rect bounds, Color color) { }
        // Layout frames issue no paint commands. CaptureFrame uses the actual backend for all layers.
        // Controls throw when a backend lacks a capability that they need, so this context has every one of them.
        public bool SupportsBlendMode(DrawingBlendMode mode) => true;
        public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes) => this;
        public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes) => this;
        public void FillRectangle(Rect bounds, Brush brush) { }
        public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style) { }
        public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style) { }
        public IDrawingState PushBlur(double sigma, long budgetBytes) => this;
        public IDrawingState PushDropShadow(double sigma, double x, double y, Color color, long budgetBytes) => this;
        public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
            Rect? sourceBounds, long budgetBytes) => this;
        public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
            Rect? sourceBounds, long budgetBytes) => this;
        public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling) { }
        public void DrawImage(DrawingImage image, Rect source, Rect destination) { }
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        public virtual TextLayout CreateTextLayout(TextLayoutRequest request) => new Layout(request);
        public void DrawTextLayout(TextLayout layout, Point origin, Color color) { }
        // Only approximate advances are available without fonts. Do not reuse
        // these measurements as a shaping or pixel oracle in snapshot tests.
        private sealed class Layout(TextLayoutRequest request) : TextLayout(request,
            new(new(Math.Min(request.Constraint.Width, request.Text.Length * request.Style.FontSize * .6),
                Math.Min(request.Constraint.Height, request.Style.FontSize * 1.2)), Array.Empty<TextLineMetrics>()))
        { protected override void DisposeCore() { } }
    }
}
