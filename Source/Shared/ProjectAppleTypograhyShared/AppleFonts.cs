using System.Runtime.CompilerServices;
using CoreGraphics;
using NFloat = System.Runtime.InteropServices.NFloat;
using CoreText;
using Foundation;
using MicroSugar.Mxui.Typography;
#if IOS
using UIKit;
#else
using AppKit;
#endif

#if IOS
namespace MicroSugar.Mxui.iOS;
#else
namespace MicroSugar.Mxui.macOS;
#endif

/// <summary>Process-private font registration and ordered CoreText selection for native and drawing text.</summary>
public static class AppleFonts
{
    private static readonly ConditionalWeakTable<FontAsset, Registration> registered = new();
    public static string? Resolve(FontDescriptor style) => FontFamilyResolver.ResolveFirst(style,
        name => ResolveName(name, style, true),
        asset => registered.GetValue(asset, static value => new Registration(value)).Name is { } name ? ResolveName(name, style, false) : null);
    // Standard FontFallbacks: CoreText takes an ordered cascade list (Unicode ranges cannot be expressed there); the system cascade
    // still follows it. The key is shared by CTFont, NSFont and UIFont descriptors.
    private static readonly NSString CascadeListKey = new("NSCTFontCascadeListAttribute");
    private static NSArray? Cascade(FontDescriptor style)
    {
        var names = FontFamilyResolver.AllFallbacks().Select(family => Resolve(style.WithFamily(family))).OfType<string>().Distinct().ToArray();
#if IOS
        return names.Length == 0 ? null : NSArray.FromNSObjects(names.Select(name => (NSObject)UIFontDescriptor.FromName(name, 0)).ToArray());
#else
        return names.Length == 0 ? null : NSArray.FromNSObjects(names.Select(name => (NSObject)NSFontDescriptor.FromNameSize(name, 0)).ToArray());
#endif
    }
    /// <summary>The font with the application fallbacks in its cascade list (drawing text).</summary>
    public static CTFont WithFallbacks(CTFont font, FontDescriptor style)
    {
        if (Cascade(style) is not { } cascade) return font;
        var attributes = new CTFontDescriptorAttributes();
        attributes.Dictionary[CascadeListKey] = cascade;
        using var descriptor = new CTFontDescriptor(attributes);
        var derived = font.WithAttributes(font.Size, descriptor);
        if (derived is null) return font;
        font.Dispose();
        return derived;
    }
    // UIKit, AppKit and CoreText use the same normalized weight scale.
    private static NFloat Weight(int value) => value switch
    {
        < 150 => -0.8f, < 250 => -0.6f, < 350 => -0.4f, < 450 => 0,
        < 550 => 0.23f, < 650 => 0.3f, < 750 => 0.4f, < 850 => 0.56f, _ => 0.62f
    };

    internal static CTFont WeightedSystemFont(FontDescriptor style)
    {
        var size = (NFloat)style.FontSize;
        var weight = Weight(style.Weight.ToOpenTypeWeight());
#if IOS
        var font = UIFont.SystemFontOfSize(size, weight) ?? SystemFont(size);
#else
        var font = NSFont.SystemFontOfSize(size, weight)!;
#endif
        // Retain the toll-free bridged face, including the system font's variation axes.
        var result = ObjCRuntime.Runtime.GetINativeObject<CTFont>(font.Handle, false);
        GC.KeepAlive(font);
        return result ?? throw new InvalidOperationException("Missing CoreText system font.");
    }

#if IOS
    internal static UIFont SystemFont(System.Runtime.InteropServices.NFloat size)
        => UIFont.SystemFontOfSize(size) ?? UIFont.PreferredBody
            ?? throw new InvalidOperationException("UIKit did not provide a system font.");

    internal static UIFont CreateUIKitFont(FontDescriptor style)
    {
        var size = (System.Runtime.InteropServices.NFloat)style.FontSize;
        UIFont? font = Resolve(style) is { } family ? UIFont.FromName(family, size) :
            // UIKit has no weighted italic system font: italic wins over the lighter weights, as before.
            style.Style == FontStyle.Italic && style.Weight != FontWeight.Bold ? UIFont.ItalicSystemFontOfSize(size) :
            style.Weight != FontWeight.Normal ? UIFont.SystemFontOfSize(size, Weight(style.Weight.ToOpenTypeWeight())) : null;
        return WithFallbacks(font ?? SystemFont(size), style);
    }

