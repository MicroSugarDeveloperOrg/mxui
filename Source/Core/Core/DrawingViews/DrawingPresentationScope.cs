using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One displayed transform per element during a routed input/geometry query.
/// Nested hit tests, local coordinates, focus and semantic bounds share this sample.</summary>
internal sealed class DrawingPresentationScope : IDisposable
{
    [ThreadStatic] private static DrawingPresentationScope? _current;
    private readonly Dictionary<object, DrawingTransform?> _samples = new();
    private readonly Dictionary<object, object?> _metadata = new();
    private int _depth;
    internal static DrawingPresentationScope Enter()
    { var scope = _current ??= new(); scope._depth++; return scope; }
    internal static DrawingTransform? Sample(object owner, Func<DrawingTransform?> read)
    {
        if (_current is not { _depth: > 0 } scope) return read();
        if (scope._samples.TryGetValue(owner, out var sample)) return sample;
        sample = read(); scope._samples.Add(owner, sample); return sample;
    }
    internal static T SampleValue<T>(object owner, Func<T> read)
    {
        if (_current is not { _depth: > 0 } scope) return read();
        if (scope._metadata.TryGetValue(owner, out var sample)) return (T)sample!;
        var value = read(); scope._metadata.Add(owner, value); return value;
    }
    /// <summary>Animations go on during a nested wait: it takes its own samples, and the query around it takes new ones.</summary>
    internal static Action? Suspend()
    {
        if (_current is not { _depth: > 0 } scope) return null;
        _current = null;
        return () => { scope._samples.Clear(); scope._metadata.Clear(); _current = scope; };
    }
    public void Dispose() { if (--_depth == 0) { _samples.Clear(); _metadata.Clear(); } }
}
