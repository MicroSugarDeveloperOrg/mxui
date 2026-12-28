namespace MicroSugar.Mxui.Rendering;

/// <summary>A back end that can run a <see cref="DrawingPixelEffect"/> on a layer. The bounds already include
/// <see cref="DrawingPixelEffect.GetSourceBounds"/>; without them the layer covers the whole target.</summary>
public interface IPixelEffectLayerDrawingContext : IDrawingContext
{
    /// <summary>Starts a bounded effect layer within the byte budget. Dispose the returned state to composite it.</summary>
    IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes);
}

/// <summary>Runs pixel effects for back ends that captured their layer in memory.</summary>
public static class DrawingPixelEffects
{
    /// <summary>Pixels for one unit of the coordinates that this transform maps to pixels.</summary>
    public static double ScaleOf(double m11, double m12, double m21, double m22)
    {
        var scale = Math.Sqrt(Math.Abs(m11 * m22 - m12 * m21));
        return scale > 0 && !double.IsInfinity(scale) ? scale : 1;
    }

    /// <summary>Premultiplied pixels in, premultiplied pixels out. With <paramref name="bgra"/> both are in B, G, R, A order.</summary>
    public static byte[] Run(DrawingPixelEffect effect, byte[] pixels, int width, int height, double scale, bool bgra = false)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        if (pixels.Length != checked(width * height * 4)) throw new ArgumentException("Expected 4 bytes per pixel without gaps.", nameof(pixels));
        var output = new byte[pixels.Length];
        if (output.Length == 0) return output;
        var input = bgra ? Swap((byte[])pixels.Clone()) : pixels;
        effect.Run(new DrawingPixelEffectContext(input, output, width, height, scale));
        for (var i = 0; i < output.Length; i += 4)
        {
            // Blending premultiplied colors above their alpha would brighten what is behind them.
            var a = output[i + 3];
            if (output[i] > a) output[i] = a;
            if (output[i + 1] > a) output[i + 1] = a;
            if (output[i + 2] > a) output[i + 2] = a;
        }
        return bgra ? Swap(output) : output;
    }

    internal static DrawingImage Apply(DrawingImage source, DrawingPixelEffect effect, double scale)
    {
        var straight = source.PixelsForReadOnlyUse; var pixels = new byte[straight.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3] = straight[i + 3];
            for (var c = i; c < i + 3; c++) pixels[c] = (byte)((straight[c] * a + 127) / 255);
        }
        var output = Run(effect, pixels, source.PixelWidth, source.PixelHeight, scale);
        for (var i = 0; i < output.Length; i += 4)
        {
            int a = output[i + 3]; if (a is 0 or 255) continue;
            for (var c = i; c < i + 3; c++) output[c] = (byte)Math.Min(255, (output[c] * 255 + a / 2) / a);
        }
        return DrawingImage.FromOwnedRgba32(source.PixelWidth, source.PixelHeight, output);
    }

    private static byte[] Swap(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        return pixels;
    }
}
