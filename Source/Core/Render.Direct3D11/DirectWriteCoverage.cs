using MicroSugar.Mxui.Typography;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

[System.Runtime.Versioning.SupportedOSPlatform("windows10.0")]
internal static unsafe class DirectWriteCoverage
{
    internal static FontLookupStatus Probe(FontDescriptor face, int scalar, CultureInfo? culture,
        out ushort index, out FontDescriptor actual)
    {
        actual = face;
        index = 0;
        IDWriteFactory5* factory = null;
        IDWriteFontCollection* collection = null;
        IDWriteFontFamily* family = null;
        IDWriteFont* font = null;
        IDWriteFontFace* native = null;
        IDWriteFontFallback* fallback = null;
        IDWriteLocalizedStrings* names = null;
        FontAssetFile? file = null;
        try
        {
            var iid = IID.IID_IDWriteFactory5;
            if (DirectX.DWriteCreateFactory(DWRITE_FACTORY_TYPE.DWRITE_FACTORY_TYPE_SHARED, &iid, (IUnknown**)&factory) < 0)
                return FontLookupStatus.Unavailable;
            var weight = (DWRITE_FONT_WEIGHT)face.Weight.ToOpenTypeWeight();
            var stretch = (DWRITE_FONT_STRETCH)face.Stretch;
            var style = face.Style == FontStyle.Italic ? DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_ITALIC : DWRITE_FONT_STYLE.DWRITE_FONT_STYLE_NORMAL;
            if (culture is not null)
            {
                if (factory->GetSystemFontFallback(&fallback) < 0) return FontLookupStatus.Unavailable;
                var text = char.ConvertFromUtf32(scalar);
                fixed (char* value = text, locale = culture.Name.Length == 0 ? "en-US" : culture.Name)
                {
                    var source = new Source { Table = Methods, Text = value, Length = (uint)text.Length, Locale = locale };
                    uint mapped;
                    float scale;
                    if (fallback->MapCharacters((IDWriteTextAnalysisSource*)&source, 0, source.Length, null, null,
                        weight, style, stretch, &mapped, &font, &scale) < 0 || mapped != source.Length)
                        return FontLookupStatus.Unavailable;
                    if (font == null) return FontLookupStatus.Missing;
                }
                if (font->GetFontFamily(&family) < 0 || family->GetFamilyNames(&names) < 0)
                    return FontLookupStatus.Unavailable;
                uint length;
                if (names->GetStringLength(0, &length) < 0 || length is 0 or > 1024) return FontLookupStatus.Unavailable;
                char* buffer = stackalloc char[(int)length + 1];
                if (names->GetString(0, buffer, length + 1) < 0) return FontLookupStatus.Unavailable;
                actual = face.WithFamily(FontFamily.Installed(new string(buffer)));
            }
            else
            {
                var name = "Segoe UI";
                if (!face.Family.IsSystem)
                {
                    var (source, asset) = FontFamilyResolver.Candidates(face).FirstOrDefault();
                    if (source.Identifier is null) return FontLookupStatus.Missing;
                    name = asset?.FamilyName ?? source.Identifier;
                    if (asset is not null)
                    {
                        file = FontAssetFile.For(asset);
                        collection = (IDWriteFontCollection*)DirectWriteFontFallback.LoadFile(factory, file.Path);
                        if (collection == null) return FontLookupStatus.Unavailable;
                    }
                }
                else actual = face.WithFamily(FontFamily.Installed(name));
                if (collection == null && factory->GetSystemFontCollection(&collection, false) < 0)
                    return FontLookupStatus.Unavailable;
                uint position;
                BOOL found;
                fixed (char* p = name)
                    if (collection->FindFamilyName(p, &position, &found) < 0) return FontLookupStatus.Unavailable;
                if (!found) return file is null ? FontLookupStatus.Missing : FontLookupStatus.Unavailable;
                if (collection->GetFontFamily(position, &family) < 0 ||
                    family->GetFirstMatchingFont(weight, stretch, style, &font) < 0) return FontLookupStatus.Unavailable;
            }
            uint point = (uint)scalar;
            ushort glyph;
            if (font->CreateFontFace(&native) < 0 || native->GetGlyphIndices(&point, 1, &glyph) < 0)
                return FontLookupStatus.Unavailable;
            index = glyph;
            return glyph == 0 ? FontLookupStatus.Missing : FontLookupStatus.Found;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidDataException)
        { return FontLookupStatus.Unavailable; }
        finally
        {
            if (native != null) native->Release();
            if (names != null) names->Release();
            if (font != null) font->Release();
            if (family != null) family->Release();
            if (collection != null) collection->Release();
            if (fallback != null) fallback->Release();
            if (factory != null) factory->Release();
            GC.KeepAlive(file);
        }
    }

    // A single Unicode scalar is borrowed synchronously by IDWriteFontFallback.MapCharacters.
    private struct Source { public void** Table; public char* Text; public uint Length; public char* Locale; }
    private static readonly void** Methods = Create();
    private static void** Create()
    {
        var t = (void**)RuntimeHelpers.AllocateTypeAssociatedMemory(typeof(DirectWriteCoverage), 8 * sizeof(nint));
        t[0] = (delegate* unmanaged[Stdcall]<Source*, Guid*, void**, int>)&Query;
        t[1] = t[2] = (delegate* unmanaged[Stdcall]<Source*, uint>)&Ref;
        t[3] = (delegate* unmanaged[Stdcall]<Source*, uint, char**, uint*, int>)&At;
        t[4] = (delegate* unmanaged[Stdcall]<Source*, uint, char**, uint*, int>)&Before;
        t[5] = (delegate* unmanaged[Stdcall]<Source*, DWRITE_READING_DIRECTION>)&Direction;
        t[6] = (delegate* unmanaged[Stdcall]<Source*, uint, uint*, char**, int>)&Locale;
        t[7] = (delegate* unmanaged[Stdcall]<Source*, uint, uint*, IDWriteNumberSubstitution**, int>)&Numbers;
        return t;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Query(Source* s, Guid* id, void** value)
    {
        *value = null;
        if (*id != IID.IID_IUnknown && *id != IID.IID_IDWriteTextAnalysisSource) return unchecked((int)0x80004002);
        *value = s;
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint Ref(Source* s) => 1;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int At(Source* s, uint pos, char** value, uint* length)
    {
        *length = pos < s->Length ? s->Length - pos : 0;
        *value = *length == 0 ? null : s->Text + pos;
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Before(Source* s, uint pos, char** value, uint* length)
    {
        *length = pos <= s->Length ? pos : 0;
        *value = *length == 0 ? null : s->Text;
        return 0;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static DWRITE_READING_DIRECTION Direction(Source* s) => DWRITE_READING_DIRECTION.DWRITE_READING_DIRECTION_LEFT_TO_RIGHT;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Locale(Source* s, uint pos, uint* length, char** locale)
    { *length = pos < s->Length ? s->Length - pos : 0; *locale = s->Locale; return 0; }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Numbers(Source* s, uint pos, uint* length, IDWriteNumberSubstitution** numbers)
    { *length = pos < s->Length ? s->Length - pos : 0; *numbers = null; return 0; }
}
