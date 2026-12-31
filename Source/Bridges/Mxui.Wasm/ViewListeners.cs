using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

// A JS function proxy roots its managed delegate. The view owns the original
// callback; the proxy must not provide a path back to the view or its DOM node.
internal sealed class ViewListeners
{
    private readonly List<int> _ids = new();

    internal int On(JSObject view, string type, Action callback) =>
        Add(DomApiInterop.On(view, type, ViewCallbacks.Weak(callback)));
    internal int OnTextEdit(JSObject editor, Func<string, string, int, string> convert, Action<string> commit) =>
        Add(DomApiInterop.OnTextEdit(editor, convert, commit));
    internal int OnPointerEvent(JSObject view, string type, Action callback) =>
        Add(DomApiInterop.OnPointerEvent(view, type, ViewCallbacks.Weak(callback)));
    internal int OnGestureEvent(JSObject view, string type, Action callback) =>
        Add(DomApiInterop.OnGestureEvent(view, type, ViewCallbacks.Weak(callback)));
    internal int OnPointerLockChange(Action callback) =>
        Add(DomApiInterop.OnPointerLockChange(ViewCallbacks.Weak(callback)));

    private int Add(int id)
    {
        if (id != 0) _ids.Add(id);
        return id;
    }

    internal void Off(int id)
    {
        if (_ids.Remove(id)) DomApiInterop.Off(id);
    }

    ~ViewListeners()
    {
        // Browser WASM is single-threaded. Queue work for the event loop, never
        // call JS interop while the runtime is finalizing the managed graph.
        if (_ids.Count != 0)
            ThreadPool.UnsafeQueueUserWorkItem(static ids =>
            {
                foreach (var id in ids) DomApiInterop.Off(id);
            }, _ids, false);
    }
}
