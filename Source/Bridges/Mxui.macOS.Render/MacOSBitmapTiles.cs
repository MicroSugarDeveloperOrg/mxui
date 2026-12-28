using CoreAnimation;
using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Publishes independently retained tiles from one complete software bitmap.</summary>
internal sealed class MacOSBitmapTiles
{
    private const int FineEdge = 256;
    private const int CoarseEdge = 512;
    private const int FineTileLimit = 128;
    private readonly List<(Tile Tile, CGImage Image)> _pending = new();
    private Tile[] _tiles = [];
    private RenderSurfaceInfo? _presentedInfo;

    internal int Publish(CALayer parent, RenderSurfaceInfo info, IntPtr pixels,
        Rect? repaintBounds, IReadOnlyList<Rect>? repaintRegions, bool yAxisDown, IntPtr previousPixels = default)
    {
        var rebuild = !ReferenceEquals(info, _presentedInfo);
        var tiles = rebuild ? CreateTiles(info, yAxisDown) : _tiles;
        try
        {
            using var colorSpace = CGColorSpace.CreateSrgb() ??
                throw new InvalidOperationException("Could not create the bitmap color space.");
            var compared = 0;
            foreach (var tile in tiles)
            {
                if (!rebuild && repaintBounds is Rect clip &&
                    !tile.Intersects(clip, repaintRegions)) continue;
                // A matching retained surface already displays these pixels. Keep its
                // image and layer contents when painting produced identical output.
                if (!rebuild && previousPixels != IntPtr.Zero)
                {
                    compared++;
                    if (tile.PixelsEqual(info, pixels, previousPixels)) continue;
                }
                _pending.Add((tile, tile.CopyPixels(info, pixels, colorSpace)));
            }
            // Prepare all images before swapping the layer tree. A failed
            // allocation leaves the last successful frame visible.
            if (rebuild)
            {
                Clear();
                _tiles = tiles;
                _presentedInfo = info;
                parent.MasksToBounds = true;
                parent.Contents = null;
                foreach (var tile in tiles) parent.AddSublayer(tile.Layer);
            }
            foreach (var update in _pending) update.Tile.Layer.Contents = update.Image;
            if (RenderPerformanceDiagnostics.IsEnabled)
                RenderPerformanceDiagnostics.Count("macOS.Software.TileSubmission",
                    FormattableString.Invariant($"{_pending.Count}/{tiles.Length} compared={compared} rebuilt={rebuild}"));
            return _pending.Count;
        }
        finally
        {
            foreach (var update in _pending) update.Image.Dispose();
            _pending.Clear();
            if (rebuild && !ReferenceEquals(tiles, _tiles))
                foreach (var tile in tiles) tile.Dispose();
        }
    }

    internal void Clear()
    {
        foreach (var tile in _tiles) tile.Dispose();
        _tiles = [];
        _presentedInfo = null;
    }

    private static Tile[] CreateTiles(RenderSurfaceInfo info, bool yAxisDown)
    {
        var edge = FineEdge;
        var columns = (info.PixelWidth - 1) / edge + 1;
        var rows = (info.PixelHeight - 1) / edge + 1;
        // Keep the smaller repair area for ordinary windows without multiplying
        // the layer count on large backing surfaces.
        if ((long)columns * rows > FineTileLimit)
        {
            edge = CoarseEdge;
            columns = (info.PixelWidth - 1) / edge + 1;
            rows = (info.PixelHeight - 1) / edge + 1;
        }
        var tiles = new Tile[checked(columns * rows)];
        var count = 0;
        try
        {
            for (var row = 0; row < rows; row++)
                for (var column = 0; column < columns; column++)
                {
                    var left = column * edge;
                    var top = row * edge;
                    tiles[count++] = new(info, left, top,
                        Math.Min(edge, info.PixelWidth - left), Math.Min(edge, info.PixelHeight - top), yAxisDown);
                }
            return tiles;
        }
        catch
        {
            for (var i = 0; i < count; i++) tiles[i]?.Dispose();
            throw;
        }
    }

    private sealed class Tile : IDisposable
    {
        private readonly int _left, _top, _width, _height;
        private readonly Rect _logical;
        private readonly AppleFrameBufferPool _storage = new();
        internal CALayer Layer { get; }

        internal Tile(RenderSurfaceInfo info, int left, int top, int width, int height, bool yAxisDown)
        {
            _left = left; _top = top; _width = width; _height = height;
            _logical = new(left / info.ScaleX, top / info.ScaleY, width / info.ScaleX, height / info.ScaleY);
            var y = yAxisDown ? _logical.Top : info.LogicalSize.Height - _logical.Bottom;
            // AppKit already gives a flipped view top-down sublayer positions.
            // A standalone unflipped layer needs a conversion from bitmap rows.
            Layer = new CALayer
            {
                Opaque = false,
                ContentsScale = (nfloat)info.ScaleX,
                Frame = new CGRect(_logical.X, y, _logical.Width, _logical.Height)
            };
        }

        internal bool Intersects(Rect clip, IReadOnlyList<Rect>? regions)
        {
            if (RenderDamageRegion.Intersect(_logical, clip).IsEmpty) return false;
            if (regions is null) return true;
            for (var i = 0; i < regions.Count; i++)
                if (!RenderDamageRegion.Intersect(_logical, regions[i]).IsEmpty) return true;
            return false;
        }

        internal unsafe bool PixelsEqual(RenderSurfaceInfo info, IntPtr pixels, IntPtr previousPixels)
        {
            var stride = checked(info.PixelWidth * 4);
            var rowLength = _width * 4;
            var offset = checked(_top * stride + _left * 4);
            var current = (byte*)pixels + offset;
            var previous = (byte*)previousPixels + offset;
            for (var row = 0; row < _height; row++, current += stride, previous += stride)
                if (!new ReadOnlySpan<byte>(current, rowLength).SequenceEqual(new ReadOnlySpan<byte>(previous, rowLength)))
                    return false;
            return true;
        }

        internal unsafe CGImage CopyPixels(RenderSurfaceInfo info, IntPtr source, CGColorSpace colorSpace)
        {
            var stride = checked(info.PixelWidth * 4);
            var rowBytes = _width * 4;
            var length = rowBytes * _height;
            using var provider = _storage.Rent(length, out var target);
            var frame = new ReadOnlySpan<byte>((void*)source, checked(stride * info.PixelHeight));
            var tile = new Span<byte>((void*)target, length);
            for (var row = 0; row < _height; row++)
                frame.Slice((_top + row) * stride + _left * 4, rowBytes).CopyTo(tile.Slice(row * rowBytes, rowBytes));
            return new CGImage(_width, _height, 8, 32, rowBytes, colorSpace,
                CGImageAlphaInfo.PremultipliedLast, provider, null, false, CGColorRenderingIntent.Default);
        }

        public void Dispose()
        {
            Layer.RemoveFromSuperLayer();
            Layer.Dispose();
            _storage.Dispose();
        }
    }
}
