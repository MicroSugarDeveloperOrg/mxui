namespace MicroSugar.Mxui.Typography;

/// <summary>The kind of one platform-independent font family candidate.</summary>
public enum FontFamilySourceKind
{
    /// <summary>A family installed on the target system.</summary>
    Installed,
    /// <summary>A font asset registered by the application under a stable key.</summary>
    Embedded
}

/// <summary>One candidate in a font fallback chain. It does not own a native font handle.</summary>
public readonly record struct FontFamilySource
{
    public FontFamilySourceKind Kind { get; }
    public string Identifier { get; }

    public FontFamilySource(FontFamilySourceKind kind, string identifier)
    {
        if (kind is not (FontFamilySourceKind.Installed or FontFamilySourceKind.Embedded))
            throw new ArgumentOutOfRangeException(nameof(kind));
        if (string.IsNullOrWhiteSpace(identifier))
            throw new ArgumentException("A font family name or asset key is required.", nameof(identifier));
        Kind = kind;
        Identifier = identifier;
    }
}

/// <summary>
/// Immutable font family preference. Candidates preserve the requested order; System requests
/// the native UI font and Application expands the startup preference. Backend resolvers honor supported candidates in order; unsupported or missing
/// assets fall through to later candidates, then to the platform's system/glyph fallback.
/// </summary>
public sealed class FontFamily : IEquatable<FontFamily>
{
    private readonly FontFamilySource[] _sources;
    internal FontRegistry? AssetScope { get; }
    public static FontFamily System { get; } = new([]);
    /// <summary>Use the application's startup font preference, then any explicit fallback candidates.</summary>
    public static FontFamily Application { get; } = new([], true);
    public IReadOnlyList<FontFamilySource> Sources { get; }
    public bool IsSystem => !IsApplication && _sources.Length == 0;
    public bool IsApplication { get; }

    private FontFamily(FontFamilySource[] sources, bool application = false, FontRegistry? scope = null)
    {
        _sources = sources; AssetScope = scope;
        IsApplication = application;
        Sources = Array.AsReadOnly(sources);
    }

    public static FontFamily Installed(string familyName)
        => new([new FontFamilySource(FontFamilySourceKind.Installed, familyName)]);

    public static FontFamily Embedded(string assetKey)
        => new([new FontFamilySource(FontFamilySourceKind.Embedded, assetKey)]);

    /// <summary>Document-scoped font faces. The immutable family retains its bytes; no application or system registration is changed.</summary>
    public static FontFamily FromAssets(IEnumerable<FontAsset> assets)
    {
        var faces = (assets ?? throw new ArgumentNullException(nameof(assets))).ToArray();
        if (faces.Length == 0 || faces.Length > 32 || faces.Any(f => f is null) || faces.Sum(f => (long)f.Length) > 64L * 1024 * 1024)
            throw new ArgumentException("Expected one bounded family of font faces.", nameof(assets));
        if (faces.Any(f => f.FamilyName != faces[0].FamilyName)) throw new ArgumentException("Faces must belong to the same internal family.", nameof(assets));
        var scope = new FontRegistry(); var key = "document-" + Guid.NewGuid().ToString("N");
        foreach (var face in faces)
            scope.Register(FontAsset.FromSource(key, face.FamilyName, face.Length, face.OpenRead, face.FamilyNames, face.Weight, face.Style));
        scope.Seal(); return new(new[] { new FontFamilySource(FontFamilySourceKind.Embedded, key) }, scope: scope);
    }

    internal FontFamily SingleSource(FontFamilySource source) => new([source], scope: AssetScope);

    public FontFamily WithFallback(FontFamilySource source)
    {
        _ = new FontFamilySource(source.Kind, source.Identifier);
        if (_sources.Length >= 32) throw new InvalidOperationException("At most 32 font candidates may be declared.");
        return new([.. _sources, source], IsApplication, AssetScope);
    }

    // Each declaration is bounded to 32 sources; expanding an application
    // default and a local fallback declaration can contain at most 64.
    internal FontFamily ExpandApplication(FontFamily defaultFamily)
        => !IsApplication ? this : _sources.Length == 0 ? defaultFamily
            : new([.. defaultFamily._sources, .. _sources], scope: defaultFamily.AssetScope);

    public bool Equals(FontFamily? other)
        => ReferenceEquals(this, other) || other is not null && IsApplication == other.IsApplication && ReferenceEquals(AssetScope, other.AssetScope) && _sources.SequenceEqual(other._sources);
    public override bool Equals(object? obj) => obj is FontFamily other && Equals(other);
    public override int GetHashCode()
    {
        unchecked
        {
            var hash = (IsApplication ? 19 : 17) ^ (AssetScope is null ? 0 : global::System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(AssetScope));
            foreach (var source in _sources) hash = hash * 31 + source.GetHashCode();
            return hash;
        }
    }

    /// <summary>Legacy single-name bridge; embedded assets require a platform resolver.</summary>
    public string? FirstInstalledName => _sources.FirstOrDefault(source =>
        source.Kind == FontFamilySourceKind.Installed).Identifier;
}
