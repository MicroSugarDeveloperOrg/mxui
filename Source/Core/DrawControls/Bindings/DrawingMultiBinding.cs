using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One child of a <see cref="DrawingMultiBinding"/>: a one-way recipe with its own source and options.</summary>
public sealed class DrawingMultiBindingChild
{
    public DrawingMultiBindingChild(DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (segments is null || segments.Length == 0) throw new ArgumentException("A child binding needs a path.", nameof(segments));
        Binding = DrawingStyleBinding.DataContext(options, segments);
    }

    public DrawingMultiBindingChild(DrawingStyleBinding binding)
    {
        Binding = binding ?? throw new ArgumentNullException(nameof(binding));
        if (binding.IsMulti) throw new ArgumentException("Nested multi-bindings are not supported.", nameof(binding));
    }

    internal DrawingStyleBinding Binding { get; }
}

/// <summary>
/// Standard XAML MultiBinding (OneWay): observes several sources and combines their values with a
/// <see cref="IMultiValueConverter"/>, a composite StringFormat ("{0} {1}"), or else the first value. Until every
/// child has a value the target takes FallbackValue (when set); a null result takes TargetNullValue (when set).
/// </summary>
public sealed class DrawingMultiBinding : BindingBase
{
    /// <summary>The slot child observers evaluate against: object-typed, so child values stay raw until combined.</summary>
    internal static readonly BindableProperty<DrawingElement, object?> ChildSlotProperty =
        BindableProperty<DrawingElement, object?>.CreateAttached("MultiBindingChild", null);
    private static readonly object Unset = new();
    private readonly DrawingMultiBindingChild[] _children;
    private readonly IMultiValueConverter? _converter;
    private readonly object? _parameter;
    private readonly DrawingBindingValueOptions _options;
    private readonly object? _stringFormat;
    private IDisposable? _subscription;
    private DrawingElement? _target;
    private BindableProperty? _property;
    private bool _disposed;

    /// <summary>由页面编译器使用。</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public DrawingMultiBinding(bool hasFallbackValue, object? fallbackValue, IBindableValueFactory formatFactory,
        IMultiValueConverter? converter, object? converterParameter, bool hasTargetNullValue, object? targetNullValue, params DrawingMultiBindingChild[] children)
        : this(converter, converterParameter, null, hasFallbackValue, fallbackValue, hasTargetNullValue, targetNullValue, children)
    {
        _stringFormat = formatFactory ?? throw new ArgumentNullException(nameof(formatFactory));
    }

    public DrawingMultiBinding(IMultiValueConverter? converter, object? converterParameter, string? stringFormat,
        bool hasFallbackValue, object? fallbackValue, bool hasTargetNullValue, object? targetNullValue, params DrawingMultiBindingChild[] children)
    {
        if (children is null || children.Length == 0) throw new ArgumentException("A multi-binding needs at least one child binding.", nameof(children));
        _children = (DrawingMultiBindingChild[])children.Clone();
        _converter = converter; _parameter = converterParameter; _stringFormat = stringFormat;
        _options = new DrawingBindingValueOptions(hasFallbackValue, fallbackValue, hasTargetNullValue, targetNullValue);
    }

    internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingMultiBinding));
        if (target is not DrawingElement) throw new ArgumentException("A multi-binding requires a DrawingElement target.", nameof(target));
        targetProperty.ValidateOwner(target);
        if (_converter is null && _stringFormat is not null && targetProperty.PropertyType != typeof(string) && targetProperty.PropertyType != typeof(object))
            throw new ArgumentException("MultiBinding StringFormat requires a String target property.", nameof(targetProperty));
        if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource) throw new NotSupportedException("MultiBinding is OneWay.");
        if (_target is not null && (!ReferenceEquals(_target, target) || !ReferenceEquals(_property, targetProperty)))
            throw new InvalidOperationException("This binding is already attached to another target property.");
    }

    internal override void Attach(BindableObject target, BindableProperty targetProperty)
    {
        ValidateTarget(target, targetProperty);
        if (_target is not null) return;
        _target = (DrawingElement)target; _property = targetProperty;
        try
        {
            var subscription = Observe(_target, target, targetProperty, (hasValue, value) =>
            {
                if (_disposed) return;
                if (hasValue) target.SetValueFromBinding(targetProperty, value, this);
                else target.ResetValueFromBinding(targetProperty, this);
            });
            if (_disposed) subscription.Dispose();
            else _subscription = subscription;
        }
        catch { _target = null; _property = null; throw; }
    }

    internal IDisposable Observe(DrawingElement scope, BindableObject target, BindableProperty property, Action<bool, object?> publish)
    {
        var subscription = new Subscription(this, scope, target, property, publish);
        try { subscription.Start(); return subscription; }
        catch { subscription.Dispose(); throw; }
    }

    private sealed class Subscription(DrawingMultiBinding recipe, DrawingElement scope, BindableObject target,
        BindableProperty property, Action<bool, object?> publish) : IDisposable
    {
        private readonly List<IDisposable> _observers = new();
        private readonly object?[] _values = Enumerable.Repeat(Unset, recipe._children.Length).ToArray();
        private bool _disposed;

        internal void Start()
        {
            for (var index = 0; index < _values.Length; index++)
            {
                var slot = index;
                _observers.Add(recipe._children[index].Binding.ObserveChild(scope, (hasValue, value) =>
                {
                    if (_disposed) return;
                    _values[slot] = hasValue ? value : Unset;
                    if (_observers.Count >= _values.Length) Publish();
                }));
            }
            if (recipe._stringFormat is IBindableValueFactory factory)
                _observers.Add(new DrawingBindingOptionValues.FormatSlot(target, factory, Publish));
            Publish();
        }

        private void Publish()
        {
            try
            {
                var ready = Array.IndexOf(_values, Unset) < 0;
                object? result = null;
                if (ready)
                {
                    var culture = CultureInfo.CurrentCulture;
                    result = recipe._converter is { } converter
                        ? converter.Convert(_values.ToList(), property.PropertyType, recipe._parameter, culture)
                        : recipe._stringFormat is string format ? string.Format(culture, format, _values) : _values[0];
                    if (recipe._converter is null && _observers[_observers.Count - 1] is DrawingBindingOptionValues.FormatSlot slot)
                    {
                        try { result = string.Format(culture, slot.Read(), _values); }
                        catch (FormatException)
                        {
                            publish(true, Convert.ToString(result, culture));
                            throw;
                        }
                    }
                }
                if (_disposed) return;
                DrawingBindingValueEvaluator.Evaluate(scope, property, recipe._options, ready, result, publish,
                    alreadyConverted: recipe._converter is not null);
                target.ClearValidationErrors(property, this);
            }
            catch (Exception error) when (!_disposed && error is FormatException or OverflowException)
            {
                target.SetValidationErrors(property, this, [new(error.Message, DataValidationErrorKind.Conversion)]);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var observer in _observers) observer.Dispose();
            _observers.Clear();
            target.ClearValidationErrors(property, this);
        }
    }

    public override void Dispose()
    {
        if (_disposed) return;
        if (_property is not null && _target?.ReleaseBinding(_property, this) == true) return;
        _disposed = true;
        _subscription?.Dispose();
        _subscription = null;
        _target = null;
        _property = null;
    }
}
