namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional host coordination. Ordinary content works synchronously without these capabilities.</summary>
public static class DrawingUpdates
{
    [ThreadStatic] private static BindableInheritedReadScope? _reads;
    public static IDisposable? Begin(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) return null;
        if (DrawingTree.GetVisualTreeRoot(element) is not { IsDisposed: false } root || root is not IDrawingUpdateHost host) return null;
        var notifications = host.BeginUpdate();
        if (root is not DrawingScene scene) return notifications;
        var reads = BindableInheritedReadScope.Current is null ? (_reads ??= new()).Enter() : null;
        try { return new SubtreeUpdate(notifications, scene.BeginDamageUpdate(element), reads); }
        catch
        {
            try { reads?.Dispose(); } finally { notifications.Dispose(); }
            throw;
        }
    }
    private sealed class SubtreeUpdate(IDisposable notifications, IDisposable damage, IDisposable? reads) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            try { damage.Dispose(); }
            finally { try { notifications.Dispose(); } finally { reads?.Dispose(); } }
        }
    }
    /// <summary>Record source damage before raising Invalidated. Optional for custom implementations;
    /// framework collections provide a conservative fallback for foreign elements.</summary>
    public static void Record(IDrawingElement element)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (element.IsDisposed) return;
        var frameworkPath = true;
        for (var current = element; current is not null; current = current.VisualParent)
        {
            frameworkPath &= current is DrawingElement;
            if (current.IsDisposed || current is not IDrawingInvalidationHost host) continue;
            // Framework links cannot execute application callbacks while read.
            // This walk already proves scene ownership; avoid walking it again
            // through the public host validation path for every property change.
            // Foreign trees retain that validation because their getters can reenter.
            if (frameworkPath && current is DrawingScene scene) scene.RecordDamage(element);
            else host.RecordInvalidation(element);
            return;
        }
    }
}
