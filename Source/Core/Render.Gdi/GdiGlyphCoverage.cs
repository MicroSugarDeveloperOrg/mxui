using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.Gdi;

internal sealed class GdiGlyphCoverage
{
    private readonly ulong[] _bits = new ulong[1024];
    private readonly bool _known;
    private static readonly ConcurrentDictionary<(string Family, System.Drawing.FontStyle Style, long Asset), GdiGlyphCoverage> Faces = new();
    private static readonly object ReadLock = new();

    internal static GdiGlyphCoverage For(Font font)
    {
        var face = GdiFontFactory.GetMeasurementFace(font);
        var key = (face.Family, font.Style, face.AssetIdentity);
        if (Faces.TryGetValue(key, out var existing)) return existing;
        lock (ReadLock)
        {
            if (Faces.TryGetValue(key, out existing)) return existing;
            return Faces[key] = new GdiGlyphCoverage(font);
        }
    }

    // GetFontUnicodeRanges describes only the BMP. Keep the supplementary ranges
    // of the selected face's Unicode full-repertoire cmap (OpenType format 12).
    private readonly (uint First, uint Last)[] _ranges = [];
    internal bool Missing(int value) => _known && !Contains(value);
    internal bool Contains(int value)
    {
        if ((uint)value <= 0xffff) return (_bits[value >> 6] & (1UL << (value & 63))) != 0;
        int lo = 0, hi = _ranges.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            var group = _ranges[mid];
            if (value < group.First) hi = mid - 1;
            else if (value > group.Last) lo = mid + 1;
            else return true;
        }
        return false;
    }

    private static (uint, uint)[] SupplementaryRanges(nint dc)
    {
        const uint cmap = 0x70616d63;
        uint size = GetFontData(dc, cmap, 0, null, 0);
        if (size is < 4 or > 16 * 1024 * 1024) return [];
        var bytes = new byte[size];
        if (GetFontData(dc, cmap, 0, bytes, size) != size) return [];
        ushort Word(int pos) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(pos));
        uint DWord(int pos) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(pos));
        var tables = Word(2);
        if (4 + tables * 8 > bytes.Length) return [];
        for (int i = 0; i < tables; i++)
        {
            var record = 4 + i * 8;
            if ((Word(record), Word(record + 2)) is not ((3, 10) or (0, 4))) continue;
            var offset = (int)DWord(record + 4);
            if (offset < 0 || offset > bytes.Length - 16 || Word(offset) != 12) continue;
            uint length = DWord(offset + 4), count = DWord(offset + 12);
            if (length < 16 || length > bytes.Length - offset || count > (length - 16) / 12) continue;
            List<(uint, uint)> ranges = new();
            for (int j = 0; j < count; j++)
            {
                int group = offset + 16 + j * 12;
                uint first = DWord(group), last = DWord(group + 4);
                if (last < 0x10000) continue;
                if (last > 0x10ffff || first > last) return [];
                if (DWord(group + 8) == 0) first++;
                if (first <= last) ranges.Add((first, last));
            }
            return ranges.ToArray();
        }
        return [];
    }

    [DllImport("gdi32.dll")]
    private static extern uint GetFontData(nint dc, uint table, uint offset, [Out] byte[]? buffer, uint size);

    private GdiGlyphCoverage(Font font)
    {
        // PrivateFace also registers the in-memory font with GDI. Select the actual HFONT
        // so that regular/bold and different embedded font generations have distinct coverage.
        var dc = CreateCompatibleDC(0);
        if (dc == 0) return;
        nint face = 0, previous = 0, data = 0;
        try
        {
            face = font.ToHfont();
            previous = SelectObject(dc, face);
            if (previous == 0 || previous == -1) return;
            var bytes = GetFontUnicodeRanges(dc, 0);
            if (bytes < 16 || bytes > 16 + 65536 * 4) return;
            data = Marshal.AllocHGlobal((int)bytes);
            if (GetFontUnicodeRanges(dc, data) != bytes) return;
            var count = Marshal.ReadInt32(data, 12);
            if (count < 0 || count > (bytes - 16) / 4) return;
            for (var i = 0; i < count; i++)
            {
                var first = (ushort)Marshal.ReadInt16(data, 16 + 4 * i);
                var length = (ushort)Marshal.ReadInt16(data, 18 + 4 * i);
                for (int c = first, end = Math.Min(65536, first + length); c < end; c++)
                    _bits[c >> 6] |= 1UL << (c & 63);
            }
            _ranges = SupplementaryRanges(dc);
            _known = true;
        }
        finally
        {
            if (data != 0) Marshal.FreeHGlobal(data);
            if (previous != 0 && previous != -1) SelectObject(dc, previous);
            if (face != 0) DeleteObject(face);
            DeleteDC(dc);
        }
    }

    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern uint GetFontUnicodeRanges(nint dc, nint glyphSet);
}
