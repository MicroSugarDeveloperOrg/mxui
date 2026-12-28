using System.Globalization;
using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Immutable double-precision TRS snapshot of a <see cref="Scene3DNode"/> suitable for atomic Undo/Redo history.</summary>
public readonly struct Transform3DSnapshot : IEquatable<Transform3DSnapshot>
{
    public Vector3d Position { get; }
    public Quaterniond Rotation { get; }
    public Vector3d Scale { get; }

    public Transform3DSnapshot(Vector3d position, Quaterniond rotation, Vector3d scale)
    {
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public static Transform3DSnapshot Capture(Scene3DNode node)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
        return new(node.Position, node.Rotation, node.Scale);
    }

    public void ApplyTo(Scene3DNode node)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
        node.SetTrs(Position, Rotation, Scale);
    }

    public bool ApproxEquals(Transform3DSnapshot other, double epsilon = 1e-9) =>
        Vector3d.Distance(Position, other.Position) <= epsilon &&
        Vector3d.Distance(Scale, other.Scale) <= epsilon &&
        Math.Abs(Rotation.X * other.Rotation.X + Rotation.Y * other.Rotation.Y + Rotation.Z * other.Rotation.Z + Rotation.W * other.Rotation.W) >= 1.0 - Math.Max(epsilon, 1e-9);

    public bool Equals(Transform3DSnapshot other) =>
        Position.Equals(other.Position) && Rotation.Equals(other.Rotation) && Scale.Equals(other.Scale);

    public override bool Equals(object? obj) => obj is Transform3DSnapshot other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            var h = Position.GetHashCode();
            h = (h * 397) ^ Rotation.GetHashCode();
            h = (h * 397) ^ Scale.GetHashCode();
            return h;
        }
    }

    public static bool operator ==(Transform3DSnapshot a, Transform3DSnapshot b) => a.Equals(b);
    public static bool operator !=(Transform3DSnapshot a, Transform3DSnapshot b) => !a.Equals(b);
}
