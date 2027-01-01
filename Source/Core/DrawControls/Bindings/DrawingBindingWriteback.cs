using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Writes an edited target value to the current typed path without reflection.</summary>
internal sealed class DrawingBindingWriteback : IDisposable
{
    private readonly DrawingElement _target;
    private readonly BindableProperty _property;
    private readonly Func<object?> _resolveTerminal;
    private readonly Action<object, object?> _write;
    private readonly Func<bool> _shouldWrite;
    private readonly DrawingBindingValueOptions? _options;
    private bool _disposed, _writing, _pending, _dirty;
    // Standard UpdateSourceTrigger: LostFocus and Explicit keep an edit pending (_dirty) instead of writing at once.
    private UpdateSourceTrigger Trigger => _options?.UpdateSourceTrigger ?? UpdateSourceTrigger.Default;
    private int _sourceUpdates;
    private object? _baseValue;

    internal DrawingBindingWriteback(DrawingElement target, BindableProperty property,
        Func<object?> resolveTerminal, Action<object, object?> write, Func<bool> shouldWrite,
        DrawingBindingValueOptions? options = null)
    {
        _target = target;
        _property = property;
        _resolveTerminal = resolveTerminal;
        _write = write;
        _shouldWrite = shouldWrite;
        _options = options;
        _baseValue = target.GetValueWithoutAnimation(property);
        target.BindableContributorsChanged += TargetChanged;
        target.BindablePropertySetCompleted += TargetSetCompleted;
        target.VisualRootChanged += RootChanged;
        if (Trigger == UpdateSourceTrigger.LostFocus) target.LostFocus += TargetLostFocus;
    }

    private void RootChanged(object? sender, DrawingRootChangedEventArgs args)
    { if (args.NewRoot is null) _target.ClearValidationErrors(_property, this); }

    // A value coming from the source replaces any pending edit.
    internal void BeginSourceUpdate() { _sourceUpdates++; _dirty = false; }
    internal void EndSourceUpdate() => _sourceUpdates--;

    private void TargetChanged(BindableProperty property)
    {
        if (_disposed || _target.IsDisposed || !ReferenceEquals(property, _property)) return;
        var value = _target.GetValueWithoutAnimation(property);
        if (Equals(value, _baseValue)) return;
        _baseValue = value;
        if (_writing || _sourceUpdates != 0 || !_shouldWrite()) return;
        _pending = true;
    }

    private void TargetSetCompleted(BindableProperty property)
    {
        if (!ReferenceEquals(property, _property) || !_pending) return;
        _pending = false;
        if (_disposed || _target.IsDisposed || !_shouldWrite()) return;
        if (Trigger is UpdateSourceTrigger.LostFocus or UpdateSourceTrigger.Explicit) { _dirty = true; return; }
        PushCurrent();
    }

    private void TargetLostFocus(object? sender, EventArgs args) { if (_dirty) Flush(); }

    /// <summary>Writes the current target value now (standard UpdateSource), whatever the trigger.</summary>
    internal bool Flush()
    {
        if (_disposed || _target.IsDisposed) return false;
        _dirty = false; PushCurrent(); return true;
    }

    internal void PushCurrent()
    {
        if (_disposed || _writing || _sourceUpdates != 0 || _target.IsDisposed || !_shouldWrite()) return;
        _writing = true;
        try
        {
            var terminal = _resolveTerminal();
            if (terminal is null) return;
            if (!DrawingBindingValueEvaluator.TryConvertBack(
                _target, _property, _options, _target.GetValueWithoutAnimation(_property), out var value, out var conversionError))
            {
                if (conversionError is not null)
                    _target.SetValidationErrors(_property, this, [new(conversionError, DataValidationErrorKind.SourceWrite)]);
                return;
            }
            _write(terminal, value);
            _target.ClearValidationErrors(_property, this);
        }
        catch (Exception error) { _target.SetValidationErrors(_property, this, [new(error.Message, DataValidationErrorKind.SourceWrite)]); }
        finally { _writing = false; }
    }

    internal static object? ResolveTerminal(object? source, IReadOnlyList<DrawingBindingPathSegment> segments)
    {
        for (var index = 0; index < segments.Count - 1; index++)
        {
            var segment = segments[index];
            if (!segment.SourceType.IsInstanceOfType(source)) return null;
            source = segment.Read(source!);
        }
        return segments[^1].SourceType.IsInstanceOfType(source) ? source : null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _target.BindableContributorsChanged -= TargetChanged;
        _target.BindablePropertySetCompleted -= TargetSetCompleted;
        _target.VisualRootChanged -= RootChanged;
        _target.LostFocus -= TargetLostFocus;
        _target.ClearValidationErrors(_property, this);
    }
}
