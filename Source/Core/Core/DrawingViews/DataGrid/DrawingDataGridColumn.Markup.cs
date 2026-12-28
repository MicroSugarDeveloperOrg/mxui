using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingDataGridColumn
{
    private Dictionary<BindableProperty, MarkupValue>? _markupValues;
    private WeakReference<IDrawingDataGrid>? _markupOwner;
    private bool _markupSuspended;

    private sealed class MarkupValue(IBindableValueFactory factory)
    {
        internal IBindableValueFactory Factory { get; } = factory;
        internal BindingBase? Binding { get; set; }
        internal bool Attaching { get; set; }
    }

    private IDrawingDataGrid? MarkupOwner => _markupOwner is not null && _markupOwner.TryGetTarget(out var owner) ? owner : null;

    internal void SetMarkupValue(BindableProperty property, IBindableValueFactory factory)
    {
        var owner = DataGrid ?? throw new InvalidOperationException("A column markup value requires an owning DataGrid.");
        if (owner.IsDisposed) throw new ObjectDisposedException(nameof(DrawingDataGridColumn));
        if (_markupValues is null)
        {
            _markupValues = new();
            _markupOwner = new(owner);
            owner.Loaded += ResumeMarkup;
            owner.Unloaded += SuspendMarkup;
            owner.Disposed += DisposeMarkup;
        }

        var entry = new MarkupValue(factory);
        _markupValues.TryGetValue(property, out var previous);
        _markupValues[property] = entry;
        try
        {
            if (previous is not null) ReleaseMarkupBinding(property, previous);
            AttachMarkupValue(property, entry);
        }
        catch
        {
            if (_markupValues?.TryGetValue(property, out var current) == true && ReferenceEquals(current, entry))
                _markupValues.Remove(property);
            throw;
        }
    }

    private void AttachMarkupValue(BindableProperty property, MarkupValue entry)
    {
        if (_markupSuspended || MarkupOwner?.IsDisposed != false || entry.Binding is not null || entry.Attaching) return;
        entry.Attaching = true;
        try
        {
            var binding = BindableValueSubscription.ApplyLocalValue(this, property, entry.Factory);
            if (_markupSuspended || _markupValues?.TryGetValue(property, out var current) != true || !ReferenceEquals(current, entry))
                binding?.Dispose();
            else if (binding is not null)
                entry.Binding = binding;
            else
                _markupValues.Remove(property);
        }
        finally { entry.Attaching = false; }
    }

    private void ReleaseMarkupBinding(BindableProperty property, MarkupValue entry)
    {
        var binding = entry.Binding;
        entry.Binding = null;
        if (binding is null) return;
        if (!IsPropertySetting(property)) { binding.Dispose(); return; }
        // A source publication can synchronously remove its column. Release the
        // binding when the property store has finished that write.
        BindableValueWriteCompleted += AfterWrite;
        void AfterWrite(BindableProperty written)
        {
            if (written != property) return;
            BindableValueWriteCompleted -= AfterWrite;
            binding.Dispose();
        }
    }

    private void SuspendMarkup(object? sender, EventArgs args)
    {
        _markupSuspended = true;
        ReleaseMarkupBindings(_markupValues);
    }

    private void ResumeMarkup(object? sender, EventArgs args)
    {
        _markupSuspended = false;
        if (_markupValues is null) return;
        foreach (var entry in _markupValues.ToArray()) AttachMarkupValue(entry.Key, entry.Value);
    }

    private void DisposeMarkup(object? sender, EventArgs args) => MarkupOwnerChanged(null);

    private void MarkupOwnerChanged(IDrawingDataGrid? newOwner)
    {
        var owner = MarkupOwner;
        if (ReferenceEquals(owner, newOwner) || _markupValues is null) return;
        if (owner is not null)
        {
            owner.Loaded -= ResumeMarkup;
            owner.Unloaded -= SuspendMarkup;
            owner.Disposed -= DisposeMarkup;
        }
        var values = _markupValues;
        _markupValues = null;
        _markupOwner = null;
        _markupSuspended = false;
        ReleaseMarkupBindings(values);
    }

    private void ReleaseMarkupBindings(Dictionary<BindableProperty, MarkupValue>? values)
    {
        if (values is null) return;
        List<Exception>? errors = null;
        foreach (var entry in values.ToArray())
        {
            try { ReleaseMarkupBinding(entry.Key, entry.Value); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors is not null) throw new AggregateException(errors);
    }
}
