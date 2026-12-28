namespace MicroSugar.Mxui.DrawControls;

/// <summary>Owned generated container; its item is data, not an owned drawing element.</summary>
public class DrawingItemContainer : DrawingContentControl
{
    public object? Item { get; protected set; }
    internal IDrawingDataTemplate? SelectedDataTemplate { get; set; }
    internal IDrawingElement? SelectedDataTemplateScope { get; set; }
    internal IDrawingRecyclingDataTemplate? RecyclingTemplate { get; set; }
    private IDrawingElement? _generated;
    private long _restoredFactoryRevision;
    private IDrawingRecyclingDataTemplate? _retainedTemplate;
    internal IDrawingElement? RetainedTemplateScope { get; private set; }
    protected DrawingItemContainer() { }

    internal DrawingItemContainer(object? item, IDrawingDataTemplate template)
    {
        try { Activate(item, template); }
        catch { Dispose(); throw; }
    }

    internal virtual bool CanRecycle => !IsDisposed && VisualParent is null && LogicalParent is null &&
        StyleClasses.Count == 0 &&
        HasPropertyStateOutside(DataContextProperty, TemplateProperty) == false;

    internal virtual void Deactivate()
    {
        if (RecyclingTemplate is { } reusable && _generated is { IsDisposed: false } root)
        {
            reusable.Reset(root);
            root.DataContext = null;
            _retainedTemplate = reusable;
            RetainedTemplateScope = SelectedDataTemplateScope;
        }
        else { Template = null; _generated = null; }
        SelectedDataTemplate = null;
        SelectedDataTemplateScope = null;
        DataContext = null;
        Item = null;
    }

    internal virtual void Activate(object? item, IDrawingDataTemplate template)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingItemContainer));
        if (Item is not null || Template is not null && _retainedTemplate is null)
            throw new InvalidOperationException("An active item container cannot be reused.");
        if (_retainedTemplate is not null)
        {
            var reusable = _retainedTemplate; _retainedTemplate = null;
            RetainedTemplateScope = null;
            if (ReferenceEquals(reusable, RecyclingTemplate) && _generated is { IsDisposed: false } root)
            {
                Item = item; DataContext = item;
                root.DataContext = item;
                reusable.Rebind(root, item);
                return;
            }
            Template = null; _generated = null;
        }
        Item = item;
        DataContext = item;
        Template = new DrawingControlTemplate(_ =>
        {
            var generated = DrawingTree.CreateDataTemplate(template, Item, this);
            if (ReferenceEquals(generated, Item))
                throw new InvalidOperationException("An item template cannot return its borrowed data item as an owned visual.");
            _generated = generated;
            return generated;
        });
    }

    internal bool RestoreDataTemplateFactory(IDrawingElement expected, DrawingDataTemplate template, object? item, IDrawingElement scope)
    {
        if (IsDisposed || !ReferenceEquals(TemplateRoot, expected) || !ReferenceEquals(_generated, expected)) return false;
        _restoredFactoryRevision++;
        Template = new DrawingControlTemplate(_ =>
        {
            var root = template.Create(item, scope);
            if (ReferenceEquals(root, item)) throw new InvalidOperationException("An item template cannot own its borrowed item.");
            _generated = root;
            return root;
        });
        return true;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var revision = _restoredFactoryRevision;
        var size = base.MeasureOverride(constraint);
        // This one framework-owned replacement restores the authoritative tree
        // during the deferred root's first measure. Finish that new root now;
        // arbitrary user template replacement retains the base reentrancy rule.
        if (revision == _restoredFactoryRevision || IsDisposed || TemplateRoot is not { IsDisposed: false } root) return size;
        root.Measure(constraint.Width, constraint.Height);
        return !IsDisposed && !root.IsDisposed && ReferenceEquals(root, TemplateRoot) ? root.DesiredSize : Size.Zero;
    }
    protected override void OnDispose()
    {
        try { base.OnDispose(); }
        finally { _generated = null; _retainedTemplate = null; RecyclingTemplate = null; RetainedTemplateScope = null; }
    }
}
