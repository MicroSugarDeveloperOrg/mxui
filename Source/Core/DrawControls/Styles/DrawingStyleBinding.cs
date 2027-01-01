using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Statically generated binding streams, owned by the matching style rather than the local value slot.</summary>
public sealed class DrawingStyleBinding : IBindableValueFactory
{
    private readonly Func<DrawingElement, BindableObject, BindableProperty, Action<bool, object?>, IDisposable> _observe;
    private readonly bool _oneTime;
    private DrawingBindingPathSegment[]? _plainItemPath;
    private IDrawingDataTemplate? _itemTemplate;
    internal IDrawingDataTemplate ItemTemplate => _itemTemplate ??= new DrawingDataTemplate(item => CreateLabel(item));

    internal DrawingTextBlock CreateLabel(object? item)
    {
        var caption = new DrawingTextBlock { DataContext = item };
        BindableValueSubscription.ApplyLocal(caption, DrawingTextBlock.TextProperty, this);
        return caption;
    }

    internal string ItemText(object? item)
    {
        // Filtering a large source must not materialize a visual or subscribe per row.
        if (_plainItemPath is not null)
        {
            foreach (var segment in _plainItemPath)
            {
                if (!segment.SourceType.IsInstanceOfType(item)) return "";
                item = segment.Read(item!);
            }
            return item?.ToString() ?? "";
        }
        using var label = CreateLabel(item);
        return label.Text ?? "";
    }
    private DrawingStyleBinding(Func<DrawingElement, BindableObject, BindableProperty, Action<bool, object?>, IDisposable> observe,
        DrawingBindingValueOptions? options = null)
    {
        if (options?.Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            throw new ArgumentException("Style bindings are OneWay or OneTime; source-writing bindings belong on control properties.", nameof(options));
        _observe = observe; _oneTime = options?.Mode == BindingMode.OneTime;
    }

    internal bool IsMulti { get; private set; }

    /// <summary>Creates a fresh, one-way group of observers for each style or template target.</summary>
    public static DrawingStyleBinding Multi(IMultiValueConverter? converter, object? converterParameter, string? stringFormat,
        bool hasFallbackValue, object? fallbackValue, bool hasTargetNullValue, object? targetNullValue,
        params DrawingMultiBindingChild[] children)
    {
        var recipe = new DrawingMultiBinding(converter, converterParameter, stringFormat, hasFallbackValue, fallbackValue,
            hasTargetNullValue, targetNullValue, children);
        return Multi(recipe);
    }

    internal static DrawingStyleBinding Multi(DrawingMultiBinding recipe)
        => new DrawingStyleBinding(recipe.Observe) { IsMulti = true };

    internal IDisposable ObserveChild(DrawingElement target, Action<bool, object?> publish)
        => new Stream(this, target, target, DrawingMultiBinding.ChildSlotProperty).Subscribe(publish);

    public static DrawingStyleBinding Template(BindableProperty source)
        => Template(source, null);

    public static DrawingStyleBinding Template(BindableProperty source, DrawingBindingValueOptions? options)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        return new((target, valueTarget, property, publish) => new DrawingSourceObserver(target, property,
            DrawingSourceReference.TemplatedParent,
            owner => owner is BindableObject bindable && source.IsValidOwner(bindable.GetType())
                ? bindable.GetValue(source) : throw new InvalidOperationException("TemplateBinding source has an incompatible owner."),
            source.Name, options, publish, valueTarget: valueTarget), options);
    }

    public static DrawingStyleBinding DataContext(DrawingBindingValueOptions? options,
        params DrawingBindingPathSegment[] segments)
    {
        var path = (DrawingBindingPathSegment[])segments.Clone();
        return new((target, valueTarget, property, publish) => new DrawingDataContextPathObserver(target, property, options, path, publish, valueTarget: valueTarget), options)
        {
            // Compiled bindings also emit an empty options object when no conversion was requested.
            _plainItemPath = (options is null or { HasFallbackValue: false, HasTargetNullValue: false,
                Converter: null, StringFormat: null }) && !path.Any(segment => segment.IsIndexer) ? path : null
        };
    }
    public static DrawingStyleBinding Source(DrawingSourceReference reference, Func<IDrawingElement, object?> read,
        string? sourcePropertyName, DrawingBindingValueOptions? options = null)
        => new((target, valueTarget, property, publish) => new DrawingSourceObserver(target, property, reference, read,
            sourcePropertyName, options, publish, valueTarget: valueTarget), options);

    public static DrawingStyleBinding Source(DrawingSourceReference reference, DrawingBindingValueOptions? options,
        DrawingBindingPathSegment firstSegment, params DrawingBindingPathSegment[] additionalSegments)
    {
        if (firstSegment is null) throw new ArgumentNullException(nameof(firstSegment));
        var path = new[] { firstSegment }.Concat(additionalSegments).ToArray();
        return new((target, valueTarget, property, publish) => new DrawingSourcePathObserver(target, property,
            reference, options, path, publish, valueTarget: valueTarget), options);
    }

    public static DrawingStyleBinding ResourceSource(DrawingBindingResourceSource source,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        var path = (DrawingBindingPathSegment[])segments.Clone();
        return new((target, valueTarget, property, publish) =>
        {
            var resolver = new DrawingBindingSourceResolver(target, source);
            try { return new ObserverLease(new DrawingDataContextPathObserver(target, property, options, path, publish, sourceResolver: resolver, valueTarget: valueTarget), resolver); }
            catch { resolver.Dispose(); throw; }
        }, options);
    }

    public object Evaluate(BindableObject target, BindableProperty property)
        => (target as DrawingElement ?? (target as DrawingDataGridColumn)?.DataGrid as DrawingElement) is { } drawing
            ? new Stream(this, drawing, target, property)
            : throw new ArgumentException("Drawing style bindings require a drawing scope.", nameof(target));

    internal object EvaluateForTarget(DrawingElement drawing, BindableObject valueTarget, BindableProperty property)
        => new Stream(this, drawing, valueTarget, property);

    private sealed class ObserverLease(IDisposable observer, IDisposable source) : IDisposable
    { public void Dispose() { try { observer.Dispose(); } finally { source.Dispose(); } } }

    private sealed class Stream(DrawingStyleBinding factory, DrawingElement target, BindableObject valueTarget, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            var lease = new StreamLease(factory, target, valueTarget, property, publish);
            try { lease.Start(); return lease; }
            catch { lease.Dispose(); throw; }
        }
    }
    private sealed class StreamLease(DrawingStyleBinding factory, DrawingElement target,
        BindableObject valueTarget, BindableProperty property, Action<bool, object?> publish) : IDisposable
    {
        private IDisposable? _observer;
        private bool _disposed, _resolved;
        internal void Start()
        {
            var observer = factory._observe(target, valueTarget, property, (hasValue, value) =>
            {
                if (_disposed || _resolved) return;
                publish(hasValue, value);
                if (hasValue && factory._oneTime) { _resolved = true; _observer?.Dispose(); _observer = null; }
            });
            if (_disposed || _resolved) observer.Dispose(); else _observer = observer;
        }
        public void Dispose() { if (_disposed) return; _disposed = true; _observer?.Dispose(); _observer = null; }
    }
}
