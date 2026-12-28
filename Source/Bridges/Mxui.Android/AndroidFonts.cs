using System.Runtime.CompilerServices;
using System.Xml;
using MicroSugar.Mxui.Typography;
using global::Android.Graphics;

namespace MicroSugar.Mxui.Android;

/// <summary>Ordered primary-family selection. Android retains its native missing-glyph fallback.</summary>
public static class AndroidFonts
{
    private static readonly HashSet<string> installed = InstalledNames();
    internal static bool IsInstalled(string family) => installed.Contains(family);
    private static readonly ConditionalWeakTable<FontAsset, Registration> registered = new();
    private static readonly ConditionalWeakTable<FontRegistry, Cache> caches = new();
    /// <summary>Returns a cached typeface shared by callers. Callers must not dispose it.</summary>
    public static Typeface Create(FontDescriptor descriptor)
        => caches.GetValue(FontRegistry.Current, static _ => new Cache()).Get(descriptor);
    private sealed class Cache
    {
        private readonly Dictionary<FontDescriptor, Typeface> values = new();
        private readonly Queue<FontDescriptor> order = new();
        internal Typeface Get(FontDescriptor descriptor)
        {
            if (values.TryGetValue(descriptor, out var face)) return face;
            face = Resolve(descriptor); values.Add(descriptor, face); order.Enqueue(descriptor);
            if (order.Count > 64) values.Remove(order.Dequeue());
            return face;
        }
    }
    private static Typeface Resolve(FontDescriptor descriptor)
    {
        var style = descriptor.Weight.ToOpenTypeWeight() >= 600
            ? descriptor.Style == FontStyle.Italic ? TypefaceStyle.BoldItalic : TypefaceStyle.Bold
            : descriptor.Style == FontStyle.Italic ? TypefaceStyle.Italic : TypefaceStyle.Normal;
        if (WithFallbacks(descriptor) is { } custom) return custom;
        return FontFamilyResolver.ResolveFirst(descriptor,
            name => installed.Contains(name) ? Weighted(Typeface.Create(name, style), descriptor, style) : null,
            asset => Weighted(registered.GetValue(asset, static value => new Registration(value)).Face, descriptor, style))
            ?? Weighted(Typeface.Default, descriptor, style) ?? throw new InvalidOperationException("Android's system font is unavailable.");
    }
    // Standard FontFallbacks: Typeface.CustomFallbackBuilder (API 29) takes file-backed families, so it applies when the primary
    // face is an embedded asset; embedded fallbacks follow in order and the first installed fallback becomes the system fallback.
    // An installed primary keeps Android's own fallback (its font files are not exposed by name); ranges are not expressible.
    private static Typeface? WithFallbacks(FontDescriptor descriptor)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(29) || FontRegistry.Current.Fallbacks.Count == 0) return null;
        string? primary = null;
        foreach (var candidate in FontFamilyResolver.Candidates(descriptor))
        {
            if (candidate.Asset is null) { if (installed.Contains(candidate.Source.Identifier)) return null; continue; }
            if (registered.GetValue(candidate.Asset, static value => new Registration(value)).Path is { } path) { primary = path; break; }
        }
        if (primary is null) return null;
        try
        {
            var builder = new Typeface.CustomFallbackBuilder(Family(primary));
            var system = false;
            foreach (var family in FontFamilyResolver.AllFallbacks())
                foreach (var candidate in FontFamilyResolver.Candidates(descriptor.WithFamily(family)))
                {
                    if (candidate.Asset is { } asset)
                    {
                        if (registered.GetValue(asset, static value => new Registration(value)).Path is not { } path) continue;
                        builder.AddCustomFallback(Family(path)); break;
                    }
                    if (!installed.Contains(candidate.Source.Identifier)) continue;
                    if (!system) { builder.SetSystemFallback(candidate.Source.Identifier); system = true; }
                    break;
                }
            builder.SetStyle(new global::Android.Graphics.Fonts.FontStyle(Math.Clamp(descriptor.Weight.ToOpenTypeWeight(), 1, 1000),
                descriptor.Style == FontStyle.Italic ? global::Android.Graphics.Fonts.FontSlant.Italic : global::Android.Graphics.Fonts.FontSlant.Upright));
            return builder.Build();
        }
        catch (Java.Lang.Exception) { return null; }
        catch (System.IO.IOException) { return null; }

        static global::Android.Graphics.Fonts.FontFamily Family(string path)
            => new global::Android.Graphics.Fonts.FontFamily.Builder(new global::Android.Graphics.Fonts.Font.Builder(new Java.IO.File(path)).Build()).Build();
    }
    private static Typeface? Weighted(Typeface? face, FontDescriptor descriptor, TypefaceStyle fallback)
        => face is null ? null : OperatingSystem.IsAndroidVersionAtLeast(28)
            ? Typeface.Create(face, descriptor.Weight.ToOpenTypeWeight(), descriptor.Style == FontStyle.Italic)
            : Typeface.Create(face, fallback);
    private static HashSet<string> InstalledNames()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sans-serif", "serif", "monospace", "cursive", "fantasy" };
        foreach (var path in new[] { "/system/etc/fonts.xml", "/product/etc/fonts_customization.xml" })
            try
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 });
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element && reader.Name is "family" or "alias" && reader.GetAttribute("name") is { } name) result.Add(name);
            }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (XmlException) { }
        return result;
    }
    private sealed class Registration
    {
        private readonly FontAssetFile? file;
        internal Typeface? Face { get; }
        internal string? Path => Face is null ? null : file?.Path;
        internal Registration(FontAsset asset)
        {
            try { file = FontAssetFile.For(asset); Face = Typeface.CreateFromFile(file.Path); }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (Java.Lang.RuntimeException) { }
        }
    }
}
