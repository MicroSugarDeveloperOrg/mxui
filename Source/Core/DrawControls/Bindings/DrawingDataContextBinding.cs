using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One statically typed, reflection-free step in a DataContext binding path.</summary>
public sealed class DrawingBindingPathSegment
{
    public Type SourceType { get; }
    public Func<object, object?> Read { get; }
    public string PropertyName { get; }
    public Action<object, object?>? Write { get; }
    /// <summary>Indexer steps observe collection changes and treat missing entries as an unresolved path.</summary>
    public bool IsIndexer => PropertyName == "Item[]";

    public DrawingBindingPathSegment(Type sourceType, Func<object, object?> read, string propertyName,
        Action<object, object?>? write = null)
    {
        SourceType = sourceType ?? throw new ArgumentNullException(nameof(sourceType));
        Read = read ?? throw new ArgumentNullException(nameof(read));
        PropertyName = !string.IsNullOrWhiteSpace(propertyName)
            ? propertyName : throw new ArgumentException("A source property name is required.", nameof(propertyName));
        Write = write;
    }
}

/// <summary>A statically generated conversion delegate; no runtime member lookup is performed.</summary>
public sealed class DrawingBindingValueConverter
{
    /// <summary>Statically typed Boolean shorthand; nullable Boolean values remain null in both directions.</summary>
    public static DrawingBindingValueConverter BooleanNot { get; } = new(
        static value => value is bool boolean ? !boolean : value is null ? null : throw new InvalidCastException("Boolean negation requires a Boolean value."),
        static value => value is bool boolean ? !boolean : value is null ? null : throw new InvalidCastException("Boolean negation requires a Boolean value."));
    private readonly Func<object?, object?>? _convert;
    private readonly Func<object?, object?, object?>? _convertWithParameter;
    private readonly Func<object?, object?>? _convertBack;
    private readonly Func<object?, object?, object?>? _convertBackWithParameter;

    public DrawingBindingValueConverter(Func<object?, object?> convert)
        => _convert = convert ?? throw new ArgumentNullException(nameof(convert));

    public DrawingBindingValueConverter(Func<object?, object?, object?> convert)
        => _convertWithParameter = convert ?? throw new ArgumentNullException(nameof(convert));

    public DrawingBindingValueConverter(Func<object?, object?> convert, Func<object?, object?> convertBack)
    {
        _convert = convert ?? throw new ArgumentNullException(nameof(convert));
        _convertBack = convertBack ?? throw new ArgumentNullException(nameof(convertBack));
    }

    public DrawingBindingValueConverter(Func<object?, object?, object?> convert,
        Func<object?, object?, object?> convertBack)
    {
        _convertWithParameter = convert ?? throw new ArgumentNullException(nameof(convert));
        _convertBackWithParameter = convertBack ?? throw new ArgumentNullException(nameof(convertBack));
    }

    internal INotifyPropertyChanged? ObservableConverter { get; }

    /// <summary>Adapt the common native/drawing converter interface without runtime member discovery.</summary>
    public DrawingBindingValueConverter(IValueConverter converter, Type sourceType, Type targetType)
    {
        if (converter is null) throw new ArgumentNullException(nameof(converter));
        if (sourceType is null) throw new ArgumentNullException(nameof(sourceType));
        if (targetType is null) throw new ArgumentNullException(nameof(targetType));
        ObservableConverter = converter as INotifyPropertyChanged;
        _convert = value => converter.Convert(value, targetType, null, CultureInfo.InvariantCulture);
        _convertBack = value => converter.ConvertBack(value, sourceType, null, CultureInfo.InvariantCulture);
        _convertWithParameter = (value, parameter) => converter.Convert(value, targetType, parameter, CultureInfo.InvariantCulture);
        _convertBackWithParameter = (value, parameter) => converter.ConvertBack(value, sourceType, parameter, CultureInfo.InvariantCulture);
    }

    public bool CanConvertBack => _convertBack is not null || _convertBackWithParameter is not null;

    public object? Convert(object? value) => _convert is not null ? _convert(value) :
        throw new InvalidOperationException("This converter requires a parameter.");

