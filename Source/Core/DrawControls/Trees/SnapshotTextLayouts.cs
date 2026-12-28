using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

// A layout belongs to a render host and generation. Never lend the live cache to
// a synchronous capture, even when its request and device scale are identical.
internal sealed class SnapshotTextLayouts : IDisposable
{
    [ThreadStatic] private static SnapshotTextLayouts? _current;
    private readonly SnapshotTextLayouts? _parent = _current;
    private readonly ITextLayoutContext? _target;
    private Dictionary<TextLayoutRequest, TextLayout>? _cache;
    private List<TextLayout>? _owned;

    internal SnapshotTextLayouts(IDrawingContext target)
    {
        _target = target as ITextLayoutContext;
        _current = this;
    }

    internal static bool IsActive => _current is not null;

    internal static SnapshotTextLayouts? For(ITextLayoutContext target) =>
        ReferenceEquals(_current?._target, target) ? _current : null;

    internal TextLayout Get(TextLayoutRequest request)
    {
        _cache ??= new();
        if (_cache.TryGetValue(request, out var layout)) return layout;
        layout = _target!.CreateTextLayout(request);
        (_owned ??= new()).Add(layout);
        _cache.Add(request, layout);
        return layout;
    }

    public void Dispose()
    {
        _current = _parent;
        if (_owned is null) return;
        var cleanup = new DrawingNotificationBatch();
        for (var i = _owned.Count - 1; i >= 0; i--) cleanup.Dispose(_owned[i]);
        cleanup.ThrowIfAny();
    }
}
