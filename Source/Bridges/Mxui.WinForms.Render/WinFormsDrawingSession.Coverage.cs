using MicroSugar.Mxui.Typography;
using Family = MicroSugar.Mxui.Typography.FontFamily;
using WpfMedia = System.Windows.Media;

namespace MicroSugar.Mxui.WinForms.Rendering;

internal sealed partial class WinFormsDrawingSession : IFontCoverage
{
    /// <summary>The probe reads font files and needs no Graphics, so it also works outside a drawing session.</summary>
    internal static readonly IFontCoverage DetachedCoverage = new ProbeFontCoverage(ProbeGlyph);

    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int codePoint, out ushort index)
    {
        CheckAccess();
        return FontCoverageSearch.GetGlyph(face, codePoint, out index, ProbeGlyph);
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match,
        System.Globalization.CultureInfo? culture)
    {
        CheckAccess();
        return FontCoverageSearch.Match(request, codePoint, out match, culture, ProbeGlyph);
    }

    private static FontLookupStatus ProbeGlyph(FontDescriptor face, int scalar,
        System.Globalization.CultureInfo? culture, out ushort index, out FontDescriptor actual)
    {
        index = 0;
        actual = face;
        if (culture is not null)
        {
            var platform = PlatformFamily(scalar, culture.Name);
            if (platform is null) return FontLookupStatus.Unavailable;
            actual = face = face.WithFamily(Family.Installed(platform));
        }
        try
        {
            using var font = WinFormsFonts.Create(face);
            WpfMedia.GlyphTypeface? physical;
            FontAssetFile? file = null;
            var (source, asset) = FontFamilyResolver.Candidates(face).FirstOrDefault();
            if (asset is not null)
            {
                if (!asset.MatchesFamilyName(font.Name)) return FontLookupStatus.Unavailable;
                file = FontAssetFile.For(asset);
                physical = new WpfMedia.GlyphTypeface(new Uri(file.Path));
            }
            else
            {
                if (face.Family.IsSystem) actual = face.WithFamily(Family.Installed(font.Name));
                else if (!string.Equals(source.Identifier, font.Name, StringComparison.OrdinalIgnoreCase))
                    return FontLookupStatus.Missing;
                var selected = new WpfMedia.Typeface(new WpfMedia.FontFamily(font.Name),
                    font.Italic ? System.Windows.FontStyles.Italic : System.Windows.FontStyles.Normal,
                    font.Bold ? System.Windows.FontWeights.Bold : System.Windows.FontWeights.Normal,
                    System.Windows.FontStretches.Normal);
                if (!selected.TryGetGlyphTypeface(out physical)) return FontLookupStatus.Unavailable;
            }
            physical.CharacterToGlyphMap.TryGetValue(scalar, out index);
            GC.KeepAlive(file);
            return index == 0 ? FontLookupStatus.Missing : FontLookupStatus.Found;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException
            or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        { return FontLookupStatus.Unavailable; }
    }

    // Match the script policy used by the GDI text path, including supplementary emoji.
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
}
