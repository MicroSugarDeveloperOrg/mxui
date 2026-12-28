using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Retained subtree layers for <see cref="ICachedLayerDrawingContext"/> backends: one entry per element (weakly held), replaced when the epoch, slot or scale changes and released on resource
/// retirement, unload or disposal. Retained elements can record again after remounting.
/// Not thread-safe: backends use it from their UI thread.
/// </summary>
public sealed class DrawingCachedLayerStore<T> where T : class
{
    private sealed class Entry
    {
        internal uint Epoch, OwnerEpoch; internal int Slot; internal double Scale; internal T? Value;
        internal IDisposable? Lease;
        internal Action<T>? ReleaseValue;
        internal void Clear()
        {
            var value = Value; Value = null;
            var lease = Lease; Lease = null; lease?.Dispose();
            if (value is not null) ReleaseValue?.Invoke(value);
        }
    }
    private readonly ConditionalWeakTable<IDrawingElement, Entry> _entries = new();
    private readonly Action<T>? _release;

    /// <param name="release">Releases a replaced or orphaned layer (defaults to <see cref="IDisposable.Dispose"/>).</param>
    public DrawingCachedLayerStore(Action<T>? release = null) => _release = release ?? (static value => (value as IDisposable)?.Dispose());

    public bool TryGet(EffectLayerKey key, double scale, out T value)
        => TryGetCore(key, scale, out value, out _);

    /// <summary>Replay lookup with opt-in miss counters. Internal publication checks should use TryGet instead.
    /// RasterScale is the backend's combined raster key; it does not distinguish DPI from RenderAtScale.</summary>
    public bool TryGetForReplay(EffectLayerKey key, double scale, out T value, IDrawingContext context)
    {
        var found = TryGetCore(key, scale, out value, out var reason);
        if (!found && RenderPerformanceDiagnostics.IsEnabled)
        {
            var element = key.Element;
            var subject = context.GetType().FullName + " | " + element?.GetType().FullName;
            if (element is IStyleable { StyleId: { } id }) subject += " #" + id;
            RenderPerformanceDiagnostics.Count(reason!, subject);
        }
        return found;
    }

    private bool TryGetCore(EffectLayerKey key, double scale, out T value, out string? reason)
    {
        value = null!; reason = null;
        if (key.Element is not { IsDisposed: false } element) reason = "Scene.Cache.Miss.InvalidOwner";
        else if (element is IDrawingRenderRevision revision && revision.EffectEpoch != key.OwnerEpoch) reason = "Scene.Cache.Miss.StaleKey";
        else if (!_entries.TryGetValue(element, out var entry)) reason = "Scene.Cache.Miss.NotRecorded";
        else if (entry.Value is null) reason = "Scene.Cache.Miss.Released";
        else if (entry.Epoch != key.Epoch || entry.OwnerEpoch != key.OwnerEpoch) reason = "Scene.Cache.Miss.ContentEpoch";
        else if (entry.Slot != key.Slot) reason = "Scene.Cache.Miss.Slot";
        else if (Math.Abs(entry.Scale - scale) > 1e-9) reason = "Scene.Cache.Miss.RasterScale";
        else { value = entry.Value; return true; }
        return false;
    }

    public void Set(EffectLayerKey key, double scale, T value)
    {
        if (key.Element is not { IsDisposed: false } element ||
            element is IDrawingRenderRevision revision && revision.EffectEpoch != key.OwnerEpoch)
        { _release?.Invoke(value); return; }
        var entry = _entries.GetValue(element, static _ => new Entry());
        var old = entry.Value;
        entry.Epoch = key.Epoch; entry.OwnerEpoch = key.OwnerEpoch; entry.Slot = key.Slot; entry.Scale = scale; entry.Value = value;
        entry.ReleaseValue = _release;
        entry.Lease ??= DrawingCachedLayerLifetime.Register(element, entry.Clear);
        if (old is not null && !ReferenceEquals(old, value)) _release?.Invoke(old);
    }

    /// <summary>Releases the layer of <paramref name="element"/> (for example when its CacheMode is cleared).</summary>
    public void Remove(IDrawingElement element)
    {
        if (_entries.TryGetValue(element, out var entry)) entry.Clear();
    }
}
