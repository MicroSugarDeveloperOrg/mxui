using System.Drawing;
using System.Text;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering.Gdi;

internal sealed class GdiFontFallback : IDisposable
{
    internal readonly record struct Face(string Name, FontAsset? Asset = null);
    private sealed record Entry(Face Face, Font Font, GdiGlyphCoverage Coverage, float Ascent, float Descent);
    private readonly Font _primary;
    private readonly TextLayoutRequest _request;
    private GdiGlyphCoverage? _coverage;
    private List<Entry>? _entries;
    private Dictionary<int, int>? _slots;
    private HashSet<Face>? _unavailable;

    internal GdiFontFallback(Font primary, TextLayoutRequest request)
        => (_primary, _request) = (primary, request);
    internal static GdiFontFallback? ForText(Font primary, TextLayoutRequest request)
    {
        var text = request.Text;
        var appFallback = FontRegistry.Current.Fallbacks.Count != 0 ||
            FontFamilyResolver.ResolveFamily(request.Style.Family).Sources.Count > 1;
        var checkCoverage = appFallback;
        // All script ranges supported by PlatformFamily start at or above Hangul Jamo.
        // Isolates require directional runs even when no character changes face.
        foreach (char c in text)
        {
            if (c is >= '\u2066' and <= '\u2069')
                return new GdiFontFallback(primary, request);
            if (c >= '\u1100')
                checkCoverage = true;
        }
        if (text.Length == 0 || !checkCoverage) return null;
        var coverage = GdiGlyphCoverage.For(primary);
        foreach (var rune in text.EnumerateRunes())
        {
            int c = rune.Value;
            if (coverage.Missing(c) && CanSelectFont(c) &&
                (appFallback || PlatformFamily(c, request.Language ?? "en-US") is not null))
                return new GdiFontFallback(primary, request) { _coverage = coverage };
        }
        return null;
    }

    internal Font FontAt(int slot) => slot == 0 ? _primary : _entries![slot - 1].Font;
    internal (float Ascent, float Descent) CellAt(int slot)
    {
        var entry = _entries![slot - 1];
        return (entry.Ascent, entry.Descent);
    }
    internal bool HasFaces => _entries is { Count: > 0 };
    internal Face[] Faces => _entries?.Select(e => e.Face).ToArray() ?? [];
    internal void Restore(Face[] faces)
    {
        foreach (var face in faces)
            if (Load(face) == 0) throw new InvalidOperationException($"Cached font {face.Name} is no longer available.");
    }

    internal bool NeedsRuns(string text)
    {
        foreach (var rune in text.EnumerateRunes()) if (Slot(rune.Value) != 0) return true;
        return false;
    }

    private static bool CanSelectFont(int c) => Rune.IsValid(c) && c is not (>= 0xfe00 and <= 0xfe0f or >= 0xe0100 and <= 0xe01ef)
        && Rune.GetUnicodeCategory(new Rune(c)) is not (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format);

    internal int Slot(string text, int start) => Rune.TryGetRuneAt(text, start, out var rune) ? Slot(rune.Value) : 0;

    private int Slot(int c)
    {
        if (!CanSelectFont(c))
            return 0;
        _coverage ??= GdiGlyphCoverage.For(_primary);
        if (!_coverage.Missing(c)) return 0;
        _slots ??= new();
        if (_slots.TryGetValue(c, out var existing)) return existing;
        var slot = Resolve(c);
        _slots.Add(c, slot);
        return slot;
    }

    private int Resolve(int c)
    {
        if (FontFamilyResolver.ResolveFamily(_request.Style.Family).Sources.Count > 1)
        {
            foreach (var (source, asset) in FontFamilyResolver.Candidates(_request.Style).Skip(1))
            {
                int slot = Load(new Face(source.Identifier, asset));
                if (slot > 0 && _entries![slot - 1].Coverage.Contains(c)) return slot;
            }
        }
        foreach (var family in FontFamilyResolver.Fallbacks(c))
        {
            foreach (var (source, asset) in FontFamilyResolver.Candidates(_request.Style.WithFamily(family)))
            {
                int slot = Load(new Face(source.Identifier, asset));
                if (slot > 0 && _entries![slot - 1].Coverage.Contains(c)) return slot;
            }
        }
        var name = PlatformFamily(c, _request.Language ?? "en-US");
        if (name is null) return 0;
        var mapped = Load(new Face(name));
        return mapped > 0 && _entries![mapped - 1].Coverage.Contains(c) ? mapped : 0;
    }

    private int Load(Face face)
    {
        if (_entries is not null)
            for (int i = 0; i < _entries.Count; i++)
                if (_entries[i].Face == face) return i + 1;
        if (_unavailable?.Contains(face) == true) return 0;
        var font = GdiFontFactory.TryCreateFace(face.Name, face.Asset, _primary.Size, _primary.Style, _primary.Unit);
        if (font is null)
        {
            (_unavailable ??= new()).Add(face);
            return 0;
        }
        try
        {
            var family = font.FontFamily;
            var scale = font.Size / family.GetEmHeight(font.Style);
            (_entries ??= new()).Add(new Entry(face, font, GdiGlyphCoverage.For(font),
                family.GetCellAscent(font.Style) * scale, family.GetCellDescent(font.Style) * scale));
        }
        catch { font.Dispose(); throw; }
        return _entries.Count;
    }

    private static string? PlatformFamily(int c, string language)
    {
        if (c is >= 0x1f000 and <= 0x1faff or >= 0x2600 and <= 0x27bf) return "Segoe UI Emoji";
        // Explicit language families verified against DirectWrite glyph runs on en-US Windows.
        // Default Han uses simplified Chinese by application policy, even when DirectWrite
        // would split an untagged sentence between Japanese and Traditional Chinese faces.
        if (c is >= '\u3040' and <= '\u30ff' or >= '\u31f0' and <= '\u31ff' or >= '\uff66' and <= '\uff9f') return "Yu Gothic UI";
        if (c is >= '\u1100' and <= '\u11ff' or >= '\u3130' and <= '\u318f' or >= '\ua960' and <= '\ua97f' or >= '\uac00' and <= '\ud7ff' or >= '\uffa0' and <= '\uffdc') return "Malgun Gothic";
        if (c is >= '\u3100' and <= '\u312f' or >= '\u31a0' and <= '\u31bf') return "Microsoft JhengHei UI";
        if (c is not (>= '\u2e80' and <= '\u303f' or >= '\u31c0' and <= '\u31ef' or >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff' or >= '\uff01' and <= '\uff60')) return null;
        if (Tag(language, "ja")) return "Yu Gothic UI";
        if (Tag(language, "ko")) return "Malgun Gothic";
        if (Tag(language, "zh-Hant") || Tag(language, "zh-TW") || Tag(language, "zh-HK") || Tag(language, "zh-MO")) return "Microsoft JhengHei UI";
        return "Microsoft YaHei UI";
    }
    private static bool Tag(string language, string prefix) => language.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        (language.Length == prefix.Length || language[prefix.Length] == '-');

    public void Dispose()
    {
        if (_entries is not null) foreach (var entry in _entries) entry.Font.Dispose();
    }
}
