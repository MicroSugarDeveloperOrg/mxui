using MatrixTransform = Microsoft.UI.Xaml.Media.MatrixTransform;
using ImageSampling = MicroSugar.Mxui.Media.ImageSampling;
using MicroSugar.Mxui.Typography;
using Microsoft.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Win2D;
using System.Runtime.InteropServices.WindowsRuntime;
using DrawingBrush = MicroSugar.Mxui.Media.Brush;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>Records one frame as native XAML shapes. Coordinates remain in logical units.</summary>
internal sealed partial class WinUIDrawingSession : IDrawingSession, IDrawingContext, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, IMultilineTextGeometryContext, IBrushDrawingContext, IOpacityLayerDrawingContext, ITextMaskDrawingContext
{
    private readonly Canvas _canvas;
    private Canvas _current;
    private readonly Action<Canvas> _publish;
    private readonly Action _onDisposed;
    private readonly CanvasDevice _device;
    private readonly TextLayoutScope _textScope;
    private readonly bool _ownsTextScope;
    private readonly object _layoutOwner;
    private readonly WinUITextLayout.FormatPool _textFormats = new();
    private readonly long _generation;
    private readonly float _dpi;
    private bool _disposed;
    private readonly DrawingStateStack _states;
    private readonly Dictionary<DrawingImage, WriteableBitmap> _images = new();
    public IDrawingContext Context { get { CheckAccess(); return this; } }

