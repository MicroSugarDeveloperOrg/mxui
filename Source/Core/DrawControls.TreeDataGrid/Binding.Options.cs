using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;
public abstract partial class DrawingTreeDataGridBinding
{
    internal virtual bool IsOneTime => false;
    internal virtual bool IsSourceOnly => false;

    public BindingBase ToPropertyBinding() => new PropertyBinding(this);
    public static object UnsetValue { get; } = new();

    public DrawingTreeDataGridBinding WithOptions(DrawingBindingValueOptions options, DrawingElement? resourceHost = null) => new OptionBinding(this, options ?? throw new ArgumentNullException(nameof(options)), resourceHost);
    public DrawingTreeDataGridBinding WithHost(DrawingElement host, Func<DrawingElement, object?> resolve) => new HostBinding(this, host, resolve);
    private sealed class Snapshot(object? value)
    {
        internal object? Value { get; } = value;
    }

    private sealed class OptionBinding(DrawingTreeDataGridBinding inner, DrawingBindingValueOptions options, DrawingElement? resourceHost) : DrawingTreeDataGridBinding
    {
        private readonly ConditionalWeakTable<object, Snapshot> _snapshots = new();
        private Snapshot? _nullSnapshot;
        internal override bool IsOneTime => options.Mode == BindingMode.OneTime;
        internal override bool IsSourceOnly => options.Mode == BindingMode.OneWayToSource;

        private readonly DrawingTreeDataGridBinding _innerBinding = inner;
        private readonly WeakReference<DrawingElement>? _resourceHost = resourceHost is null ? null : new(resourceHost);
        private DrawingElement? ResourceHost => _resourceHost?.TryGetTarget(out var host) == true && !host.IsDisposed ? host : null;
        private bool HasDynamicOptions => options.FallbackValue is DrawingBindingDynamicResource || options.TargetNullValue is DrawingBindingDynamicResource || options.ConverterParameter is DrawingBindingDynamicResource;
        internal override string? DirectPropertyName => IsOneTime || IsSourceOnly || HasDynamicOptions ? null : _innerBinding.DirectPropertyName;
        public override bool CanWrite => _innerBinding.CanWrite && options.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource;

        private object? Evaluate(object? item)
        {
            var value = _innerBinding.Read(item);
            if (!options.HasFallbackValue && !options.HasTargetNullValue && options.Converter is null && options.StringFormat is null &&
                (value is not DrawingBindingDynamicResource || ResourceHost is not null))
                return value;
            if (ResourceHost is { } host)
            {
                object? result = UnsetValue;
                DrawingBindingValueEvaluator.Evaluate(host, DrawingElement.DataContextProperty, options, !ReferenceEquals(value, UnsetValue), value, (hasValue, converted) => result = hasValue ? converted : UnsetValue);
                return result;
            }

            // WPF: FallbackValue and TargetNullValue are shown as given, without StringFormat.
            var formatted = true;
            if (ReferenceEquals(value, UnsetValue))
            {
                if (!options.HasFallbackValue)
                    return UnsetValue;
                value = options.FallbackValue; formatted = false;
            }
            else
            {
                if (options.Converter is { } converter)
                    value = options.HasConverterParameter ? converter.Convert(value, options.ConverterParameter) : converter.Convert(value);
                if (value is null && options.HasTargetNullValue)
                { value = options.TargetNullValue; formatted = false; }
            }

            if (value is DrawingBindingDynamicResource)
                return UnsetValue;
            return formatted && options.StringFormat is { } format ? string.Format(CultureInfo.InvariantCulture, format, value) : value;
        }

        public override object? Read(object? item)
        {
            if (IsSourceOnly)
                return item is null ? _nullSnapshot?.Value : _snapshots.TryGetValue(item, out var current) ? current.Value : null;
            if (!IsOneTime)
                return Evaluate(item);
            if (item is null && _nullSnapshot is not null)
                return _nullSnapshot.Value;
            if (item is not null && _snapshots.TryGetValue(item, out var saved))
                return saved.Value;
            var value = Evaluate(item);
            if (ReferenceEquals(value, UnsetValue))
                return value;
            if (item is null)
                _nullSnapshot = new(value);
            else
                value = _snapshots.GetValue(item, _ => new(value)).Value;
            return value;
        }

        public override void Write(object? item, object? value)
        {
            if (!TryWrite(item, value, out var error))
                throw new FormatException(error);
        }

