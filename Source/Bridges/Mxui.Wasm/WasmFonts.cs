using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Wasm;

/// <summary>One escaped CSS family chain shared by DOM and Canvas2D.</summary>
public static partial class WasmFonts
{
    private static readonly ConditionalWeakTable<FontAsset, Registration> registered = new();
    private sealed class FamilyCacheEntry(FontRegistry registry, FontFamily defaultFamily, string? value)
    {
        internal readonly FontRegistry Registry = registry;
        internal readonly FontFamily DefaultFamily = defaultFamily;
        internal readonly string? Value = value;
    }
    private static readonly ConditionalWeakTable<FontDescriptor, FamilyCacheEntry> FamilyCache = new();
    public static string? FamilyList(FontDescriptor style)
    {
        var registry = FontRegistry.Current;
        var defaultFamily = registry.DefaultFamily;
        if (FamilyCache.TryGetValue(style, out var cached) && ReferenceEquals(cached.Registry, registry) && ReferenceEquals(cached.DefaultFamily, defaultFamily))
            return cached.Value;
        var names = new List<string>();
        foreach (var candidate in FontFamilyResolver.CandidatesWithFallbacks(style, registry)) // application fallbacks follow (standard FontFallbacks)
        {
            var name = candidate.Asset is { } asset ? registered.GetValue(asset, static value => new Registration(value)).Name : candidate.Source.Identifier;
            if (name is not null) names.Add("\"" + name.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "") + "\"");
        }
        var value = names.Count == 0 ? null : string.Join(",", names) + ",sans-serif";
        FamilyCache.AddOrUpdate(style, new FamilyCacheEntry(registry, defaultFamily, value));
        return value;
    }
    private sealed class Registration
    {
        internal string? Name { get; }
        internal Registration(FontAsset asset)
        {
            var alias = "mxui-font-" + Guid.NewGuid().ToString("N");
            // Keep the asset's defensive copy. A synchronous MemoryView avoids
            // the array marshaller's separate native/JS staging copies; JS owns
            // the one upload buffer before the borrowed span expires.
            var bytes = asset.GetBytes();
            if (Register(alias, bytes.AsSpan(), asset.Weight.ToOpenTypeWeight(), asset.Style == FontStyle.Italic)) Name = alias;
        }
    }
    [JSImport("registerFont", "mxui")]
    private static partial bool Register(string alias, [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes, int bold, bool italic);
}