    public object? Convert(object? value, object? parameter)
        => _convertWithParameter is not null ? _convertWithParameter(value, parameter) :
            throw new InvalidOperationException("This converter does not accept a parameter.");

    public object? ConvertBack(object? value) => _convertBack is not null ? _convertBack(value) :
        throw new InvalidOperationException("This converter does not support parameterless reverse conversion.");

    public object? ConvertBack(object? value, object? parameter)
        => _convertBackWithParameter is not null ? _convertBackWithParameter(value, parameter) :
            throw new InvalidOperationException("This converter does not support parameterized reverse conversion.");
}

/// <summary>Distinguishes an unresolved path from a resolved path whose final value is null.</summary>
public sealed class DrawingBindingValueOptions
{
    public bool HasFallbackValue { get; }
    public object? FallbackValue { get; }
    public bool HasTargetNullValue { get; }
    public object? TargetNullValue { get; }
    public DrawingBindingValueConverter? Converter { get; }
    public bool HasConverterParameter { get; }
    public object? ConverterParameter { get; }
    internal object? FormatValue { get; set; }
    public string? StringFormat => FormatValue as string;

    /// <summary>由页面编译器使用。</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public DrawingBindingValueOptions(IBindableValueFactory formatFactory, bool hasFallbackValue, object? fallbackValue,
        bool hasTargetNullValue, object? targetNullValue, DrawingBindingValueConverter? converter = null,
        bool hasConverterParameter = false, object? converterParameter = null,
        BindingMode mode = BindingMode.OneWay, UpdateSourceTrigger updateSourceTrigger = UpdateSourceTrigger.Default)
        : this(hasFallbackValue, fallbackValue, hasTargetNullValue, targetNullValue, converter,
            hasConverterParameter, converterParameter, null, mode, updateSourceTrigger)
    {
        if (mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
            throw new ArgumentException("Cannot write a formatted value back to the source.", nameof(mode));
        FormatValue = formatFactory ?? throw new ArgumentNullException(nameof(formatFactory));
    }

    public BindingMode Mode { get; }
    /// <summary>When a source-writing binding writes back (standard UpdateSourceTrigger).</summary>
    public UpdateSourceTrigger UpdateSourceTrigger { get; }

    public DrawingBindingValueOptions(bool hasFallbackValue, object? fallbackValue,
        bool hasTargetNullValue, object? targetNullValue,
        DrawingBindingValueConverter? converter = null,
        bool hasConverterParameter = false, object? converterParameter = null,
        string? stringFormat = null, BindingMode mode = BindingMode.OneWay, UpdateSourceTrigger updateSourceTrigger = UpdateSourceTrigger.Default)
    {
        HasFallbackValue = hasFallbackValue;
        FallbackValue = fallbackValue;
        HasTargetNullValue = hasTargetNullValue;
        TargetNullValue = targetNullValue;
        Converter = converter;
        HasConverterParameter = hasConverterParameter;
        ConverterParameter = converterParameter;
        if (stringFormat is not null)
            _ = string.Format(CultureInfo.InvariantCulture, stringFormat, "value");
        FormatValue = stringFormat;
        if (mode is not (BindingMode.OneWay or BindingMode.OneTime or BindingMode.TwoWay or BindingMode.OneWayToSource))
            throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
            (stringFormat is not null || converter is { CanConvertBack: false }))
            throw new ArgumentException("Source-writing drawing bindings require a reversible Converter and no StringFormat.", nameof(mode));
        Mode = mode;
        if (updateSourceTrigger is < UpdateSourceTrigger.Default or > UpdateSourceTrigger.Explicit) throw new ArgumentOutOfRangeException(nameof(updateSourceTrigger));
        UpdateSourceTrigger = updateSourceTrigger;
    }
}

/// <summary>A Binding option that follows a resource in the target's drawing scope.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingBindingDynamicResource
{
    public object Key { get; }
    public Type? ExpectedType { get; }

    public DrawingBindingDynamicResource(string key, Type? expectedType = null)
        : this((object)key, expectedType) { }

    public DrawingBindingDynamicResource(object key, Type? expectedType = null)
    {
        Key = DrawingBindingResource.RequireKey(key);
        ExpectedType = expectedType;
    }
}