    public WinUIDrawingSession(RenderSurfaceInfo info, CanvasDevice device, object layoutOwner,
        Action<Canvas> publish, Action onDisposed, TextLayoutScope? textScope = null)
    {
        _ownsTextScope = textScope is null;
        _textScope = textScope ?? new TextLayoutScope(info);
        _device = device;
        _layoutOwner = layoutOwner;
        _generation = info.Generation;
        _dpi = checked((float)(96d * Math.Max(info.ScaleX, info.ScaleY)));
        _publish = publish;
        _onDisposed = onDisposed;
        _states = new DrawingStateStack(CheckAccess);
        _canvas = new Canvas
        {
            Width = info.LogicalSize.Width, Height = info.LogicalSize.Height,
            IsHitTestVisible = false,
            Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height) }
        };
        _current = _canvas;
    }

    public IDrawingState Save() => _states.Save(this,
        static session => session._current, static (session, parent) => session._current = parent);
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return _states.Save(() =>
        {
            var parent = _current;
            AddScope(new Canvas { Opacity = opacity });
            return () => _current = parent;
        });
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, t) =>
    {
        session.AddScope(new Canvas
        {
            RenderTransform = new MatrixTransform
            {
                Matrix = new Matrix(t.M11, t.M12, t.M21, t.M22, t.OffsetX, t.OffsetY)
            }
        });
    });
    public void ClipRectangle(Rect bounds)
    {
        CheckAccess(); Validate(bounds);
        AddScope(new Canvas
        {
            Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height) }
        });
    }
    private void AddScope(Canvas child)
    {
        child.Width = _canvas.Width;
        child.Height = _canvas.Height;
        child.IsHitTestVisible = false;
        _current.Children.Add(child);
        _current = child;
    }

    void IDrawingContext.FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule)
    {
        CheckAccess();
        FillPath(DrawingPath.FromPath(path), color, fillRule);
    }
    void IDrawingContext.StrokePath(IDrawingPath path, DrawingColor color, double width)
    {
        CheckAccess();
        StrokePath(DrawingPath.FromPath(path), color, width);
    }

    public void FillPath(DrawingPath path, DrawingColor color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        AddPath(path, color, fillRule, 0);
    }
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        DrawingPathValidation.Fill(path, fillRule);
        Validate(brushBounds, nameof(brushBounds));
        if (brushBounds.IsEmpty || path.Commands.Count == 0) return;

        var x = brushBounds.X;
        var y = brushBounds.Y;
        var geometry = CreatePathGeometry(path, fillRule, x, y);
        AddShape(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = geometry,
            Stretch = Stretch.None,
            Fill = Brush(brush, brushBounds, x, y)
        }, x, y);
    }
    public void StrokePath(DrawingPath path, DrawingColor color, double width = 1)
    {
        CheckAccess();
        StrokePath(path, color, new DrawingStrokeStyle(width));
    }
    public void StrokePath(DrawingPath path, DrawingColor color, DrawingStrokeStyle style)
    {
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            FillPath(path.StrokeToFillPath(style), color);
            return;
        }
        AddPath(path, color, DrawingFillRule.NonZero, style.Width, style);
    }
    private void AddPath(DrawingPath path, DrawingColor color, DrawingFillRule rule, double width, DrawingStrokeStyle? style = null)
    {
        if (path.Commands.Count == 0) return;
        var minX = double.PositiveInfinity; var minY = double.PositiveInfinity;
        foreach (var c in path.Commands)
        {
            if (c.Kind == DrawingPathCommandKind.Close) continue;
            minX = Math.Min(minX, c.P1.X); minY = Math.Min(minY, c.P1.Y);
            if (c.Kind == DrawingPathCommandKind.CubicTo)
            {
                minX = Math.Min(minX, Math.Min(c.P2.X, c.P3.X));
                minY = Math.Min(minY, Math.Min(c.P2.Y, c.P3.Y));
            }
        }
        var x = minX - width / 2; var y = minY - width / 2;
        Finite(x); Finite(y);
        Windows.Foundation.Point Local(Point p)
        {
            var px = p.X - x; var py = p.Y - y;
            Finite(px); Finite(py);
            return new Windows.Foundation.Point(px, py);
        }
        var geometry = new PathGeometry { FillRule = rule == DrawingFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.Nonzero };
        PathFigure? figure = null;
        foreach (var c in path.Commands)
        {
            switch (c.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    figure = new PathFigure { StartPoint = Local(c.P1), IsFilled = true };
                    geometry.Figures.Add(figure); break;
                case DrawingPathCommandKind.LineTo: figure!.Segments.Add(new LineSegment { Point = Local(c.P1) }); break;
                case DrawingPathCommandKind.CubicTo:
                    figure!.Segments.Add(new BezierSegment { Point1 = Local(c.P1), Point2 = Local(c.P2), Point3 = Local(c.P3) }); break;
                case DrawingPathCommandKind.Close: figure!.IsClosed = true; break;
            }
        }
        var shape = new Microsoft.UI.Xaml.Shapes.Path { Data = geometry, Stretch = Stretch.None };
        if (width == 0) shape.Fill = Brush(color);
        else
        {
            shape.Stroke = Brush(color); shape.StrokeThickness = width;
            var cap = style!.Cap == DrawingLineCap.Round ? PenLineCap.Round : style.Cap == DrawingLineCap.Square ? PenLineCap.Square : PenLineCap.Flat;
            shape.StrokeStartLineCap = cap; shape.StrokeEndLineCap = cap;
            shape.StrokeLineJoin = style.Join == DrawingLineJoin.Bevel ? PenLineJoin.Bevel : PenLineJoin.Round;
            if (style.DashPattern.Count > 0)
            {
                var dashes = new Microsoft.UI.Xaml.Media.DoubleCollection();
                foreach (var value in style.DashPattern)
                {
                    var scaled = value / width;
                    Finite(scaled);
                    if (scaled <= 0) throw new ArgumentOutOfRangeException(nameof(style));
                    dashes.Add(scaled);
                }
                var offset = style.DashOffset / width;
                Finite(offset);
                shape.StrokeDashArray = dashes;
                shape.StrokeDashOffset = offset;
                shape.StrokeDashCap = PenLineCap.Flat;
            }
        }
        AddShape(shape, x, y);
    }
    private static PathGeometry CreatePathGeometry(DrawingPath path, DrawingFillRule rule, double originX, double originY)
    {
        var geometry = new PathGeometry { FillRule = rule == DrawingFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.Nonzero };
        Windows.Foundation.Point Local(Point point)
        {
            var x = point.X - originX;
            var y = point.Y - originY;
            Finite(x);
            Finite(y);
            return new Windows.Foundation.Point(x, y);
        }

        PathFigure? figure = null;
        foreach (var command in path.Commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    figure = new PathFigure { StartPoint = Local(command.P1), IsFilled = true };
                    geometry.Figures.Add(figure);
                    break;
                case DrawingPathCommandKind.LineTo:
                    figure!.Segments.Add(new LineSegment { Point = Local(command.P1) });
                    break;
                case DrawingPathCommandKind.CubicTo:
                    figure!.Segments.Add(new BezierSegment
                    {
                        Point1 = Local(command.P1), Point2 = Local(command.P2), Point3 = Local(command.P3)
                    });
                    break;
                case DrawingPathCommandKind.Close:
                    figure!.IsClosed = true;
                    break;
            }
        }
        return geometry;
    }

    public void FillRectangle(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        AddShape(new Rectangle { Width = bounds.Width, Height = bounds.Height, Fill = Brush(color) }, bounds.X, bounds.Y);
    }
    public void FillRectangle(Rect bounds, DrawingBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        AddShape(new Rectangle { Width = bounds.Width, Height = bounds.Height, Fill = Brush(brush, bounds, bounds.X, bounds.Y) }, bounds.X, bounds.Y);
    }
    public void FillEllipse(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        AddShape(new Ellipse { Width = bounds.Width, Height = bounds.Height, Fill = Brush(color) }, bounds.X, bounds.Y);
    }
    public void DrawLine(Point start, Point end, DrawingColor color, double width = 1)
    {
        CheckAccess();
        Finite(start.X); Finite(start.Y); Finite(end.X); Finite(end.Y); Finite(width);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        // Normalize into positive local coordinates so XAML shape measure handles negative
        // endpoint coordinates without shifting or clipping the stroke's own layout box.
        var x = Math.Min(start.X, end.X) - width / 2;
        var y = Math.Min(start.Y, end.Y) - width / 2;
        Finite(x); Finite(y);
        var x1 = start.X - x; var y1 = start.Y - y;
        var x2 = end.X - x; var y2 = end.Y - y;
        Finite(x1); Finite(y1); Finite(x2); Finite(y2);
        AddShape(new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = Brush(color), StrokeThickness = width,
            StrokeStartLineCap = PenLineCap.Flat, StrokeEndLineCap = PenLineCap.Flat
        }, x, y);
    }
    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        RequireImageSampling(sampling);
        image.ValidateSourceRectangle(source);
        Validate(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;

        AddImage(GetImage(image), source, destination);
    }

    internal static unsafe WriteableBitmap CopyBorrowedRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        var bitmap = new WriteableBitmap(info.PixelWidth, info.PixelHeight);
        using var stream = bitmap.PixelBuffer.AsStream();
        var visibleRowBytes = checked(info.PixelWidth * 4);
        // The published XAML Image owns this bitmap. Release Skia's buffer as soon as the copy returns.
        if (rowBytes == visibleRowBytes)
            stream.Write(new ReadOnlySpan<byte>((void*)pixels, checked(rowBytes * info.PixelHeight)));
        else
        {
            for (var row = 0; row < info.PixelHeight; row++)
                stream.Write(new ReadOnlySpan<byte>((void*)(pixels + (nint)row * rowBytes), visibleRowBytes));
        }
        return bitmap;
    }

    internal void DrawRasterFrame(WriteableBitmap bitmap, RenderSurfaceInfo info)
    {
        CheckAccess();
        AddImage(bitmap, new Rect(0, 0, info.PixelWidth, info.PixelHeight),
            new Rect(0, 0, info.PixelWidth / info.ScaleX, info.PixelHeight / info.ScaleY));
    }

    private void AddImage(WriteableBitmap bitmap, Rect source, Rect destination)
    {
        var scaleX = ImageTransformValue(destination.Width / source.Width);
        var scaleY = ImageTransformValue(destination.Height / source.Height);
        var offsetX = ImageTransformValue(destination.X - source.X * scaleX);
        var offsetY = ImageTransformValue(destination.Y - source.Y * scaleY);
        var container = new Canvas
        {
            Width = _canvas.Width,
            Height = _canvas.Height,
            IsHitTestVisible = false,
            Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(destination.X, destination.Y, destination.Width, destination.Height) }
        };
        var native = new Microsoft.UI.Xaml.Controls.Image
        {
            Source = bitmap,
            Width = bitmap.PixelWidth,
            Height = bitmap.PixelHeight,
            Stretch = Stretch.None,
            IsHitTestVisible = false,
            RenderTransform = new MatrixTransform { Matrix = new Matrix(scaleX, 0, 0, scaleY, offsetX, offsetY) }
        };
        container.Children.Add(native);
        _current.Children.Add(container);
    }
    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        RequireImageSampling(brush.Sampling);
        if (bounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds));

        foreach (var tile in tiles)
        {
            var clip = TileClip(tile.Destination, bounds);
            if (clip.Width <= 0 || clip.Height <= 0) continue;
            var shape = new Rectangle
            {
                Width = tile.Destination.Width,
                Height = tile.Destination.Height,
                Fill = ImageTileBrush(brush, tile),
                Clip = new RectangleGeometry { Rect = clip }
            };
            AddShape(shape, tile.Destination.X, tile.Destination.Y);
        }
    }
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(brushBounds, nameof(brushBounds));
        RequireImageSampling(brush.Sampling);
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, brushBounds, nameof(brushBounds));

        foreach (var tile in tiles)
        {
            var clip = TileClip(tile.Destination, brushBounds);
            if (clip.Width <= 0 || clip.Height <= 0) continue;
            var shape = new Microsoft.UI.Xaml.Shapes.Path
            {
                Width = tile.Destination.Width,
                Height = tile.Destination.Height,
                Data = CreatePathGeometry(path, fillRule, tile.Destination.X, tile.Destination.Y),
                Stretch = Stretch.None,
                Fill = ImageTileBrush(brush, tile),
                Clip = new RectangleGeometry { Rect = clip }
            };
            AddShape(shape, tile.Destination.X, tile.Destination.Y);
        }
    }
    private static IEnumerable<DrawingImageBrushTile> ValidateImageBrushTiles(
        DrawingImageBrush brush, Rect bounds, string boundsParameterName)
    {
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
        foreach (var tile in tiles)
        {
            Validate(tile.Destination, boundsParameterName);
            _ = ImageTileTransform(brush, tile);
        }
        return tiles;
    }
    private Microsoft.UI.Xaml.Media.ImageBrush ImageTileBrush(DrawingImageBrush brush, DrawingImageBrushTile tile)
    {
        var transform = ImageTileTransform(brush, tile);
        return new Microsoft.UI.Xaml.Media.ImageBrush
        {
            ImageSource = GetImage(brush.Image),
            Stretch = Stretch.Fill,
            RelativeTransform = new MatrixTransform
            {
                Matrix = new Matrix(
                    transform.ScaleX, 0, 0, transform.ScaleY,
                    transform.OffsetX, transform.OffsetY)
            }
        };
    }
    private static (double ScaleX, double ScaleY, double OffsetX, double OffsetY) ImageTileTransform(
        DrawingImageBrush brush, DrawingImageBrushTile tile)
    {
        var scaleX = brush.Image.PixelWidth / tile.Source.Width;
        var scaleY = brush.Image.PixelHeight / tile.Source.Height;
        var offsetX = -tile.Source.X / tile.Source.Width;
        var offsetY = -tile.Source.Y / tile.Source.Height;
        if (tile.FlipX) { scaleX = -scaleX; offsetX = 1d - offsetX; }
        if (tile.FlipY) { scaleY = -scaleY; offsetY = 1d - offsetY; }
        if (!double.IsFinite(scaleX) || !double.IsFinite(scaleY)
            || !double.IsFinite(offsetX) || !double.IsFinite(offsetY))
            throw new ArgumentOutOfRangeException(nameof(brush),
                "The image brush transform is outside the supported numeric range.");
        return (scaleX, scaleY, offsetX, offsetY);
    }
    private static Windows.Foundation.Rect TileClip(Rect tile, Rect bounds)
    {
        var left = Math.Max(tile.Left, bounds.Left);
        var top = Math.Max(tile.Top, bounds.Top);
        var right = Math.Min(tile.Right, bounds.Right);
        var bottom = Math.Min(tile.Bottom, bounds.Bottom);
        return new Windows.Foundation.Rect(
            left - tile.X, top - tile.Y,
            Math.Max(0, right - left), Math.Max(0, bottom - top));
    }
    private static void RequireImageSampling(ImageSampling sampling)
    {
        if (sampling is ImageSampling.Linear or ImageSampling.HighQuality) return; // XAML immediate drawing smooths linearly
        if (sampling == ImageSampling.Nearest)
            throw new NotSupportedException("WinUI XAML immediate drawing cannot guarantee nearest-neighbor image sampling.");
        throw new ArgumentOutOfRangeException(nameof(sampling));
    }
    private static double ImageTransformValue(double value)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException("destination",
                "The source-to-destination image transform is outside the supported numeric range.");
        return value;
    }
    private WriteableBitmap GetImage(DrawingImage image)
    {
        if (_images.TryGetValue(image, out var existing)) return existing;
        // This cache lasts only for this drawing session. The published Canvas retains the Image
        // source until the next frame replaces it; a DrawingImage never owns a WinUI bitmap.
        var bitmap = new WriteableBitmap(image.PixelWidth, image.PixelHeight);
        using (var stream = bitmap.PixelBuffer.AsStream())
        {
            var rgba = image.PixelsForReadOnlyUse;
            var bgra = new byte[rgba.Length];
            for (var index = 0; index < rgba.Length; index += 4)
            {
                var alpha = rgba[index + 3];
                bgra[index] = Premultiply(rgba[index + 2], alpha);
                bgra[index + 1] = Premultiply(rgba[index + 1], alpha);
                bgra[index + 2] = Premultiply(rgba[index], alpha);
                bgra[index + 3] = alpha;
            }
            stream.Write(bgra, 0, bgra.Length);
        }
        _images.Add(image, bitmap);
        return bitmap;
    }
    private static byte Premultiply(byte component, byte alpha)
        => (byte)((component * alpha + 127) / 255);
    public void DrawText(string text, Point origin, DrawingColor color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        Finite(origin.X); Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();
        var native = new TextBlock
        {
            Text = text,
            FontSize = style.FontSize,
            FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(999, style.Weight.ToOpenTypeWeight()) },
            FontStyle = style.Style == MicroSugar.Mxui.Typography.FontStyle.Italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal,
            Foreground = Brush(color),
            IsHitTestVisible = false
        };
        if (WinUIFonts.Resolve(style) is { } family) native.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(family);
        Canvas.SetLeft(native, origin.X);
        Canvas.SetTop(native, origin.Y);
        _current.Children.Add(native);
    }
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        if (request is null) throw new ArgumentNullException(nameof(request));
        return WinUITextLayout.Create(_device, request, _layoutOwner, _generation, _textFormats).BindGeometry(_textScope);
    }
    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, textPosition);
    }
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, position);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, position);
    }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_device, _layoutOwner, _generation, point);
    }
    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_device, _layoutOwner, _generation, point);
    }
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_device, _layoutOwner, _generation, start, length);
    }
    public void StrokeTextLayout(TextLayout layout, Point origin, DrawingColor color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess();var pad=DrawingTextStroke.Padding(style);Finite(origin.X);Finite(origin.Y);
        if(layout is not WinUITextLayout native)throw new ArgumentException("The layout belongs to another text backend.",nameof(layout));
        var source=native.Render(_device,_layoutOwner,_generation,_dpi,color,style);if(source is null)return;
        var image=new Microsoft.UI.Xaml.Controls.Image{Source=source,Width=layout.Metrics.Size.Width+pad*2,Height=layout.Metrics.Size.Height+pad*2,Stretch=Stretch.Fill,IsHitTestVisible=false};
        Canvas.SetLeft(image,origin.X-pad);Canvas.SetTop(image,origin.Y-pad);_current.Children.Add(image);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, DrawingColor color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        Finite(origin.X); Finite(origin.Y);
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        var source = native.Render(_device, _layoutOwner, _generation, _dpi, color);
        if (source is null) return;
        // CanvasImageSource 以 96×scale dpi 栅格化：像素尺寸 = 逻辑尺寸 × scale，但 XAML Image
        // 在 Stretch.None 下按"像素大小"显示无 dpi 元数据的合成面 —— 150% 屏上文字会放大 1.5 倍
        // 且越出布局盒被邻位内容盖住。显式拉伸回逻辑 DIP 盒：合成比例与 dpi 匹配时缓冲像素
        // 与物理像素 1:1，尺寸正确且保持清晰。
        var image = new Microsoft.UI.Xaml.Controls.Image
        {
            Source = source,
            Width = layout.Metrics.Size.Width,
            Height = layout.Metrics.Size.Height,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(image, origin.X);
        Canvas.SetTop(image, origin.Y);
        _current.Children.Add(image);
    }
    private void AddShape(Shape shape, double x, double y)
    {
        shape.IsHitTestVisible = false;
        Canvas.SetLeft(shape, x);
        Canvas.SetTop(shape, y);
        _current.Children.Add(shape);
    }
    private static SolidColorBrush Brush(DrawingColor c)
        => new(Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B));
    private static Microsoft.UI.Xaml.Media.Brush Brush(DrawingBrush brush, Rect bounds, double originX, double originY)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid) return Brush(solid.Color);
        if (brush is MicroSugar.Mxui.Media.RadialGradientBrush radial)
            return RadialBrush(radial, bounds, originX, originY);
        if (brush is not MicroSugar.Mxui.Media.LinearGradientBrush gradient)
            throw new NotSupportedException($"WinUI immediate drawing does not support {brush.GetType().Name}.");

        // XAML owns this brush through the current frame's Shape. Absolute mapping keeps the
        // caller-provided brushBounds stable even when a path has a different tight geometry box.
        var axis = LinearGradientAxis.Resolve(bounds, gradient);
        var native = new Microsoft.UI.Xaml.Media.LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Windows.Foundation.Point(
                axis.Start.X - originX,
                axis.Start.Y - originY),
            EndPoint = new Windows.Foundation.Point(
                axis.End.X - originX,
                axis.End.Y - originY)
        };
        foreach (var stop in gradient.GradientStops)
            native.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop
            {
                Offset = stop.Offset,
                Color = Windows.UI.Color.FromArgb(stop.Color.A, stop.Color.R, stop.Color.G, stop.Color.B)
            });
        return native;
    }
    private static Microsoft.UI.Xaml.Media.RadialGradientBrush RadialBrush(MicroSugar.Mxui.Media.RadialGradientBrush gradient, Rect bounds, double originX, double originY)
    {
        var centerX = Finite(bounds.X + bounds.Width * gradient.Center.X);
        var centerY = Finite(bounds.Y + bounds.Height * gradient.Center.Y);
        var focalX = Finite(bounds.X + bounds.Width * gradient.Origin.X);
        var focalY = Finite(bounds.Y + bounds.Height * gradient.Origin.Y);
        var radiusX = Finite(bounds.Width * gradient.RadiusX);
        var radiusY = Finite(bounds.Height * gradient.RadiusY);
        if (radiusX <= 0 || radiusY <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
        var focalDistance = (focalX - centerX) * (focalX - centerX) / (radiusX * radiusX) +
                            (focalY - centerY) * (focalY - centerY) / (radiusY * radiusY);
        if (focalDistance >= 1d)
            throw new NotSupportedException("WinUI immediate drawing requires a radial gradient Origin strictly inside its ellipse.");

        var native = new Microsoft.UI.Xaml.Media.RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Windows.Foundation.Point(centerX - originX, centerY - originY),
            GradientOrigin = new Windows.Foundation.Point(focalX - originX, focalY - originY),
            RadiusX = radiusX,
            RadiusY = radiusY
        };
        foreach (var stop in gradient.GradientStops)
            native.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop
            {
                Offset = stop.Offset,
                Color = Windows.UI.Color.FromArgb(stop.Color.A, stop.Color.R, stop.Color.G, stop.Color.B)
            });
        return native;
    }
    private static void Validate(Rect bounds, string parameterName = "bounds")
    {
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) ||
            !double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Bottom) ||
            bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(parameterName);
    }
    private static double Finite(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        return value;
    }
    private void CheckThread()
    {
        if (!_canvas.DispatcherQueue.HasThreadAccess) throw new InvalidOperationException("Drawing must run on the WinUI thread.");
    }
    private void CheckAccess()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(WinUIDrawingSession));
    }
    public void Dispose()
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        var published = false;
        DrawingSessionCleanup.Run(
            () => { _states.Close(); _publish(_canvas); published = true; },
            () => { if (!published) ReleaseFrame(_canvas); },
            // The published Canvas owns the WriteableBitmap references needed for presentation.
            // The completed session must not keep a second reference set alive.
            () => _images.Clear(),
            _textFormats.Dispose,
            () => { if (_ownsTextScope) _textScope.Retire(); },
            _onDisposed);
    }
}
