using Gtk;

namespace MicroSugar.Mxui.GTK4.Rendering;

public sealed partial class Gtk4RenderSurfaceHost
{
    internal Widget? QueryFirstSemanticChild(int id) => QuerySemanticPeer(_semantics.GetNativeChild(id, 0));
    internal Widget? QueryNextSemanticSibling(int id)
    {
        if (_disposed || !_semantics.TryGetNode(id, out _)) return null;
        var parent = _semantics.GetParent(id); var index = _semantics.GetNativeChildIndex(parent, id);
        return index < 0 ? null : QuerySemanticPeer(_semantics.GetNativeChild(parent, index + 1));
    }
    internal Widget? QuerySemanticParent(int id)
    {
        if (_disposed || !_semantics.TryGetNode(id, out _)) return null;
        var parent = _semantics.GetParent(id);
        return parent == 0 ? _semanticLayer : QuerySemanticPeer(parent);
    }
    private Widget? QuerySemanticPeer(int id)
    {
        if (_disposed || id <= 0 || !_semantics.TryGetNode(id, out _)) return null;
        if (_semanticPeers.TryGetValue(id, out var existing)) return existing;
        _queriedSemanticIds.Add(id);
        // Native getters can run while GTK is being notified about a peer. Do not recurse
        // through another publication; the next normal query/update sees the deferred ID.
        if (!_updatingSemantics) UpdateSemantics();
        else if (_semanticIdle == 0)
            _semanticIdle = GLib.Functions.IdleAdd(200, () => {
                _semanticIdle = 0;
                if (!_disposed) { _semantics.FlushUpdates(); UpdateSemantics(); }
                return false;
            });
        return _semanticPeers.TryGetValue(id, out var peer) ? peer : null;
    }
}
