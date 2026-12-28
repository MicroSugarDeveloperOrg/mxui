using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Tree-relative binding with reflection-free source accessors.</summary>
public sealed class DrawingSourceBinding : BindingBase
{
    private readonly DrawingSourceReference _reference;
    private readonly Func<IDrawingElement, object?>? _read;
    private readonly Action<IDrawingElement, object?>? _write;
    private readonly string? _sourcePropertyName;
    private readonly DrawingBindingPathSegment[]? _segments;
    private readonly DrawingBindingValueOptions? _options;
    private DrawingElement? _target;
    private BindableProperty? _property;
    private IDisposable? _observer;
    private DrawingBindingWriteback? _writeback;
    private bool _disposed;
    private bool _oneTimeResolved;

    public DrawingSourceBinding(DrawingSourceReference reference, Func<IDrawingElement, object?> read,
        string? sourcePropertyName = null, DrawingBindingValueOptions? options = null,
        Action<IDrawingElement, object?>? write = null)
    {
        _reference = reference ?? throw new ArgumentNullException(nameof(reference));
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _write = write;
        _sourcePropertyName = sourcePropertyName;
        _options = options;
        Mode = options?.Mode ?? BindingMode.OneWay;
    }

    public DrawingSourceBinding(DrawingSourceReference reference, DrawingBindingValueOptions? options,
        DrawingBindingPathSegment firstSegment, params DrawingBindingPathSegment[] additionalSegments)
    {
        _reference = reference ?? throw new ArgumentNullException(nameof(reference));
        if (firstSegment is null) throw new ArgumentNullException(nameof(firstSegment));
        if (additionalSegments is null || additionalSegments.Any(segment => segment is null))
            throw new ArgumentException("Binding path segments cannot be null.", nameof(additionalSegments));
        _segments = [firstSegment, .. additionalSegments];
        _options = options;
        Mode = options?.Mode ?? BindingMode.OneWay;
    }

    internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingSourceBinding));
        if (target is not DrawingElement)
            throw new ArgumentException("A drawing source binding requires a DrawingElement target.", nameof(target));
        targetProperty.ValidateOwner(target);
        if (_options?.StringFormat is not null && targetProperty.PropertyType != typeof(string) && targetProperty.PropertyType != typeof(object))
            throw new ArgumentException("Binding StringFormat requires a String target property.", nameof(targetProperty));
        if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
            (_segments is null ? _write is null : _segments[^1].Write is null))
            throw new ArgumentException("Source-writing binding requires a writable source property.", nameof(targetProperty));
        if (_target is not null && (!ReferenceEquals(_target, target) || !ReferenceEquals(_property, targetProperty)))
            throw new InvalidOperationException("This binding is already attached to another property.");
    }

    internal override void Attach(BindableObject target, BindableProperty targetProperty)
    {
        ValidateTarget(target, targetProperty);
        if (_target is not null) return;
        _target = (DrawingElement)target;
        _property = targetProperty;
        try
        {
            if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            {
                Func<object?> resolve = _segments is null
                    ? () => DrawingTree.ResolveSource(_target, _reference)
                    : () => DrawingBindingWriteback.ResolveTerminal(
                        DrawingTree.ResolveBindingSource(_target, _reference), _segments);
                Action<object, object?> write = _segments is null
                    ? (source, value) => _write!((IDrawingElement)source, value)
                    : _segments[^1].Write!;
                _writeback = new DrawingBindingWriteback(_target, targetProperty, resolve, write,
                    () => Mode == BindingMode.OneWayToSource ||
                        _target.GetValueSourceWithoutAnimation(targetProperty) == ValueSource.Binding, _options);
            }
            void Publish(bool hasValue, object? value)
            {
                if (_disposed || _target is null || _property is null) return;
                if (Mode == BindingMode.OneWayToSource) { _writeback?.PushCurrent(); return; }
                _writeback?.BeginSourceUpdate();
                try
                {
                    if (hasValue) _target.SetValueFromBinding(_property, value, this);
                    else _target.ResetValueFromBinding(_property, this);
                }
                finally { _writeback?.EndSourceUpdate(); }
                if (Mode == BindingMode.OneTime && hasValue &&
                    (_segments is null ? DrawingTree.ResolveSource(_target, _reference) :
                        DrawingBindingWriteback.ResolveTerminal(
                            DrawingTree.ResolveBindingSource(_target, _reference), _segments)) is not null)
                { _oneTimeResolved = true; _observer?.Dispose(); _observer = null; }
            }
            _observer = _segments is null
                ? new DrawingSourceObserver(_target, targetProperty, _reference,
                    Mode == BindingMode.OneWayToSource ? static _ => null : _read!,
                    _sourcePropertyName, _options, Publish,
                    observeSourceProperty: Mode != BindingMode.OneWayToSource)
                : new DrawingSourcePathObserver(_target, targetProperty, _reference, _options,
                    _segments, Publish, sourceOnly: Mode == BindingMode.OneWayToSource);
            if (_oneTimeResolved) { _observer.Dispose(); _observer = null; }
        }
        catch { _writeback?.Dispose(); _writeback = null; _target = null; _property = null; throw; }
    }

    /// <inheritdoc />
    public override bool UpdateSource() => _writeback?.Flush() ?? false;

    public override void Dispose()
    {
        if (_disposed) return;
        var target = _target;
        var property = _property;
        if (property is not null && target?.ReleaseBinding(property, this) == true) return;
        _disposed = true;
        _observer?.Dispose();
        _writeback?.Dispose();
        _observer = null;
        _writeback = null;
        _target = null;
        _property = null;
    }
}
