namespace MicroSugar.Mxui.Input;

/// <summary>A UTF-16 text range. The editor keeps its endpoints on text-element boundaries.</summary>
public readonly struct TextSelection : IEquatable<TextSelection>
{
    public int Start { get; }
    public int Length { get; }
    public int End => checked(Start + Length);

    public TextSelection(int start, int length)
    {
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (length < 0 || (long)start + length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(length));
        Start = start;
        Length = length;
    }

    public bool Equals(TextSelection other) => Start == other.Start && Length == other.Length;
    public override bool Equals(object? obj) => obj is TextSelection other && Equals(other);
    public override int GetHashCode() => (Start * 397) ^ Length;
    public static bool operator ==(TextSelection left, TextSelection right) => left.Equals(right);
    public static bool operator !=(TextSelection left, TextSelection right) => !left.Equals(right);
}
