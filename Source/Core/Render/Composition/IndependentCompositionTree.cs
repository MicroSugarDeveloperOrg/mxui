namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>One complete forest in paint order. Bounds remain layer-local to the declared parent;
/// the parent's transform, clip and group opacity apply to every descendant.</summary>
public sealed class IndependentCompositionTree
{
    public IReadOnlyList<IndependentCompositionTreeNode> Nodes { get; }
    public IndependentCompositionTree(IReadOnlyList<IndependentCompositionTreeNode> nodes)
    {
        if (nodes is null) throw new ArgumentNullException(nameof(nodes));
        if (nodes.Count > 16) throw new ArgumentException("Native tree layer budget exceeded.", nameof(nodes));
        var copy = nodes.ToArray(); var visited = new HashSet<IIndependentCompositionLayer>();
        foreach (var node in copy)
        {
            if (node is null || node.Layer.IsDisposed || !visited.Add(node.Layer)) throw new ArgumentException("Null, released or duplicate tree node.", nameof(nodes));
            // Parent-first order is also a bounded acyclicity proof and deterministic sibling order.
            if (node.Parent is { } parent && !visited.Contains(parent)) throw new ArgumentException("A parent must precede its children.", nameof(nodes));
            if (ReferenceEquals(node.Layer, node.Parent)) throw new ArgumentException("A node cannot parent itself.", nameof(nodes));
        }
        Nodes = Array.AsReadOnly(copy);
    }
}

public sealed class IndependentCompositionTreeNode
{
    public IIndependentCompositionLayer Layer { get; }
    public IIndependentCompositionLayer? Parent { get; }
    public Rect? Clip { get; }
    public IndependentCompositionTreeNode(IIndependentCompositionLayer layer, IIndependentCompositionLayer? parent = null, Rect? clip = null)
    {
        Layer = layer ?? throw new ArgumentNullException(nameof(layer)); Parent = parent;
        if (clip is { } r && (double.IsNaN(r.X) || double.IsNaN(r.Y) || double.IsNaN(r.Width) || double.IsNaN(r.Height) ||
            double.IsInfinity(r.X) || double.IsInfinity(r.Y) || double.IsInfinity(r.Right) || double.IsInfinity(r.Bottom) || r.Width < 0 || r.Height < 0 ||
            Math.Abs(r.Left) > 1e8 || Math.Abs(r.Top) > 1e8 || Math.Abs(r.Right) > 1e8 || Math.Abs(r.Bottom) > 1e8 || r.Width > 1e8 || r.Height > 1e8))
            throw new ArgumentOutOfRangeException(nameof(clip));
        Clip = clip;
    }
}

/// <summary>Optional real hierarchy consumer. SetTree changes only structure/clips/order, never
/// animation origins or pixels. A complete plan is validated before any native mutation.</summary>
public interface IRenderSurfaceIndependentCompositionTreeFeature : IRenderSurfaceFeature
{
    void SetTree(IndependentCompositionTree tree);
}
