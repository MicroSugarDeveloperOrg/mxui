using System.ComponentModel;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Data;

/// <summary>Type-inferred factories for explicit-source, reflection-free bindings.</summary>
public static class TypedBinding
{
    /// <summary>Bind a model exposing a conventional Changed event. Supply static event adapters;
    /// the binding owns weak observation and preserves a local draft during its own writeback.</summary>
    public static TypedBinding<TSource, TValue> FromEvent<TSource, TValue>(TSource source, Func<TSource, TValue> read, string sourceProperty,
        Action<TSource, EventHandler> addChanged, Action<TSource, EventHandler> removeChanged,
        Action<TSource, TValue>? write = null) where TSource : class
        => new(source, read, sourceProperty, write is null ? BindingMode.OneWay : BindingMode.TwoWay, write,
            addChanged ?? throw new ArgumentNullException(nameof(addChanged)), removeChanged ?? throw new ArgumentNullException(nameof(removeChanged)));
    public static TypedBinding<TSource, TValue> Create<TSource, TValue>(TSource source,
        Func<TSource, TValue> read, string sourceProperty, BindingMode mode = BindingMode.OneWay)
        where TSource : class => new(source, read, sourceProperty, mode);

    public static TypedBinding<TSource, TValue> Create<TSource, TValue>(TSource source,
        Func<TSource, TValue> read, string sourceProperty, Action<TSource, TValue> write,
        BindingMode mode = BindingMode.TwoWay) where TSource : class => new(source, read, sourceProperty, mode, write);
}

/// <summary>AOT-safe explicit-source binding shared by native and drawing objects.</summary>
public sealed class TypedBinding<TSource, TValue> : BindingBase where TSource : class
{
    private TSource? source;
    private Func<TSource, TValue>? read;
    private readonly string sourceProperty;
    private BindableObject? target;
    private BindableProperty? property;
    private bool disposed;
    private readonly Action<TSource, TValue>? write;
    private DataValidationObserver? validation;
    private bool updating;
    private IDisposable? sourceSubscription;
    private readonly Action<TSource, EventHandler>? _addChanged, _removeChanged;
    private void RootChanged(object? sender, DrawingRootChangedEventArgs args)
    {
        validation?.Dispose(); validation = null;
        if (target is null || property is null || disposed) return;
        target.ClearValidationErrors(property, this);
        if (args.NewRoot is not null && DataValidationObserver.CanObserve(source))
        { validation = new(target, property); validation.Observe(source, sourceProperty); }
    }
    public TypedBinding(TSource source, Func<TSource, TValue> read, string sourceProperty, BindingMode mode = BindingMode.OneWay)
        : this(source, read, sourceProperty, mode, null) { }
    public TypedBinding(TSource source, Func<TSource, TValue> read, string sourceProperty, BindingMode mode,
        Action<TSource, TValue>? write)
        : this(source, read, sourceProperty, mode, write, null, null) { }
    internal TypedBinding(TSource source, Func<TSource, TValue> read, string sourceProperty, BindingMode mode,
        Action<TSource, TValue>? write, Action<TSource, EventHandler>? addChanged, Action<TSource, EventHandler>? removeChanged)
    {
        this.source = source ?? throw new ArgumentNullException(nameof(source));
        this.read = read ?? throw new ArgumentNullException(nameof(read));
        this.sourceProperty = !string.IsNullOrWhiteSpace(sourceProperty) ? sourceProperty : throw new ArgumentException("A property name is required.");
        if (mode is BindingMode.TwoWay or BindingMode.OneWayToSource && write is null) throw new ArgumentException("A writer is required.", nameof(write));
        if (mode is not (BindingMode.OneWay or BindingMode.OneTime or BindingMode.TwoWay or BindingMode.OneWayToSource)) throw new ArgumentOutOfRangeException(nameof(mode));
        this.write = write;
        _addChanged = addChanged; _removeChanged = removeChanged;
        Mode = mode;
    }
    internal override void ValidateTarget(BindableObject value, BindableProperty field)
    {
        if (disposed) throw new ObjectDisposedException(nameof(TypedBinding<TSource, TValue>));
        field.ValidateOwner(value);
        if (target is not null && (!ReferenceEquals(target, value) || !ReferenceEquals(property, field)))
            throw new InvalidOperationException("The binding is already attached.");
    }
    internal override void Attach(BindableObject value, BindableProperty field)
    {
        ValidateTarget(value, field);
        if (target is not null) return;
        target = value; property = field;
        try
        {
            if (Mode != BindingMode.OneTime && _addChanged is not null)
                sourceSubscription = new WeakEventSubscription<TSource, TypedBinding<TSource, TValue>>(source!, this, _addChanged, _removeChanged!,
                    static (binding, _, _) => { if (!binding.updating) binding.Update(); });
            else if (Mode != BindingMode.OneTime && source is INotifyPropertyChanged observable)
                sourceSubscription = new WeakPropertySubscription<TypedBinding<TSource, TValue>>(observable, this,
                    static (binding, sender, args) => binding.Changed(sender, args));
            if (value is IDrawingRootAware root) root.VisualRootChanged += RootChanged;
            if (DataValidationObserver.CanObserve(source))
            { validation = new(value, field); validation.Observe(source, sourceProperty); }
            if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource) value.BindableValueWriteCompleted += TargetChanged;
            if (Mode == BindingMode.OneWayToSource) TargetChanged(field); else Update();
        }
        catch { Dispose(); throw; }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    { if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == sourceProperty) Update(); }
    private void Update()
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        void Apply()
        {
            var currentTarget = target; var currentProperty = property; var currentRead = read; var currentSource = source;
            if (disposed || currentTarget is null || currentProperty is null || currentRead is null || currentSource is null) return;
            bool Current() => !disposed && ReferenceEquals(target, currentTarget) && ReferenceEquals(property, currentProperty);
            if (Mode == BindingMode.OneWayToSource) { validation?.Refresh(); return; }
            updating = true;
            try
            {
                var result = currentRead(currentSource);
                if (!Current()) return; // A source getter may synchronously detach this binding.
                currentTarget.SetValueFromBinding(currentProperty, result, this);
                if (!Current()) return; // Target notifications may dispose/replace it too.
                currentTarget.ClearValidationErrors(currentProperty, this); validation?.Refresh();
            }
            catch (Exception error)
            {
                if (Current()) currentTarget.SetValidationErrors(currentProperty, this, [new(error.Message, DataValidationErrorKind.Conversion)]);
            }
            finally { updating = false; }
        }
        if (dispatcher?.IsInvokeRequired == true) dispatcher.Invoke(Apply); else Apply();
    }
    private void TargetChanged(BindableProperty changed)
    {
        if (disposed || updating || !ReferenceEquals(property, changed) || target is null || source is null || write is null) return;
        updating = true;
        try { write(source, (TValue)target.GetValueWithoutAnimation(changed)!); target.ClearValidationErrors(changed, this); validation?.Refresh(); }
        catch (Exception error) { target.SetValidationErrors(changed, this, [new(error.Message, DataValidationErrorKind.SourceWrite)]); }
        finally { updating = false; }
    }
    public override void Dispose()
    {
        if (disposed) return;
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        disposed = true;
        if (target is not null) { target.BindableValueWriteCompleted -= TargetChanged; if (target is IDrawingRootAware root) root.VisualRootChanged -= RootChanged; if (property is not null) target.ClearValidationErrors(property, this); }
        validation?.Dispose(); validation = null;
        sourceSubscription?.Dispose(); sourceSubscription = null;
        target = null; property = null; source = null; read = null;
    }
}
