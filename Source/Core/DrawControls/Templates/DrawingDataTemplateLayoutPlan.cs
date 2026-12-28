using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Build-time description of a passive data template. The ordinary factory remains authoritative
/// on renderers which do not explicitly accept this description.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingDataTemplateLayoutPlan
{
    public DrawingDataTemplateLayoutPlan(DrawingDataTemplateLayoutNode[] nodes, DrawingDataTemplateLayoutBinding[] bindings)
    {
        if (nodes is null || nodes.Length == 0) throw new ArgumentException("A layout plan needs a root.", nameof(nodes));
        for (var i = 0; i < nodes.Length; i++)
            if (nodes[i] is null || nodes[i].Parent < -1 || nodes[i].Parent >= i || (i > 0 && nodes[i].Parent < 0))
                throw new ArgumentException("Layout nodes must form one parent-first tree.", nameof(nodes));
        if (bindings is null) throw new ArgumentNullException(nameof(bindings));
        foreach (var binding in bindings)
            if (binding is null || binding.Node < 0 || binding.Node >= nodes.Length)
                throw new ArgumentException("A binding must name a layout node.", nameof(bindings));
        Nodes = Array.AsReadOnly((DrawingDataTemplateLayoutNode[])nodes.Clone());
        Bindings = Array.AsReadOnly((DrawingDataTemplateLayoutBinding[])bindings.Clone());
    }
    public IReadOnlyList<DrawingDataTemplateLayoutNode> Nodes { get; }
    public IReadOnlyList<DrawingDataTemplateLayoutBinding> Bindings { get; }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingDataTemplateLayoutNode
{
    public DrawingDataTemplateLayoutNode(int parent, Type elementType)
    { Parent = parent; ElementType = elementType ?? throw new ArgumentNullException(nameof(elementType)); }
    public int Parent { get; }
    public Type ElementType { get; }
}

/// <summary>Statically generated getter; no reflective property access or runtime code generation.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingDataTemplateLayoutBinding
{
    public DrawingDataTemplateLayoutBinding(int node, BindableProperty property, Func<object?, object?> read)
        : this(node, property, read, null) { }
    /// <summary>Bindable source identity for compiled OneWay control-template slots.</summary>
    public DrawingDataTemplateLayoutBinding(int node, BindableProperty property, Func<object?, object?> read, BindableProperty? sourceProperty)
    { Node = node; Property = property ?? throw new ArgumentNullException(nameof(property)); Read = read ?? throw new ArgumentNullException(nameof(read)); SourceProperty = sourceProperty; }
    public BindableProperty? SourceProperty { get; }
    public int Node { get; }
    public BindableProperty Property { get; }
    public Func<object?, object?> Read { get; }
}

/// <summary>Optional layout feature, selected per surface rather than per application.</summary>
internal interface IDrawingDataTemplateLayoutFeature : IRenderSurfaceFeature
{
    IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item);
}

/// <summary>Independent opt-in for passive control-template layouts. The same static node/value protocol is reused.</summary>
internal interface IDrawingControlTemplateLayoutFeature : IDrawingDataTemplateLayoutFeature { }

/// <summary>Optional reuse of a qualified prototype's resolved presentation values.
/// Identity is scope-local and must be held weakly by caches. A version change invalidates
/// every cached value; bindings remain item-local. The original feature is the fallback.</summary>
internal interface IDrawingDataTemplateLayoutPrototypeFeature : IDrawingDataTemplateLayoutFeature
{
    IDrawingDataTemplateLayoutPresentation? TryCreate(DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item, object prototypeIdentity, long prototypeVersion);
}

/// <summary>Optional in-place refresh with unchanged layout metrics. False must leave
/// the borrowed presentation unchanged; the owner then uses creation/factory fallback.</summary>
internal interface IDrawingDataTemplateLayoutPrototypeUpdateFeature : IDrawingDataTemplateLayoutPrototypeFeature
{
    bool TryUpdate(IDrawingDataTemplateLayoutPresentation presentation, DrawingDataTemplateLayoutPlan plan,
        IReadOnlyList<IDrawingElement> styledPrototype, object? item, object prototypeIdentity, long prototypeVersion);
}

/// <summary>A passive browser-layout island. The owner still participates in the Drawing layout and input tree.</summary>
internal interface IDrawingDataTemplateLayoutPresentation : IDisposable
{
    void Update(object? item);
    Size Measure(Size constraint);
    void Draw(IDrawingContext context, Size size);
}

/// <summary>Optional vector/CSS presentation lifetime. Opting in retains the same lease
/// across density-only changes on the same surface generation. Measure/Draw must use
/// current logical geometry; detach, generation changes and explicit resource release still retire it.</summary>
internal interface IDrawingDataTemplateLayoutDensityBehavior
{
    bool RetainOnDensityChange { get; }
}
/// <summary>Optional value negotiation. A declined live value materializes the ordinary template;
/// existing presentations keep their Update contract and exceptions are not swallowed.
/// Accepted values must be visible to the next Measure/Draw; consumers may coalesce native submissions until then.</summary>
internal interface IDrawingDataTemplateLayoutValueUpdates
{
    bool TryUpdate(object? item);
}

/// <summary>Marks a context which can paint an accepted data-template layout island.
/// Other contexts require the ordinary factory before layout and painting.</summary>
internal interface IDrawingDataTemplateLayoutDrawingContext : IDrawingContext { }
