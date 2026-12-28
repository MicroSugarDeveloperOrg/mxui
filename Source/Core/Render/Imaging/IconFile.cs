namespace MicroSugar.Mxui.Rendering;

/// <summary>An icon or cursor file holds the same picture in several sizes; only the largest and deepest one is decoded.</summary>
internal static class IconFile
{
    /// <summary>Returns the chosen picture as a file of its own, or null when the directory is damaged.</summary>
    internal static byte[]? SelectLargest(byte[] data)
    {
        if (data.Length < 6) return null;
        var count = EncodedImageHeader.Little16(data, 4); var best = -1; var bestArea = 0; var bestDepth = 0;
        for (var index = 0; index < count && 6 + (index + 1) * 16 <= data.Length; index++)
        {
            var entry = 6 + index * 16; var start = EncodedImageHeader.Little32(data, entry + 12); var length = EncodedImageHeader.Little32(data, entry + 8);
            if (start < 0 || length < 16 || start > data.Length || length > data.Length - start) continue;
            var (width, height, depth) = Describe(data, entry, start);
            var area = width * height;
            if (area < bestArea || area == bestArea && depth <= bestDepth) continue;
            best = entry; bestArea = area; bestDepth = depth;
        }
        if (best < 0) return null;
        var from = EncodedImageHeader.Little32(data, best + 12); var size = EncodedImageHeader.Little32(data, best + 8);
        if (IsPng(data, from)) { var png = new byte[size]; Buffer.BlockCopy(data, from, png, 0, size); return png; }
        var icon = new byte[22 + size];
        icon[2] = 1; icon[4] = 1; // one icon; a cursor stores its hotspot where an icon has planes and depth
        Buffer.BlockCopy(data, best, icon, 6, 4);
        icon[10] = 1; icon[12] = (byte)bestDepth;
        for (var index = 0; index < 4; index++) icon[14 + index] = (byte)(size >> index * 8);
        icon[18] = 22;
        Buffer.BlockCopy(data, from, icon, 22, size);
        return icon;
    }

    private static bool IsPng(byte[] data, int at) => EncodedImageHeader.Matches(data, at, 0x89, 'P', 'N', 'G');

    // The picture knows its size and depth; a directory entry may leave them out.
    private static (int Width, int Height, int Depth) Describe(byte[] data, int entry, int start)
    {
        var width = data[entry] == 0 ? 256 : data[entry]; var height = data[entry + 1] == 0 ? 256 : data[entry + 1];
        return (width, height, IsPng(data, start) ? 33 : EncodedImageHeader.Little16(data, start + 14));
    }
}
