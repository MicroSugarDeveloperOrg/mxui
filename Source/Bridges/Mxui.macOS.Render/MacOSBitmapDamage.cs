using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Retains the packed pixels of the last successful Core Graphics submission.</summary>
internal sealed class MacOSBitmapDamage : IRenderSurfaceDamageFeature, IRenderSurfaceRegionDamageFeature
{
    private CGDataProvider? _provider;
    private RenderSurfaceInfo? _presentedInfo;
    private IntPtr _pixels;
    private Rect? _requested;
    private IReadOnlyList<Rect>? _requestedRegions;
    private (Rect Bounds, Rect[] Rectangles)? _frameRegions;

    public void SetDamage(Rect? logicalBounds)
    {
        _requested = logicalBounds;
        _requestedRegions = null;
        // The scene can widen or replace the exposed damage before BeginDraw.
        if (_frameRegions?.Bounds != logicalBounds) _frameRegions = null;
    }

    public void SetDamageRegions(IReadOnlyList<Rect>? regions)
    {
        _requested = null;
        _requestedRegions = regions;
    }

    internal RenderSurfaceExposeEventArgs? PrepareFrame(RenderSurfaceInfo info)
    {
        var regions = _requestedRegions;
        _requestedRegions = null;
        _frameRegions = null;
        if (regions is null || !ReferenceEquals(info, _presentedInfo) || _pixels == IntPtr.Zero ||
            regions.Count > RenderDamageRegion.MaximumRectangles) return null;

        Span<Rect> aligned = stackalloc Rect[RenderDamageRegion.MaximumRectangles];
        var count = 0;
        var bounds = Rect.Zero;
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            if (!double.IsFinite(region.Left) || !double.IsFinite(region.Top) ||
                !double.IsFinite(region.Right) || !double.IsFinite(region.Bottom)) return null;
            var clip = RenderDamageRegion.AlignToDevicePixels(region, info);
            if (clip.IsEmpty) continue;
            aligned[count++] = clip;
            bounds = count == 1 ? clip : RenderDamageRegion.Union(bounds, clip);
        }
        if (count == 0) return null;
        var rectangles = aligned[..count].ToArray();
        _frameRegions = (bounds, rectangles);
        return new RenderSurfaceExposeEventArgs(bounds, null, rectangles);
    }

    internal void CompleteFrame() => _frameRegions = null;

    internal (IntPtr Pixels, Rect? Damage, Rect[]? Regions) Acquire(RenderSurfaceInfo info)
    {
        var damage = _requested;
        var regions = _frameRegions;
        _requested = null;
        _frameRegions = null;
        return ReferenceEquals(info, _presentedInfo)
            ? (_pixels, regions?.Bounds ?? damage, regions?.Rectangles)
            : default;
    }

    internal void Presented(RenderSurfaceInfo info, CGImage image, IntPtr pixels)
    {
        // The image and our CPU repair path have independent ownership. Holding
        // a provider reference prevents the pool from reusing this address.
        var provider = image.DataProvider;
        var previous = _provider;
        _provider = provider;
        _presentedInfo = info;
        _pixels = pixels;
        previous?.Dispose();
    }

    internal void Clear()
    {
        _pixels = IntPtr.Zero;
        _presentedInfo = null;
        _requested = null;
        _requestedRegions = null;
        _frameRegions = null;
        var provider = _provider;
        _provider = null;
        provider?.Dispose();
    }

    internal static unsafe Rect? InitializePixels(IntPtr pixels, IntPtr previousPixels, RenderSurfaceInfo info,
        Rect? requested)
    {
        if (pixels == IntPtr.Zero || previousPixels == IntPtr.Zero || requested is not { IsEmpty: false } bounds ||
            !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top) ||
            !double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Bottom))
            return null;

        var left = (int)Math.Clamp(Math.Floor(bounds.Left * info.ScaleX), 0, info.PixelWidth);
        var top = (int)Math.Clamp(Math.Floor(bounds.Top * info.ScaleY), 0, info.PixelHeight);
        var right = (int)Math.Clamp(Math.Ceiling(bounds.Right * info.ScaleX), 0, info.PixelWidth);
        var bottom = (int)Math.Clamp(Math.Ceiling(bounds.Bottom * info.ScaleY), 0, info.PixelHeight);
        if (right <= left || bottom <= top ||
            left == 0 && top == 0 && right == info.PixelWidth && bottom == info.PixelHeight)
            return null;

        var stride = checked(info.PixelWidth * 4);
        var length = checked(stride * info.PixelHeight);
        var oldFrame = new ReadOnlySpan<byte>((void*)previousPixels, length);
        var newFrame = new Span<byte>((void*)pixels, length);
        var after = bottom * stride;
        oldFrame[..(top * stride)].CopyTo(newFrame);
        oldFrame[after..].CopyTo(newFrame[after..]);
        var leftBytes = left * 4;
        var rightBytes = right * 4;
        for (var offset = top * stride; offset < after; offset += stride)
        {
            var source = oldFrame.Slice(offset, stride);
            var row = newFrame.Slice(offset, stride);
            source[..leftBytes].CopyTo(row);
            row[leftBytes..rightBytes].Clear();
            source[rightBytes..].CopyTo(row[rightBytes..]);
        }

        return new Rect(left / info.ScaleX, top / info.ScaleY,
            (right - left) / info.ScaleX, (bottom - top) / info.ScaleY);
    }

    internal static unsafe bool InitializeRegionPixels(IntPtr pixels, IntPtr previousPixels,
        RenderSurfaceInfo info, Rect[] regions)
    {
        if (pixels == IntPtr.Zero || previousPixels == IntPtr.Zero) return false;
        var stride = checked(info.PixelWidth * 4);
        var length = checked(stride * info.PixelHeight);
        var newFrame = new Span<byte>((void*)pixels, length);
        new ReadOnlySpan<byte>((void*)previousPixels, length).CopyTo(newFrame);
        foreach (var region in regions)
        {
            // These coordinates have already been aligned. Round back to the
            // original pixels without expanding a second time.
            var left = (int)Math.Round(region.Left * info.ScaleX) * 4;
            var top = (int)Math.Round(region.Top * info.ScaleY);
            var right = (int)Math.Round(region.Right * info.ScaleX) * 4;
            var bottom = (int)Math.Round(region.Bottom * info.ScaleY);
            for (var row = top; row < bottom; row++)
                newFrame.Slice(row * stride + left, right - left).Clear();
        }
        return true;
    }
}