/// <summary>An external, borrowed binding source resolved from the drawing resource scope.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingBindingResourceSource
{
    internal object? StaticValue { get; }
    internal bool HasStaticValue { get; }
    public object Key { get; }
    public Type ExpectedType { get; }
    public bool IsDynamic { get; }

    public DrawingBindingResourceSource(string key, Type expectedType, bool isDynamic = false)
        : this((object)key, expectedType, isDynamic) { }

    // Three arguments distinguish a resource key from the borrowed static-object overload.
    public DrawingBindingResourceSource(object key, Type expectedType, bool isDynamic)
    {
        Key = DrawingBindingResource.RequireKey(key);
        ExpectedType = expectedType ?? throw new ArgumentNullException(nameof(expectedType));
        IsDynamic = isDynamic;
    }
    /// <summary>A borrowed static object source, accessed by generated delegates without reflection.</summary>
    public DrawingBindingResourceSource(object source, Type expectedType)
    {
        Key = ""; ExpectedType = expectedType ?? throw new ArgumentNullException(nameof(expectedType));
        if (source is null || !expectedType.IsInstanceOfType(source)) throw new ArgumentException("Static source has an incompatible type.", nameof(source));
        StaticValue = source; HasStaticValue = true;
    }
}

internal sealed class DrawingBindingSourceResolver : IDisposable
{
    private readonly DrawingElement _target;
    private readonly DrawingBindingResourceSource _source;
    private object? _captured;
    private bool _hasCaptured;

    internal DrawingBindingSourceResolver(DrawingElement target, DrawingBindingResourceSource source)
    { _target = target; _source = source; }

    internal object Key => _source.Key;

    internal object? Resolve()
    {
        if (_source.HasStaticValue) return _source.StaticValue;
        if (!_source.IsDynamic && _hasCaptured) return _captured;
        if (!_target.TryFindResource(_source.Key, out var value)) return null;
        if (!_source.ExpectedType.IsInstanceOfType(value))
            throw new InvalidOperationException($"Binding Source resource '{_source.Key}' has the wrong object type.");
        if (!_source.IsDynamic) { _captured = value; _hasCaptured = true; }
        return value;
    }

    public void Dispose() { _captured = null; _hasCaptured = false; }
}

/// <summary>Resolve a statically declared Binding option resource when the generated tree is linked.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public static class DrawingBindingResource
{
    public static object? ResolveStatic(DrawingElement target, string key, Type expectedType)
        => ResolveStatic(target, (object)key, expectedType);

    public static object? ResolveStatic(DrawingElement target, object key, Type expectedType)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        RequireKey(key);
        if (!target.TryFindResource(key, out var value))
            throw new KeyNotFoundException($"Binding option resource '{key}' was not found in the current drawing scope.");
        return ValidateStatic(value, key, expectedType);
    }

    public static object? ValidateStatic(object? value, object key, Type expectedType)
    {
        RequireKey(key);
        if (expectedType is null) throw new ArgumentNullException(nameof(expectedType));
        if ((value is null && expectedType.IsValueType && Nullable.GetUnderlyingType(expectedType) is null) ||
            (value is not null && !expectedType.IsInstanceOfType(value)))
            throw new InvalidOperationException($"Binding option resource '{key}' has the wrong value type.");
        return value;
    }

    internal static object RequireKey(object key)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (key is string text && string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("A resource key is required.", nameof(key));
        return key;
    }
}

internal static class DrawingBindingValueEvaluator
{
    internal static bool TryConvertBack(DrawingElement target, BindableProperty property,
        DrawingBindingValueOptions? options, object? value, out object? result)
        => TryConvertBack(target, property, options, value, out result, out _);

    internal static bool TryConvertBack(DrawingElement target, BindableProperty property,
        DrawingBindingValueOptions? options, object? value, out object? result, out string? error)
    {
        result = value;
        error = null;
        if (options?.Converter is not { } converter) return true;
        if (options.HasConverterParameter)
        {
            if (!TryResolveOption(target, property, options.ConverterParameter, out var parameter)) return false;
            result = converter.ConvertBack(value, parameter);
        }
        else result = converter.ConvertBack(value);
        if (BindingText.TryGetConversionError(result, out var conversionError))
        {
            result = null;
            error = conversionError;
            return false;
        }
        return true;
    }

