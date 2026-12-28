using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Build-time length coefficients resolved against the current drawing context.</summary>
public interface IDrawingCssContextValue
{
    object Resolve(DrawingElement target, BindableProperty property);
}

internal sealed class DrawingCssContextValueSource(IDrawingCssContextValue value, DrawingElement target,
    BindableProperty property, bool fonts, bool size) : IBindableValueSource
{
    public IDisposable Subscribe(Action<bool, object?> publish)
    {
        void Refresh()
        {
            if (target.IsDisposed) return;
            object result;
            try { result = value.Resolve(target, property); }
            catch (ArgumentOutOfRangeException) { publish(false, null); return; }
            var valid = property.GetEffectiveMetadata(target.GetType()).ValidateValue?.Invoke(target, result) != false;
            publish(valid, valid ? result : null);
        }
        EventHandler resized = (_, _) => Refresh();
        IDisposable? metrics = null;
        try
        {
            if (size) target.SizeChanged += resized;
            if (fonts || value is IDrawingCssInputs) metrics = new DrawingFontMetrics(target, false, Refresh,true);
            else Refresh();
            return new Lease(() => { if (size) target.SizeChanged -= resized; metrics?.Dispose(); });
        }
        catch { if (size) target.SizeChanged -= resized; metrics?.Dispose(); throw; }
    }
    private sealed class Lease(Action close) : IDisposable
    { private Action? _close = close; public void Dispose() { var action = _close; _close = null; action?.Invoke(); } }
}
