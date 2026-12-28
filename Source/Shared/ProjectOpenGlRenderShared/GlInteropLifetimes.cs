#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Dispose retires CPU ownership only. The backend releases native interop objects
// with its context current, or abandons them after the native context is destroyed.
internal sealed class GlInteropLifetimes
{
    private readonly List<Lifetime> _items = new();
    private sealed class Lifetime(Action release, Action abandon) : IDisposable
    {
        internal bool Retired;
        private Action? _release = release, _abandon = abandon;
        public void Dispose() => Retired = true;
        internal void Release(bool abandoned)
        {
            var action = abandoned ? _abandon : _release;
            _release = _abandon = null;
            action?.Invoke();
        }
    }
    internal IDisposable Own(Action release, Action abandon)
    { var item = new Lifetime(release, abandon); _items.Add(item); return item; }
    internal void Drain()
    {
        if (!_items.Exists(static item => item.Retired)) return;
        var retired = _items.Where(i => i.Retired).ToArray();
        foreach (var item in retired) _items.Remove(item);
        Run(retired.Select<Lifetime, Action>(item => () => item.Release(false)).ToArray());
    }
    internal void Release(bool abandoned)
    {
        if (_items.Count == 0) return;
        var items = _items.ToArray(); _items.Clear();
        Run(items.Select<Lifetime, Action>(item => () => item.Release(abandoned)).ToArray());
    }
    private static void Run(Action[] actions)
    {
        List<Exception>? errors = null;
        foreach (var action in actions)
        {
            try { action(); } catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors is not null) throw new AggregateException("GPU interop cleanup failed.", errors);
    }
}
