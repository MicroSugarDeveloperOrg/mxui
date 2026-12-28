using System.Globalization;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Android.Rendering;

internal sealed partial class AndroidDrawingSession : IFontCoverage
{
    internal static readonly IFontCoverage DetachedCoverage = new ProbeFontCoverage(ProbeGlyph);

    public FontLookupStatus GetGlyph(FontDescriptor face, int codePoint, out ushort glyphIndex)
    {
        CheckAccess();
        return FontCoverageSearch.GetGlyph(face, codePoint, out glyphIndex, ProbeGlyph);
    }

    public FontLookupStatus MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match, CultureInfo? culture = null)
    {
        CheckAccess();
        return FontCoverageSearch.Match(request, codePoint, out match, culture, ProbeGlyph);
    }

    private static FontLookupStatus ProbeGlyph(FontDescriptor face, int scalar, CultureInfo? culture,
        out ushort glyph, out FontDescriptor actual)
    {
        glyph = 0;
        actual = face;
        try
        {
            AndroidFontMap map;
            var (source, asset) = FontFamilyResolver.Candidates(face).FirstOrDefault();
            if (culture is null && asset is not null)
            {
                using var stream = asset.OpenRead();
                map = new AndroidFontMap(stream, 0);
            }
            else
            {
                string family = "sans-serif";
                if (culture is null && !face.Family.IsSystem)
                {
                    if (source.Identifier is null || !AndroidFonts.IsInstalled(source.Identifier)) return FontLookupStatus.Missing;
                    family = source.Identifier;
                }
                if (!OperatingSystem.IsAndroidVersionAtLeast(29)) return FontLookupStatus.Unavailable;
                // Select the primary face independently of the queried character. Only the
                // platform fallback pass asks Minikin to choose a face covering that scalar.
                map = MatchSystemFont(family, face, culture, scalar);
            }
            var index = map.Glyph(scalar);
            if (index == 0) return FontLookupStatus.Missing;
            if (culture is not null || face.Family.IsSystem)
            {
                if (string.IsNullOrWhiteSpace(map.Family)) return FontLookupStatus.Unavailable;
                actual = face.WithFamily(FontFamily.Installed(map.Family));
            }
            glyph = index;
            return FontLookupStatus.Found;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or OverflowException or NotSupportedException or EntryPointNotFoundException)
        {
            return FontLookupStatus.Unavailable;
        }
    }

    private static AndroidFontMap MatchSystemFont(string family, FontDescriptor style, CultureInfo? culture, int scalar)
    {
        var matcher = AFontMatcher_create();
        if (matcher == 0) throw new NotSupportedException();
        nint font = 0;
        try
        {
            AFontMatcher_setStyle(matcher, (ushort)style.Weight.ToOpenTypeWeight(), (byte)(style.Style == FontStyle.Italic ? 1 : 0));
            if (culture?.Name.Length > 0) AFontMatcher_setLocales(matcher, culture.Name);
            var text = culture is null ? " " : char.ConvertFromUtf32(scalar);
            font = AFontMatcher_match(matcher, family, text, (uint)text.Length, 0);
            if (font == 0) throw new NotSupportedException();
            var path = Marshal.PtrToStringUTF8(AFont_getFontFilePath(font)) ?? throw new NotSupportedException();
            using var file = File.OpenRead(path);
            return new AndroidFontMap(file, checked((int)AFont_getCollectionIndex(font)));
        }
        finally
        {
            if (font != 0) AFont_close(font);
            AFontMatcher_destroy(matcher);
        }
    }

    [DllImport("libandroid.so")] private static extern nint AFontMatcher_create();
    [DllImport("libandroid.so")] private static extern void AFontMatcher_destroy(nint matcher);
    [DllImport("libandroid.so")] private static extern void AFontMatcher_setStyle(nint matcher, ushort weight, byte italic);
    [DllImport("libandroid.so")] private static extern void AFontMatcher_setLocales(nint matcher, [MarshalAs(UnmanagedType.LPUTF8Str)] string locales);
    [DllImport("libandroid.so")] private static extern nint AFontMatcher_match(nint matcher,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string family, [MarshalAs(UnmanagedType.LPWStr)] string text, uint length, nint run);
    [DllImport("libandroid.so")] private static extern nint AFont_getFontFilePath(nint font);
    [DllImport("libandroid.so")] private static extern nuint AFont_getCollectionIndex(nint font);
    [DllImport("libandroid.so")] private static extern void AFont_close(nint font);
}
