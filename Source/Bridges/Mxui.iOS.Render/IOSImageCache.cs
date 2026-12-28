using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Rendering;
using System.Linq;

namespace MicroSugar.Mxui.iOS.Rendering;

/// <summary>
/// Host-owned bounded cache of native image uploads, shared across frames.
///
/// <para>
/// <b>为什么必须在宿主而不是 session 上</b>：session 每帧新建（见
/// <see cref="IOSRenderSurfaceHost.BeginDraw"/>），session 级缓存等于每帧把每一张
/// <see cref="DrawingImage"/> 重新预乘 + 重新 <c>ToImage()</c> 上传一遍 —— 静态图片
/// 在每个重绘帧都付出整张的转换代价。宿主持有、按 <see cref="DrawingImage"/> 引用
/// 键控、LRU 限量（与 <see cref="DrawingRasterEffectCache"/> 同一预算档），只在
/// 图片内容变化（新实例）或表面销毁时失效。
/// </para>
/// </summary>
internal sealed class IOSImageCache : IDisposable
{
    private readonly DrawingNativeImageCache<CachedImage> _cache;

    public IOSImageCache(long capacityBytes = 16L * 1024 * 1024)
    {
        _cache = new DrawingNativeImageCache<CachedImage>(capacityBytes);
    }

    public DrawingNativeImageCache<CachedImage>.Lease Acquire(DrawingImage image)
    {
        if (image is null) throw new ArgumentNullException(nameof(image));
        return _cache.Acquire(image, source => new CachedImage(source));
    }

    public void Clear() => _cache.Clear();
    public void Dispose() => _cache.Dispose();

    /// <summary>Premultiplied native representation of one <see cref="DrawingImage"/>.</summary>
    internal sealed class CachedImage : IDisposable
    {
        private readonly CGBitmapContext _context;
        public CGImage Image { get; }

        public unsafe CachedImage(DrawingImage image)
        {
            var stride = checked(image.PixelWidth * 4);
            var rgba = image.PixelsForReadOnlyUse;
            using var colorSpace = CGColorSpace.CreateSrgb();
            _context = new CGBitmapContext(IntPtr.Zero, image.PixelWidth, image.PixelHeight, 8, stride, colorSpace, CGImageAlphaInfo.PremultipliedLast);
            try
            {
                if (_context.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics did not allocate image storage.");
                var pixels = new Span<byte>((void*)_context.Data, rgba.Length);
                for (var i = 0; i < pixels.Length; i += 4)
                {
                    var alpha = rgba[i + 3];
                    pixels[i] = Premultiply(rgba[i], alpha);
                    pixels[i + 1] = Premultiply(rgba[i + 1], alpha);
                    pixels[i + 2] = Premultiply(rgba[i + 2], alpha);
                    pixels[i + 3] = alpha;
                }
                Image = _context.ToImage() ?? throw new InvalidOperationException("CoreGraphics failed to create an image.");
            }
            catch { _context.Dispose(); throw; }
        }

        public void Dispose()
        {
            DrawingSessionCleanup.Run(Image.Dispose, _context.Dispose);
        }

        private static byte Premultiply(byte component, byte alpha) => (byte)((component * alpha + 127) / 255);
    }
}
