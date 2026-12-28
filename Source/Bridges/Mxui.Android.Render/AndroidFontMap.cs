using System.Buffers.Binary;
using System.Text;

namespace MicroSugar.Mxui.Android.Rendering;

// Read the nominal mapping, not a shaped run (which may substitute glyphs or change faces).
internal sealed class AndroidFontMap
{
    private readonly byte[] _map;
    public string? Family { get; }

    public AndroidFontMap(Stream file, int face)
    {
        Span<byte> header = stackalloc byte[12];
        file.ReadExactly(header);
        if (U32(header, 0) == 0x74746366) // ttcf
        {
            if ((uint)face >= U32(header, 8)) throw new InvalidDataException();
            file.Position = 12 + 4L * face;
            file.ReadExactly(header[..4]);
            file.Position = U32(header, 0);
            file.ReadExactly(header);
        }
        else if (face != 0) throw new InvalidDataException();
        int count = U16(header, 4);
        if (count > 4096) throw new InvalidDataException();
        Span<byte> record = stackalloc byte[16];
        byte[]? cmap = null;
        for (int i = 0; i < count; i++)
        {
            file.ReadExactly(record);
            var tag = U32(record, 0);
            if (tag is not (0x636d6170 or 0x6e616d65)) continue; // cmap, name
            long next = file.Position;
            file.Position = U32(record, 8);
            var size = U32(record, 12);
            if (size > 4 * 1024 * 1024 || size > file.Length - file.Position) throw new InvalidDataException();
            var table = new byte[size];
            file.ReadExactly(table);
            file.Position = next;
            if (tag == 0x636d6170) cmap = table;
            else Family = ReadName(table);
        }
        _map = SelectUnicode(cmap ?? throw new InvalidDataException());
    }

    private static ushort U16(ReadOnlySpan<byte> data, int i) => BinaryPrimitives.ReadUInt16BigEndian(data[i..]);
    private static uint U32(ReadOnlySpan<byte> data, int i) => BinaryPrimitives.ReadUInt32BigEndian(data[i..]);

    private static string? ReadName(ReadOnlySpan<byte> table)
    {
        for (int i = 0; i < U16(table, 2); i++)
        {
            int p = 6 + 12 * i;
            if (U16(table, p) is not (0 or 3) || U16(table, p + 6) != 1) continue;
            return Encoding.BigEndianUnicode.GetString(table.Slice(U16(table, 4) + U16(table, p + 10), U16(table, p + 8)));
        }
        return null;
    }

    private static byte[] SelectUnicode(ReadOnlySpan<byte> table)
    {
        ReadOnlySpan<byte> bmp = default;
        for (int i = 0; i < U16(table, 2); i++)
        {
            int p = 4 + 8 * i;
            if (U16(table, p) != 0 && !(U16(table, p) == 3 && U16(table, p + 2) is 1 or 10)) continue;
            var sub = table[checked((int)U32(table, p + 4))..];
            if (U16(sub, 0) == 12) return sub[..checked((int)U32(sub, 4))].ToArray();
            if (U16(sub, 0) == 4) bmp = sub[..U16(sub, 2)];
        }
        if (bmp.IsEmpty) throw new InvalidDataException();
        return bmp.ToArray();
    }

    internal ushort Glyph(int scalar)
    {
        var data = _map;
        bool groups = U16(data, 0) == 12;
        int n = groups ? checked((int)U32(data, 12)) : U16(data, 6) / 2;
        if (n > data.Length / (groups ? 12 : 8)) throw new InvalidDataException();
        int lo = 0, hi = n;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            uint end = groups ? U32(data, 20 + mid * 12) : U16(data, 14 + mid * 2);
            if (scalar > end) lo = mid + 1;
            else hi = mid;
        }
        if (lo == n) return 0;
        if (groups)
        {
            int p = 16 + lo * 12;
            uint start = U32(data, p);
            return scalar < start ? (ushort)0 : checked((ushort)(U32(data, p + 8) + scalar - start));
        }
        int pos = 16 + n * 2 + lo * 2;
        int offset = scalar - U16(data, pos);
        if (offset < 0) return 0;
        int delta = U16(data, pos + n * 2);
        pos += n * 4;
        int distance = U16(data, pos);
        int index = distance == 0 ? scalar : U16(data, pos + distance + offset * 2);
        return distance != 0 && index == 0 ? (ushort)0 : unchecked((ushort)(index + delta));
    }
}
