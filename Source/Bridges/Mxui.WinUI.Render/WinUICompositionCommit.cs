namespace MicroSugar.Mxui.WinUI.Rendering;

/// <summary>WinUI only commits CompositionDrawingSurface updates on every other Rendering callback
/// unless a XAML element changes in the same frame. Flips an invisible marker once per frame that
/// actually handed over a new composition image; idle frames and independent compositor animations
/// never touch XAML. Remove this once WinUI fixes the commit cadence.</summary>
internal sealed class WinUICompositionCommit(Action<bool> toggle)
{
    private readonly Action<bool> _toggle = toggle ?? throw new ArgumentNullException(nameof(toggle));
    private bool _inFrame, _presented, _phase;

    internal void BeginFrame()
    {
        _inFrame = true;
        _presented = false;
    }

    internal void MarkPresented()
    {
        if (_inFrame) _presented = true;
    }

    internal void EndFrame(bool commit)
    {
        var shouldCommit = _inFrame && _presented && commit;
        _inFrame = false;
        _presented = false;
        if (!shouldCommit) return;
        _phase = !_phase;
        _toggle(_phase);
    }

    internal void Reset()
    {
        _inFrame = false;
        _presented = false;
    }
}
