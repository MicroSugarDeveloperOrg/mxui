using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional retained asset geometry. Implementations must not read a rendered surface.</summary>
public interface IDrawingWindowInputGeometrySource
{
    WindowInputRegion GetWindowInputGeometry(byte alphaThreshold);
}

/// <summary>One bounded snapshot per image control; immutable decoded pixels are borrowed, never GPU pixels.</summary>
public sealed class DrawingImageInputRegion
{
    private DrawingImage? _image;
    private Size _size;
    private ImageStretch _stretch;
    private ImageSampling _sampling;
    private byte _threshold;
    private CornerRadius _corners;
    private WindowInputRegion? _region;
    private static readonly ImageSource ProjectionSource = ImageSource.FromBytes(new byte[] { 0 });
    public void Clear() { _image = null; _region = null; }
    public WindowInputRegion Get(DrawingImage? image, Size size, ImageStretch stretch, byte threshold, ImageSampling sampling = ImageSampling.Linear, CornerRadius corners = default)
    {
        if (_region is not null && ReferenceEquals(image, _image) && size.Equals(_size) && stretch == _stretch && threshold == _threshold && sampling == _sampling && corners.Equals(_corners))
            return _region;
        var region = new WindowInputRegion();
        if (image is not null && size.Width > 0 && size.Height > 0)
        {
            if (!WindowTitleBarLayout.Finite(size.Width) || !WindowTitleBarLayout.Finite(size.Height) ||
                size.Width > 16_777_216 || size.Height > 16_777_216 || Math.Ceiling(size.Width) * Math.Ceiling(size.Height) > 16_777_216)
                throw new InvalidOperationException("Image input geometry exceeds its sampling budget.");
            var projection = ImageProjection.Project(new ImageBrush(ProjectionSource, stretch), new Size(image.PixelWidth, image.PixelHeight), size);
            if (!projection.IsDegenerate)
            {
                var pixels = image.PixelsForReadOnlyUse;
                var source = projection.SourceRectPx; var destination = projection.DestRectPx;
                var clip = corners.Equals(default(CornerRadius)) ? null : DrawingRoundedRectangle.GetPath(new Rect(0, 0, size.Width, size.Height), corners).CreateGeometrySnapshot();
                var width = (int)Math.Ceiling(size.Width); var height = (int)Math.Ceiling(size.Height);
                double Alpha(int x, int y) => pixels[(Math.Max(0, Math.Min(y, image.PixelHeight - 1)) * image.PixelWidth + Math.Max(0, Math.Min(x, image.PixelWidth - 1))) * 4 + 3];
                region = DrawingWindowInputRegion.Sample(width, height, (x, y) =>
                {
                    var px = (x + .5) / width * size.Width; var py = (y + .5) / height * size.Height;
                    if (!destination.Contains(px, py)) return false;
                    if (clip is not null && !clip.FillContains(new Point(px, py))) return false;
                    var sx = source.X + (px - destination.X) / destination.Width * source.Width - .5;
                    var sy = source.Y + (py - destination.Y) / destination.Height * source.Height - .5;
                    if (sampling == ImageSampling.Nearest) return Alpha((int)Math.Floor(sx + .5), (int)Math.Floor(sy + .5)) > threshold;
                    var ix = (int)Math.Floor(sx); var iy = (int)Math.Floor(sy); var fx = sx - ix; var fy = sy - iy;
                    return ((1 - fx) * Alpha(ix, iy) + fx * Alpha(ix + 1, iy)) * (1 - fy) +
                        ((1 - fx) * Alpha(ix, iy + 1) + fx * Alpha(ix + 1, iy + 1)) * fy > threshold;
                });
            }
        }
        _image = image; _size = size; _stretch = stretch; _threshold = threshold; _sampling = sampling; _corners = corners;
        return _region = region;
    }
}
