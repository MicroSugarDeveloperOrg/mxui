using System.Collections.ObjectModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Shared declarations, not shared animation instances. The last declaration for a property wins.</summary>
public sealed class Transitions : ObservableCollection<TransitionBase>
{
    protected override void InsertItem(int index, TransitionBase item)
        => base.InsertItem(index, item ?? throw new ArgumentNullException(nameof(item)));
    protected override void SetItem(int index, TransitionBase item)
        => base.SetItem(index, item ?? throw new ArgumentNullException(nameof(item)));
}

/// <summary>A UI-thread property transition declaration. Instances can be shared by styles.</summary>
public abstract class TransitionBase
{
    private BindableProperty? _property;
    private TimeSpan _duration, _delay;
    private DrawingEasing _easing;
    private MicroSugar.Mxui.Animations.IAnimationEasing? _easingFunction;
    private object? _durationResourceKey;
    /// <summary>Optional scoped duration token, sampled when an interaction starts. Duration is the fallback.</summary>
    public object? DurationResourceKey
    { get => _durationResourceKey; set { if (Equals(_durationResourceKey, value)) return; _durationResourceKey = value; Changed?.Invoke(this, EventArgs.Empty); } }
    internal TimeSpan ResolveDuration(DrawingElement target) => DurationResourceKey is { } key && target.TryFindResource(key, out var value) && value is TimeSpan duration && duration >= TimeSpan.Zero && duration.Ticks <= long.MaxValue - Delay.Ticks
        ? duration : Duration;
    public MicroSugar.Mxui.Animations.IAnimationEasing? EasingFunction
    { get => _easingFunction; set { if (ReferenceEquals(value, _easingFunction)) return; _easingFunction = value; Changed?.Invoke(this, EventArgs.Empty); } }
    public event EventHandler? Changed;
    protected void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);
    public BindableProperty? Property
    {
        get => _property;
        set
        {
            if (value is not null && (value.IsReadOnly || !Supports(value.PropertyType)))
                throw new ArgumentException("Transition requires a writable property of the matching value type.", nameof(value));
            if (ReferenceEquals(_property, value)) return;
            _property = value; Changed?.Invoke(this, EventArgs.Empty);
        }
    }
    public TimeSpan Duration
    {
        get => _duration;
        set { ValidateTime(value, _delay); if (_duration == value) return; _duration = value; Changed?.Invoke(this, EventArgs.Empty); }
    }
    public TimeSpan Delay
    {
        get => _delay;
        set { ValidateTime(value, _duration); if (_delay == value) return; _delay = value; Changed?.Invoke(this, EventArgs.Empty); }
    }
    public DrawingEasing Easing
    {
        get => _easing;
        set
        {
            if (!Enum.IsDefined(typeof(DrawingEasing), value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (_easing == value) return;
            _easing = value; Changed?.Invoke(this, EventArgs.Empty);
        }
    }
    private static void ValidateTime(TimeSpan value, TimeSpan other)
    {
        if (value < TimeSpan.Zero || value.Ticks > long.MaxValue - other.Ticks)
            throw new ArgumentOutOfRangeException(nameof(value));
    }
    protected abstract bool Supports(Type propertyType);
    /// <summary>Unsupported endpoints snap to the base value, retaining the exact destination.</summary>
    protected abstract bool TryCreateInterpolator(object? from, object? to, out Func<double, object?> interpolate);
    internal bool TryCreate(object? from, object? to, out Func<double, object?> interpolate)
        => TryCreateInterpolator(from, to, out interpolate);
}

/// <summary>Typed extensibility without runtime reflection or property-name resolution.</summary>
public abstract class Transition<T> : TransitionBase
{
    protected override bool Supports(Type propertyType) => propertyType == typeof(T);
    protected override bool TryCreateInterpolator(object? from, object? to, out Func<double, object?> interpolate)
    {
        interpolate = null!;
        if (from is not T a || to is not T b || !CanInterpolate(a, b)) return false;
        interpolate = progress => Interpolate(progress, a, b);
        return true;
    }
    protected virtual bool CanInterpolate(T from, T to) => true;
    protected abstract T Interpolate(double progress, T from, T to);
}
