using MicroSugar.Mxui.HarmonyOS.Native;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

internal sealed unsafe class KeyboardProvider : IKeyboardProvider, IHardwareKeyboardSource, IApplicationInitializationProvider
{
    public HardwareKeyboardPresence HardwareKeyboard => HarmonyOSContext.KeyboardPresence;
    public event EventHandler? HardwareKeyboardChanged;
    private void NotifyHardware() => HardwareKeyboardChanged?.Invoke(this, EventArgs.Empty);

    public IEnumerable<ApplicationInitialization> GetInitializations()
    {
        yield return new ApplicationInitialization("Mxui.HarmonyOS.HardwareKeyboard", (context, token) =>
        {
            token.ThrowIfCancellationRequested();
            context.RegisterCleanup(new Subscription(this));
            HarmonyOSContext.KeyboardChanged += NotifyHardware;
            return Task.CompletedTask;
        });
    }

    private sealed class Subscription(KeyboardProvider owner) : IDisposable
    {
        public void Dispose() => HarmonyOSContext.KeyboardChanged -= owner.NotifyHardware;
    }

    // Include duplicate physical codes (main Enter and numpad Enter, for example).
    private static readonly ILookup<Key, int> Codes = Enumerable.Range(10, 13)
        .Concat(Enumerable.Range(2000, 121)).ToLookup(OhosKeyMap.Translate);

    public bool IsSupported => HarmonyOSContext.HasHostApi;
    public bool IsKeyDown(Key key)
    {
        try { return IsSupported && IsPressed(key, Query); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    internal static bool IsPressed(Key key, Func<int, bool> query)
        => key switch
        {
            Key.ControlKey => IsPressed(Key.LeftCtrl, query) || IsPressed(Key.RightCtrl, query),
            Key.ShiftKey => IsPressed(Key.LeftShift, query) || IsPressed(Key.RightShift, query),
            Key.Menu => IsPressed(Key.LeftAlt, query) || IsPressed(Key.RightAlt, query),
            _ => key != Key.None && Codes[key].Any(query)
        };

    private static bool Query(int code)
    {
        nint state = Abi.OH_Input_CreateKeyState();
        if (state == 0) return false;
        try
        {
            Abi.OH_Input_SetKeyCode(state, code);
            return Abi.OH_Input_GetKeyState(state) == 0 && Abi.OH_Input_GetKeyPressed(state) == 0;
        }
        finally { Abi.OH_Input_DestroyKeyState((nint)(&state)); }
    }
}
