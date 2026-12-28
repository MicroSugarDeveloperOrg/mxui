namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    private readonly HashSet<DrawingStyleCascade> _pendingStyleDispatch = new();
    private bool _flushingStyleDispatch;
    internal bool QueueStyleDispatch(DrawingStyleCascade cascade, IDrawingElement? damageSource = null)
    {
        if (IsDisposed || _pendingStyleDispatch.Count >= 256) return false;
        _pendingStyleDispatch.Add(cascade);
        try { InvalidateFor(damageSource ?? this); return true; }
        catch { _pendingStyleDispatch.Remove(cascade); throw; }
    }
    internal void RemoveStyleDispatch(DrawingStyleCascade cascade) => _pendingStyleDispatch.Remove(cascade);
    private void FlushStyleDispatch()
    {
        if (_pendingStyleDispatch.Count == 0) return;
        // Layout/style changes during this pass join the next boundary, never reenter capture.
        _flushingStyleDispatch = true;
        try
        {
            UpdateLayout();
            var pending = _pendingStyleDispatch.ToArray(); _pendingStyleDispatch.Clear();
            foreach (var cascade in pending)
            {
                if (IsDisposed) break;
                cascade.ProcessStyleDispatch(this);
            }
        }
        finally { _flushingStyleDispatch = false; }
    }
    private void CancelStyleDispatch()
    {
        var pending = _pendingStyleDispatch.ToArray(); _pendingStyleDispatch.Clear();
        var cleanup = new DrawingNotificationBatch();
        foreach (var cascade in pending) cleanup.Run(() => cascade.CancelStyleDispatch(this));
        cleanup.ThrowIfAny();
    }
}
