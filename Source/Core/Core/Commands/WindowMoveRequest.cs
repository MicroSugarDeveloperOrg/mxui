using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>Optional native window move initiated synchronously during a primary press.
/// Bridges return false when unavailable; no synthetic position loop or background polling.</summary>
public sealed class WindowMoveRequest(PointerEventArgs pointer) : RetrievePlatformValueRequest<bool>
{
    public const string Command = "BeginWindowMove";
    public PointerEventArgs Pointer { get; } = pointer ?? throw new ArgumentNullException(nameof(pointer));
}

public static class WindowMoveExtensions
{
    /// <summary>Call from a drag region's preview press. Unsupported platforms return false.
    /// Do not retain Pointer.NativeEvent beyond its native dispatch callback.</summary>
    public static bool TryBeginMove(this IWindow window, PointerEventArgs pointer)
    {
        if (window is null) throw new ArgumentNullException(nameof(window));
        if (pointer is null) throw new ArgumentNullException(nameof(pointer));
        if (pointer.Phase != PointerPhase.Pressed || pointer.Button != MouseButton.Left || window.IsFullScreen || window.IsInputTransparent) return false;
        var request = new WindowMoveRequest(pointer);
        window.Handler?.Invoke(WindowMoveRequest.Command, request);
        request.TrySetResult(false);
        if (request.Result) pointer.ReleaseNativeCapture?.Invoke();
        return request.Result;
    }
}
