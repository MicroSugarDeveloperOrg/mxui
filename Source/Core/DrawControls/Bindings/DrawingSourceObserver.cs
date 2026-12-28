using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shared ElementName/relative-source observation, independent of value priority.</summary>
internal sealed class DrawingSourceObserver : IDisposable
{
    private readonly DrawingElement _target;
    private readonly BindableObject _valueTarget;
    private readonly BindableProperty _property;
    private readonly DrawingSourceReference _reference;
    private readonly Func<IDrawingElement, object?> _read;
    private readonly string? _sourcePropertyName;
    private readonly bool _observeSourceProperty;
    private readonly bool _plainTemplateBinding;
    private readonly DrawingBindingValueOptions? _options;
    private readonly DrawingBindingOptionValues? _optionValues;
    private readonly Action<bool, object?> _publish;
    private readonly List<DrawingResourceDictionary> _resourceSubscriptions = new();
    private readonly object? _fallbackResourceKey;
    private readonly object? _targetNullResourceKey;
    private readonly object? _converterParameterResourceKey;
    private object? _source;
    private readonly bool _objectSource;
    private IDisposable? _sourceProperties;
    private DrawingNameScope? _scope;
    private bool _disposed;
    private bool _reportedMissingPopupAncestor;
    private readonly DrawingBindingValidation? _validation;

    internal DrawingSourceObserver(DrawingElement target, BindableProperty property,
        DrawingSourceReference reference, Func<IDrawingElement, object?> read,
        string? sourcePropertyName, DrawingBindingValueOptions? options,
        Action<bool, object?> publish, bool observeSourceProperty = true, bool plainTemplateBinding = false,bool objectSource=false, BindableObject? valueTarget = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _property = property ?? throw new ArgumentNullException(nameof(property));
        _objectSource=objectSource;
        _reference = reference ?? throw new ArgumentNullException(nameof(reference));
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _sourcePropertyName = sourcePropertyName;
        _valueTarget = valueTarget ?? target;
        if (sourcePropertyName is not null) _validation = new(target, property, _valueTarget);
        _observeSourceProperty = observeSourceProperty;
        _plainTemplateBinding = plainTemplateBinding;
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        _fallbackResourceKey = (options?.FallbackValue as DrawingBindingDynamicResource)?.Key;
        _targetNullResourceKey = (options?.TargetNullValue as DrawingBindingDynamicResource)?.Key;
        _converterParameterResourceKey = (options?.ConverterParameter as DrawingBindingDynamicResource)?.Key;
        target.AncestryChanged += OnAncestryChanged;
        try
        {
            _options = DrawingBindingOptionValues.Attach(options, _valueTarget, property, UpdateValue, out _optionValues);
            if (HasDynamicOptions) RebuildResourceSubscriptions();
            RefreshSource();
        }
        catch { Dispose(); throw; }
    }

    internal DrawingBindingValueOptions? ResolvedOptions => _options;

    private bool HasDynamicOptions => _fallbackResourceKey is not null || _targetNullResourceKey is not null ||
        _converterParameterResourceKey is not null;

    private void OnAncestryChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (HasDynamicOptions) RebuildResourceSubscriptions();
        RefreshSource(skipUnchangedSource: _plainTemplateBinding);
    }

    private void OnNameChanged(object? sender, DrawingNameChangedEventArgs e)
    {
        if (string.Equals(e.Name, _reference.Name, StringComparison.Ordinal)) RefreshSource();
    }

    private void OnSourceDisposed(object? sender, EventArgs e) => RefreshSource();

    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (!_disposed && e.Theme is null && (e.Key is null || Equals(e.Key, _fallbackResourceKey) ||
            Equals(e.Key, _targetNullResourceKey) || Equals(e.Key, _converterParameterResourceKey))) UpdateValue();
    }

    private void RebuildResourceSubscriptions()
        => DrawingResourceSubscriptions.Update(_target, _resourceSubscriptions, ResourceChanged);

    private void RefreshSource(bool skipUnchangedSource = false)
    {
        if (_disposed || _target.IsDisposed) return;
        var scope = _reference.Kind == DrawingSourceKind.ElementName
            ? DrawingTree.GetNearestNameScope(_target) : null;
        if (!ReferenceEquals(scope, _scope))
        {
            if (_scope is not null) _scope.Changed -= OnNameChanged;
            _scope = scope;
            if (_scope is not null) _scope.Changed += OnNameChanged;
        }
        var inOpenPopup = false;
        var source = _objectSource && _reference.Kind == DrawingSourceKind.ElementName
            ? DrawingTree.ResolveBindingSource(_target, _reference)
            : DrawingTree.ResolveSource(_target, _reference, out inOpenPopup);
        if (source is IDrawingElement {IsDisposed:true}) source = null;
        if (source is null && inOpenPopup && !_reportedMissingPopupAncestor)
        {
            _reportedMissingPopupAncestor = true;
            System.Diagnostics.Trace.TraceWarning(
                $"FindAncestor could not find '{_reference.AncestorType!.Name}' (level {_reference.AncestorLevel}) for '{_property.Name}' inside the popup. Use PlacementTarget to bind to a control outside it.");
        }
        // Plain TemplateBinding reads a registered property whose live INPC
        // subscription already publishes value/inheritance changes. Reattaching
        // the same owner does not require withdrawing/reinstalling that value.
        // General relative bindings and converters/resource options still refresh.
        if (skipUnchangedSource && source is not null && ReferenceEquals(source, _source)) return;
        if (!ReferenceEquals(source, _source))
        {
            _sourceProperties?.Dispose();
            _sourceProperties = null;
            if (_source is IDrawingElement oldElement) oldElement.Disposed -= OnSourceDisposed;
            _source = source;
            if (_observeSourceProperty && _source is INotifyPropertyChanged newNotifier)
                _sourceProperties = DrawingSourcePropertyObserver.Attach(newNotifier, _sourcePropertyName, UpdateValue);
            if (_source is IDrawingElement newElement) newElement.Disposed += OnSourceDisposed;
        }
        UpdateValue();
    }

    private void UpdateValue()
    {
        if (_disposed || _target.IsDisposed) return;
        // The path observer consumes the root object and validates only the terminal value.
        if (_objectSource)
        {
            _publish(_source is not null, _source);
            return;
        }
        _validation?.Observe(_source, _sourcePropertyName);
        try
        {
            DrawingBindingValueEvaluator.Evaluate(_target, _property, _options, _source is not null,
                _source is null ? null : _read((IDrawingElement)_source), _publish);
            _valueTarget.ClearValidationErrors(_property, this);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        { _valueTarget.SetValidationErrors(_property, this, [new(error.Message, DataValidationErrorKind.Conversion)]); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _optionValues?.Dispose();
        _validation?.Dispose();
        _valueTarget.ClearValidationErrors(_property, this);
        _target.AncestryChanged -= OnAncestryChanged;
        if (_scope is not null) _scope.Changed -= OnNameChanged;
        _sourceProperties?.Dispose();
        _sourceProperties = null;
        if (_source is IDrawingElement oldElement) oldElement.Disposed -= OnSourceDisposed;
        foreach (var dictionary in _resourceSubscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
        _resourceSubscriptions.Clear();
        _scope = null;
        _source = null;
    }
}