    internal static void Evaluate(DrawingElement target, BindableProperty property,
        DrawingBindingValueOptions? options, bool hasSource, object? value,
        Action<bool, object?> publish, bool alreadyConverted = false)
    {
        void Checked(object? candidate, bool convertText = false)
        {
            if (Accepts(property, candidate)) { publish(true, candidate); return; }
            if (convertText && candidate is string text && TryConvertText(text, property.PropertyType, out var converted))
            { publish(true, converted); return; }
            if (hasSource && options?.HasFallbackValue == true &&
                TryResolveOption(target, property, options.FallbackValue, out var fallback) && Accepts(property, fallback))
                publish(true, fallback);
            else publish(false, null);
            // Observers translate format failures into a Conversion error owned by this binding.
            throw new FormatException($"Cannot assign '{candidate?.GetType().FullName ?? "null"}' to '{property.PropertyType.FullName}'.");
        }

        if (!hasSource)
        {
            // WPF: FallbackValue and TargetNullValue are shown as given, without StringFormat.
            if (options?.HasFallbackValue == true && TryResolveOption(target, property, options.FallbackValue, out value))
                Checked(value);
            else publish(false, null);
            return;
        }
        if (options?.Converter is { } converter)
        {
            if (options.HasConverterParameter)
            {
                if (!TryResolveOption(target, property, options.ConverterParameter, out var parameter))
                { publish(false, null); return; }
                value = converter.Convert(value, parameter);
            }
            else value = converter.Convert(value);
        }
        if (value is null && options?.HasTargetNullValue == true)
        {
            if (!TryResolveOption(target, property, options.TargetNullValue, out value)) { publish(false, null); return; }
            if (value is not null || !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null)
            { Checked(value); return; }
        }
        if (value is null && property.PropertyType.IsValueType &&
            Nullable.GetUnderlyingType(property.PropertyType) is null)
            publish(false, null);
        else PublishValue(value);

        void PublishValue(object? result)
        {
            if (options?.FormatValue is { } format)
            {
                if (property.PropertyType != typeof(string) && property.PropertyType != typeof(object))
                    throw new InvalidOperationException("Binding StringFormat requires a String target property.");
                if (format is string literal) result = string.Format(CultureInfo.InvariantCulture, literal, result);
                else
                {
                    try { result = string.Format(CultureInfo.InvariantCulture, ((DrawingBindingOptionValues.FormatSlot)format).Read(), result); }
                    catch (FormatException)
                    {
                        publish(true, Convert.ToString(result, CultureInfo.InvariantCulture));
                        throw;
                    }
                }
            }
            Checked(result, !alreadyConverted && options?.Converter is null);
        }
    }

    // Keep conversion off the normal, already assignable binding path.
    private static bool TryConvertText(string text, Type destination, out object? result)
    {
        var type = Nullable.GetUnderlyingType(destination) ?? destination;
        result = null;
        try
        {
            if (type.IsEnum)
                result = Enum.Parse(type, text, ignoreCase: true);
            else if (Type.GetTypeCode(type) is TypeCode.Boolean or TypeCode.Byte or TypeCode.SByte or
                TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or
                TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal)
                result = Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
            return result is not null;
        }
        catch (Exception error) when (error is FormatException or OverflowException or ArgumentException)
        {
            return false;
        }
    }

    private static bool Accepts(BindableProperty property, object? value)
        => value is null ? !property.PropertyType.IsValueType || Nullable.GetUnderlyingType(property.PropertyType) is not null
            : property.PropertyType.IsInstanceOfType(value);

