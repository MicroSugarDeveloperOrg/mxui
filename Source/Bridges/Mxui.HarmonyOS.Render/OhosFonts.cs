using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

/// <summary>Scalar coverage for OH_Drawing text.</summary>
internal static unsafe class OhosFonts
{
    private static readonly ConditionalWeakTable<FontAsset, AssetFace> Faces = new();
    private static readonly Lazy<nint> Manager = new(() => Abi.OH_Drawing_FontMgrCreate());

    internal static readonly IFontCoverage Coverage = new ProbeFontCoverage(Probe);

    internal static FontLookupStatus Probe(FontDescriptor face, int scalar, CultureInfo? culture, out ushort glyph, out FontDescriptor actual)
    {
        glyph = 0;
        actual = face;
        try
        {
            if (Manager.Value == 0) return FontLookupStatus.Unavailable;
            return culture is null ? ProbeFace(face, scalar, out glyph) : ProbeFallback(face, scalar, culture, out glyph, out actual);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or IOException or InvalidOperationException)
        {
            if (error is not DllNotFoundException) HarmonyOSErrors.Log(error);
            return FontLookupStatus.Unavailable;
        }
    }

    private static FontLookupStatus ProbeFace(FontDescriptor face, int scalar, out ushort glyph)
    {
        glyph = 0;
        var (source, asset) = FontFamilyResolver.Candidates(face).FirstOrDefault();
        if (asset is not null)
        {
            var loaded = Faces.GetValue(asset, static value => new AssetFace(value));
            if (loaded.Typeface == 0) return FontLookupStatus.Unavailable;
            glyph = Glyph(loaded.Typeface, scalar);
            GC.KeepAlive(loaded);
        }
        else
        {
            // An embedded family that is not registered resolves to nothing.
            if (source.Identifier is null && !face.Family.IsSystem) return FontLookupStatus.Missing;
            nint typeface = Installed(source.Identifier ?? OhosTextStyle.SystemFamily, face);
            if (typeface == 0 && source.Identifier is null) typeface = Abi.OH_Drawing_TypefaceCreateDefault();
            if (typeface == 0) return source.Identifier is null ? FontLookupStatus.Unavailable : FontLookupStatus.Missing;
            try { glyph = Glyph(typeface, scalar); }
            finally { Abi.OH_Drawing_TypefaceDestroy(typeface); }
        }
        return glyph == 0 ? FontLookupStatus.Missing : FontLookupStatus.Found;
    }

    private static FontLookupStatus ProbeFallback(FontDescriptor face, int scalar, CultureInfo culture, out ushort glyph, out FontDescriptor actual)
    {
        glyph = 0;
        actual = face;
        ushort wanted;
        fixed (byte* family = OhosTextStyle.Utf8(OhosTextStyle.SystemFamily))
        fixed (byte* language = OhosTextStyle.Utf8(culture.Name))
        {
            nint languages = (nint)language;
            nint match = OhosFontApi.MatchFamilyStyleCharacter(Manager.Value, (nint)family, OhosTextStyle.FontStyle(face), (nint)(&languages),
                culture.Name.Length == 0 ? 0 : 1, scalar);
            if (match == 0) return FontLookupStatus.Missing;
            try { wanted = Glyph(match, scalar); }
            finally { Abi.OH_Drawing_TypefaceDestroy(match); }
        }
        if (wanted == 0) return FontLookupStatus.Missing;
        // The system does not name the face it matched. A family that has the character at the same index stands for it.
        int count = Abi.OH_Drawing_FontMgrGetFamilyCount(Manager.Value);
        for (int i = 0; i < count; i++)
        {
            nint text = Abi.OH_Drawing_FontMgrGetFamilyName(Manager.Value, i);
            if (text == 0) continue;
            string? name;
            try { name = Marshal.PtrToStringUTF8(text); }
            finally { Abi.OH_Drawing_FontMgrDestroyFamilyName(text); }
            if (string.IsNullOrWhiteSpace(name)) continue;
            nint typeface = Installed(name, face);
            if (typeface == 0) continue;
            try { if (Glyph(typeface, scalar) != wanted) continue; }
            finally { Abi.OH_Drawing_TypefaceDestroy(typeface); }
            glyph = wanted;
            actual = face.WithFamily(FontFamily.Installed(name));
            return FontLookupStatus.Found;
        }
        return FontLookupStatus.Unavailable;
    }

    /// <summary>An owned typeface, or zero when the family is not installed.</summary>
    private static nint Installed(string family, FontDescriptor style)
    {
        fixed (byte* name = OhosTextStyle.Utf8(family))
        {
            // Matching a style can answer an unknown family with a default face.
            nint set = Abi.OH_Drawing_FontMgrMatchFamily(Manager.Value, (nint)name);
            if (set == 0) return 0;
            Abi.OH_Drawing_FontMgrDestroyFontStyleSet(set);
            return OhosFontApi.MatchFamilyStyle(Manager.Value, (nint)name, OhosTextStyle.FontStyle(style));
        }
    }

    private static ushort Glyph(nint typeface, int scalar)
    {
        nint font = Abi.OH_Drawing_FontCreate();
        if (font == 0) throw new InvalidOperationException("OH_Drawing_FontCreate failed.");
        try
        {
            Abi.OH_Drawing_FontSetTypeface(font, typeface);
            Span<byte> text = stackalloc byte[4];
            int length = new Rune(scalar).EncodeToUtf8(text);
            ushort glyph = 0;
            fixed (byte* bytes = text)
                return Abi.OH_Drawing_FontTextToGlyphs(font, (nint)bytes, (uint)length, 0, (nint)(&glyph), 1) == 1 ? glyph : (ushort)0;
        }
        finally { Abi.OH_Drawing_FontDestroy(font); }
    }

    private sealed class AssetFace
    {
        internal nint Typeface { get; }

        internal AssetFace(FontAsset asset)
        {
            var bytes = asset.GetBytes();
            fixed (byte* data = bytes)
            {
                nint stream = Abi.OH_Drawing_MemoryStreamCreate((nint)data, (ulong)bytes.Length, 1);
                // The typeface takes the stream over, also when it cannot read it.
                if (stream != 0) Typeface = Abi.OH_Drawing_TypefaceCreateFromStream(stream, 0);
            }
        }

        ~AssetFace() { if (Typeface != 0) Abi.OH_Drawing_TypefaceDestroy(Typeface); }
    }
}
