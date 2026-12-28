namespace MicroSugar.Mxui;

/// <summary>A named appearance variant. Default requests the application's system preference.</summary>
public sealed class ThemeVariant : IEquatable<ThemeVariant>
{
    public static ThemeVariant Default { get; } = new("default");
    public static ThemeVariant Light { get; } = new("light");
    public static ThemeVariant Dark { get; } = new("dark");
    public string Key { get; }
    public ThemeVariant(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Any(char.IsWhiteSpace))
            throw new ArgumentException("A theme variant requires a nonempty name without whitespace.", nameof(key));
        Key = key;
    }
    public bool Equals(ThemeVariant? other) => other is not null && Key == other.Key;
    public override bool Equals(object? obj) => obj is ThemeVariant other && Equals(other);
    public override int GetHashCode() => Key.GetHashCode();
    public override string ToString() => Key;
}