        internal override bool TryWrite(object? item, object? value, out string? error)
        {
            error = null;
            if (!CanWrite)
                throw new InvalidOperationException("The binding is read only.");
            var targetValue = value;
            if (ResourceHost is { } host)
            {
                if (!DrawingBindingValueEvaluator.TryConvertBack(host, DrawingElement.DataContextProperty, options, value, out value, out var conversionError))
                {
                    if (conversionError is not null)
                    {
                        error = conversionError;
                        return false;
                    }
                    throw new InvalidOperationException("The converter parameter resource is unavailable.");
                }
            }
            else if (options.Converter is { } converter)
            {
                value = options.HasConverterParameter ? converter.ConvertBack(value, options.ConverterParameter) : converter.ConvertBack(value);
                if (BindingText.TryGetConversionError(value, out var conversionError))
                {
                    error = conversionError;
                    return false;
                }
            }
            if (!_innerBinding.TryWrite(item, value, out error))
                return false;
            if (IsSourceOnly)
            {
                if (item is null)
                    _nullSnapshot = new(targetValue);
                else
                {
                    _snapshots.Remove(item);
                    _snapshots.Add(item, new(targetValue));
                }
            }
            return true;
        }

        public override bool TryParse(string text, CultureInfo culture, out object? value) => _innerBinding.TryParse(text, culture, out value);
        public override IDisposable Observe(object? item, Action changed) => options.Mode is BindingMode.OneTime or BindingMode.OneWayToSource ? new TreeGridLease(() =>
        {
        }) : HasDynamicOptions ? new OptionObservation(this, item, changed) : _innerBinding.Observe(item, changed);
        private sealed class OptionObservation : IDisposable
        {
            private readonly OptionBinding _binding;
            private readonly Action _changed;
            private readonly List<ResourceWatcher> _resources = new();
            private readonly EventHandler _scopeChanged;
            private IDisposable? _inner;
            private bool _disposed;
            public OptionObservation(OptionBinding binding, object? item, Action changed)
            {
                _binding = binding;
                _changed = changed;
                var weak = new WeakReference<OptionObservation>(this);
                _scopeChanged = (_, _) =>
                {
                    if (weak.TryGetTarget(out var owner))
                        owner.Rewire();
                };
                _inner = binding._innerBinding.Observe(item, changed);
                if (binding.ResourceHost is { } host)
                {
                    host.ResourcesChanged += _scopeChanged;
                    host.AncestryChanged += _scopeChanged;
                    host.Disposed += _scopeChanged;
                    UpdateResources(host);
                }
            }

            private sealed class ResourceWatcher : IDrawingResourceObserver, IDisposable
            {
                private readonly WeakReference<OptionObservation> _owner;
                private readonly WeakReference<DrawingResourceDictionary> _source;
                internal DrawingResourceDictionary? Source => _source.TryGetTarget(out var source) ? source : null;

                public ResourceWatcher(OptionObservation owner, DrawingResourceDictionary source)
                {
                    _owner = new(owner);
                    _source = new(source);
                    source.AddObserver(this);
                }

                public bool IsAlive => _owner.TryGetTarget(out var owner) && !owner._disposed;

                public void Changed(DrawingResourceDictionary source, DrawingResourceChangedEventArgs args)
                {
                    if (_owner.TryGetTarget(out var owner) && !owner._disposed)
                        owner._changed();
                    else
                        source.RemoveObserver(this);
                }

                public void Dispose()
                {
                    if (Source is { } source)
                        source.RemoveObserver(this);
                }
            }

            private void UpdateResources(DrawingElement host)
            {
                var next = new HashSet<DrawingResourceDictionary>();
                var seen = new HashSet<IDrawingElement>();
                for (IDrawingElement? node = host; node is not null && seen.Add(node); node = node.LogicalParent ?? node.TemplatedParent)
                    next.Add(node.Resources);
                foreach (var observer in _resources.ToArray())
                    if (observer.Source is not { } source || !next.Contains(source))
                    {
                        observer.Dispose();
                        _resources.Remove(observer);
                    }

                foreach (var source in next)
                    if (!_resources.Any(observer => ReferenceEquals(observer.Source, source)))
                        _resources.Add(new(this, source));
            }

            private void Rewire()
            {
                if (_disposed)
                    return;
                if (_binding.ResourceHost is not { } host)
                {
                    Dispose();
                    return;
                }

                UpdateResources(host);
                _changed();
            }

            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                _inner?.Dispose();
                _inner = null;
                if (_binding._resourceHost?.TryGetTarget(out var host) == true)
                {
                    host.ResourcesChanged -= _scopeChanged;
                    host.AncestryChanged -= _scopeChanged;
                    host.Disposed -= _scopeChanged;
                }

