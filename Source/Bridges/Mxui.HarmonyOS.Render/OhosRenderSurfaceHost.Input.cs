using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

public sealed unsafe partial class OhosRenderSurfaceHost
{
    // native_interface_xcomponent.h, arm64-v8a and x86_64.
    [StructLayout(LayoutKind.Sequential)]
    internal struct TouchPoint
    {
        public int Id;
        public float ScreenX, ScreenY, X, Y;
        public OhosTouchEventType Type;
        public double Size;
        public float Force;
        public long Time;
        public byte Pressed;
    }

    [InlineArray(10)]
    internal struct TouchPoints { private TouchPoint _first; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct TouchEvent
    {
        public int Id;
        public float ScreenX, ScreenY, X, Y;
        public OhosTouchEventType Type;
        public double Size;
        public float Force;
        public long DeviceId, Time;
        public TouchPoints Points;
        public uint Count;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseEvent
    {
        public float X, Y, ScreenX, ScreenY;
        public long Time;
        public int Action, Button;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseCallbacks
    {
        public delegate* unmanaged[Cdecl]<nint, nint, void> Mouse;
        public delegate* unmanaged[Cdecl]<nint, byte, void> Hover;
    }

    private static MouseCallbacks _mouseCallbacks = new() { Mouse = &OnMouse, Hover = &OnHover };
    private const int AxisType = 2;
    private int _sdk;
    private float _mouseX, _mouseY;

    private void RegisterInput(nint component)
    {
        _sdk = Abi.OH_GetSdkApiVersion();
        fixed (MouseCallbacks* callbacks = &_mouseCallbacks)
            _ = Abi.OH_NativeXComponent_RegisterMouseEventCallback(component, (nint)callbacks);
        if (_node?.HasAxisEvents != true)
            _ = Abi.OH_NativeXComponent_RegisterUIInputEventCallback(component,
                (nint)(delegate* unmanaged[Cdecl]<nint, nint, int, void>)&OnAxis, AxisType);
        // Prefer the ArkUI key event: it also carries the keyboard layout's Unicode scalar.
        if (_node?.HasKeyEvents == true) return;
        if (_sdk < 14 || Abi.OH_NativeXComponent_RegisterKeyEventCallbackWithResult(component,
                (nint)(delegate* unmanaged[Cdecl]<nint, nint, byte>)&OnKeyResult) != 0)
            _ = Abi.OH_NativeXComponent_RegisterKeyEventCallback(component,
                (nint)(delegate* unmanaged[Cdecl]<nint, nint, void>)&OnKey);
    }

    private static OhosRenderSurfaceHost? ActiveHost(nint component)
        => ActiveXComponents.TryGetValue(component, out var host) && host.IsVisible && host.IsAvailable ? host : null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnNativeDispatchTouch(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (window == 0 || ActiveHost(component) is not { } host) return;
            TouchEvent data = default;
            if (Abi.OH_NativeXComponent_GetTouchEvent(component, window, (nint)(&data)) != 0) return;
            int source = 0;
            // Mouse presses are also delivered as touch events on some devices.
            if (Abi.OH_NativeXComponent_GetTouchEventSourceType(component, data.Id, (nint)(&source)) == 0 && source == 1)
                return;
            host.DispatchTouch(component, in data);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    internal void DispatchTouch(nint component, in TouchEvent data)
    {
        if (data.Type == OhosTouchEventType.Cancel)
        {
            _input.CancelContacts();
            return;
        }
        if (data.Type is not (OhosTouchEventType.Down or OhosTouchEventType.Up or OhosTouchEventType.Move)) return;
        bool found = false;
        for (uint i = 0; i < Math.Min(10u, data.Count); i++)
        {
            ref readonly var point = ref data.Points[(int)i];
            bool changed = point.Id == data.Id;
            // Down/up describe the changed id only. Move may contain several moving fingers.
            if (!changed && (data.Type != OhosTouchEventType.Move || point.Pressed == 0)) continue;
            found |= changed;
            var tool = OhosTouchToolType.Finger;
            float tx = float.NaN, ty = float.NaN;
            if (component != 0)
            {
                _ = Abi.OH_NativeXComponent_GetTouchPointToolType(component, i, (nint)(&tool));
                if (tool == OhosTouchToolType.Mouse) continue;
                if (OhosSurfaceInput.MapToolType(tool) == PointerDeviceType.Pen)
                {
                    _ = Abi.OH_NativeXComponent_GetTouchPointTiltX(component, i, (nint)(&tx));
                    _ = Abi.OH_NativeXComponent_GetTouchPointTiltY(component, i, (nint)(&ty));
                }
            }
            _input.DispatchRawPointer(new(data.Type, tool, point.Id, point.X, point.Y, _density,
                point.Force, tx, ty, MouseButton.None, _input.Modifiers) { Timestamp = data.Time / 1e6 });
        }
        // Some releases omit the lifted point from the list of active fingers.
        if (!found)
            _input.DispatchRawPointer(new(data.Type, _input.ContactTool(data.Id), data.Id, data.X, data.Y,
                _density, data.Force, float.NaN, float.NaN, MouseButton.None, _input.Modifiers) { Timestamp = data.Time / 1e6 });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnMouse(nint component, nint window)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (window == 0 || ActiveHost(component) is not { } host) return;
            MouseEvent data = default;
            if (Abi.OH_NativeXComponent_GetMouseEvent(component, window, (nint)(&data)) != 0) return;
            nint info = 0;
            ulong flags = 0;
            var modifiers = host._input.Modifiers;
            if (host._sdk >= 20 && Abi.OH_NativeXComponent_GetExtraMouseEventInfo(component, (nint)(&info)) == 0 &&
                info != 0 && Abi.OH_NativeXComponent_GetMouseEventModifierKeyStates(info, (nint)(&flags)) == 0)
                modifiers = OhosKeyMap.FromNative(flags) | (modifiers & ModifierKeys.Cmd);
            host.DispatchMouse(data, modifiers);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    internal void DispatchMouse(MouseEvent data, ModifierKeys modifiers)
    {
        var type = data.Action switch
        {
            1 => OhosTouchEventType.Down, 2 => OhosTouchEventType.Up,
            3 => OhosTouchEventType.Move, 4 => OhosTouchEventType.Cancel, _ => OhosTouchEventType.Unknown
        };
        var button = data.Button switch
        {
            1 => MouseButton.Left, 2 => MouseButton.Right, 4 => MouseButton.Middle,
            8 => MouseButton.X1, 16 => MouseButton.X2, _ => MouseButton.None
        };
        _mouseX = data.X;
        _mouseY = data.Y;
        if (type == OhosTouchEventType.Cancel) { _input.CancelContacts(mouse: true); return; }
        _input.DispatchRawPointer(new(type, OhosTouchToolType.Mouse, 0, data.X, data.Y,
            _density, Button: button, Modifiers: modifiers) { Timestamp = data.Time / 1e6 });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnHover(nint component, byte entered)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (ActiveHost(component) is not { } host) return;
            host._input.DispatchRawPointer(new(entered != 0 ? OhosTouchEventType.Enter : OhosTouchEventType.Leave,
                OhosTouchToolType.Mouse, 0, host._mouseX, host._mouseY, host._density,
                Button: MouseButton.None, Modifiers: host._input.Modifiers));
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private ModifierKeys EventModifiers(nint input)
        => ReadModifiers(input) is { } modifiers ? modifiers | (_input.Modifiers & ModifierKeys.Cmd) : _input.Modifiers;

    private ModifierKeys? ReadModifiers(nint input)
    {
        ulong flags = 0;
        return _sdk >= 17 && Abi.OH_ArkUI_UIInputEvent_GetModifierKeyStates(input, (nint)(&flags)) == 0
            ? OhosKeyMap.FromNative(flags) : null;
    }

    // ArkUI node coordinates are vp. XComponent mouse/touch coordinates above are px.
    private void OnSurfaceKey(nint input)
    {
        if (input == 0 || !IsVisible || !IsAvailable) return;
        int action = Abi.OH_ArkUI_KeyEvent_GetType(input);
        if (action is not (0 or 1)) return;
        int code = Abi.OH_ArkUI_KeyEvent_GetKeyCode(input);
        var modifiers = ReadModifiers(input);
        // Some keyboards omit standalone modifier events. Read the chord on the
        // actual event, including left/right Meta which is not in ArkUI's bitmask.
        int count = 32;
        int* keys = stackalloc int[count];
        if (Abi.OH_ArkUI_UIInputEvent_GetPressedKeys(input, (nint)keys, (nint)(&count)) == 0)
        {
            for (int i = 0; i < Math.Min(count, 32); i++)
                if (action == 0 || keys[i] != code)
                    modifiers = modifiers.GetValueOrDefault() | OhosKeyMap.Modifier(OhosKeyMap.Translate(keys[i]));
        }
        if (_input.DispatchKey(code, action == 0, modifiers, Abi.OH_ArkUI_KeyEvent_GetUnicode(input)))
            Abi.OH_ArkUI_KeyEvent_SetConsumed(input, 1);
    }

    private void OnPenHover(nint input)
    {
        if (input == 0 || !IsVisible || !IsAvailable) return;
        _input.DispatchRawPointer(new(OhosTouchEventType.Move, OhosTouchToolType.Pen, 0,
            Abi.OH_ArkUI_PointerEvent_GetX(input), Abi.OH_ArkUI_PointerEvent_GetY(input), 1, 0,
            Abi.OH_ArkUI_PointerEvent_GetTiltX(input, 0), Abi.OH_ArkUI_PointerEvent_GetTiltY(input, 0),
            MouseButton.None, EventModifiers(input)) { Timestamp = Abi.OH_ArkUI_UIInputEvent_GetEventTime(input) / 1e6 });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAxis(nint component, nint input, int type)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            if (type == AxisType) ActiveHost(component)?.DispatchAxis(input);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); }
    }

    private void DispatchAxis(nint input)
    {
        if (input == 0 || !IsVisible || !IsAvailable) return;
        _input.DispatchRawPointer(new(OhosTouchEventType.Wheel, OhosTouchToolType.Mouse, 0,
            Abi.OH_ArkUI_PointerEvent_GetX(input), Abi.OH_ArkUI_PointerEvent_GetY(input), 1,
            Button: MouseButton.None, Modifiers: EventModifiers(input))
        {
            Timestamp = Abi.OH_ArkUI_UIInputEvent_GetEventTime(input) / 1e6,
            DeltaX = Abi.OH_ArkUI_AxisEvent_GetHorizontalAxisValue(input),
            DeltaY = -Abi.OH_ArkUI_AxisEvent_GetVerticalAxisValue(input)
        });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnKey(nint component, nint window) => DispatchNativeKey(component);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnKeyResult(nint component, nint window) => DispatchNativeKey(component) ? (byte)1 : (byte)0;

    private static bool DispatchNativeKey(nint component)
    {
        using var uiContext = HarmonyOSContext.EnterUiSynchronizationContext();
        try
        {
            nint key = 0;
            int action = -1, code = -1;
            if (ActiveHost(component) is not { } host ||
                Abi.OH_NativeXComponent_GetKeyEvent(component, (nint)(&key)) != 0 || key == 0 ||
                Abi.OH_NativeXComponent_GetKeyEventAction(key, (nint)(&action)) != 0 || action is not (0 or 1) ||
                Abi.OH_NativeXComponent_GetKeyEventCode(key, (nint)(&code)) != 0) return false;
            ulong flags = 0;
            ModifierKeys? modifiers = host._sdk >= 20 && Abi.OH_NativeXComponent_GetKeyEventModifierKeyStates(key, (nint)(&flags)) == 0
                ? OhosKeyMap.FromNative(flags) : null;
            return host._input.DispatchKey(code, action == 0, modifiers);
        }
        catch (Exception error) { HarmonyOSErrors.Report(error); return false; }
    }
}
