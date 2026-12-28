using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Graphics.Canvas.Text;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Rendering.Win2D;

internal static class Win2DFonts
{
    private static readonly Lazy<HashSet<string>> Families = new(() =>
        new(CanvasTextFormat.GetSystemFontFamilies(), StringComparer.OrdinalIgnoreCase));
    // Each face loads once, on whichever thread asks first; a concurrent caller waits for it.
    private static readonly ConditionalWeakTable<FontAsset, Lazy<Selection>> Assets = new();
    private static readonly ConditionalWeakTable<FontAsset, Lazy<Selection>>.CreateValueCallback CreateEntry =
        static asset => new Lazy<Selection>(() => Load(asset), LazyThreadSafetyMode.ExecutionAndPublication);
    internal sealed record Selection(string? Family, FontAssetFile? File);
    internal static string? Resolve(FontDescriptor style) => Select(style).Family;
    internal static Selection Select(FontDescriptor style) => FontFamilyResolver.ResolveFirst(style,
        name => Families.Value.Contains(name) ? new Selection(name, null) : null,
        asset =>
        {
            var selection = Assets.GetValue(asset, CreateEntry).Value;
            return selection.Family is null ? null : selection;
        }) ?? new Selection(null, null);

    // Registered faces are matched by weight; probing these finds every face a family declares.
    private static readonly int[] PrewarmWeights = [100, 150, 200, 250, 300, 350, 400, 450, 500, 550, 600, 650, 700, 750, 800, 850, 900, 950, 1000];

    /// <summary>Load the system family names, the embedded faces of the startup and fallback families, and the
    /// registry's DirectWrite fallback before the first layout needs them. Runs on a worker thread; first layout
    /// then finds each face ready or waits for the one still loading instead of loading it again.</summary>
    internal static void Prewarm(FontRegistry registry)
    {
        _ = Families.Value;
        var families = new List<FontFamily> { registry.DefaultFamily };
        foreach (var fallback in registry.Fallbacks) families.Add(fallback.FontFamily);
        foreach (var family in families)
            foreach (var source in family.Sources)
            {
                if (source.Kind != FontFamilySourceKind.Embedded) continue;
                foreach (var weight in PrewarmWeights)
                    if (registry.TryGet(source.Identifier, FontWeightExtensions.FromOpenTypeWeight(weight), FontStyle.Normal, out var asset) && asset is not null)
                        _ = Assets.GetValue(asset, CreateEntry).Value;
            }
        Win2DFontFallback.Prewarm(registry);
    }

    private static Selection Load(FontAsset asset)
    {
        try
        {
            var file = FontAssetFile.For(asset);
            var uri = new Uri(file.Path);
            // Win2D >= 1.2 supports file URIs in text formats as well as font sets.
            // Validate the actual file: an invalid URI/family otherwise silently
            // selects a system face and would make CPU and GPU disagree.
            using var set = new CanvasFontSet(uri);
            var matchedFamily = new[] { CanvasFontPropertyIdentifier.FamilyName,
                CanvasFontPropertyIdentifier.PreferredFamilyName, CanvasFontPropertyIdentifier.Win32FamilyName }
                // A FontAsset is a single face. Query its localized strings directly so C#/WinRT
                // does not need to marshal the non-blittable CanvasFontProperty[] used by the set overload.
                .SelectMany(property => set.GetPropertyValues(0, property).Values)
                .FirstOrDefault(asset.MatchesFamilyName);
            return matchedFamily is not null ? new Selection(uri.AbsoluteUri + "#" + matchedFamily, file) : new Selection(null, null);
        }
        catch (ArgumentException) { return new Selection(null, null); }
        catch (COMException) { return new Selection(null, null); }
        catch (IOException) { return new Selection(null, null); }
        catch (UnauthorizedAccessException) { return new Selection(null, null); }
    }
}
