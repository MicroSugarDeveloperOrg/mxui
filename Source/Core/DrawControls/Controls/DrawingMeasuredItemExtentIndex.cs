namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immutable, sparse AVL prefix sums for framework-owned measurements.
/// A small update copies only its search paths; previous layout delegates remain valid.</summary>
internal sealed class DrawingMeasuredItemExtentIndex : DrawingSparseItemExtentIndex
{
    private readonly Node? _root;
    private readonly double _defaultExtent;
    internal override double TotalExtent { get; }

    internal DrawingMeasuredItemExtentIndex(int count, double defaultExtent)
        : this(count, defaultExtent, null) { }

    private DrawingMeasuredItemExtentIndex(int count, double defaultExtent, Node? root)
        : base(count, defaultExtent)
    {
        _defaultExtent = defaultExtent;
        _root = root;
        TotalExtent = count * defaultExtent + Sum(root);
        if (!Finite(TotalExtent) || TotalExtent < 0)
            throw new InvalidOperationException("The total item extent must be finite and non-negative.");
    }

    internal DrawingMeasuredItemExtentIndex WithMeasurements(IReadOnlyDictionary<int, double> changes,
        bool ignoreStaleIndexes = false)
    {
        if (changes is null) throw new ArgumentNullException(nameof(changes));
        if (changes.Count == 0) return this;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Virtual.Estimate.Update", nameof(DrawingMeasuredItemExtentIndex));
        var root = _root;
        foreach (var change in changes)
        {
            if (change.Key < 0 || change.Key >= Count)
            {
                if (!ignoreStaleIndexes)
                    throw new ArgumentOutOfRangeException(nameof(changes), "A measured index is outside the source.");
                Rendering.RenderPerformanceDiagnostics.Count("Virtual.Estimate.StaleIndex", nameof(DrawingMeasuredItemExtentIndex));
                continue;
            }
            if (!Finite(change.Value) || change.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(changes), "Each item extent must be finite and positive.");
            root = Set(root, change.Key, change.Value - _defaultExtent);
        }
        return ReferenceEquals(root, _root) ? this : new(Count, _defaultExtent, root);
    }

    internal override double GetOffset(int index)
    {
        if (index < 0 || index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        var delta = 0d;
        for (var node = _root; node is not null;)
        {
            if (index <= node.Index) node = node.Left;
            else { delta += Sum(node.Left) + node.Delta; node = node.Right; }
        }
        return index * _defaultExtent + delta;
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static double Sum(Node? node) => node?.Sum ?? 0;
    private static int Height(Node? node) => node?.Height ?? 0;

    private sealed class Node
    {
        internal readonly int Index, Height;
        internal readonly double Delta, Sum;
        internal readonly Node? Left, Right;
        internal Node(int index, double delta, Node? left, Node? right)
        {
            Index = index; Delta = delta; Left = left; Right = right;
            Height = 1 + Math.Max(DrawingMeasuredItemExtentIndex.Height(left), DrawingMeasuredItemExtentIndex.Height(right));
            Sum = DrawingMeasuredItemExtentIndex.Sum(left) + delta + DrawingMeasuredItemExtentIndex.Sum(right);
            if (!Finite(Sum)) throw new InvalidOperationException("The total item extent must be finite.");
        }
    }

    private static Node Set(Node? node, int index, double delta)
    {
        if (node is null) return new(index, delta, null, null);
        if (index == node.Index)
            return delta == node.Delta ? node : new(index, delta, node.Left, node.Right);
        var left = node.Left; var right = node.Right;
        if (index < node.Index) left = Set(left, index, delta); else right = Set(right, index, delta);
        if (ReferenceEquals(left, node.Left) && ReferenceEquals(right, node.Right)) return node;
        if (Height(left) - Height(right) > 1)
        {
            var pivot = left!;
            if (Height(pivot.Left) >= Height(pivot.Right))
                return new(pivot.Index, pivot.Delta, pivot.Left, new(node.Index, node.Delta, pivot.Right, right));
            var middle = pivot.Right!;
            return new(middle.Index, middle.Delta, new(pivot.Index, pivot.Delta, pivot.Left, middle.Left),
                new(node.Index, node.Delta, middle.Right, right));
        }
        if (Height(right) - Height(left) > 1)
        {
            var pivot = right!;
            if (Height(pivot.Right) >= Height(pivot.Left))
                return new(pivot.Index, pivot.Delta, new(node.Index, node.Delta, left, pivot.Left), pivot.Right);
            var middle = pivot.Left!;
            return new(middle.Index, middle.Delta, new(node.Index, node.Delta, left, middle.Left),
                new(pivot.Index, pivot.Delta, middle.Right, pivot.Right));
        }
        return new(node.Index, node.Delta, left, right);
    }
}
