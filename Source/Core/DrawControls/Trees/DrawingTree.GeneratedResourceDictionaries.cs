namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    /// <summary>Attach one generated resource dictionary until the returned lease or its owner is disposed.</summary>
    public static IDisposable AttachGeneratedResourceDictionary(IDrawingElement owner, DrawingResourceDictionary resources)
    {
        if (owner is null) throw new ArgumentNullException(nameof(owner));
        if (resources is null) throw new ArgumentNullException(nameof(resources));
        if (owner.IsDisposed) throw new ObjectDisposedException(nameof(owner));
        var lease = new GeneratedDictionaryLease(owner, resources);
        try { owner.Resources.MergedDictionaries.Add(resources); return lease; }
        catch (Exception error)
        {
            try { lease.Dispose(); }
            catch (Exception cleanupError) { throw new AggregateException(error, cleanupError); }
            throw;
        }
    }
    private sealed class GeneratedDictionaryLease : IDisposable
    {
        private IDrawingElement? _owner;
        private readonly DrawingResourceDictionary _resources;
        internal GeneratedDictionaryLease(IDrawingElement owner, DrawingResourceDictionary resources)
        { _owner = owner; _resources = resources; owner.Disposed += OwnerDisposed; }
        private void OwnerDisposed(object? sender, EventArgs e) => Dispose();
        public void Dispose()
        {
            var owner = _owner; if (owner is null) return; _owner = null;
            owner.Disposed -= OwnerDisposed;
            owner.Resources.MergedDictionaries.Remove(_resources);
        }
    }
}
