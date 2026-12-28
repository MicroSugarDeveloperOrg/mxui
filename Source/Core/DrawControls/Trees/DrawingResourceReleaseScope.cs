namespace MicroSugar.Mxui.DrawControls;

// Keep the existing virtual resource-release chain. Only a presentation which
// explicitly owns density-independent geometry may retain its lease at this boundary.
internal sealed class DrawingResourceReleaseScope : IDisposable
{
    [ThreadStatic] private static DrawingResourceReleaseScope? _current;
    private readonly DrawingResourceReleaseScope? _previous;
    private readonly bool _densityOnly;
    private bool _disposed;
    internal static bool DensityOnly => _current?._densityOnly == true;
    internal DrawingResourceReleaseScope(bool densityOnly)
    { _previous = _current; _densityOnly = densityOnly; _current = this; }
    public void Dispose()
    {
        if (_disposed) return;
        if (!ReferenceEquals(_current, this)) throw new InvalidOperationException("Resource release scopes must end in reverse order.");
        _disposed = true; _current = _previous;
    }
}