    private static bool TryResolveOption(DrawingElement target, BindableProperty property,
        object? configured, out object? value)
    {
        if (configured is DrawingBindingOptionValues.ValueSlot slot)
        {
            value = slot.Value;
            return slot.HasValue;
        }
        if (configured is not DrawingBindingDynamicResource resource)
        { value = configured; return true; }
        if (!target.TryFindResource(resource.Key, out value)) return false;
        var expectedType = resource.ExpectedType ?? property.PropertyType;
        if ((value is null && expectedType.IsValueType && Nullable.GetUnderlyingType(expectedType) is null) ||
            (value is not null && !expectedType.IsInstanceOfType(value)))
            throw new InvalidOperationException($"Binding option resource '{resource.Key}' has the wrong value type.");
        return true;
    }
}

/// <summary>Reflection-free DataContext binding with static path accessors.</summary>
public sealed class DrawingDataContextBinding : BindingBase
{
    private readonly DrawingBindingPathSegment[] _segments;
    private readonly DrawingBindingValueOptions? _options;
    private DrawingDataContextPathObserver? _observer;
    private DrawingBindingWriteback? _writeback;
    private readonly DrawingBindingResourceSource? _resourceSource;
    private DrawingBindingSourceResolver? _sourceResolver;
    private DrawingElement? _target;
    private BindableProperty? _property;
    private bool _disposed;
    private bool _oneTimeResolved;

    public DrawingDataContextBinding(Type sourceType, Func<object, object?> read, string sourcePropertyName)
        : this(new DrawingBindingPathSegment(sourceType, read, sourcePropertyName)) { }

    public DrawingDataContextBinding(params DrawingBindingPathSegment[] segments)
        : this(null, segments) { }

    public DrawingDataContextBinding(DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
    {
        if (segments is null) throw new ArgumentNullException(nameof(segments));
        if (segments.Length == 0 || segments.Any(segment => segment is null))
            throw new ArgumentException("A nonempty binding path is required.", nameof(segments));
        _segments = (DrawingBindingPathSegment[])segments.Clone();
        _options = options;
        Mode = options?.Mode ?? BindingMode.OneWay;
    }

    public DrawingDataContextBinding(DrawingBindingResourceSource source,
        DrawingBindingValueOptions? options, params DrawingBindingPathSegment[] segments)
        : this(options, segments)
    {
        _resourceSource = source ?? throw new ArgumentNullException(nameof(source));
        if (!_segments[0].SourceType.IsAssignableFrom(source.ExpectedType))
            throw new ArgumentException("The resource source type must match the first binding path segment.", nameof(source));
    }

    private object? ResolveSource() => _sourceResolver is null ? _target?.DataContext : _sourceResolver.Resolve();

    internal override void ValidateTarget(BindableObject target, BindableProperty targetProperty)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DrawingDataContextBinding));
        if (target is not DrawingElement)
            throw new ArgumentException("A drawing data binding requires a DrawingElement target.", nameof(target));
        targetProperty.ValidateOwner(target);
        if (_options?.FormatValue is not null && targetProperty.PropertyType != typeof(string) && targetProperty.PropertyType != typeof(object))
            throw new ArgumentException("Binding StringFormat requires a String target property.", nameof(targetProperty));
        if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource && _segments[^1].Write is null)
            throw new ArgumentException("Source-writing binding requires a writable final path segment.", nameof(targetProperty));
        if (_target is not null && (!ReferenceEquals(_target, target) || !ReferenceEquals(_property, targetProperty)))
            throw new InvalidOperationException("This binding is already attached to another target property.");
    }

    internal override void Attach(BindableObject target, BindableProperty targetProperty)
    {
        ValidateTarget(target, targetProperty);
        if (_target is not null) return;
        _target = (DrawingElement)target;
        _property = targetProperty;
        try
        {
            if (_resourceSource is not null)
                _sourceResolver = new DrawingBindingSourceResolver(_target, _resourceSource);
            if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
                _writeback = new DrawingBindingWriteback(_target, targetProperty,
                    () => DrawingBindingWriteback.ResolveTerminal(ResolveSource(), _segments),
                    _segments[^1].Write!,
                    () => Mode == BindingMode.OneWayToSource || _target.GetValueSourceWithoutAnimation(targetProperty) == ValueSource.Binding,
                    _options);
            _observer = new DrawingDataContextPathObserver(_target, targetProperty, _options,
                _segments, (hasValue, value) =>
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
                        DrawingBindingWriteback.ResolveTerminal(ResolveSource(), _segments) is not null)
                    { _oneTimeResolved = true; _observer?.Dispose(); _observer = null; }
                }, sourceOnly: Mode == BindingMode.OneWayToSource, sourceResolver: _sourceResolver,
                privateSegments: true);
            if (_oneTimeResolved) { _observer.Dispose(); _observer = null; }
        }
        catch
        {
            _writeback?.Dispose(); _sourceResolver?.Dispose();
            _writeback = null; _sourceResolver = null; _target = null; _property = null;
            throw;
        }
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
        _sourceResolver?.Dispose();
        _observer = null;
        _writeback = null;
        _sourceResolver = null;
        _target = null;
        _property = null;
    }
}

