using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm.Rendering;

// Deterministic interop boundary only. No browser rendering or .NET/JS marshalling is simulated.
internal static class RenderInterop
{
    private static readonly Dictionary<int, (string Name, Action Callback)> Listeners = new();
    private static int _next;
    internal static bool SurfaceReleased;
    internal static int CaptureReleases;
    private static string _pointerData = "";
    internal static void Reset() { Listeners.Clear(); _next = CaptureReleases = 0; SurfaceReleased = false; }
    internal static void Send(string name, string pointerType = "mouse", int pointerId = 1)
    {
        _pointerData = System.Text.Json.JsonSerializer.Serialize(new { pointerType, pointerId, button = 0,
            x = 12, y = 20, ctrlKey = false, shiftKey = false, altKey = false, metaKey = false,
            pressure = .5, width = 10, height = 10, tiltX = 0, tiltY = 0, twist = 0 });
        Listeners.Values.First(item => item.Name == name).Callback();
    }
    internal static int AttachPointerListener(JSObject canvas, string name, Action callback)
    { Listeners[++_next] = (name, callback); return _next; }
    internal static int AttachNativePointerPreviewListener(JSObject canvas, Func<bool> callback)
        => AttachPointerListener(canvas, "nativepointerpreview", () => callback());
    internal static int AttachListener(JSObject canvas, string name, Action callback) => AttachPointerListener(canvas, name, callback);
    internal static int AttachWheelListener(JSObject canvas, Func<bool> callback) => AttachPointerListener(canvas, "wheel", () => callback());
    internal static int AttachContextMenuListener(JSObject canvas, Func<bool> callback) => AttachPointerListener(canvas, "contextmenu", () => callback());
    internal static int AttachTouchPadListener(JSObject canvas, string name, Func<bool> callback) => AttachPointerListener(canvas, name, () => callback());
    internal static string GetLastTouchPadData() => "{\"magnify\":0,\"rotate\":0,\"x\":0,\"y\":0}";
    internal static bool IsTextComposing(JSObject canvas) => false;
    internal static void DetachListener(int handle) => Listeners.Remove(handle);
    internal static void ReleasePointerCapture(JSObject canvas)
    {
        if (SurfaceReleased) throw new ObjectDisposedException("JSObject");
        CaptureReleases++;
    }
    internal static string GetLastPointerData() => _pointerData;
    internal static string GetLastTextData() => "";
    internal static int AttachTextInput(JSObject canvas, Action committed, Action composing) => 0;
    internal static void DetachTextInput(int handle) { }
    internal static int SoftKeyboardCapabilities() => 0;
    internal static int SetSoftKeyboardVisible(JSObject canvas, bool visible) => 0;
    internal static void SetSurfaceInputState(JSObject canvas, bool enabled, bool focusable) { }
    internal static void FocusPressedEditor(JSObject canvas) { }
    internal static bool RequestSurfaceFocus(JSObject canvas) => false;
    internal static bool IsSurfaceTextFocusTransfer(JSObject canvas) => false;
    internal static void SetTextCaret(JSObject canvas, bool visible, double x, double y, double width, double height) { }
    internal static void SetTextPassword(JSObject canvas, bool password) { }
}
