using System.Buffers.Binary;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IMeasureCapability{TRequest}"/> for <see cref="ImageSource"/>.
/// Parses common raster headers (PNG, GIF, BMP, JPEG, WebP) in pure AOT/trim-safe C#
/// and converts physical pixel dimensions to logical vp using the active window density.
/// Synchronous and non-throwing: returns <see cref="Size.Zero"/> when decoding fails.
/// </summary>
public sealed class OhosImageMeasurer : IMeasureCapability<ImageSource>
{
    private readonly Func<ImageSource, Size>? _measureOverride;

    public OhosImageMeasurer() : this(null) { }

    internal OhosImageMeasurer(Func<ImageSource, Size>? measureOverride)
    {
        _measureOverride = measureOverride;
    }

    public bool IsSupported => true;

    public Size Measure(ImageSource source)
    {
        if (source is null)
            return Size.Zero;

        try
        {
            if (_measureOverride is not null)
                return _measureOverride(source);

            if (!TryGetPixelDimensions(source, out int widthPx, out int heightPx) || widthPx <= 0 || heightPx <= 0)
                return Size.Zero;

            double density = HarmonyOSContext.Windows.Primary?.Density is > 0 and var d ? d : 1.0;
            return new Size(widthPx / density, heightPx / density);
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return Size.Zero;
        }
    }

    internal static bool TryGetPixelDimensions(ImageSource source, out int widthPx, out int heightPx)
    {
        widthPx = 0;
        heightPx = 0;

        // The control that shows the same stream shares the bytes that are read here.
        if (new NativeImageInput(source).Bytes is { } bytes) return TryParseHeader(bytes, out widthPx, out heightPx);
        using var stream = OhosImageData.Open(source);
        return TryParseStream(stream, out widthPx, out heightPx);
    }

    private static bool TryParseStream(Stream stream, out int widthPx, out int heightPx)
    {
        widthPx = 0;
        heightPx = 0;

        // Read up to 64 KiB for header parsing (covers PNG/GIF/BMP/WebP and JPEG SOF segments).
        byte[] buffer = new byte[Math.Min(65536, stream.CanSeek ? (int)Math.Min(65536, Math.Max(0, stream.Length - stream.Position)) : 65536)];
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer, total, buffer.Length - total);
            if (read <= 0) break;
            total += read;
        }
        return TryParseHeader(buffer.AsSpan(0, total), out widthPx, out heightPx);
    }

    internal static bool TryParseHeader(ReadOnlySpan<byte> data, out int widthPx, out int heightPx)
    {
        widthPx = 0;
        heightPx = 0;

        // PNG: 8-byte signature + 4-byte length + "IHDR" + width (BE u32) + height (BE u32)
        if (data.Length >= 24 &&
            data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 &&
            data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A &&
            data[12] == (byte)'I' && data[13] == (byte)'H' && data[14] == (byte)'D' && data[15] == (byte)'R')
        {
            uint w = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(16, 4));
            uint h = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(20, 4));
            if (w > 0 && h > 0 && w <= int.MaxValue && h <= int.MaxValue)
            {
                widthPx = (int)w;
                heightPx = (int)h;
                return true;
            }
            return false;
        }

        // GIF: "GIF87a" / "GIF89a" + width (LE u16) + height (LE u16)
        if (data.Length >= 10 &&
            data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' &&
            data[3] == (byte)'8' && (data[4] == (byte)'7' || data[4] == (byte)'9') && data[5] == (byte)'a')
        {
            widthPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6, 2));
            heightPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8, 2));
            return widthPx > 0 && heightPx > 0;
        }

        // BMP: "BM" + ... + BITMAPINFOHEADER / BITMAPCOREHEADER
        if (data.Length >= 26 && data[0] == (byte)'B' && data[1] == (byte)'M')
        {
            uint dibSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(14, 4));
            if (dibSize == 12 && data.Length >= 22)
            {
                widthPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(18, 2));
                heightPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(20, 2));
                return widthPx > 0 && heightPx > 0;
            }
            if (dibSize >= 40)
            {
                int w = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(18, 4));
                int h = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(22, 4));
                widthPx = Math.Abs(w);
                heightPx = Math.Abs(h);
                return widthPx > 0 && heightPx > 0;
            }
            return false;
        }

        // WebP: "RIFF" ???? "WEBP" followed by VP8X / VP8L / VP8
        if (data.Length >= 30 &&
            data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F' &&
            data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P')
        {
            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'X')
            {
                widthPx = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
                heightPx = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
                return widthPx > 0 && heightPx > 0;
            }
            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'L' && data[20] == 0x2F)
            {
                uint bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
                widthPx = 1 + (int)(bits & 0x3FFF);
                heightPx = 1 + (int)((bits >> 14) & 0x3FFF);
                return widthPx > 0 && heightPx > 0;
            }
            if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)' ' &&
                data[23] == 0x9D && data[24] == 0x01 && data[25] == 0x2A)
            {
                widthPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF;
                heightPx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF;
                return widthPx > 0 && heightPx > 0;
            }
            return false;
        }

        // JPEG: SOI (FF D8) -> scan markers for SOF0..SOF3, SOF5..SOF7, SOF9..SOF11, SOF13..SOF15
        if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8)
        {
            int pos = 2;
            while (pos + 9 < data.Length)
            {
                if (data[pos] != 0xFF)
                {
                    pos++;
                    continue;
                }
                while (pos < data.Length && data[pos] == 0xFF) pos++;
                if (pos >= data.Length) break;

                byte marker = data[pos++];
                if (marker is 0xD8 or 0xD9 or 0x01 || marker is >= 0xD0 and <= 0xD7)
                    continue;
                if (pos + 2 > data.Length) break;

                int length = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2));
                if (length < 2 || pos + length > data.Length) break;

                bool isSof = marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7)
                    or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF);
                if (isSof && pos + 7 <= data.Length)
                {
                    heightPx = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos + 3, 2));
                    widthPx = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos + 5, 2));
                    return widthPx > 0 && heightPx > 0;
                }
                pos += length;
            }
        }

        return false;
    }
}
