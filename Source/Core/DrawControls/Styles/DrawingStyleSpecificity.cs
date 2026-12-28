namespace MicroSugar.Mxui.DrawControls;

/// <summary>CSS-like specificity compared lexicographically: IDs, classes/states, then types.</summary>
public readonly struct DrawingStyleSpecificity : IComparable<DrawingStyleSpecificity>, IEquatable<DrawingStyleSpecificity>
{
    public int Ids { get; }
    public int ClassesAndStates { get; }
    public int Types { get; }

    public DrawingStyleSpecificity(int ids, int classesAndStates, int types)
    {
        if (ids < 0 || classesAndStates < 0 || types < 0) throw new ArgumentOutOfRangeException(nameof(ids));
        Ids = ids; ClassesAndStates = classesAndStates; Types = types;
    }

    public int CompareTo(DrawingStyleSpecificity other)
    {
        var result = Ids.CompareTo(other.Ids);
        if (result != 0) return result;
        result = ClassesAndStates.CompareTo(other.ClassesAndStates);
        return result != 0 ? result : Types.CompareTo(other.Types);
    }

    public bool Equals(DrawingStyleSpecificity other) => Ids == other.Ids &&
        ClassesAndStates == other.ClassesAndStates && Types == other.Types;
    public override bool Equals(object? obj) => obj is DrawingStyleSpecificity other && Equals(other);
    public override int GetHashCode() => (Ids * 397 ^ ClassesAndStates) * 397 ^ Types;
    public static DrawingStyleSpecificity operator +(DrawingStyleSpecificity left, DrawingStyleSpecificity right)
        => new(checked(left.Ids + right.Ids), checked(left.ClassesAndStates + right.ClassesAndStates),
            checked(left.Types + right.Types));
}