                foreach (var observer in _resources)
                    observer.Dispose();
                _resources.Clear();
            }
        }
    }

    private sealed class HostBinding : DrawingTreeDataGridBinding
    {
        private readonly DrawingTreeDataGridBinding _inner;
        private Snapshot? _snapshot;
        internal override bool IsOneTime => _inner.IsOneTime;
        internal override bool IsSourceOnly => _inner.IsSourceOnly;

        internal readonly WeakReference<DrawingElement> Host;
        private readonly Func<DrawingElement, object?> _resolve;
        internal object? Resolve() => Host.TryGetTarget(out var host) && !host.IsDisposed ? _resolve(host) : null;
        public HostBinding(DrawingTreeDataGridBinding inner, DrawingElement host, Func<DrawingElement, object?> resolve)
        {
            _inner = inner;
            Host = new(host ?? throw new ArgumentNullException(nameof(host)));
            _resolve = resolve ?? throw new ArgumentNullException(nameof(resolve));
        }

        public override bool CanWrite => _inner.CanWrite;

        public override object? Read(object? item)
        {
            if (_snapshot is not null)
                return _snapshot.Value;
            var value = _inner.Read(Resolve());
            if (IsOneTime && !ReferenceEquals(value, UnsetValue))
                _snapshot = new(value);
            return value;
        }

        public override void Write(object? item, object? value) => _inner.Write(Resolve(), value);
        internal override bool TryWrite(object? item, object? value, out string? error) => _inner.TryWrite(Resolve(), value, out error);
        public override bool TryParse(string text, CultureInfo culture, out object? value) => _inner.TryParse(text, culture, out value);
        public override IDisposable Observe(object? item, Action changed) => new HostObservation(this, changed);
        private sealed class HostObservation : IDisposable
        {
            private readonly HostBinding _binding;
            private readonly Action _changed;
            private IDisposable? _inner;
            private WeakReference<object>? _root;
            private WeakReference<DrawingNameScope>? _scope;
            private readonly EventHandler _hostChanged;
            private readonly EventHandler<DrawingNameChangedEventArgs> _nameChanged;
            private bool _disposed;
            public HostObservation(HostBinding binding, Action changed)
            {
                _binding = binding;
                _changed = changed;
                var weak = new WeakReference<HostObservation>(this);
                _hostChanged = (_, _) =>
                {
                    if (weak.TryGetTarget(out var owner))
                        owner.Rebind(true);
                };
                _nameChanged = (_, _) =>
                {
                    if (weak.TryGetTarget(out var owner))
                        owner.Rebind(true);
                };
                if (binding.Host.TryGetTarget(out var host))
                {
                    host.AncestryChanged += _hostChanged;
                    host.Invalidated += _hostChanged;
                    host.Disposed += _hostChanged;
                }

                Rebind(false);
            }

            private void Rebind(bool notify)
            {
                if (_disposed)
                    return;
                var root = _binding.Resolve();
                object? previous = null;
                _root?.TryGetTarget(out previous);
                if (_binding.Host.TryGetTarget(out var host))
                {
                    var scope = DrawingTree.GetNearestNameScope(host);
                    DrawingNameScope? oldScope = null;
                    _scope?.TryGetTarget(out oldScope);
                    if (!ReferenceEquals(scope, oldScope))
                    {
                        if (oldScope is not null)
                            oldScope.Changed -= _nameChanged;
                        _scope = scope is null ? null : new(scope);
                        if (scope is not null)
                            scope.Changed += _nameChanged;
                    }
                }

                if (ReferenceEquals(root, previous) && _inner is not null)
                    return;
                _inner?.Dispose();
                _inner = null;
                _root = root is null ? null : new(root);
                _inner = _binding._inner.Observe(root, _changed);
                if (notify)
                    _changed();
            }

            public void Dispose()
            {
                if (_disposed)
                    return;
                _disposed = true;
                _inner?.Dispose();
                _inner = null;
                if (_binding.Host.TryGetTarget(out var host))
                {
                    host.AncestryChanged -= _hostChanged;
                    host.Invalidated -= _hostChanged;
                    host.Disposed -= _hostChanged;
                }

                if (_scope?.TryGetTarget(out var scope) == true)
                    scope.Changed -= _nameChanged;
                _scope = null;
                _root = null;
            }
        }
    }
}
