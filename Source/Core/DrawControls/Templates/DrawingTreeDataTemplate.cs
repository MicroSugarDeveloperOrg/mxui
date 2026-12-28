using System.Collections;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>AOT-safe header factory plus a typed-delegate hierarchy accessor.</summary>
public sealed class DrawingTreeDataTemplate : IDrawingTreeDataTemplate, IDrawingTypedDataTemplate, IDrawingContextualDataTemplate
{
    private readonly DrawingDataTemplate _headers;
    private readonly Func<object?, IEnumerable?> _children;
    internal IReadOnlyList<string>? ChildrenPropertyNames { get; }
    public DrawingTreeDataTemplate(Func<object?, IDrawingElement> factory, Func<object?, IEnumerable?> children, Type? dataType = null, string[]? childPropertyNames = null)
    { _headers = new DrawingDataTemplate(factory, dataType); _children = children ?? throw new ArgumentNullException(nameof(children)); ChildrenPropertyNames = childPropertyNames?.ToArray(); }
    public DrawingTreeDataTemplate(Func<object?, IDrawingElement?, IDrawingElement> factory, Func<object?, IEnumerable?> children, Type? dataType = null, string[]? childPropertyNames = null)
    { _headers = new DrawingDataTemplate(factory, dataType); _children = children ?? throw new ArgumentNullException(nameof(children)); ChildrenPropertyNames = childPropertyNames?.ToArray(); }
    public Type? DataType => _headers.DataType;
    public bool Match(object? item) => _headers.Match(item);
    public IDrawingElement Create(object? item) => _headers.Create(item);
    public IDrawingElement Create(object? item, IDrawingElement host) => _headers.Create(item, host);
    public IEnumerable? GetChildren(object? item) => _children(item);
}
