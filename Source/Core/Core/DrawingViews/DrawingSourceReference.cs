namespace MicroSugar.Mxui.DrawControls;

public enum DrawingSourceKind
{
    Self,
    ElementName,
    Ancestor,
    TemplatedParent
}

public enum DrawingAncestorTree
{
    Logical,
    Visual
}

/// <summary>A tree-relative source description with an explicit ancestor tree.</summary>
public sealed class DrawingSourceReference
{
    private DrawingSourceReference(DrawingSourceKind kind, string? name, Type? ancestorType, int ancestorLevel,
        DrawingAncestorTree ancestorTree = DrawingAncestorTree.Logical)
    {
        Kind = kind;
        Name = name;
        AncestorType = ancestorType;
        AncestorLevel = ancestorLevel;
        AncestorTree = ancestorTree;
    }

    public DrawingSourceKind Kind { get; }
    public string? Name { get; }
    public Type? AncestorType { get; }
    public int AncestorLevel { get; }
    public DrawingAncestorTree AncestorTree { get; }

    public static DrawingSourceReference Self { get; } = new(DrawingSourceKind.Self, null, null, 0);
    public static DrawingSourceReference TemplatedParent { get; } = new(DrawingSourceKind.TemplatedParent, null, null, 0);

    public static DrawingSourceReference ElementName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A nonempty name is required.", nameof(name));
        return new(DrawingSourceKind.ElementName, name, null, 0);
    }

    public static DrawingSourceReference Ancestor(Type ancestorType, int level = 1)
        => Ancestor(ancestorType, level, DrawingAncestorTree.Logical);

    public static DrawingSourceReference Ancestor(Type ancestorType, int level, DrawingAncestorTree tree)
    {
        if (ancestorType is null) throw new ArgumentNullException(nameof(ancestorType));
        if (!typeof(IDrawingElement).IsAssignableFrom(ancestorType))
            throw new ArgumentException("Ancestor type must implement IDrawingElement.", nameof(ancestorType));
        if (level < 1) throw new ArgumentOutOfRangeException(nameof(level));
        if (tree is not (DrawingAncestorTree.Logical or DrawingAncestorTree.Visual))
            throw new ArgumentOutOfRangeException(nameof(tree));
        return new(DrawingSourceKind.Ancestor, null, ancestorType, level, tree);
    }

    public static DrawingSourceReference Ancestor<TElement>(int level = 1)
        where TElement : IDrawingElement => Ancestor(typeof(TElement), level);

    public static DrawingSourceReference Ancestor<TElement>(int level, DrawingAncestorTree tree)
        where TElement : IDrawingElement => Ancestor(typeof(TElement), level, tree);
}
