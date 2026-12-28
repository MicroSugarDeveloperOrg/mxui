using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>One presentation's observed logical allocation. Temporary unload withdraws
/// the contribution but retains that surface's latest frame; a new presentation starts unknown.</summary>
internal sealed class DrawingAdaptiveViewportScope(IDrawingContent content, Action<Rect> applyFrame) : IDisposable
{
    private double? _width, _publishedWidth;
    private bool _loaded, _disposed, _applying;
    private Rect _applyingBounds;
    private Rect? _pendingFrame;
    internal void ObserveWidth(double width) { if (!_disposed) { _width = width; Publish(); } }
    internal void SetLoaded(bool loaded)
    {
        if (_disposed || _loaded == loaded) return;
        _loaded = loaded; if (loaded) Publish(); else Withdraw();
    }
    private void Publish()
    {
        if (!_loaded || _disposed || content is not BindableObject target || content.IsDisposed ||
            _width is not { } width || _publishedWidth == width) return;
        _publishedWidth = width;
        try { target.SetValueFromProvider(Adaptive.ViewportWidthProperty, width, BindableValuePriority.Theme, this); }
        catch { _publishedWidth = null; throw; }
    }
    private void Withdraw()
    {
        if (_publishedWidth is null) return;
        _publishedWidth = null;
        if (content is BindableObject target && !content.IsDisposed)
            target.ClearValueFromProvider(Adaptive.ViewportWidthProperty, this);
    }
    internal void SetFrame(Rect frame)
    {
        if (_disposed) return;
        if (_applying) { _pendingFrame = frame.Equals(_applyingBounds) ? null : frame; return; }
        _applying = true;
        try
        {
            // Inherited viewport values and the native frame are one allocation.
            // Keep property/style callbacks synchronous; publish scene input and
            // invalidation after every descendant has its final geometry.
            using var update = !content.IsDisposed ? (content as IDrawingUpdateHost)?.BeginUpdate() : null;
            var remaining = 32;
            do
            {
                if (--remaining < 0) throw new InvalidOperationException("Drawing host frame changes did not converge after 32 updates.");
                _applyingBounds = frame; _pendingFrame = null;
                // The allocation comes from outside drawing layout, never content DesiredSize.
                ObserveWidth(frame.Width);
                if (_disposed) return;
                applyFrame(frame);
                if (_pendingFrame is not { } next || _disposed) return;
                frame = next;
            } while (true);
        }
        finally { _applying = false; _pendingFrame = null; }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _loaded = false; _width = null; _pendingFrame = null;
        Withdraw();
    }
}
