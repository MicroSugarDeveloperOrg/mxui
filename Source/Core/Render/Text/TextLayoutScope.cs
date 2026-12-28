namespace MicroSugar.Mxui.Rendering;

/// <summary>One backend state (device, surface generation and scale) that text layouts are shaped for.
/// Every layout of that state shares this object, so binding a layout allocates nothing.</summary>
internal sealed class TextLayoutScope
{
    private readonly RenderSurfaceInfo _created;
    private readonly Func<RenderSurfaceInfo?>? _current;
    private bool _retired;

    /// <param name="created">The surface the layouts are shaped for.</param>
    /// <param name="current">The live surface, or null once the backend or its device is gone.
    /// Omit it for a scope that stays current until <see cref="Retire"/>.</param>
    internal TextLayoutScope(RenderSurfaceInfo created, Func<RenderSurfaceInfo?>? current = null)
    {
        _created = created ?? throw new ArgumentNullException(nameof(created));
        _current = current;
        CurrentGeneration = () => Live?.Generation;
        HasCurrentGeneration = () => Live?.Generation == _created.Generation;
    }

    private RenderSurfaceInfo? Live => _retired ? null : _current is null ? _created : _current();
    // Geometry survives a density change because it is stored in DIP. A new generation ends it.
    internal Func<long?> CurrentGeneration { get; }
    internal Func<bool> HasCurrentGeneration { get; }
    internal bool IsCurrent => Live is { } live && Matches(live);
    internal bool Matches(RenderSurfaceInfo info) => !_retired && info.Generation == _created.Generation &&
        info.ScaleX == _created.ScaleX && info.ScaleY == _created.ScaleY;
    internal void Retire() => _retired = true;
}
