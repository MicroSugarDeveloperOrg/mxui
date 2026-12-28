using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Nonvisual command declarations borrow their owner's typed DataContext path and lifetime.</summary>
internal sealed class DrawingInputBindingExpression(DrawingElement owner, DrawingBindingValueOptions? options,
    DrawingBindingPathSegment[] segments) : BindingBase
{
    private BindableObject? target;
    private BindableProperty? property;
    private DrawingDataContextPathObserver? observer;
    private bool disposed;
    private bool publishing;
    private bool disposeRequested;
    internal override void ValidateTarget(BindableObject value, BindableProperty field)
    {
        if (disposed || owner.IsDisposed) throw new ObjectDisposedException(nameof(DrawingInputBindingExpression));
        if (value is not (InputBinding or DrawingInline)) throw new ArgumentException("An InputBinding or text inline target is required.");
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            throw new NotSupportedException("Input declarations support OneWay and OneTime DataContext bindings.");
        field.ValidateOwner(value);
    }
    internal override void Attach(BindableObject value, BindableProperty field)
    {
        ValidateTarget(value, field); target = value; property = field;
        var resolved = false;
        observer = new DrawingDataContextPathObserver(owner, field, options, segments, (hasValue, result) =>
        {
            if (disposed || resolved) return;
            publishing = true;
            try
            {
                if (hasValue) value.SetValueFromBinding(field, result, this);
                else value.ResetValueFromBinding(field, this);
            }
            finally
            {
                publishing = false;
                if (disposeRequested) Dispose();
            }
            if (disposed) return;
            if (hasValue && options?.Mode == BindingMode.OneTime && DrawingBindingWriteback.ResolveTerminal(owner.DataContext, segments) is not null)
            { resolved = true; observer?.Dispose(); }
        }, valueTarget: value);
        if (resolved) { observer.Dispose(); observer = null; }
    }
    public override void Dispose()
    {
        if (disposed) return;
        if (publishing) { disposeRequested = true; return; }
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        disposed = true; observer?.Dispose(); observer = null; target = null; property = null;
    }
}
