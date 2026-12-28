using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Target-specific values for markup factories used in binding fallback options.</summary>
internal sealed class DrawingBindingOptionValues : IDisposable
{
    private readonly List<IDisposable> _subscriptions = new(2);
    private bool _ready, _disposed;

    internal static DrawingBindingValueOptions? Attach(DrawingBindingValueOptions? options,
        BindableObject target, BindableProperty property, Action changed, out DrawingBindingOptionValues? lease)
    {
        lease = null;
        var observable = options?.Converter?.ObservableConverter;
        if (options is null || observable is null && options.FallbackValue is not IBindableValueFactory && options.TargetNullValue is not IBindableValueFactory)
            return options;

        var binding = new DrawingBindingOptionValues();
        try
        {
            if (observable is not null && target is DrawingElement element)
                binding._subscriptions.Add(new ConverterSubscription(element, observable, changed));
            var fallback = Bind(options.FallbackValue);
            var targetNull = Bind(options.TargetNullValue);
            var resolved = new DrawingBindingValueOptions(options.HasFallbackValue, fallback, options.HasTargetNullValue, targetNull,
                options.Converter, options.HasConverterParameter, options.ConverterParameter, options.StringFormat, options.Mode,
                options.UpdateSourceTrigger);
            binding._ready = true;
            lease = binding;
            return resolved;
        }
        catch
        {
            binding.Dispose();
            throw;
        }

        object? Bind(object? value)
        {
            if (value is not IBindableValueFactory factory) return value;
            var result = factory.Evaluate(target, property);
            if (result is BindingBase)
                throw new InvalidOperationException("A binding option cannot itself target a property binding.");
            if (result is not IBindableValueSource source) return result;

            var slot = new ValueSlot();
            binding._subscriptions.Add(source.Subscribe((hasValue, updated) =>
            {
                if (binding._disposed) return;
                slot.HasValue = hasValue;
                slot.Value = updated;
                if (binding._ready) changed();
            }));
            return slot;
        }
    }

    // A shared resource must not retain detached template instances. Refresh on
    // remount even when no part of the DataContext path changed while detached.
    private sealed class ConverterSubscription : IDisposable
    {
        private readonly DrawingElement _element;
        private readonly INotifyPropertyChanged _converter;
        private readonly Action _refresh;
        private bool _observing, _disposed;

        internal ConverterSubscription(DrawingElement element, INotifyPropertyChanged converter, Action refresh)
        {
            _element = element;
            _converter = converter;
            _refresh = refresh;
            if (element.IsPresentationLoaded) Start();
            element.Loaded += Loaded;
            element.Unloaded += Unloaded;
        }

        private void Start()
        {
            if (_observing) return;
            _converter.PropertyChanged += Changed;
            _observing = true;
        }

        private void Loaded(object? sender, EventArgs args)
        {
            if (_disposed || !_element.IsPresentationLoaded) return;
            Start();
            _refresh();
        }

        private void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (_observing) _refresh();
        }

        private void Unloaded(object? sender, EventArgs args)
        {
            if (!_observing) return;
            _observing = false;
            _converter.PropertyChanged -= Changed;
        }

        public void Dispose()
        {
            _disposed = true;
            _element.Loaded -= Loaded;
            _element.Unloaded -= Unloaded;
            Unloaded(null, EventArgs.Empty);
        }
    }

    internal sealed class ValueSlot
    {
        internal bool HasValue { get; set; }
        internal object? Value { get; set; }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var subscription in _subscriptions) subscription.Dispose();
        _subscriptions.Clear();
    }
}
