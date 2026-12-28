using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Observes a typed path starting at a named or tree-relative drawing source.</summary>
internal sealed class DrawingSourcePathObserver : IDisposable
{
    private readonly DrawingBindingValidation _validation;
    private readonly DrawingElement _target;
    private readonly BindableObject _valueTarget;
    private readonly BindableProperty _property;
    private readonly DrawingBindingValueOptions? _options;
    private readonly DrawingBindingOptionValues? _optionValues;
    private readonly DrawingBindingPathSegment[] _segments;
    private readonly object?[] _sources;
    private readonly IDisposable?[] _subscriptions;
    private readonly Action<bool, object?> _publish;
    private readonly bool _sourceOnly;
    private DrawingSourceObserver? _sourceObserver;
    private readonly List<DrawingResourceDictionary> _resourceSubscriptions = new();
    private readonly object? _fallbackResourceKey;
    private readonly object? _targetNullResourceKey;
    private readonly object? _converterParameterResourceKey;
    private object? _source;
    private bool _disposed, _refreshing, _dirty;

    internal DrawingSourcePathObserver(DrawingElement target, BindableProperty property,
        DrawingSourceReference reference, DrawingBindingValueOptions? options,
        DrawingBindingPathSegment[] segments, Action<bool, object?> publish, bool sourceOnly = false, BindableObject? valueTarget = null)
    {
        if (segments is null || segments.Length == 0 || segments.Any(segment => segment is null))
            throw new ArgumentException("A nonempty binding path is required.", nameof(segments));
        _target = target;
        _valueTarget = valueTarget ?? target;
        _validation = new(target, property, _valueTarget);
        _property = property;
        _fallbackResourceKey = (options?.FallbackValue as DrawingBindingDynamicResource)?.Key;
        _targetNullResourceKey = (options?.TargetNullValue as DrawingBindingDynamicResource)?.Key;
        _converterParameterResourceKey = (options?.ConverterParameter as DrawingBindingDynamicResource)?.Key;
        _segments = (DrawingBindingPathSegment[])segments.Clone();
        _sources = new object?[_segments.Length];
        _subscriptions = new IDisposable?[_segments.Length];
        _publish = publish;
        _sourceOnly = sourceOnly;
        try
        {
            _options = DrawingBindingOptionValues.Attach(options, _valueTarget, property, Refresh, out _optionValues);
            _sourceObserver = new DrawingSourceObserver(target, property, reference,
                static element => element, null, options: null, OnSourceResolved,
                observeSourceProperty: false,objectSource:true);
            if (HasDynamicOptions)
            {
                target.AncestryChanged += OnTargetAncestryChanged;
                RebuildResourceSubscriptions();
            }
        }
        catch { Dispose(); throw; }
    }

    private bool HasDynamicOptions => _fallbackResourceKey is not null || _targetNullResourceKey is not null ||
        _converterParameterResourceKey is not null;

    private void OnTargetAncestryChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        RebuildResourceSubscriptions();
        Refresh();
    }

    private void OnResourceChanged(object? sender, DrawingResourceChangedEventArgs e)
    {
        if (!_disposed && e.Theme is null && (e.Key is null || Equals(e.Key, _fallbackResourceKey) ||
            Equals(e.Key, _targetNullResourceKey) || Equals(e.Key, _converterParameterResourceKey))) Refresh();
    }

    private void RebuildResourceSubscriptions()
        => DrawingResourceSubscriptions.Update(_target, _resourceSubscriptions, OnResourceChanged);

    private void OnSourceResolved(bool hasValue, object? value)
    {
        _source = hasValue ? value : null;
        Refresh();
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
                using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Binding.Path.Refresh", nameof(DrawingSourcePathObserver));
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
        object? current = _source;
        for (var index = 0; index < _segments.Length; index++)
        {
            if (_disposed || _target.IsDisposed) { ClearSubscriptions(); return; }
            var segment = _segments[index];
            if (!segment.SourceType.IsInstanceOfType(current))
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
        if (HasDynamicOptions) _target.AncestryChanged -= OnTargetAncestryChanged;
        foreach (var dictionary in _resourceSubscriptions) DrawingResourceSubscriptions.Remove(dictionary, OnResourceChanged);
        _resourceSubscriptions.Clear();
        _sourceObserver?.Dispose();
        _sourceObserver = null;
        _optionValues?.Dispose();
        ClearSubscriptions();
        _validation.Dispose();
        _valueTarget.ClearValidationErrors(_property, this);
        _source = null;
    }
}
