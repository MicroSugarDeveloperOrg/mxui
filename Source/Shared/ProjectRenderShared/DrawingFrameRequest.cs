namespace MicroSugar.Mxui.Rendering;

// Per-request identity, independent of native IDs which may be reused after cancellation.
internal sealed class DrawingFrameRequest
{
    private object? _current;
    public object Begin() => _current = new object();
    public bool IsCurrent(object request) => ReferenceEquals(_current, request);
    public void Cancel() => _current = null;
}
