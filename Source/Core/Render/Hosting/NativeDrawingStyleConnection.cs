using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Tracks native ancestry and supplies drawing scopes without joining the two control trees.</summary>
internal sealed class NativeDrawingStyleConnection : IDisposable
{
    private readonly DrawingContentView _view;
    private readonly IDrawingStyleScopeTarget _target;
    private readonly List<MxObject> _ancestors = new();
    private bool _disposed;
    internal NativeDrawingStyleConnection(DrawingContentView view, IDrawingStyleScopeTarget target)
    { _view = view; _target = target; try { Refresh(); } catch { Dispose(); throw; } }
    private void Changed(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        if (_disposed) return;
        foreach (var ancestor in _ancestors) { ancestor.ParentChanged -= Changed; ancestor.Disposed -= Changed; }
        _ancestors.Clear();
        var scopes = new List<DrawingStyleScope>();
        var seen = new HashSet<IVirtualView>();
        for (IVirtualView? node = _view; node is not null && seen.Add(node); node = node.Parent)
        {
            if (node is MxObject mx)
            {
                if (mx.IsDisposed) break;
                _ancestors.Add(mx); mx.ParentChanged += Changed; mx.Disposed += Changed;
            }
            if (node is View view) scopes.Add(view.DrawingStyleScope);
        }
        scopes.Reverse();
        _target.SetNativeStyleScopes(scopes);
    }
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var ancestor in _ancestors) { ancestor.ParentChanged -= Changed; ancestor.Disposed -= Changed; }
        _ancestors.Clear();
        _target.SetNativeStyleScopes(Array.Empty<DrawingStyleScope>());
    }
}