    /// <summary>The font with the application fallbacks in its cascade list (native controls).</summary>
    public static UIFont WithFallbacks(UIFont font, FontDescriptor style)
        => Cascade(style) is { } cascade
            ? UIFont.FromDescriptor(font.FontDescriptor.CreateWithAttributes(new UIFontAttributes(NSDictionary.FromObjectAndKey(cascade, CascadeListKey))), font.PointSize) ?? font
            : font;
#else
    internal static NSFont CreateAppKitFont(FontDescriptor style)
    {
        var size = (NFloat)style.FontSize;
        var font = Resolve(style) is { } name ? NSFont.FromFontName(name, size) : null;
        return WithFallbacks(font ?? NSFont.SystemFontOfSize(size, Weight(style.Weight.ToOpenTypeWeight()))!, style);
    }

    /// <summary>The font with the application fallbacks in its cascade list (native controls).</summary>
    public static NSFont WithFallbacks(NSFont font, FontDescriptor style)
        => Cascade(style) is { } cascade
            ? NSFont.FromDescription(font.FontDescriptor.FontDescriptorByAddingAttributes(NSDictionary.FromObjectAndKey(cascade, CascadeListKey)), font.PointSize) ?? font
            : font;
#endif
    private static string? ResolveName(string name, FontDescriptor style, bool check)
    {
        using var font = new CTFont(name, (System.Runtime.InteropServices.NFloat)style.FontSize);
        if (check && !string.Equals(font.FamilyName, name, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(font.PostScriptName, name, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(font.FullName, name, StringComparison.OrdinalIgnoreCase)) return null;
        var weight = style.Weight.ToOpenTypeWeight();
        if (check && weight is not (400 or 700) && string.Equals(font.FamilyName, name, StringComparison.OrdinalIgnoreCase))
        {
            // Ask CoreText to match a face within the family. Do not pin the regular face's PostScript name.
            var attributes = new CTFontDescriptorAttributes
            {
                FamilyName = font.FamilyName,
                Traits = new CTFontTraits
                {
                    Weight = (float)Weight(weight),
                    SymbolicTraits = style.Style == FontStyle.Italic ? CTFontSymbolicTraits.Italic : CTFontSymbolicTraits.None
                }
            };
            using var descriptor = new CTFontDescriptor(attributes);
            using var face = new CTFont(descriptor, (NFloat)style.FontSize);
            if (string.Equals(face.FamilyName, font.FamilyName, StringComparison.OrdinalIgnoreCase))
                return face.PostScriptName;
        }
        var traits = CTFontSymbolicTraits.None;
        if (check && style.Weight.ToOpenTypeWeight() >= 600) traits |= CTFontSymbolicTraits.Bold;
        if (style.Style == FontStyle.Italic) traits |= CTFontSymbolicTraits.Italic;
        if (traits == CTFontSymbolicTraits.None) return font.PostScriptName;
        using var derived = font.WithSymbolicTraits((System.Runtime.InteropServices.NFloat)style.FontSize, traits, traits);
        return derived?.PostScriptName ?? font.PostScriptName;
    }
    private sealed class Registration
    {
        private readonly FontAssetFile? file;
        private readonly NSUrl? url;
        private readonly bool owned;
        internal string? Name { get; }
        internal Registration(FontAsset asset)
        {
            try
            {
                // Registration already needs the persistent URL. Reuse the same
                // file for metadata instead of copying the entire face again.
                file = FontAssetFile.For(asset);
                using var provider = new CGDataProvider(file.Path);
                using var font = CGFont.CreateFromProvider(provider);
                if (font is null) return;
                url = NSUrl.FromFilename(file.Path);
                using var error = CTFontManager.RegisterFontsForUrl(url, CTFontManagerScope.Process);
                owned = error is null;
                // A duplicate registration must not steal or unregister another owner's font.
                if (owned) Name = font.PostScriptName;
            }
            catch (ArgumentException) { }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        ~Registration()
        {
            if (url is null) return;
            if (owned)
            {
                using var error = CTFontManager.UnregisterFontsForUrl(url, CTFontManagerScope.Process);
            }
            url.Dispose();
            // CoreText requires the registered file to remain at the same URL until unregistered.
            GC.KeepAlive(file);
        }
    }
}
