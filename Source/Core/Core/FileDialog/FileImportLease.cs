namespace MicroSugar.Mxui;

/// <summary>Explicit shared native grant. The last retained owner/stream releases it once.</summary>
public sealed class FileImportLease : IDisposable
{
    private sealed class State(Action release) { internal readonly object Gate = new(); internal int Count = 1; internal Action? Release = release; }
    private readonly State _state;
    private bool _disposed;
    public FileImportLease(Action release) => _state = new(release ?? throw new ArgumentNullException(nameof(release)));
    private FileImportLease(State state) => _state = state;
    public FileImportLease Retain()
    { lock (_state.Gate) { if (_disposed) throw new ObjectDisposedException(nameof(FileImportLease)); _state.Count++; return new(_state); } }
    public void Dispose()
    {
        Action? release = null;
        lock (_state.Gate) { if (_disposed) return; _disposed = true; if (--_state.Count == 0) { release = _state.Release; _state.Release = null; } }
        release?.Invoke();
    }
}
public interface IDrawingFileImportHost
{
    bool CanImportFiles(Input.DragData data, Point position);
    bool ImportFiles(Input.DragData data, Point position);
}
