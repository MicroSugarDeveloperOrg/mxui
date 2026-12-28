using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Nonvisual definitions borrow the owning grid's DataContext and resource scope.</summary>
internal sealed class DrawingGridDefinitionBinding(DrawingGrid grid, DrawingBindingValueOptions? options,
    DrawingBindingPathSegment[] segments) : BindingBase
{
    private BindableObject? target;
    private BindableProperty? property;
    private DrawingDataContextPathObserver? observer;
    private bool disposed;
    internal override void ValidateTarget(BindableObject value, BindableProperty field)
    {
        if (disposed || grid.IsDisposed) throw new ObjectDisposedException(nameof(DrawingGridDefinitionBinding));
        if (value is not (RowDefinition or ColumnDefinition)) throw new ArgumentException("A track definition is required.");
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            throw new NotSupportedException("Definition declarations currently support OneWay and OneTime bindings.");
        field.ValidateOwner(value);
    }
    internal override void Attach(BindableObject value, BindableProperty field)
    {
        ValidateTarget(value, field);
        target = value; property = field;
        var resolved = false;
        observer = new DrawingDataContextPathObserver(grid, field, options, segments, (hasValue, result) =>
        {
            if (disposed || resolved) return;
            if (hasValue) value.SetValueFromBinding(field, result, this);
            else value.ResetValueFromBinding(field, this);
            if (hasValue && options?.Mode == BindingMode.OneTime && DrawingBindingWriteback.ResolveTerminal(grid.DataContext, segments) is not null)
            { resolved = true; observer?.Dispose(); }
        }, valueTarget: value);
        if (resolved) { observer.Dispose(); observer = null; }
    }
    public override void Dispose()
    {
        if (disposed) return;
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        disposed = true; observer?.Dispose(); observer = null; target = null; property = null;
    }
}
