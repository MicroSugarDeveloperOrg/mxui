namespace MicroSugar.Mxui;

/// <summary>剪贴板的 CF_DIB：没有文件头的 BMP，几乎所有程序都认识。</summary>
internal static class ClipboardDib
{
    internal const int Header = 40;

    /// <summary>32 位、不带颜色掩码、自下而上：兼容性最好的一种。</summary>
    internal static byte[] Encode(ClipboardImage image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        var dib = new byte[checked(Header + width * height * 4)];
        BitConverter.TryWriteBytes(dib.AsSpan(0), Header);
        BitConverter.TryWriteBytes(dib.AsSpan(4), width);
        BitConverter.TryWriteBytes(dib.AsSpan(8), height);
        BitConverter.TryWriteBytes(dib.AsSpan(12), (short)1);
        BitConverter.TryWriteBytes(dib.AsSpan(14), (short)32);
        BitConverter.TryWriteBytes(dib.AsSpan(20), width * height * 4);
        var source = image.Rgba32;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var from = (y * width + x) * 4;
                var to = Header + ((height - 1 - y) * width + x) * 4;
                dib[to] = source[from + 2]; dib[to + 1] = source[from + 1]; dib[to + 2] = source[from]; dib[to + 3] = source[from + 3];
            }
        return dib;
    }
}
