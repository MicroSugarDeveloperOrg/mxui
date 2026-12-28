namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// CPU fallback for desktop backends without a native perspective path (GDI+, Cairo): each destination pixel maps back
/// through the layer-to-device homography and samples the captured layer bilinearly (transparent outside, so edges stay
/// antialiased). Pixels are 4 bytes premultiplied in any channel order. Rows advance incrementally in homogeneous
/// coordinates: one division and one bilinear tap per pixel. Platforms with native or GPU perspective never use it.
/// </summary>
public static class DrawingProjectiveResampler
{
    /// <summary>Integer device bounds of a projected <paramref name="width"/>×<paramref name="height"/> layer within the
    /// surface; false when nothing is visible.</summary>
    public static bool TryGetBounds(DrawingProjectiveTransform layerToDevice, int width, int height, int surfaceWidth, int surfaceHeight,
        out DrawingEffectLayerBounds bounds)
    {
        bounds = default;
        var area = layerToDevice.TryTransformBounds(new Rect(0, 0, width, height), out var projected) ? projected : new Rect(0, 0, surfaceWidth, surfaceHeight);
        var left = Math.Max(0, (int)Math.Floor(Math.Max(area.Left, -1e9))); var top = Math.Max(0, (int)Math.Floor(Math.Max(area.Top, -1e9)));
        var right = Math.Min(surfaceWidth, (int)Math.Ceiling(Math.Min(area.Right, 1e9))); var bottom = Math.Min(surfaceHeight, (int)Math.Ceiling(Math.Min(area.Bottom, 1e9)));
        if (right <= left || bottom <= top) return false;
        bounds = new DrawingEffectLayerBounds(left, top, right - left, bottom - top);
        return true;
    }

    /// <summary>Writes the projected layer into <paramref name="destination"/> (the device rectangle <paramref name="area"/>,
    /// cleared by the caller). <paramref name="layerToDevice"/> maps layer pixel coordinates to device pixels.</summary>
    public static void Resample(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, int sourceStride,
        DrawingProjectiveTransform layerToDevice, Span<byte> destination, DrawingEffectLayerBounds area, int destinationStride)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0 || !layerToDevice.TryInvert(out var inverse)) return;
        if (source.Length < (sourceHeight - 1) * sourceStride + sourceWidth * 4) throw new ArgumentException("Source is smaller than its dimensions.", nameof(source));
        if (destination.Length < (area.Height - 1) * destinationStride + area.Width * 4) throw new ArgumentException("Destination is smaller than the area.", nameof(destination));
        for (var row = 0; row < area.Height; row++)
        {
            double deviceX = area.X + .5, deviceY = area.Y + row + .5;
            double qx = inverse.M11 * deviceX + inverse.M21 * deviceY + inverse.M31;
            double qy = inverse.M12 * deviceX + inverse.M22 * deviceY + inverse.M32;
            double qw = inverse.M13 * deviceX + inverse.M23 * deviceY + inverse.M33;
            var line = destination.Slice(row * destinationStride, area.Width * 4);
            for (var column = 0; column < area.Width; column++, qx += inverse.M11, qy += inverse.M12, qw += inverse.M13)
            {
                if (qw == 0) continue;
                double sx = qx / qw, sy = qy / qw;
                if (layerToDevice.M13 * sx + layerToDevice.M23 * sy + layerToDevice.M33 <= DrawingProjectiveTransform.MinimumW) continue;
                double fx = sx - .5, fy = sy - .5;
                if (!(fx > -1 && fy > -1 && fx < sourceWidth && fy < sourceHeight)) continue;
                int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
                double ax = fx - x0, ay = fy - y0;
                double w00 = (1 - ax) * (1 - ay), w10 = ax * (1 - ay), w01 = (1 - ax) * ay, w11 = ax * ay;
                var target = column * 4;
                for (var channel = 0; channel < 4; channel++)
                {
                    var value = w00 * Tap(source, sourceWidth, sourceHeight, sourceStride, x0, y0, channel) +
                                w10 * Tap(source, sourceWidth, sourceHeight, sourceStride, x0 + 1, y0, channel) +
                                w01 * Tap(source, sourceWidth, sourceHeight, sourceStride, x0, y0 + 1, channel) +
                                w11 * Tap(source, sourceWidth, sourceHeight, sourceStride, x0 + 1, y0 + 1, channel);
                    line[target + channel] = (byte)Math.Min(255, (int)(value + .5));
                }
            }
        }
    }

    private static int Tap(ReadOnlySpan<byte> source, int width, int height, int stride, int x, int y, int channel)
        => (uint)x < (uint)width && (uint)y < (uint)height ? source[y * stride + x * 4 + channel] : 0;
}
