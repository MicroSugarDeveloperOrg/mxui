namespace MicroSugar.Mxui.Rendering.Metal;

// Session disposal only seals encoding. The enclosing native callback decides
// whether to publish, so a later event-handler exception can still cancel it.
internal sealed class MetalFramePublication
{
    private bool _started, _ready, _aborted, _submitted;
    internal bool CanSubmit => _started && _ready && !_aborted && !_submitted;
    internal void BeginSession()
    {
        if (_started || _aborted || _submitted) throw new InvalidOperationException("One session is allowed per Metal frame.");
        _started = true;
    }
    internal void Seal()
    {
        if (!_started || _submitted) throw new InvalidOperationException("Seal an active Metal frame.");
        _ready = true;
    }
    internal void Abort() => _aborted = true;
    internal void Submitted()
    {
        if (!CanSubmit) throw new InvalidOperationException("The Metal frame cannot be published.");
        _submitted = true;
    }
}
