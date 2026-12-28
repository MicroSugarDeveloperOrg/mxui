using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

// Weak metadata owns no native resources or element references. The DOM host
// retains only entries used by its latest successful frame.
internal sealed class DomContentIdentities
{
    internal sealed class Identity(int id)
    {
        internal readonly int Id = id;
        internal int Token;
        internal long EnvironmentVersion = -1;
        internal long Version = -1;
        internal double Width, Height;
        internal IDrawingPath? Clip;
        internal bool Empty;
        internal int RetainedFrame = -1;
        internal bool CanReplay(int previousFrame) => previousFrame >= 0 && RetainedFrame == previousFrame;
    }
    private ConditionalWeakTable<IDrawingElement, Identity> _ids = new();
    private int _next;
    private RenderSurfaceInfo? _environment;
    private int _hostEpoch;
    private long _environmentVersion;
    internal void SetHostEpoch(int epoch)
    {
        if (_hostEpoch == epoch) return;
        _ids = new(); _hostEpoch = epoch;
    }
    internal void SetEnvironment(RenderSurfaceInfo info)
    {
        if (_environment is { } old && old.LogicalSize.Equals(info.LogicalSize) && old.PixelWidth == info.PixelWidth &&
            old.PixelHeight == info.PixelHeight && old.ScaleX == info.ScaleX && old.ScaleY == info.ScaleY && old.Generation == info.Generation) return;
        // Size changes invalidate recorded viewport geometry, while the same
        // host still owns its DOM nodes. Keep their reconciliation identities.
        if (_environment is not { } previous || previous.ScaleX != info.ScaleX || previous.ScaleY != info.ScaleY || previous.Generation != info.Generation)
            Clear();
        _environment = info;
        unchecked { _environmentVersion++; }
    }
    internal void Clear() { _ids = new(); _environment = null; _hostEpoch = 0; }
    internal int GetId(IDrawingElement element) => Identify(element).Id;
    private Identity Identify(IDrawingElement element)
    {
        if (!_ids.TryGetValue(element, out var entry)) { entry = new Identity(++_next); _ids.Add(element, entry); }
        return entry;
    }
    internal Identity Get(IDrawingElement element, long version, IDrawingPath? clip)
    {
        var entry = Identify(element);
        var rect = element.LayoutRect;
        if (entry.EnvironmentVersion != _environmentVersion || entry.Version != version || entry.Width != rect.Width || entry.Height != rect.Height || !ReferenceEquals(entry.Clip, clip))
        {
            entry.EnvironmentVersion = _environmentVersion;
            entry.Version = version; entry.Width = rect.Width; entry.Height = rect.Height; entry.Clip = clip;
            unchecked { entry.Token++; }
            entry.Empty = false;
            entry.RetainedFrame = -1;
        }
        return entry;
    }
}
