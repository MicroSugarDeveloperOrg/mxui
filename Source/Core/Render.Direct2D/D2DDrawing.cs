using System.Numerics;
using MicroSugar.Mxui.Media;
using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
using DrawingColor = MicroSugar.Mxui.Media.Color;
using DrawingBrush = MicroSugar.Mxui.Media.Brush;

namespace MicroSugar.Mxui.Rendering.Direct2D;

internal sealed unsafe class D2DDrawing : IDisposable
{
    internal ID2D1DeviceContext* Native;
    internal readonly D2DDevice Device;
    private readonly D2DImage _target;
    private ID2D1SolidColorBrush* _solid;
    internal D2DDrawing(D2DDevice device, D2DImage target)
    {
        Device = device; _target = target; Native = device.CreateContext();
        Native->SetTarget(target.Native); Native->BeginDraw();
    }
    internal Matrix3x2 Transform
    {
        get { D2D_MATRIX_3X2_F m; Native->GetTransform(&m); return *(Matrix3x2*)&m; }
        set { Native->SetTransform((D2D_MATRIX_3X2_F*)&value); }
    }
    internal D2D1_TEXT_ANTIALIAS_MODE TextAntialias { get => Native->GetTextAntialiasMode(); set => Native->SetTextAntialiasMode(value); }
    internal bool Aliased
    {
        get => Native->GetAntialiasMode() == D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED;
        set => Native->SetAntialiasMode(value ? D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED : D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
    }
    internal void Clear(DrawingColor color) { var c = Device.RenderColor(color); Native->Clear(&c); }
    internal bool CopyBlend { set => Native->SetPrimitiveBlend(value ? D2D1_PRIMITIVE_BLEND.D2D1_PRIMITIVE_BLEND_COPY : D2D1_PRIMITIVE_BLEND.D2D1_PRIMITIVE_BLEND_SOURCE_OVER); }
    internal IDisposable CreateLayer(float opacity, Rect? bounds = null, D2DGeometry? geometry = null)
    {
        // Rectangular clipping must not introduce a transparent intermediate:
        // COPY damage clearing has to erase the retained target itself.
        if(opacity == 1 && bounds is { } rectangle && geometry is null)
        {
            var clip=Bounds(rectangle);Native->PushAxisAlignedClip(&clip,D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
            return new Layer(this,true);
        }
        var p = new D2D1_LAYER_PARAMETERS1
        {
            contentBounds = bounds is { } b ? Bounds(b) : new() { left = float.NegativeInfinity, top = float.NegativeInfinity, right = float.PositiveInfinity, bottom = float.PositiveInfinity },
            geometricMask = geometry is null ? null : geometry.Native,
            maskAntialiasMode = D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE,
            maskTransform = new() { m11 = 1, m22 = 1 }, opacity = opacity
        };
        Native->PushLayer(&p, null); return new Layer(this,false);
    }
    private sealed class Layer(D2DDrawing drawing,bool axis) : IDisposable
    {
        private D2DDrawing? _drawing = drawing;
        public void Dispose() { if (_drawing is { } d) { _drawing = null; if(axis)d.Native->PopAxisAlignedClip();else d.Native->PopLayer(); } }
    }
    internal ID2D1Brush* Solid(DrawingColor color)
    {
        var c = Device.RenderColor(color);
        if (_solid == null) { ID2D1SolidColorBrush* brush = null; HR(Native->CreateSolidColorBrush(&c, null, &brush)); _solid = brush; }
        else _solid->SetColor(&c);
        return (ID2D1Brush*)_solid;
    }
    internal void FillRectangle(Rect bounds, DrawingColor color) { var b = Bounds(bounds); Native->FillRectangle(&b, Solid(color)); }
    internal void FillRectangle(Rect bounds, D2DBrush brush) { var b = Bounds(bounds); Native->FillRectangle(&b, brush.Native); }
    internal void FillGeometry(D2DGeometry geometry, DrawingColor color) => Native->FillGeometry(geometry.Native, Solid(color), null);
    internal void FillGeometry(D2DGeometry geometry, D2DBrush brush) => Native->FillGeometry(geometry.Native, brush.Native, null);
    internal void DrawGeometry(D2DGeometry geometry, DrawingColor color, float width, DrawingStrokeStyle style)
    { var native = Stroke(style); try { Native->DrawGeometry(geometry.Native, Solid(color), width, native); } finally { native->Release(); } }
    internal void FillEllipse(float x, float y, float rx, float ry, DrawingColor color)
    { var e = new D2D1_ELLIPSE { point = new() { x = x, y = y }, radiusX = rx, radiusY = ry }; Native->FillEllipse(&e, Solid(color)); }
    internal void DrawLine(float x1, float y1, float x2, float y2, DrawingColor color, float width)
        => Native->DrawLine(new() { x = x1, y = y1 }, new() { x = x2, y = y2 }, Solid(color), width, null);
    internal void FillRoundedRectangle(Rect bounds, float rx, float ry, D2DBrush brush)
    { var b = new D2D1_ROUNDED_RECT { rect = Bounds(bounds), radiusX = rx, radiusY = ry }; Native->FillRoundedRectangle(&b, brush.Native); }
    internal void DrawRoundedRectangle(Rect bounds, float rx, float ry, DrawingColor color, float width)
    {
        var b = new D2D1_ROUNDED_RECT { rect = Bounds(bounds), radiusX = rx, radiusY = ry };
        var style = Stroke(new DrawingStrokeStyle(width));
        try { Native->DrawRoundedRectangle(&b, Solid(color), width, style); } finally { style->Release(); }
    }
    /// <summary>Executes pending commands so the target bitmap can be read (blend-layer backdrops).</summary>
    internal void Flush() => HR(Native->Flush(null, null));
    internal void DrawImage(D2DImage image, float x, float y)
    { var p = new D2D_POINT_2F { x = x, y = y }; Native->DrawImage(image.Native, &p, null, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER); }
    internal void DrawImage(D2DImage image, float x, float y, D2D1_COMPOSITE_MODE composite)
    { var p = new D2D_POINT_2F { x = x, y = y }; Native->DrawImage(image.Native, &p, null, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, composite); }
    internal void DrawImage(D2DBitmap image, Rect destination, Rect source, float opacity = 1, ImageSampling sampling = ImageSampling.Linear)
    {
        image = image.WorkingImage;
        var d = Bounds(destination); var s = Bounds(source);
        Native->DrawBitmap((ID2D1Bitmap*)image.Bitmap, &d, opacity, sampling == ImageSampling.Nearest ? D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_NEAREST_NEIGHBOR : sampling == ImageSampling.HighQuality ? D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_HIGH_QUALITY_CUBIC : D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, &s, null);
    }
    internal D2DBrush Brush(DrawingBrush brush, Rect bounds)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid)
        {
            ID2D1SolidColorBrush* native = null; var c = Device.RenderColor(solid.Color);
            HR(Native->CreateSolidColorBrush(&c, null, &native)); return new(Device, (ID2D1Brush*)native);
        }
        var stops = brush switch
        {
            MicroSugar.Mxui.Media.LinearGradientBrush b => b.GradientStops,
            MicroSugar.Mxui.Media.RadialGradientBrush b => b.GradientStops,
            _ => throw new NotSupportedException($"Direct2D does not support {brush.GetType().Name} as a native gradient.")
        };
        var values = stops.Select(s => new D2D1_GRADIENT_STOP { position = (float)s.Offset, color = Color(s.Color) }).ToArray();
        ID2D1GradientStopCollection* collection = null;
        fixed(D2D1_GRADIENT_STOP* data = values)
        {
            if (Device.ExtendedColor)
            {
                // Preserve the theme's sRGB interpolation; convert the interpolated result
                // to linear scRGB instead of changing the gradient by linearizing its stops.
                ID2D1GradientStopCollection1* extended = null;
                HR(Native->CreateGradientStopCollection(data, (uint)values.Length, D2D1_COLOR_SPACE.D2D1_COLOR_SPACE_SRGB,
                    D2D1_COLOR_SPACE.D2D1_COLOR_SPACE_SCRGB, D2D1_BUFFER_PRECISION.D2D1_BUFFER_PRECISION_16BPC_FLOAT,
                    D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, D2D1_COLOR_INTERPOLATION_MODE.D2D1_COLOR_INTERPOLATION_MODE_PREMULTIPLIED, &extended));
                collection = (ID2D1GradientStopCollection*)extended;
            }
            else HR(Native->CreateGradientStopCollection(data, (uint)values.Length, D2D1_GAMMA.D2D1_GAMMA_2_2, D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, &collection));
        }
        try
        {
            if (brush is MicroSugar.Mxui.Media.LinearGradientBrush linear)
            {
                var axis = LinearGradientAxis.Resolve(bounds, linear);
                var p = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES { startPoint = Point(axis.Start), endPoint = Point(axis.End) };
                ID2D1LinearGradientBrush* native = null; HR(Native->CreateLinearGradientBrush(&p, null, collection, &native));
                return new(Device, (ID2D1Brush*)native);
            }
            var radial = (MicroSugar.Mxui.Media.RadialGradientBrush)brush;
            var ox=(radial.Origin.X-radial.Center.X)/radial.RadiusX;
            var oy=(radial.Origin.Y-radial.Center.Y)/radial.RadiusY;
            if(ox*ox+oy*oy>=1)throw new NotSupportedException("Native radial gradients require their origin inside the ellipse.");
            var r = new D2D1_RADIAL_GRADIENT_BRUSH_PROPERTIES
            {
                center = new() { x = (float)(bounds.X + bounds.Width * radial.Center.X), y = (float)(bounds.Y + bounds.Height * radial.Center.Y) },
                gradientOriginOffset = new() { x = (float)(bounds.Width * (radial.Origin.X - radial.Center.X)), y = (float)(bounds.Height * (radial.Origin.Y - radial.Center.Y)) },
                radiusX = (float)(bounds.Width * radial.RadiusX), radiusY = (float)(bounds.Height * radial.RadiusY)
            };
            ID2D1RadialGradientBrush* result = null; HR(Native->CreateRadialGradientBrush(&r, null, collection, &result));
            return new(Device, (ID2D1Brush*)result);
        }
        finally { collection->Release(); }
    }
    internal ID2D1StrokeStyle* Stroke(DrawingStrokeStyle style)
    {
        var p = new D2D1_STROKE_STYLE_PROPERTIES
        {
            startCap = Cap(style.Cap), endCap = Cap(style.Cap), dashCap = D2D1_CAP_STYLE.D2D1_CAP_STYLE_FLAT,
            lineJoin = style.Join switch { DrawingLineJoin.Round => D2D1_LINE_JOIN.D2D1_LINE_JOIN_ROUND, DrawingLineJoin.Bevel => D2D1_LINE_JOIN.D2D1_LINE_JOIN_BEVEL, _ => D2D1_LINE_JOIN.D2D1_LINE_JOIN_MITER },
            miterLimit = (float)style.MiterLimit, dashOffset = (float)(style.DashOffset / style.Width),
            dashStyle = style.DashPattern.Count > 0 ? D2D1_DASH_STYLE.D2D1_DASH_STYLE_CUSTOM : D2D1_DASH_STYLE.D2D1_DASH_STYLE_SOLID
        };
        var dashes = style.DashPattern.Select(x => (float)(x / style.Width)).ToArray();
        ID2D1StrokeStyle* native = null;
        fixed(float* data = dashes) HR(Device.Factory->CreateStrokeStyle(&p, data, (uint)dashes.Length, &native));
        return native;
    }
    private static D2D1_CAP_STYLE Cap(DrawingLineCap cap) => cap switch { DrawingLineCap.Round => D2D1_CAP_STYLE.D2D1_CAP_STYLE_ROUND, DrawingLineCap.Square => D2D1_CAP_STYLE.D2D1_CAP_STYLE_SQUARE, _ => D2D1_CAP_STYLE.D2D1_CAP_STYLE_FLAT };
    internal static DXGI_RGBA Color(DrawingColor c) => new() { r = c.R / 255f, g = c.G / 255f, b = c.B / 255f, a = c.A / 255f };
    internal static D2D_RECT_F Bounds(Rect r) => new() { left = (float)r.Left, top = (float)r.Top, right = (float)r.Right, bottom = (float)r.Bottom };
    internal static D2D_POINT_2F Point(Point p) => new() { x = (float)p.X, y = (float)p.Y };
    public void Dispose()
    {
        if (Native == null) return;
        try
        {
            using var timing=RenderPerformanceDiagnostics.Begin("D2D.Draw.End",nameof(D2DDrawing));
            HR(Native->EndDraw(null, null));
            if (_target is D2DCommandList) HR(((ID2D1CommandList*)_target.Native)->Close());
        }
        finally { Native->SetTarget(null); if (_solid != null) { _solid->Release(); _solid = null; } Native->Release(); Native = null; }
    }
}
