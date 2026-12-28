namespace MicroSugar.Mxui.Wasm;

internal sealed class WasmApplicationStateSource : ApplicationStateSourceBase
{
    int _handle;
    Action? _callback;
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Visibility |
        ApplicationStateCapabilities.Activity | ApplicationStateCapabilities.Suspension;
    protected override void StartCore(long version)
    {
        _callback = () => { if (IsCurrent(version)) Read(version); };
        _handle = DomApiInterop.WatchApplicationState(_callback);
        if (_handle == 0) throw new InvalidOperationException("A browser document is required to observe application state.");
        Read(version);
    }
    void Read(long version)
    {
        var state = DomApiInterop.GetApplicationState(_handle);
        // Native facade sends three bounded enum values; no runtime reflection/JSON serializer.
        if (state.Length != 3 || state[0] < '0' || state[0] > '2' ||
            state[1] < '0' || state[1] > '2' || state[2] < '0' || state[2] > '2') return;
        Publish(version, new((ApplicationVisibility)(state[0] - '0'), (ApplicationActivity)(state[1] - '0'),
            (ApplicationExecution)(state[2] - '0')));
    }
    protected override void StopCore()
    {
        var handle = _handle; _handle = 0; _callback = null;
        if (handle != 0) DomApiInterop.UnwatchApplicationState(handle);
    }
}
