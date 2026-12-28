namespace MicroSugar.Mxui.Rendering;

internal enum EncodedImageFormat { Unknown, Png, Jpeg, Gif, WebP, Bmp, Icon, Tiff, Heif, Avif }

/// <summary>What the first bytes of a file say, without decoding pixels. Width and height are 0 when only the system can tell.</summary>
internal readonly struct EncodedImageHeader(EncodedImageFormat format, int width = 0, int height = 0, int orientation = 1, bool animated = false)
{
    internal EncodedImageFormat Format { get; } = format;
    internal int Width { get; } = width;
    internal int Height { get; } = height;

    /// <summary>The EXIF orientation, 1 to 8.</summary>
    internal int Orientation { get; } = orientation;
    internal bool IsAnimated { get; } = animated;
    internal bool SwapsDimensions => Orientation >= 5;

    internal static EncodedImageHeader Read(byte[] data)
    {
        if (Matches(data, 0, 0x89, 'P', 'N', 'G', 13, 10, 26, 10))
            return data.Length >= 24 && Matches(data, 12, 'I', 'H', 'D', 'R') ? Sized(EncodedImageFormat.Png, Big32(data, 16), Big32(data, 20)) : new(EncodedImageFormat.Png);
        if (Matches(data, 0, 0xff, 0xd8)) return Jpeg(data);
        if (Matches(data, 0, 'G', 'I', 'F', '8')) return data.Length >= 10 ? Sized(EncodedImageFormat.Gif, Little16(data, 6), Little16(data, 8)) : new(EncodedImageFormat.Gif);
        if (Matches(data, 0, 'R', 'I', 'F', 'F') && Matches(data, 8, 'W', 'E', 'B', 'P')) return WebP(data);
        if (Matches(data, 0, 'B', 'M'))
        {
            if (data.Length < 26) return new(EncodedImageFormat.Bmp);
            return Little32(data, 14) == 12 ? Sized(EncodedImageFormat.Bmp, Little16(data, 18), Little16(data, 20))
                : Sized(EncodedImageFormat.Bmp, Little32(data, 18), Little32(data, 22) is var height && height == int.MinValue ? 0 : Math.Abs(height));
        }
        if (Matches(data, 0, 0, 0, 1, 0) || Matches(data, 0, 0, 0, 2, 0)) return new(EncodedImageFormat.Icon);
        if (Matches(data, 0, 'I', 'I', 42, 0) || Matches(data, 0, 'M', 'M', 0, 42)) return new(EncodedImageFormat.Tiff);
        if (Matches(data, 4, 'f', 't', 'y', 'p'))
        {
            if (Matches(data, 8, 'a', 'v', 'i')) return new(EncodedImageFormat.Avif);
            if (Matches(data, 8, 'h', 'e') || Matches(data, 8, 'm', 'i', 'f', '1') || Matches(data, 8, 'm', 's', 'f', '1')) return new(EncodedImageFormat.Heif);
        }
        return default;
    }

    private static EncodedImageHeader Sized(EncodedImageFormat format, int width, int height, int orientation = 1, bool animated = false)
        => new(format, Math.Max(0, width), Math.Max(0, height), orientation, animated);

    private static EncodedImageHeader Jpeg(byte[] data)
    {
        var orientation = 1;
        for (var at = 2; at + 4 <= data.Length;)
        {
            if (data[at] != 0xff) break;
            var marker = data[at + 1];
            if (marker == 0xff) { at++; continue; } // fill byte
            if (marker is 0x01 or >= 0xd0 and <= 0xd8) { at += 2; continue; }
            if (marker is 0xd9 or 0xda) break;
            var length = Big16(data, at + 2);
            if (length < 2) break;
            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
                return at + 9 <= data.Length ? Sized(EncodedImageFormat.Jpeg, Big16(data, at + 7), Big16(data, at + 5), orientation) : new(EncodedImageFormat.Jpeg);
            if (marker == 0xe1 && Matches(data, at + 4, 'E', 'x', 'i', 'f', 0, 0))
                orientation = ExifOrientation(data, at + 10, Math.Min(data.Length, at + 2 + length));
            at += 2 + length;
        }
        return new(EncodedImageFormat.Jpeg);
    }

    private static EncodedImageHeader WebP(byte[] data)
    {
        if (Matches(data, 12, 'V', 'P', '8', 'X') && data.Length >= 30)
        {
            var flags = data[20]; var orientation = 1;
            if ((flags & 8) != 0)
                foreach (var (tag, start, length) in RiffChunks(data, 30))
                    if (tag == Tag('E', 'X', 'I', 'F'))
                    {
                        // Some writers keep the JPEG prefix.
                        var body = Matches(data, start, 'E', 'x', 'i', 'f', 0, 0) ? start + 6 : start;
                        orientation = ExifOrientation(data, body, start + length); break;
                    }
            return Sized(EncodedImageFormat.WebP, Little24(data, 24) + 1, Little24(data, 27) + 1, orientation, (flags & 2) != 0);
        }
        if (Matches(data, 12, 'V', 'P', '8', 'L') && data.Length >= 25 && data[20] == 0x2f)
        {
            var bits = (uint)Little32(data, 21);
            return Sized(EncodedImageFormat.WebP, (int)(bits & 0x3fff) + 1, (int)(bits >> 14 & 0x3fff) + 1);
        }
        if (Matches(data, 12, 'V', 'P', '8', ' ') && data.Length >= 30 && Matches(data, 23, 0x9d, 0x01, 0x2a))
            return Sized(EncodedImageFormat.WebP, Little16(data, 26) & 0x3fff, Little16(data, 28) & 0x3fff);
        return new(EncodedImageFormat.WebP);
    }

    /// <summary>Complete chunks from <paramref name="at"/> on; a truncated last chunk is left out.</summary>
    internal static IEnumerable<(uint Tag, int Start, int Length)> RiffChunks(byte[] data, int at, int end = int.MaxValue)
    {
        end = Math.Min(end, data.Length);
        while (at + 8 <= end)
        {
            var length = Little32(data, at + 4);
            if (length < 0 || length > end - at - 8) yield break;
            yield return ((uint)Little32(data, at), at + 8, length);
            at += 8 + length;
            if ((length & 1) != 0) { if (at == int.MaxValue) yield break; at++; }
        }
    }

    internal static uint Tag(char a, char b, char c, char d) => (uint)(a | b << 8 | c << 16 | d << 24);

    private static int ExifOrientation(byte[] data, int start, int end)
    {
        if (start + 8 > end) return 1;
        bool little;
        if (Matches(data, start, 'I', 'I', 42, 0)) little = true; else if (Matches(data, start, 'M', 'M', 0, 42)) little = false; else return 1;
        int U16(int at) => little ? Little16(data, at) : Big16(data, at);
        int U32(int at) => little ? Little32(data, at) : Big32(data, at);
        var offset = U32(start + 4);
        if (offset < 8 || offset > end - start - 2) return 1;
        var directory = start + offset; var count = U16(directory);
        for (var index = 0; index < count; index++)
        {
            var entry = directory + 2 + index * 12;
            if (entry + 12 > end) break;
            if (U16(entry) == 0x0112) return U16(entry + 2) == 3 && U16(entry + 8) is >= 1 and <= 8 and var value ? value : 1;
        }
        return 1;
    }

    internal static bool Matches(byte[] data, int at, params int[] expected)
    {
        if (at < 0 || data.Length - at < expected.Length) return false;
        for (var index = 0; index < expected.Length; index++) if (data[at + index] != expected[index]) return false;
        return true;
    }
    internal static int Little16(byte[] data, int at) => data[at] | data[at + 1] << 8;
    internal static int Little24(byte[] data, int at) => Little16(data, at) | data[at + 2] << 16;
    internal static int Little32(byte[] data, int at) => Little24(data, at) | data[at + 3] << 24;
    private static int Big16(byte[] data, int at) => data[at] << 8 | data[at + 1];
    private static int Big32(byte[] data, int at) => Big16(data, at) << 16 | Big16(data, at + 2);
}