/// <summary>Shared path evaluation and notification lifetime, independent of value priority.</summary>
internal sealed class DrawingDataContextPathObserver : IDisposable
{
    private readonly DrawingBindingValidation _validation;
    private readonly BindableObject _valueTarget;
    private readonly DrawingElement _target;
    private readonly BindableProperty _property;
    private readonly DrawingBindingValueOptions? _options;
    private readonly DrawingBindingOptionValues? _optionValues;
    private readonly DrawingBindingPathSegment[] _segments;
    private readonly object?[] _sources;
    private readonly IDisposable?[] _subscriptions;
    private readonly Action<bool, object?> _publish;
    private readonly bool _sourceOnly;
    private List<DrawingResourceDictionary>? _resourceSubscriptions;
    private readonly object? _fallbackResourceKey;
    private readonly object? _targetNullResourceKey;
    private readonly object? _converterParameterResourceKey;
    private readonly DrawingBindingSourceResolver? _sourceResolver;
    private bool _disposed, _refreshing, _dirty;

    internal DrawingDataContextPathObserver(DrawingElement target, BindableProperty property,
        DrawingBindingValueOptions? options, DrawingBindingPathSegment[] segments,
        Action<bool, object?> publish, bool sourceOnly = false,
        DrawingBindingSourceResolver? sourceResolver = null, BindableObject? valueTarget = null,
        bool privateSegments = false)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (segments is null || segments.Length == 0 || segments.Any(segment => segment is null))
            throw new ArgumentException("A nonempty binding path is required.", nameof(segments));
        _target = target; _property = property;
        _valueTarget = valueTarget ?? target;
        _validation = new(target, property, _valueTarget);
        _fallbackResourceKey = (options?.FallbackValue as DrawingBindingDynamicResource)?.Key;
        _targetNullResourceKey = (options?.TargetNullValue as DrawingBindingDynamicResource)?.Key;
        _converterParameterResourceKey = (options?.ConverterParameter as DrawingBindingDynamicResource)?.Key;
        _publish = publish ?? throw new ArgumentNullException(nameof(publish));
        _sourceOnly = sourceOnly;
        _sourceResolver = sourceResolver;
        // DrawingDataContextBinding already took a defensive copy. Its immutable
        // path can be shared with its own observer; other callers keep isolation.
        _segments = privateSegments ? segments : (DrawingBindingPathSegment[])segments.Clone();
        _sources = new object?[_segments.Length];
        _subscriptions = new IDisposable?[_segments.Length];
        target.PropertyChanged += TargetChanged;
        if (HasDynamicOptions) target.AncestryChanged += AncestryChanged;
        try
        {
            _options = DrawingBindingOptionValues.Attach(options, _valueTarget, property, Refresh, out _optionValues);
            if (HasDynamicOptions) RebuildResourceSubscriptions();
            Refresh();
        }
        catch { Dispose(); throw; }
    }

    private bool HasDynamicOptions => _fallbackResourceKey is not null || _targetNullResourceKey is not null ||
        _converterParameterResourceKey is not null || _sourceResolver is not null;

    private void AncestryChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        RebuildResourceSubscriptions();
        Refresh();
    }

    private void ResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (!_disposed && (e.Key is null || Equals(e.Key, _fallbackResourceKey) ||
            Equals(e.Key, _targetNullResourceKey) || Equals(e.Key, _converterParameterResourceKey) ||
            Equals(e.Key, _sourceResolver?.Key)) &&
            e.Theme is null) Refresh();
    }

    private void RebuildResourceSubscriptions()
        => DrawingResourceSubscriptions.Update(_target, _resourceSubscriptions ??= new(), ResourceChanged);

    private void TargetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_disposed && (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName == nameof(DrawingElement.DataContext))) Refresh();
    }

    private void ClearSubscriptions(int index = 0)
        => DrawingBindingPathSubscriptions.ClearFrom(_sources, _subscriptions, index);

    private void Refresh()
    {
        if (_disposed || _target.IsDisposed) return;
        if (_refreshing) { _dirty = true; return; }
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false;
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Binding.Path.Refresh", nameof(DrawingDataContextPathObserver));
                try { RefreshCore(); _valueTarget.ClearValidationErrors(_property, this); }
                catch (Exception error) when (error is FormatException or OverflowException)
                { _valueTarget.SetValidationErrors(_property, this, [new(error.Message, DataValidationErrorKind.Conversion)]); }
                if (++passes > 16 && _dirty && !_disposed && !_target.IsDisposed)
                    throw new InvalidOperationException("Drawing binding path did not settle after 16 passes.");
            } while (_dirty && !_disposed && !_target.IsDisposed);
        }
        finally { _refreshing = false; }
    }
    private void RefreshCore()
    {
        object? current;
        try { current = _sourceResolver is null ? _target.DataContext : _sourceResolver.Resolve(); }
        catch { ClearSubscriptions(); throw; }
        for (var index = 0; index < _segments.Length; index++)
        {
            if (_disposed || _target.IsDisposed) { ClearSubscriptions(); return; }
            var segment = _segments[index];
            if (!segment.SourceType.IsInstanceOfType(current) && !(segment.PropertyName == "." && current is null))
            {
                ClearSubscriptions(index);
                _validation.Observe(null, null);
                DrawingBindingValueEvaluator.Evaluate(_target, _property, _options, false, null, _publish);
                return;
            }
            DrawingBindingPathSubscriptions.Update(_sources, _subscriptions, index, current!,
                !_sourceOnly || index < _segments.Length - 1, this,
                static (observer, sender, args, segmentIndex) =>
                {
                    if (!observer._disposed && (string.IsNullOrEmpty(args.PropertyName) ||
                        args.PropertyName == observer._segments[segmentIndex].PropertyName ||
                        observer._segments[segmentIndex].IsIndexer && args.PropertyName == "Item")) observer.Refresh();
                }, segment.IsIndexer);
            if (_disposed || _target.IsDisposed) { ClearSubscriptions(); return; }
            if (index == _segments.Length - 1) _validation.Observe(current, segment.PropertyName);
            if (_sourceOnly && index == _segments.Length - 1)
            { _publish(true, null); return; }
            try { current = segment.Read(current!); }
            catch (Exception error) when (segment.IsIndexer && error is IndexOutOfRangeException or ArgumentOutOfRangeException or KeyNotFoundException)
            {
                ClearSubscriptions(index + 1); _validation.Observe(null, null);
                DrawingBindingValueEvaluator.Evaluate(_target, _property, _options, false, null, _publish);
                return;
            }
            catch { ClearSubscriptions(index + 1); throw; }
        }
        if (_disposed || _target.IsDisposed) { ClearSubscriptions(); return; }
        DrawingBindingValueEvaluator.Evaluate(_target, _property, _options, true, current, _publish);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _target.PropertyChanged -= TargetChanged;
        if (HasDynamicOptions) _target.AncestryChanged -= AncestryChanged;
        if (_resourceSubscriptions is not null)
        {
            foreach (var dictionary in _resourceSubscriptions) DrawingResourceSubscriptions.Remove(dictionary, ResourceChanged);
            _resourceSubscriptions.Clear();
        }
        _optionValues?.Dispose();
        ClearSubscriptions();
        _validation.Dispose();
        _valueTarget.ClearValidationErrors(_property, this);
    }
}
