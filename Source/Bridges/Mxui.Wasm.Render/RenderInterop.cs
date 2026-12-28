using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm.Rendering;

internal static partial class RenderInterop
{
    [JSImport("announce", Module)]
    internal static partial void Announce(JSObject canvas, string text);
    [JSImport("clearAnnouncement", Module)]
    internal static partial void ClearAnnouncement(JSObject canvas);
    internal const string Module = "mxui-render";
    [JSImport("softKeyboardCapabilities", Module)]
    internal static partial int SoftKeyboardCapabilities();
    [JSImport("setSoftKeyboardVisible", Module)]
    internal static partial int SetSoftKeyboardVisible(JSObject canvas, bool visible);
    [JSImport("getLocationOrigin", Module)]
    internal static partial string GetLocationOrigin();
    [JSImport("trackSurface", Module)]
    internal static partial int TrackSurface(JSObject state);
    [JSImport("retireSurface", Module)]
    internal static partial void RetireSurface(int id);
    [JSImport("create", Module)]
    internal static partial JSObject Create([JSMarshalAs<JSType.Function>] Action changed, [JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> frame);
    [JSImport("createDom", Module)]
    internal static partial JSObject CreateDom([JSMarshalAs<JSType.Function>] Action changed, [JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> frame);
    [JSImport("setFrame", Module)]
    internal static partial void SetFrame(JSObject state, double x, double y, double width, double height);
    [JSImport("nativeOverlayCreateSlot", Module)]
    internal static partial JSObject NativeOverlayCreateSlot(JSObject state);
    [JSImport("nativeOverlayMount", Module)]
    internal static partial bool NativeOverlayMount(JSObject slot, JSObject element, bool fill);
    [JSImport("nativeOverlayUnmount", Module)]
    internal static partial void NativeOverlayUnmount(JSObject slot);
    [JSImport("nativeOverlayUpdate", Module)]
    internal static partial void NativeOverlayUpdate(JSObject slot, double boundsX, double boundsY, double boundsWidth, double boundsHeight,
        double clipX, double clipY, double clipWidth, double clipHeight, bool visible);
    [JSImport("nativeOverlaySetOrder", Module)]
    internal static partial void NativeOverlaySetOrder(JSObject slot, int order);
    [JSImport("nativeOverlayDisposeSlot", Module)]
    internal static partial void NativeOverlayDisposeSlot(JSObject slot);
    [JSImport("refresh", Module)]
    internal static partial void Refresh(JSObject state);
    [JSImport("requestFrame", Module)]
    internal static partial void RequestFrame(JSObject state);
    [JSImport("cancelFrame", Module)]
    internal static partial void CancelFrame(JSObject state);
    [JSImport("dispose", Module)]
    internal static partial void Dispose(JSObject state);
    [JSImport("attachSemantics", Module)]
    internal static partial void AttachSemantics(JSObject state,
        [JSMarshalAs<JSType.Function>] Action invoke,
        [JSMarshalAs<JSType.Function>] Action setText,
        [JSMarshalAs<JSType.Function>] Action setSelection,
        [JSMarshalAs<JSType.Function>] Action focus,
        [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> pattern);
    [JSImport("getLastSemanticPattern", Module)]
    internal static partial string GetLastSemanticPattern(JSObject state);
    [JSImport("getLastSemanticPatternValue", Module)]
    internal static partial double GetLastSemanticPatternValue(JSObject state);
    [JSImport("getLastSemanticId", Module)]
    internal static partial int GetLastSemanticId(JSObject state);
    [JSImport("getLastSemanticText", Module)]
    internal static partial string GetLastSemanticText(JSObject state);
    [JSImport("getLastSemanticSelectionStart", Module)]
    internal static partial int GetLastSemanticSelectionStart(JSObject state);
    [JSImport("getLastSemanticSelectionEnd", Module)]
    internal static partial int GetLastSemanticSelectionEnd(JSObject state);
    [JSImport("readRichEditorClipboard", Module)]
    internal static partial string ReadRichEditorClipboard(JSObject state, string format);
    [JSImport("writeRichEditorClipboard", Module)]
    internal static partial bool WriteRichEditorClipboard(JSObject state, string text, string html);
    [JSImport("syncSemantics", Module)]
    internal static partial void SyncSemantics(JSObject state, string rows);
    [JSImport("positionSemantics", Module)]
    internal static partial void PositionSemantics(JSObject state);

    [JSImport("attachSemanticQueries", Module)]
    internal static partial void AttachSemanticQueries(JSObject state,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number, JSType.Number, JSType.String>>] Func<int, int, int, string> query);

    // ---- 输入绑定（WasmSurfaceInput 专用；JS 实现见 render.js 的"输入绑定"一节）----
    // 与主桥 DomApiInterop.OnPointerEvent 同模式：回调无参，事件数据由 GetLastPointerData
    // 在回调内同步读取。差异只有两点：目标元素是宿主画布自身；pointerdown/up 在 JS 侧
    // 同步抢占/释放指针捕获（对应 WinForms Control.Capture / WinUI CapturePointer）。
    [JSImport("attachPointerListener", Module)]
    internal static partial int AttachPointerListener(JSObject element, string type, [JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("attachNativePointerPreviewListener", Module)]
    internal static partial int AttachNativePointerPreviewListener(JSObject element, [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> callback);
    [JSImport("attachWheelListener", Module)]
    internal static partial int AttachWheelListener(JSObject element, [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> callback);
    [JSImport("attachContextMenuListener", Module)]
    internal static partial int AttachContextMenuListener(JSObject element, [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> callback);
    [JSImport("attachListener", Module)]
    internal static partial int AttachListener(JSObject element, string type, [JSMarshalAs<JSType.Function>] Action callback);
    [JSImport("detachListener", Module)]
    internal static partial void DetachListener(int handle);
    [JSImport("getLastPointerData", Module)]
    internal static partial string GetLastPointerData();
    [JSImport("attachTouchPadListener", Module)]
    internal static partial int AttachTouchPadListener(JSObject element, string type, [JSMarshalAs<JSType.Function<JSType.Boolean>>] Func<bool> callback);
    [JSImport("getLastTouchPadData", Module)]
    internal static partial string GetLastTouchPadData();
    [JSImport("releasePointerCaptureFor", Module)]
    internal static partial void ReleasePointerCapture(JSObject element);
    [JSImport("setSurfaceInputState", Module)]
    internal static partial void SetSurfaceInputState(JSObject element, bool hitTest, bool focusable);
    [JSImport("requestSurfaceFocus", Module)]
    [return: JSMarshalAs<JSType.Boolean>]
    internal static partial bool RequestSurfaceFocus(JSObject element);
    [JSImport("attachTextInput", Module)]
    internal static partial int AttachTextInput(JSObject element,
        [JSMarshalAs<JSType.Function>] Action committed,
        [JSMarshalAs<JSType.Function>] Action composing);
    [JSImport("getLastTextData", Module)]
    internal static partial string GetLastTextData();
    [JSImport("isTextComposing", Module)]
    [return: JSMarshalAs<JSType.Boolean>]
    internal static partial bool IsTextComposing(JSObject element);
    [JSImport("detachTextInput", Module)]
    internal static partial void DetachTextInput(int handle);
    [JSImport("focusPressedEditor", Module)]
    internal static partial void FocusPressedEditor(JSObject element);
    [JSImport("setTextCaret", Module)]
    internal static partial void SetTextCaret(JSObject element, bool active,
        double x, double y, double width, double height);
    [JSImport("setTextPassword", Module)]
    internal static partial void SetTextPassword(JSObject element, bool password);
    [JSImport("setTextContentType", Module)]
    internal static partial void SetTextContentType(JSObject element, string mode);
    [JSImport("setTextInputMethodEnabled", Module)]
    internal static partial void SetTextInputMethodEnabled(JSObject element, bool enabled);
    [JSImport("setTextKeyboardOptions", Module)]
    internal static partial void SetTextKeyboardOptions(JSObject element, int key, bool automatic, [JSMarshalAs<JSType.Function>] Action action);
    [JSImport("isSurfaceTextFocusTransfer", Module)]
    [return: JSMarshalAs<JSType.Boolean>]
    internal static partial bool IsSurfaceTextFocusTransfer(JSObject element);
}
