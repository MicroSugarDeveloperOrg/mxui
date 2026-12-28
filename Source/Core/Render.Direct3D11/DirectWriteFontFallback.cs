using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MicroSugar.Mxui.Typography;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

/// <summary>Standard FontManagerOptions.FontFallbacks on DirectWrite (Direct2D and Win2D): the application fallbacks, by Unicode
/// range, ahead of the system fallback.</summary>
internal static unsafe class DirectWriteFontFallback
{
    /// <summary>The fallback for <paramref name="registry"/>, or null when the application declares none. <paramref name="resolve"/>
    /// maps a family to its DirectWrite family name and collection (0 = system collection); unresolved families are skipped.</summary>
    [SupportedOSPlatform("windows6.3")]
    internal static IDWriteFontFallback* Build(IDWriteFactory2* factory, FontRegistry registry, Func<FontFamily, (string Name, nint Collection)?> resolve)
    {
        if (registry.Fallbacks.Count == 0) return null;
        IDWriteFontFallbackBuilder* builder = null; IDWriteFontFallback* system = null; IDWriteFontFallback* result = null;
        try
        {
            HR(factory->CreateFontFallbackBuilder(&builder));
            foreach (var fallback in registry.Fallbacks)
            {
                if (resolve(fallback.FontFamily) is not { } target) continue;
                var segments = fallback.UnicodeRange.Segments;
                var ranges = new DWRITE_UNICODE_RANGE[segments.Count];
                for (var i = 0; i < ranges.Length; i++) ranges[i] = new DWRITE_UNICODE_RANGE { first = (uint)segments[i].Start, last = (uint)segments[i].End };
                fixed (DWRITE_UNICODE_RANGE* range = ranges)
                fixed (char* name = target.Name)
                {
                    var names = name;
                    HR(builder->AddMapping(range, (uint)ranges.Length, &names, 1, (IDWriteFontCollection*)target.Collection, null, null, 1));
                }
            }
            HR(factory->GetSystemFontFallback(&system));
            HR(builder->AddMappings(system));
            HR(builder->CreateFontFallback(&result));
            return result;
        }
        catch (COMException) { return null; } // Platform fallback only.
        finally { if (system != null) system->Release(); if (builder != null) builder->Release(); }
    }

    /// <summary>A collection holding the faces of one font file (for embedded fallback families), or null.</summary>
    [SupportedOSPlatform("windows10.0")]
    internal static IDWriteFontCollection1* LoadFile(IDWriteFactory5* factory, string path)
    {
        IDWriteFontSetBuilder1* builder = null; IDWriteFontFile* file = null; IDWriteFontSet* set = null; IDWriteFontCollection1* collection = null;
        try
        {
            HR(factory->CreateFontSetBuilder(&builder));
            fixed (char* value = path) HR(factory->CreateFontFileReference(value, null, &file));
            HR(builder->AddFontFile(file));
            HR(builder->CreateFontSet(&set));
            HR(factory->CreateFontCollectionFromFontSet(set, &collection));
            return collection;
        }
        catch (COMException) { return null; }
        finally { if (set != null) set->Release(); if (file != null) file->Release(); if (builder != null) builder->Release(); }
    }
}
