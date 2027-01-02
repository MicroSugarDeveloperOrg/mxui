namespace MicroSugar.Mxui.Rendering;

/// <summary>Leaf view backed by a platform render host. Construct on the registered application's UI thread.</summary>
public abstract class RenderSurfaceView : View, IRenderSurfaceView
{
    private IRenderSurfaceRenderer? _renderer;
    private RenderMode _mode;
    public IRenderSurfaceRenderer? Renderer
    {
        get => _renderer;
        set
        {
            if (ReferenceEquals(_renderer, value)) return;
            var old = _renderer;
            _renderer = value;
            try { Handler?.UpdateValue(nameof(Renderer)); }
            catch { _renderer = old; throw; }
        }
    }
    public RenderMode RenderMode
    {
        get => _mode;
        set
        {
            if (value != RenderMode.OnDemand && value != RenderMode.Continuous) throw new ArgumentOutOfRangeException(nameof(value));
            _mode = value; Handler?.UpdateValue(nameof(RenderMode));
        }
    }
    public Exception? LastRenderError { get; private set; }
    public event EventHandler? RenderFailed;
    public void OnRenderFailed(Exception error) { LastRenderError = error; RenderFailed?.Invoke(this, EventArgs.Empty); }
    internal void ClearRenderError() => LastRenderError = null;
    public void InvalidateVisual() => Handler?.Invoke(RenderSurfaceCommands.InvalidateVisual);
    public void RetryRendering()
    {
        LastRenderError = null;
        Handler?.Invoke(RenderSurfaceCommands.Retry);
    }
}
