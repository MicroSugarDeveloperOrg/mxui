using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

/// <summary>Native overlay of a browser drawing surface: absolutely positioned clip divs next to the
/// surface element (render.js nativeOverlay*). CSS pixels are Mxui logical pixels.
/// Mounted DOM elements are detached, never destroyed, on unmount or disposal.</summary>
internal sealed class WasmNativeOverlay(JSObject state) : IRenderSurfaceNativeOverlayFeature, IDisposable
{
    private readonly List<Slot> _slots = new();
    private bool _disposed;

    public INativeOverlaySlot CreateSlot()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WasmNativeOverlay));
        var slot = new Slot(this, RenderInterop.NativeOverlayCreateSlot(state));
        _slots.Add(slot);
        return slot;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var slot in _slots.ToArray()) slot.Dispose();
    }

    private sealed class Slot(WasmNativeOverlay owner, JSObject handle) : INativeOverlaySlot
    {
        private bool _disposed;

        public bool Mount(object platformView, bool fill) =>
            !_disposed && platformView is JSObject element && RenderInterop.NativeOverlayMount(handle, element, fill);

        public void Unmount() { if (!_disposed) RenderInterop.NativeOverlayUnmount(handle); }

        public void Update(Rect bounds, Rect clip, bool visible)
        {
            if (_disposed) return;
            RenderInterop.NativeOverlayUpdate(handle, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                clip.X, clip.Y, clip.Width, clip.Height, visible);
        }

        public void SetOrder(int order) { if (!_disposed) RenderInterop.NativeOverlaySetOrder(handle, order); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._slots.Remove(this);
            try { RenderInterop.NativeOverlayDisposeSlot(handle); }
            finally { handle.Dispose(); }
        }
    }
}
