namespace MicroSugar.Mxui.Typography;

/// <summary>Startup font registration. Freeze before first layout; font replacement is not implicit.</summary>
public sealed class FontRegistry
{
    private readonly Dictionary<string, List<FontAsset>> assets = new(StringComparer.Ordinal);
    private int faceCount;
    private long totalBytes;
    private FontFamily defaultFamily = FontFamily.System;
    /// <summary>Shared native/drawing startup preference. System preserves the native defaults.</summary>
    public FontFamily DefaultFamily
    {
        get => defaultFamily;
        set
        {
            if (IsSealed) throw new InvalidOperationException("Configure the default family before building the application.");
            if (value is null) throw new ArgumentNullException(nameof(value));
            if (value.IsApplication) throw new ArgumentException("The application default cannot refer to itself.", nameof(value));
            if (value.Sources.Count > 32) throw new ArgumentException("At most 32 application default candidates may be declared.", nameof(value));
            defaultFamily = value;
        }
    }
    private IReadOnlyList<FontFallback> fallbacks = Array.Empty<FontFallback>();
    /// <summary>Standard FontManagerOptions.FontFallbacks: ordered application fallbacks tried, by Unicode range, for characters the
    /// requested font lacks, before the platform's own fallback.</summary>
    public IReadOnlyList<FontFallback> Fallbacks
    {
        get => fallbacks;
        set
        {
            if (IsSealed) throw new InvalidOperationException("Configure font fallbacks before building the application.");
            if (value is null || value.Any(item => item is null || item.FontFamily.IsApplication)) throw new ArgumentException("Fallbacks name concrete families.", nameof(value));
            if (value.Count > 32) throw new ArgumentException("At most 32 font fallbacks may be declared.", nameof(value));
            fallbacks = value.ToArray();
        }
    }
    public bool IsSealed { get; private set; }
    public int Count => faceCount;
    private static readonly FontRegistry empty = CreateEmpty();
    private static FontRegistry CreateEmpty() { var value = new FontRegistry(); value.Seal(); return value; }
    public static FontRegistry Current => (MxuiApplication.SharedApplication as IFontRegistryProvider)?.Fonts ?? empty;
    public void Register(FontAsset asset)
    {
        if (asset is null) throw new ArgumentNullException(nameof(asset));
        if (IsSealed) throw new InvalidOperationException("Register fonts before building the application.");
        if (faceCount >= 128) throw new InvalidOperationException("At most 128 font faces may be registered.");
        if (totalBytes + asset.Length > 128L * 1024 * 1024) throw new InvalidOperationException("Font assets exceed the 128 MiB application budget.");
        if (!assets.TryGetValue(asset.Key, out var faces)) assets.Add(asset.Key, faces = new());
        if (faces.Any(face => face.Weight == asset.Weight && face.Style == asset.Style))
            throw new InvalidOperationException("A font face with this key, weight and style is already registered.");
        if (faces.Any(face => !string.Equals(face.FamilyName, asset.FamilyName, StringComparison.Ordinal)))
            throw new InvalidOperationException("Faces under one key must have the same internal family name.");
        faces.Add(asset); faceCount++; totalBytes += asset.Length;
    }
    public void Seal() => IsSealed = true;
    public bool TryGet(string key, FontWeight weight, FontStyle style, out FontAsset? asset)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        asset = null;
        if (!assets.TryGetValue(key, out var faces)) return false;
        if (!weight.IsValid()) throw new ArgumentOutOfRangeException(nameof(weight));
        var wanted = weight.ToOpenTypeWeight();
        // CSS matching: 400–500 search up to 500, then down, then above 500.
        // Below 400 prefer lighter; above 500 prefer heavier before the other side.
        int Rank(FontAsset face)
        {
            var actual = face.Weight.ToOpenTypeWeight();
            var rank = wanted is >= 400 and <= 500
                ? actual >= wanted && actual <= 500 ? actual - wanted : actual < wanted ? 1000 + wanted - actual : 2000 + actual - wanted
                : wanted < 400 ? actual <= wanted ? wanted - actual : 1000 + actual - wanted
                : actual >= wanted ? actual - wanted : 1000 + wanted - actual;
            return rank + (face.Style == style ? 0 : face.Style == FontStyle.Normal ? 10000 : 20000);
        }
        var best = int.MaxValue;
        foreach (var face in faces) if (Rank(face) is var rank && rank < best) { best = rank; asset = face; }
        return true;
    }
}

/// <summary>Optional shared application font service, independent of native handlers and drawing.</summary>
public interface IFontRegistryProvider { FontRegistry Fonts { get; } }
