using static MicroSugar.Mxui.Rendering.EncodedImageHeader;

namespace MicroSugar.Mxui.Rendering;

internal enum AnimatedFrameDisposal { None, Background, Previous }

internal sealed class AnimatedImageFrame(int x, int y, int width, int height, TimeSpan duration, bool blend, AnimatedFrameDisposal disposal, Func<byte[]> encode)
{
    internal int X { get; } = x;
    internal int Y { get; } = y;
    internal int Width { get; } = width;
    internal int Height { get; } = height;
    internal TimeSpan Duration { get; } = duration;
    internal bool Blend { get; } = blend;
    internal AnimatedFrameDisposal Disposal { get; } = disposal;

    /// <summary>This frame alone as a still file that any decoder of the format reads.</summary>
    internal byte[] Encode() => encode();
}

/// <summary>
/// The frames of a GIF or animated WebP file. Systems differ in how much of an animation they expose, so the file is taken
/// apart here and every frame goes to the system's still image decoder.
/// </summary>
internal sealed class AnimatedImageFile
{
    internal int Width { get; private set; }
    internal int Height { get; private set; }

    /// <summary>How often the animation plays; 0 repeats without end.</summary>
    internal int PlayCount { get; private set; } = 1;
    internal IReadOnlyList<AnimatedImageFrame> Frames => _frames;
    private readonly List<AnimatedImageFrame> _frames = new();

    /// <summary>Null when the file has no usable frame. A truncated file keeps its complete frames.</summary>
    internal static AnimatedImageFile? Read(byte[] data, in EncodedImageHeader header)
    {
        if (header.Width == 0 || header.Height == 0) return null;
        var file = new AnimatedImageFile { Width = header.Width, Height = header.Height };
        if (header.Format == EncodedImageFormat.Gif) file.ReadGif(data);
        else if (header is { Format: EncodedImageFormat.WebP, IsAnimated: true }) file.ReadWebP(data);
        return file._frames.Count == 0 ? null : file;
    }

    // Browsers show frames that ask for 10 ms or less for 100 ms; animations are authored against that.
    private static TimeSpan Duration(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds <= 10 ? 100 : milliseconds);

    private void ReadGif(byte[] data)
    {
        if (data.Length < 13) return;
        var at = 13; var global = (Start: 0, Size: 0);
        if ((data[10] & 0x80) != 0) { global = (at, 3 << (data[10] & 7) + 1); at += global.Size; }
        var control = (Delay: 0, Disposal: AnimatedFrameDisposal.None, Transparent: -1);
        while (at < data.Length)
        {
            var block = data[at++];
            if (block == 0x21 && at < data.Length)
            {
                var label = data[at++];
                if (label == 0xf9 && at + 5 <= data.Length && data[at] == 4)
                {
                    var flags = data[at + 1];
                    control = (Little16(data, at + 2) * 10, (flags >> 2 & 7) switch { 2 => AnimatedFrameDisposal.Background, 3 => AnimatedFrameDisposal.Previous, _ => AnimatedFrameDisposal.None },
                        (flags & 1) != 0 ? data[at + 4] : -1);
                }
                else if (label == 0xff && at + 16 <= data.Length && data[at] == 11 && data[at + 12] == 3 && data[at + 13] == 1 &&
                         (Matches(data, at + 1, 'N', 'E', 'T', 'S', 'C', 'A', 'P', 'E') || Matches(data, at + 1, 'A', 'N', 'I', 'M', 'E', 'X', 'T', 'S')))
                    PlayCount = Little16(data, at + 14) is > 0 and var repeats ? repeats + 1 : 0;
                if (!SkipBlocks(data, ref at)) return;
                continue;
            }
            if (block != 0x2c || at + 9 > data.Length) return; // the trailer, or damage
            int x = Little16(data, at), y = Little16(data, at + 2), width = Little16(data, at + 4), height = Little16(data, at + 6);
            var packed = data[at + 8]; at += 9;
            var palette = global;
            if ((packed & 0x80) != 0) { palette = (at, 3 << (packed & 7) + 1); at += palette.Size; }
            var start = at++; // the minimum code size
            if (at > data.Length || !SkipBlocks(data, ref at)) return;
            var end = at; var frame = control; control = (0, AnimatedFrameDisposal.None, -1);
            if (width == 0 || height == 0 || palette.Size == 0) continue;
            _frames.Add(new(x, y, width, height, Duration(frame.Delay), true, frame.Disposal,
                () => GifFrame(data, width, height, palette, packed, frame.Transparent, start, end)));
        }
    }

    private static bool SkipBlocks(byte[] data, ref int at)
    {
        while (at < data.Length)
        {
            var length = data[at++];
            if (length == 0) return true;
            at += length;
        }
        return false;
    }

    private static byte[] GifFrame(byte[] data, int width, int height, (int Start, int Size) palette, int packed, int transparent, int start, int end)
    {
        var bits = 0; while (3 << bits + 1 < palette.Size) bits++;
        using var output = new MemoryStream(40 + palette.Size + end - start);
        Write(output, 'G', 'I', 'F', '8', '9', 'a', width & 255, width >> 8, height & 255, height >> 8, 0, 0, 0);
        if (transparent >= 0) Write(output, 0x21, 0xf9, 4, 1, 0, 0, transparent, 0);
        Write(output, 0x2c, 0, 0, 0, 0, width & 255, width >> 8, height & 255, height >> 8, 0x80 | packed & 0x40 | bits);
        output.Write(data, palette.Start, palette.Size); output.Write(data, start, end - start);
        Write(output, 0x3b);
        return output.ToArray();
    }

