namespace MicroSugar.Mxui.Typography;

/// <summary>An application-owned TrueType/OpenType face; no platform handle or file installation.</summary>
public sealed class FontAsset
{
    public const int MaximumBytes = 32 * 1024 * 1024;
    private readonly Lazy<byte[]> data;
    public string Key { get; }
    public string FamilyName { get; }
    /// <summary>Original preferred, legacy or localized family names from the font metadata.
    /// These identify the same face; they do not rename or install the font.</summary>
    public IReadOnlyList<string> FamilyNames { get; }
    public FontWeight Weight { get; }
    public FontStyle Style { get; }
    /// <summary>Optional packaged font URI for backends that require a packaged font file.</summary>
    public string? PackagedUri { get; }
    public int Length { get; }
    public FontAsset(string key, string familyName, byte[] data,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal, string? packagedUri = null)
        : this(key, familyName, data, Array.Empty<string>(), weight, style, packagedUri) { }

    public FontAsset(string key, string familyName, byte[] data, IEnumerable<string> familyAliases,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal, string? packagedUri = null)
        : this(key, familyName, data, familyAliases, weight, style, packagedUri, data?.Length ?? 0, null) { }

    /// <summary>Register bounded bytes without opening the source until a backend uses this face.
    /// The framework opens and closes each source once; no caller initialization is required.</summary>
    public static FontAsset FromSource(string key, string familyName, int length, Func<System.IO.Stream> openSource,
        IEnumerable<string> familyAliases, FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal)
        => new(key, familyName, null, familyAliases, weight, style, null, length, openSource ?? throw new ArgumentNullException(nameof(openSource)));

    private FontAsset(string key, string familyName, byte[]? bytes, IEnumerable<string> familyAliases,
        FontWeight weight, FontStyle style, string? packagedUri, int length, Func<System.IO.Stream>? openSource,
        bool ownsBytes = false)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A font key is required.", nameof(key));
        if (string.IsNullOrWhiteSpace(familyName)) throw new ArgumentException("The font's internal family name is required.", nameof(familyName));
        if (familyAliases is null) throw new ArgumentNullException(nameof(familyAliases));
        var names = new List<string> { familyName };
        foreach (var alias in familyAliases)
        {
            if (string.IsNullOrWhiteSpace(alias)) throw new ArgumentException("A font family alias cannot be empty.", nameof(familyAliases));
            if (names.Contains(alias, StringComparer.OrdinalIgnoreCase)) continue;
            if (names.Count == 16) throw new ArgumentException("At most 16 original family names may be declared.", nameof(familyAliases));
            names.Add(alias);
        }
        if (bytes is null && openSource is null) throw new ArgumentNullException("data");
        if (length < 12 || length > MaximumBytes || bytes is not null && !IsOpenType(bytes))
            throw new ArgumentException("Expected a bounded TrueType/OpenType font (not WOFF or a font collection).", nameof(data));
        if (!weight.IsValid()) throw new ArgumentOutOfRangeException(nameof(weight));
        if (style is not (FontStyle.Normal or FontStyle.Italic)) throw new ArgumentOutOfRangeException(nameof(style));
        if (packagedUri is not null && (!Uri.TryCreate(packagedUri, UriKind.Absolute, out var uri) || uri.Scheme != "ms-appx" ||
            uri.Host.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0))
            throw new ArgumentException("A packaged font URI must use ms-appx.", nameof(packagedUri));
        Key = key; FamilyName = familyName; Weight = FontWeightExtensions.FromOpenTypeWeight(weight.ToOpenTypeWeight()); Style = style; PackagedUri = packagedUri; Length = length;
        FamilyNames = names.AsReadOnly();
        if (bytes is not null)
        {
            // Only FromStream can transfer an array it just created. Public byte[]
            // constructors continue to isolate caller-owned mutable input.
            var copy = ownsBytes ? bytes : (byte[])bytes.Clone(); data = new Lazy<byte[]>(() => copy);
        }
        else data = new Lazy<byte[]>(() =>
        {
            using var stream = openSource!();
            var value = new byte[length]; var offset = 0;
            while (offset < value.Length)
            {
                var count = stream.Read(value, offset, value.Length - offset);
                if (count == 0) throw new System.IO.InvalidDataException("Font source ended before its declared length.");
                offset += count;
            }
            if (stream.ReadByte() != -1 || !IsOpenType(value)) throw new System.IO.InvalidDataException("Font source does not match its bounded OpenType declaration.");
            return value;
        });
    }
    public bool MatchesFamilyName(string? name) => name is not null && FamilyNames.Contains(name, StringComparer.OrdinalIgnoreCase);
    private static bool IsOpenType(byte[] value) =>
        value[0] == 0 && value[1] == 1 && value[2] == 0 && value[3] == 0 ||
        value[0] == 'O' && value[1] == 'T' && value[2] == 'T' && value[3] == 'O';
    public System.IO.Stream OpenRead() => new System.IO.MemoryStream(data.Value, 0, Length, false, false);
    public byte[] GetBytes() => (byte[])data.Value.Clone();
    public static FontAsset FromFile(string key, string familyName, string path,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal, string? packagedUri = null)
    {
        using var stream = System.IO.File.OpenRead(path);
        return FromStream(key, familyName, stream, weight, style, packagedUri);
    }
    /// <summary>Consumes but does not close the caller's stream; rejects unbounded input.</summary>
    public static FontAsset FromStream(string key, string familyName, System.IO.Stream stream,
        FontWeight weight = FontWeight.Normal, FontStyle style = FontStyle.Normal, string? packagedUri = null)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        using var output = new System.IO.MemoryStream();
        var buffer = new byte[8192]; int count;
        while ((count = stream.Read(buffer, 0, buffer.Length)) != 0)
        {
            if (output.Length + count > MaximumBytes) throw new ArgumentException("Font asset exceeds the size limit.", nameof(stream));
            output.Write(buffer, 0, count);
        }
        return new FontAsset(key, familyName, output.ToArray(), Array.Empty<string>(), weight, style,
            packagedUri, (int)output.Length, null, ownsBytes: true);
    }
}
