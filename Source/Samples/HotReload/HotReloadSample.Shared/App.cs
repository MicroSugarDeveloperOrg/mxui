using MicroSugar.Mxui.DrawControls.Styles;
namespace MicroSugar.Mxui.HotReloadSample;
public sealed class SampleApp : MxuiApplication
{
    private SampleWindow? _window;
    public SampleApp() => Styles.Add(new AntDesignTheme());
    protected override Task<bool> OnStarting() => Task.FromResult(true);
    protected override Task<bool> OnStopping() => Task.FromResult(true);
    protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(_window = new(this));
    protected override Task<bool> OnStopped() {  _window = null; return Task.FromResult(true); }
}
