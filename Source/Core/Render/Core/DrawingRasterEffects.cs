using System.Buffers;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>A filtered RGBA snapshot and its physical-pixel displacement from the source origin.</summary>
public sealed class DrawingRasterEffectResult
{
    public DrawingImage Image { get; }
    public int OffsetX { get; }
    public int OffsetY { get; }
    internal DrawingRasterEffectResult(DrawingImage image, int offsetX, int offsetY)
    { Image = image; OffsetX = offsetX; OffsetY = offsetY; }
}

/// <summary>Shared CPU pixel kernels. These operate on physical RGBA32 snapshots, not platform canvases.</summary>
public static class DrawingRasterEffects
{
    /// <summary>Physical-pixel ceiling; normal logical effects remain limited to 64.
    /// Large kernels use a bounded-work approximation and still obey the layer budget.</summary>
    public const double MaximumSigmaPixels = 4096;
    private const double ExactSigmaThresholdPixels = 64;

    /// <summary>Gaussian blur with transparent padding of ceil(3 sigma) pixels on each side.</summary>
    public static DrawingRasterEffectResult Blur(DrawingImage source, double sigmaPixels, long budgetBytes)
        => Blur(source, sigmaPixels, sigmaPixels, budgetBytes);

    /// <summary>Axis-aligned Gaussian blur with separate horizontal and vertical deviations, padded by
    /// ceil(3 sigma) pixels on each axis. Backends use it for element-space effects under a scaled or
    /// rotated transform (see <see cref="DrawingRasterEffectSpace"/>).</summary>
    internal static DrawingRasterEffectResult Blur(DrawingImage source, double sigmaX, double sigmaY, long budgetBytes)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var radiusX = Radius(sigmaX);
        var radiusY = Radius(sigmaY);
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (radiusX == 0 && radiusY == 0) return new DrawingRasterEffectResult(source, 0, 0);
        var width = checked(source.PixelWidth + 2 * radiusX);
        var height = checked(source.PixelHeight + 2 * radiusY);
        var byteCount = checked((long)width * height * 4);
        if (byteCount > int.MaxValue) throw new InvalidOperationException("Drawing effect pixel buffer is too large.");
        var bytes = (int)byteCount;
        var large = Math.Max(sigmaX, sigmaY) > ExactSigmaThresholdPixels;
        // Large sigma uses float intermediates so repeated box passes do not discard
        // low alpha at each step. Both paths reserve their buffers before allocation.
        RequireBudget(checked(byteCount * (large ? 10 : 6)), budgetBytes);
        if (large)
            return BlurLarge(source, sigmaX, sigmaY, radiusX, radiusY, width, height, bytes);
        var input = source.PixelsForReadOnlyUse;
        var pool = ArrayPool<byte>.Shared;
        var premultiplied = pool.Rent(bytes);
        var horizontal = pool.Rent(bytes);
        var vertical = pool.Rent(bytes);
        try
        {
            Array.Clear(premultiplied, 0, bytes);
            for (var y = 0; y < source.PixelHeight; y++)
            for (var x = 0; x < source.PixelWidth; x++)
            {
                var src = (y * source.PixelWidth + x) * 4;
                var dst = ((y + radiusY) * width + x + radiusX) * 4;
                var a = input[src + 3];
                for (var c = 0; c < 3; c++) premultiplied[dst + c] = (byte)((input[src + c] * a + 127) / 255);
                premultiplied[dst + 3] = a;
            }
            Convolve(premultiplied, horizontal, width, height, radiusX, GaussianWeights(sigmaX, radiusX), horizontalAxis: true);
            Convolve(horizontal, vertical, width, height, radiusY, GaussianWeights(sigmaY, radiusY), horizontalAxis: false);
            var straight = new byte[bytes];
            for (var i = 0; i < bytes; i += 4)
            {
                var a = vertical[i + 3];
                straight[i + 3] = a;
                if (a == 0) continue;
                for (var c = 0; c < 3; c++)
                    straight[i + c] = (byte)Math.Min(255, (vertical[i + c] * 255 + a / 2) / a);
            }
            return new DrawingRasterEffectResult(DrawingImage.FromOwnedRgba32(width, height, straight), -radiusX, -radiusY);
        }
        finally
        {
            pool.Return(premultiplied);
            pool.Return(horizontal);
            pool.Return(vertical);
        }
    }

    internal static DrawingImage Displace(DrawingImage source, Rect area, double scale, IDisplacementMap map)
    {
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        var input = source.PixelsForReadOnlyUse;
        var pixels = (byte[])input.Clone();
        var row = new DisplacementSample[map.Width];
        for (var y = 0; y < map.Height; y++)
        {
            map.CopyRow(y, row);
            var py = (int)Math.Round(area.Top) + y;
            for (var x = 0; x < map.Width; x++)
            {
                var sample = row[x];
                var px = (int)Math.Round(area.Left) + x;
                var index = (py * width + px) * 4;
                if (sample.OffsetX != 0 || sample.OffsetY != 0)
                    SampleRimPixel(input, pixels, width, height, index,
                        Math.Max(0, Math.Min(width - 1, px + sample.OffsetX * scale)),
                        Math.Max(0, Math.Min(height - 1, py + sample.OffsetY * scale)));
                var light = sample.Highlight;
                if (light.A == 0) continue;
                var back = pixels[index + 3] * (1 - light.A / 255d);
                var alpha = back + light.A;
                pixels[index] = Blend(light.R, pixels[index]);
                pixels[index + 1] = Blend(light.G, pixels[index + 1]);
                pixels[index + 2] = Blend(light.B, pixels[index + 2]);
                pixels[index + 3] = (byte)Math.Round(alpha);
                byte Blend(byte front, byte original) => (byte)Math.Round((front * light.A + original * back) / alpha);
            }
        }
        return DrawingImage.FromOwnedRgba32(width, height, pixels);
    }

    private static void SampleRimPixel(byte[] source, byte[] pixels, int width, int height, int index,
        double x, double y)
    {
        var x0 = (int)x;
        var y0 = (int)y;
        var left = x - x0;
        var top = y - y0;
        var tl = (y0 * width + x0) * 4;
        var tr = (y0 * width + Math.Min(x0 + 1, width - 1)) * 4;
        var bl = (Math.Min(y0 + 1, height - 1) * width + x0) * 4;
        var br = bl + tr - tl;
        var a = (1 - left) * (1 - top) * source[tl + 3];
        var b = left * (1 - top) * source[tr + 3];
        var c = (1 - left) * top * source[bl + 3];
        var d = left * top * source[br + 3];
        var alpha = a + b + c + d;
        pixels[index + 3] = (byte)Math.Round(alpha);
        if (alpha == 0) return;
        for (var channel = 0; channel < 3; channel++)
            pixels[index + channel] = (byte)Math.Round((a * source[tl + channel] + b * source[tr + channel] +
                c * source[bl + channel] + d * source[br + channel]) / alpha);
    }

    /// <summary>Place a colored blurred alpha mask behind the source, with integer physical-pixel offset.</summary>
    public static DrawingRasterEffectResult DropShadow(DrawingImage source, double sigmaPixels,
        int offsetX, int offsetY, Color color, long budgetBytes)
        => DropShadow(source, sigmaPixels, sigmaPixels, offsetX, offsetY, color, budgetBytes);

    /// <summary>Drop shadow whose blur has separate horizontal and vertical deviations.</summary>
    internal static DrawingRasterEffectResult DropShadow(DrawingImage source, double sigmaX, double sigmaY,
        int offsetX, int offsetY, Color color, long budgetBytes)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        var radiusX = Radius(sigmaX);
        var radiusY = Radius(sigmaY);
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var shadowLeft = checked(offsetX - radiusX);
        var shadowTop = checked(offsetY - radiusY);
        var shadowRight = checked((long)offsetX + source.PixelWidth + radiusX);
        var shadowBottom = checked((long)offsetY + source.PixelHeight + radiusY);
        var left = Math.Min(0, shadowLeft);
        var top = Math.Min(0, shadowTop);
        var right = Math.Max(source.PixelWidth, shadowRight);
        var bottom = Math.Max(source.PixelHeight, shadowBottom);
        var width = checked((int)(right - left));
        var height = checked((int)(bottom - top));
        var blurWidth = checked(source.PixelWidth + 2 * radiusX);
        var blurHeight = checked(source.PixelHeight + 2 * radiusY);
        var blurBytes = checked((long)blurWidth * blurHeight * 4);
        var outputBytes = checked((long)width * height * 4);
        if (outputBytes > int.MaxValue) throw new InvalidOperationException("Drawing effect pixel buffer is too large.");
        // The shadow uses alpha only; RGB convolution would do three times the work for no benefit.
        RequireBudget(checked(blurBytes * 3 + outputBytes * 2), budgetBytes);
        var original = source.PixelsForReadOnlyUse;
        var pool = ArrayPool<byte>.Shared;
        var count = checked(blurWidth * blurHeight);
        var mask = pool.Rent(count);
        byte[]? horizontal = null;
        byte[]? blurred = null;
        try
        {
            Array.Clear(mask, 0, count);
            for (var y = 0; y < source.PixelHeight; y++)
            for (var x = 0; x < source.PixelWidth; x++)
                mask[(y + radiusY) * blurWidth + x + radiusX] = original[(y * source.PixelWidth + x) * 4 + 3];
            blurred = mask;
            if (radiusX != 0 || radiusY != 0)
            {
                if (Math.Max(sigmaX, sigmaY) > ExactSigmaThresholdPixels)
                    blurred = BlurAlphaLarge(mask, blurWidth, blurHeight, sigmaX, sigmaY, count);
                else
                {
                    horizontal = pool.Rent(count);
                    blurred = pool.Rent(count);
                    ConvolveAlpha(mask, horizontal, blurWidth, blurHeight, radiusX, GaussianWeights(sigmaX, radiusX), horizontalAxis: true);
                    ConvolveAlpha(horizontal, blurred, blurWidth, blurHeight, radiusY, GaussianWeights(sigmaY, radiusY), horizontalAxis: false);
                }
            }
            var output = new byte[(int)outputBytes];
            for (var y = 0; y < blurHeight; y++)
            for (var x = 0; x < blurWidth; x++)
            {
                var src = y * blurWidth + x;
                var dst = ((y + shadowTop - top) * width + x + shadowLeft - left) * 4;
                var alpha = (byte)((blurred[src] * color.A + 127) / 255);
                if (alpha != 0)
                { output[dst] = color.R; output[dst + 1] = color.G; output[dst + 2] = color.B; }
                output[dst + 3] = alpha;
            }
            for (var y = 0; y < source.PixelHeight; y++)
            for (var x = 0; x < source.PixelWidth; x++)
            {
                var src = (y * source.PixelWidth + x) * 4;
                var dst = ((y - top) * width + x - left) * 4;
                SourceOver(original, src, output, dst);
            }
            return new DrawingRasterEffectResult(DrawingImage.FromOwnedRgba32(width, height, output), left, top);
        }
        finally
        {
            pool.Return(mask);
            if (horizontal is not null) pool.Return(horizontal);
            if (blurred is not null && !ReferenceEquals(blurred, mask)) pool.Return(blurred);
        }
    }

    private static int Radius(double sigma)
    {
        if (double.IsNaN(sigma) || double.IsInfinity(sigma) || sigma < 0 || sigma > MaximumSigmaPixels)
            throw new ArgumentOutOfRangeException(nameof(sigma));
        return (int)Math.Ceiling(3 * sigma);
    }

    // Box decorations have constant RGB: convolve just their coverage, with exactly
    // the same Gaussian weights and byte rounding as the RGBA kernel's alpha channel.
    internal static (byte[] Pixels, int Width, int Height, int Radius) BlurAlphaMask(
        byte[] source, int sourceWidth, int sourceHeight, double sigma, long budgetBytes)
    {
        var radius = Radius(sigma);
        if (radius == 0) return (source, sourceWidth, sourceHeight, 0);
        var width = checked(sourceWidth + 2 * radius); var height = checked(sourceHeight + 2 * radius);
        var count = checked(width * height);
        RequireBudget(checked((long)count * (sigma > ExactSigmaThresholdPixels ? 10 : 3)), budgetBytes);
        var pool = ArrayPool<byte>.Shared;
        var padded = pool.Rent(count); byte[]? horizontal = null; byte[]? large = null;
        try
        {
            Array.Clear(padded, 0, count);
            for (var y = 0; y < sourceHeight; y++)
                Buffer.BlockCopy(source, y * sourceWidth, padded, (y + radius) * width + radius, sourceWidth);
            var output = new byte[count];
            if (sigma > ExactSigmaThresholdPixels)
            {
                large = BlurAlphaLarge(padded, width, height, sigma, count);
                Buffer.BlockCopy(large, 0, output, 0, count);
            }
            else
            {
                horizontal = pool.Rent(count);
                var weights = GaussianWeights(sigma, radius);
                ConvolveAlpha(padded, horizontal, width, height, radius, weights, horizontalAxis: true);
                ConvolveAlpha(horizontal, output, width, height, radius, weights, horizontalAxis: false);
            }
            return (output, width, height, radius);
        }
        finally { pool.Return(padded); if (horizontal is not null) pool.Return(horizontal); if (large is not null) pool.Return(large); }
    }

    private static DrawingRasterEffectResult BlurLarge(DrawingImage source, double sigmaX, double sigmaY,
        int radiusX, int radiusY, int width, int height, int bytes)
    {
        var count = bytes / 4;
        var pool = ArrayPool<float>.Shared;
        var first = pool.Rent(bytes);
        float[]? second = null;
        try
        {
            second = pool.Rent(bytes);
            Array.Clear(first, 0, bytes);
            var input = source.PixelsForReadOnlyUse;
            for (var y = 0; y < source.PixelHeight; y++)
            for (var x = 0; x < source.PixelWidth; x++)
            {
                var src = (y * source.PixelWidth + x) * 4;
                var dst = ((y + radiusY) * width + x + radiusX) * 4;
                var alpha = input[src + 3];
                for (var c = 0; c < 3; c++) first[dst + c] = input[src + c] * alpha / 255f;
                first[dst + 3] = alpha;
            }
            var filtered = FastGaussian(first, second, width, height, 4, sigmaX, sigmaY);
            var straight = new byte[bytes];
            for (var i = 0; i < count * 4; i += 4)
            {
                var alpha = Math.Max(0f, Math.Min(255f, filtered[i + 3]));
                var a = (byte)Math.Round(alpha, MidpointRounding.AwayFromZero);
                straight[i + 3] = a;
                if (a == 0) continue;
                for (var c = 0; c < 3; c++)
                    straight[i + c] = (byte)Math.Max(0, Math.Min(255,
                        Math.Round(filtered[i + c] * 255 / alpha, MidpointRounding.AwayFromZero)));
            }
            return new DrawingRasterEffectResult(DrawingImage.FromOwnedRgba32(width, height, straight),
                -radiusX, -radiusY);
        }
        finally { pool.Return(first); if (second is not null) pool.Return(second); }
    }

    private static byte[] BlurAlphaLarge(byte[] mask, int width, int height, double sigma, int count)
        => BlurAlphaLarge(mask, width, height, sigma, sigma, count);

    private static byte[] BlurAlphaLarge(byte[] mask, int width, int height, double sigmaX, double sigmaY, int count)
    {
        var pool = ArrayPool<float>.Shared;
        var first = pool.Rent(count);
        float[]? second = null;
        try
        {
            second = pool.Rent(count);
            for (var i = 0; i < count; i++) first[i] = mask[i];
            var filtered = FastGaussian(first, second, width, height, 1, sigmaX, sigmaY);
            var output = ArrayPool<byte>.Shared.Rent(count);
            try
            {
                for (var i = 0; i < count; i++)
                    output[i] = (byte)Math.Max(0, Math.Min(255,
                        Math.Round(filtered[i], MidpointRounding.AwayFromZero)));
                return output;
            }
            catch { ArrayPool<byte>.Shared.Return(output); throw; }
        }
        finally { pool.Return(first); if (second is not null) pool.Return(second); }
    }

    // Three odd-width box passes approximate a Gaussian with bounded work per pixel.
    // Padding still follows ceil(3 sigma), so callers retain the same bounds contract.
    private static float[] FastGaussian(float[] first, float[] second,
        int width, int height, int channels, double sigmaX, double sigmaY)
    {
        var current = first;
        var next = second;
        for (var axis = 0; axis < 2; axis++)
        {
            var sigma = axis == 0 ? sigmaX : sigmaY;
            if (sigma == 0) continue;
            var ideal = Math.Sqrt(4 * sigma * sigma + 1);
            var narrowWidth = (int)Math.Floor(ideal);
            if ((narrowWidth & 1) == 0) narrowWidth--;
            var narrowCount = Math.Max(0, Math.Min(3, (int)Math.Round(
                (12 * sigma * sigma - 3 * narrowWidth * narrowWidth - 12 * narrowWidth - 9) /
                (-4 * narrowWidth - 4))));
            for (var pass = 0; pass < 3; pass++)
            {
                var radius = (pass < narrowCount ? narrowWidth : narrowWidth + 2) / 2;
                BoxPass(current, next, width, height, channels, radius, horizontal: axis == 0);
                (current, next) = (next, current);
            }
        }
        return current;
    }

    private static void BoxPass(float[] source, float[] target, int width, int height,
        int channels, int radius, bool horizontal)
    {
        var lines = horizontal ? height : width;
        var length = horizontal ? width : height;
        var stride = horizontal ? channels : width * channels;
        var sums = new double[channels];
        var divisor = 2 * radius + 1;
        for (var line = 0; line < lines; line++)
        {
            Array.Clear(sums, 0, sums.Length);
            var start = horizontal ? line * width * channels : line * channels;
            for (var position = 0; position <= Math.Min(radius, length - 1); position++)
            for (var c = 0; c < channels; c++)
                sums[c] += source[start + position * stride + c];
            for (var position = 0; position < length; position++)
            {
                var dst = start + position * stride;
                for (var c = 0; c < channels; c++) target[dst + c] = (float)(sums[c] / divisor);
                var remove = position - radius;
                var add = position + radius + 1;
                for (var c = 0; c < channels; c++)
                {
                    if (remove >= 0) sums[c] -= source[start + remove * stride + c];
                    if (add < length) sums[c] += source[start + add * stride + c];
                }
            }
        }
    }
    private static void RequireBudget(long estimate, long budget)
    { if (estimate > budget) throw new InvalidOperationException("Drawing effect layer budget exceeded."); }

    private static double[] GaussianWeights(double sigma, int radius)
    {
        // An axis without blur (sigma below 1/3 pixel) passes pixels through unchanged.
        if (radius == 0) return [1d];
        var weights = new double[2 * radius + 1];
        var sum = 0d;
        for (var i = -radius; i <= radius; i++)
        { var weight = Math.Exp(-(double)i * i / (2 * sigma * sigma)); weights[i + radius] = weight; sum += weight; }
        for (var i = 0; i < weights.Length; i++) weights[i] /= sum;
        return weights;
    }
    private static void Convolve(byte[] source, byte[] target, int width, int height, int radius,
        double[] weights, bool horizontalAxis)
    {
        var sampleStride = horizontalAxis ? 4 : checked(width * 4);
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var first = Math.Max(-radius, horizontalAxis ? -x : -y);
            var last = Math.Min(radius, horizontalAxis ? width - x - 1 : height - y - 1);
            var pixel = (y * width + x) * 4;
            var sample = pixel + first * sampleStride;
            var red = 0d; var green = 0d; var blue = 0d; var alpha = 0d;
            for (var k = first; k <= last; k++, sample += sampleStride)
            {
                var weight = weights[k + radius];
                red += source[sample] * weight;
                green += source[sample + 1] * weight;
                blue += source[sample + 2] * weight;
                alpha += source[sample + 3] * weight;
            }
            target[pixel] = (byte)Math.Min(255, Math.Round(red, MidpointRounding.AwayFromZero));
            target[pixel + 1] = (byte)Math.Min(255, Math.Round(green, MidpointRounding.AwayFromZero));
            target[pixel + 2] = (byte)Math.Min(255, Math.Round(blue, MidpointRounding.AwayFromZero));
            target[pixel + 3] = (byte)Math.Min(255, Math.Round(alpha, MidpointRounding.AwayFromZero));
        }
    }
    private static void ConvolveAlpha(byte[] source, byte[] target, int width, int height, int radius,
        double[] weights, bool horizontalAxis)
    {
        var stride = horizontalAxis ? 1 : width;
        var length = horizontalAxis ? width : height;
        var lines = horizontalAxis ? height : width;
        for (var line = 0; line < lines; line++)
        {
            var origin = horizontalAxis ? line * width : line;
            for (var start = 0; start < length;)
            {
                var value = source[origin + start * stride];
                var end = start + 1;
                while (end < length && source[origin + end * stride] == value) end++;
                // A normalized Gaussian preserves a constant neighborhood exactly.
                // Only the ends of each run need convolution; transparent image
                // padding may extend zero runs beyond the image edges as well.
                var flatStart = value == 0 && start == 0 ? 0 : start + radius;
                var flatEnd = value == 0 && end == length ? length : end - radius;
                for (var position = start; position < end; position++)
                {
                    var pixel = origin + position * stride;
                    if (position >= flatStart && position < flatEnd) { target[pixel] = value; continue; }
                    var first = Math.Max(-radius, -position); var last = Math.Min(radius, length - position - 1);
                    var sample = pixel + first * stride; var sum = 0d;
                    for (var k = first; k <= last; k++, sample += stride) sum += source[sample] * weights[k + radius];
                    target[pixel] = (byte)Math.Min(255, Math.Round(sum, MidpointRounding.AwayFromZero));
                }
                start = end;
            }
        }
    }
    private static void SourceOver(byte[] source, int src, byte[] target, int dst)
    {
        var sourceByteAlpha = source[src + 3];
        if (sourceByteAlpha == 0) return;
        if (sourceByteAlpha == 255 || target[dst + 3] == 0)
        {
            target[dst] = source[src];
            target[dst + 1] = source[src + 1];
            target[dst + 2] = source[src + 2];
            target[dst + 3] = sourceByteAlpha;
            return;
        }
        var sourceAlpha = sourceByteAlpha / 255d;
        var targetAlpha = target[dst + 3] / 255d;
        var outputAlpha = sourceAlpha + targetAlpha * (1 - sourceAlpha);
        for (var c = 0; c < 3; c++)
            target[dst + c] = (byte)Math.Round(
                (source[src + c] * sourceAlpha + target[dst + c] * targetAlpha * (1 - sourceAlpha)) /
                outputAlpha, MidpointRounding.AwayFromZero);
        target[dst + 3] = (byte)Math.Round(outputAlpha * 255, MidpointRounding.AwayFromZero);
    }
}