    private void ReadWebP(byte[] data)
    {
        foreach (var (tag, start, length) in RiffChunks(data, 12))
        {
            if (tag == Tag('A', 'N', 'I', 'M') && length >= 6) PlayCount = Little16(data, start + 4);
            if (tag != Tag('A', 'N', 'M', 'F') || length < 24) continue;
            int x = Little24(data, start) * 2, y = Little24(data, start + 3) * 2, width = Little24(data, start + 6) + 1, height = Little24(data, start + 9) + 1;
            var flags = data[start + 15]; var end = start + length;
            _frames.Add(new(x, y, width, height, Duration(Little24(data, start + 12)), (flags & 2) == 0,
                (flags & 1) != 0 ? AnimatedFrameDisposal.Background : AnimatedFrameDisposal.None, () => WebPFrame(data, width, height, start + 16, end)));
        }
    }

    private static byte[] WebPFrame(byte[] data, int width, int height, int start, int end)
    {
        using var output = new MemoryStream(end - start + 32);
        Write(output, 'R', 'I', 'F', 'F', 0, 0, 0, 0, 'W', 'E', 'B', 'P');
        // Separate alpha is only allowed in the extended layout.
        if (Matches(data, start, 'A', 'L', 'P', 'H'))
            Write(output, 'V', 'P', '8', 'X', 10, 0, 0, 0, 0x10, 0, 0, 0, width - 1 & 255, width - 1 >> 8 & 255, width - 1 >> 16, height - 1 & 255, height - 1 >> 8 & 255, height - 1 >> 16);
        foreach (var (tag, from, length) in RiffChunks(data, start, end))
        {
            if (tag != Tag('A', 'L', 'P', 'H') && tag != Tag('V', 'P', '8', ' ') && tag != Tag('V', 'P', '8', 'L')) continue;
            output.Write(data, from - 8, 8 + length); if ((length & 1) != 0) output.WriteByte(0);
        }
        var file = output.ToArray(); var size = file.Length - 8;
        for (var index = 0; index < 4; index++) file[4 + index] = (byte)(size >> index * 8);
        return file;
    }

    private static void Write(Stream output, params int[] bytes) { foreach (var value in bytes) output.WriteByte((byte)value); }
}

/// <summary>Builds the complete pictures of an animation from its frames, in order.</summary>
internal sealed class AnimatedImageCanvas(int width, int height)
{
    private readonly byte[] _pixels = new byte[checked(width * height * 4)];
    private AnimatedImageFrame? _previous;
    private byte[]? _restore;

    /// <summary>Draws the next frame. The returned rows are valid until the next call.</summary>
    internal byte[] Draw(AnimatedImageFrame frame, PlatformImagePixels pixels)
    {
        if (pixels.Width != frame.Width || pixels.Height != frame.Height) throw new InvalidDataException("An animation frame has an unexpected size.");
        if (_previous is { Disposal: AnimatedFrameDisposal.Background } cleared) Clear(cleared);
        else if (_previous is { Disposal: AnimatedFrameDisposal.Previous } && _restore is not null) Buffer.BlockCopy(_restore, 0, _pixels, 0, _pixels.Length);
        if (frame.Disposal == AnimatedFrameDisposal.Previous) Buffer.BlockCopy(_pixels, 0, _restore ??= new byte[_pixels.Length], 0, _pixels.Length);
        _previous = frame;
        var columns = Math.Min(frame.Width, width - frame.X); var rows = Math.Min(frame.Height, height - frame.Y);
        for (var row = 0; row < rows && columns > 0; row++)
        {
            var from = row * frame.Width * 4; var to = ((row + frame.Y) * width + frame.X) * 4;
            if (!frame.Blend) { Buffer.BlockCopy(pixels.Rgba, from, _pixels, to, columns * 4); continue; }
            for (var column = 0; column < columns; column++, from += 4, to += 4) Over(pixels.Rgba, from, to);
        }
        return _pixels;
    }

    private void Clear(AnimatedImageFrame frame)
    {
        var columns = Math.Min(frame.Width, width - frame.X); if (columns <= 0) return;
        for (var row = frame.Y; row < Math.Min(height, frame.Y + frame.Height); row++) Array.Clear(_pixels, (row * width + frame.X) * 4, columns * 4);
    }

    // The straight-alpha integer blend of the WebP reference decoder.
    private void Over(byte[] source, int from, int to)
    {
        int alpha = source[from + 3];
        if (alpha == 0) return;
        int under = _pixels[to + 3];
        if (alpha == 255 || under == 0) { Buffer.BlockCopy(source, from, _pixels, to, 4); return; }
        var weight = under * (256 - alpha) >> 8; var total = alpha + weight; var scale = (1u << 24) / (uint)total;
        for (var channel = 0; channel < 3; channel++)
            _pixels[to + channel] = (byte)((uint)(source[from + channel] * alpha + _pixels[to + channel] * weight) * scale >> 24);
        _pixels[to + 3] = (byte)total;
    }
}
