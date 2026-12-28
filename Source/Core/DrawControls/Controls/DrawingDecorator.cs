using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Structural single-child layout; its borrowed child outlives the decorator.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Child))]
public class DrawingDecorator : DrawingContentPresenter, IDrawingDecorator
{
    public DrawingDecorator() : base(observeTemplates: false) { }
    protected override bool DrawOwnBackground => false;
    protected override bool UsesContentProperties => false;
    // Child is structural, not projected content: template ownership and traversal must include it.
    internal override bool IsBorrowed(IDrawingElement element) => false;
    public static readonly BindableProperty<DrawingDecorator, IDrawingElement?> ChildProperty =
        BindableProperty<DrawingDecorator, IDrawingElement?>.Create(nameof(Child), null,
            validateValue: static (border, child) => border.CanAccept(child),
            propertyChanged: static (border, oldValue, newValue) => border.ChangeChild(oldValue, newValue),
            options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingElement? Child { get => GetValue(ChildProperty); set => SetValue(ChildProperty, value); }
    private bool CanAccept(IDrawingElement? child)
    {
        if (child is null || ReferenceEquals(child, Child)) return true;
        if (child.IsDisposed || child is IDrawingRoot || child.VisualParent is not null || child.LogicalParent is not null || child.TemplatedParent is not null) return false;
        for (IDrawingElement? parent = this; parent is not null; parent = parent.LogicalParent ?? parent.TemplatedParent)
            if (ReferenceEquals(parent, child)) return false;
        for (IDrawingElement? parent = this; parent is not null; parent = parent.VisualParent)
            if (ReferenceEquals(parent, child)) return false;
        return true;
    }
    private void ChangeChild(IDrawingElement? oldValue, IDrawingElement? newValue)
    {
        // Logical ownership and visual presentation must settle together. An
        // intermediate logical detach can otherwise withdraw an implicit theme
        // before the visual unload marks the old presentation as suspended.
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        OnChildChanging();
        if (oldValue is not null) { oldValue.Disposed -= ChildDisposed; LogicalOnlyChildren.Remove(oldValue); }
        Present(null);
        if (newValue is not null) { LogicalOnlyChildren.Add(newValue); newValue.Disposed += ChildDisposed; }
        Present(newValue);
        OnChildChanged();
    }
    protected virtual void OnChildChanging() { }
    protected virtual void OnChildChanged() { }
    private void ChildDisposed(object? sender, EventArgs e) { if (ReferenceEquals(sender, Child)) Child = null; }
    protected override void OnDispose()
    {
        if (Child is { } child) child.Disposed -= ChildDisposed;
        base.OnDispose();
    }
}
