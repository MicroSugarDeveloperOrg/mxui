namespace MicroSugar.Mxui.Rendering.Metal;

internal static class MetalPixelUpload
{
    // Premultiply before filtering. Sampling straight RGB and multiplying the
    // interpolated alpha afterward leaks hidden RGB from transparent texels.
    internal static byte[] Premultiply(byte[] rgba)
    {
        if (rgba.Length % 4 != 0) throw new ArgumentException("RGBA pixel data must contain complete pixels.", nameof(rgba));
        var result = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var a = rgba[i + 3]; result[i + 3] = a;
            result[i] = (byte)((rgba[i] * a + 127) / 255);
            result[i + 1] = (byte)((rgba[i + 1] * a + 127) / 255);
            result[i + 2] = (byte)((rgba[i + 2] * a + 127) / 255);
        }
        return result;
    }
}
