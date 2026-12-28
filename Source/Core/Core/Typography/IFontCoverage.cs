using System.Globalization;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Typography;

public enum FontMatchSource { Requested, ApplicationFallback, PlatformFallback }
public enum FontLookupStatus { Found, Missing, Unavailable }

/// <summary>The glyph index is local to this face and this backend. It is not a shaped cluster.</summary>
public sealed record FontMatch(FontDescriptor Typeface, ushort GlyphIndex, FontMatchSource Source);

/// <summary>Optional scalar coverage on the current drawing session. Use only on the context thread.
/// Missing is a negative result. Unavailable means coverage could not be established reliably.</summary>
public interface IFontCoverage
{
    /// <summary>Queries only the first resolved face. Returns zero on failure. Invalid scalars throw.</summary>
    FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex);
    /// <summary>Checks requested faces, application ranges and platform fallback in that order.</summary>
    FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint,
        out FontMatch? match, CultureInfo? culture = null);
}

public static class FontCoverageExtensions
{
    /// <summary>Returns null when the actual context does not expose scalar coverage.</summary>
    public static IFontCoverage? GetFontCoverage(this IDrawingContext context)
        => (context ?? throw new ArgumentNullException(nameof(context))) as IFontCoverage;
}

/// <summary>Coverage outside a drawing session, for backends whose probe needs no session state.</summary>
internal sealed class ProbeFontCoverage(FontCoverageSearch.Probe probe) : IFontCoverage
{
    public FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
        => FontCoverageSearch.GetGlyph(face, codePoint, out glyphIndex, probe);
    public FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match, CultureInfo? culture = null)
        => FontCoverageSearch.Match(request, codePoint, out match, culture, probe);
}

/// <summary>Applies framework fallback order to a platform glyph probe.</summary>
public static class FontCoverageSearch
{
    /// <summary>Creates a font coverage service backed by the supplied scalar probe.</summary>
    public static IFontCoverage Create(Probe probe) => new ProbeFontCoverage(probe);
    /// <summary>Looks up a Unicode scalar and returns the glyph index and actual font face.</summary>
    public delegate FontLookupStatus Probe(FontDescriptor face, int scalar, CultureInfo? platformCulture,
        out ushort index, out FontDescriptor actual);

    private static void Validate(FontDescriptor descriptor, int codePoint)
    {
        if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
        if (codePoint is < 0 or > 0x10ffff or >= 0xd800 and <= 0xdfff)
            throw new ArgumentOutOfRangeException(nameof(codePoint));
    }

    private static IEnumerable<FontDescriptor> Faces(FontDescriptor request, FontFamily family)
    {
        family = FontFamilyResolver.ResolveFamily(family);
        if (family.IsSystem) yield return request.WithFamily(family);
        foreach (var source in family.Sources)
            yield return request.WithFamily(family.SingleSource(source));
    }

    internal static FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort index, Probe probe)
    {
        Validate(face, codePoint);
        var status = probe(Faces(face, face.Family).First(), codePoint, null, out index, out _);
        if (status != FontLookupStatus.Found) index = 0;
        return status == FontLookupStatus.Found && index == 0 ? FontLookupStatus.Missing : status;
    }

    internal static FontLookupStatus Match(FontDescriptor request, int codePoint, out FontMatch? match,
        CultureInfo? culture, Probe probe)
    {
        Validate(request, codePoint);
        match = null;
        var checkedFaces = new HashSet<FontFamily>();
        foreach (var family in new[] { request.Family }.Concat(FontFamilyResolver.Fallbacks(codePoint)))
        {
            var source = ReferenceEquals(family, request.Family) ? FontMatchSource.Requested : FontMatchSource.ApplicationFallback;
            foreach (var face in Faces(request, family))
            {
                if (!checkedFaces.Add(face.Family)) continue;
                var status = probe(face, codePoint, null, out var glyph, out var actual);
                if (status == FontLookupStatus.Unavailable) return status;
                if (status != FontLookupStatus.Found || glyph == 0) continue;
                match = new FontMatch(actual, glyph, source);
                return FontLookupStatus.Found;
            }
        }
        var platform = probe(request, codePoint, culture ?? CultureInfo.CurrentUICulture, out var index, out var resolved);
        if (platform != FontLookupStatus.Found) return platform;
        if (index == 0) return FontLookupStatus.Missing;
        match = new FontMatch(resolved, index, FontMatchSource.PlatformFallback);
        return FontLookupStatus.Found;
    }
}
