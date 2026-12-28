using global::Android.Hardware.Input;
using global::Android.OS;
using global::Android.Views;

namespace MicroSugar.Mxui.Android;

public sealed partial class KeyboardProvider : IHardwareKeyboardSource, IApplicationInitializationProvider
{
    private InputManager? _hardwareManager;
    private HardwareListener? _hardwareListener;
    private Handler? _hardwareHandler;
    private long _hardwareVersion;
    private bool _hardwareRunning;
    private volatile HardwareKeyboardPresence _hardwareKeyboard;
    public HardwareKeyboardPresence HardwareKeyboard => _hardwareKeyboard;
    public event EventHandler? HardwareKeyboardChanged;

    public IEnumerable<ApplicationInitialization> GetInitializations()
    {
        yield return new ApplicationInitialization("Mxui.Android.HardwareKeyboard", (context, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (_hardwareRunning) throw new InvalidOperationException("The keyboard observer is already running.");
            _hardwareRunning = true;
            var version = ++_hardwareVersion;
            context.RegisterCleanup(new HardwareCleanup(this, version));
            try
            {
                var application = AndroidContext.CurrentActivity?.Application ?? global::Android.App.Application.Context;
                _hardwareManager = application?.GetSystemService(global::Android.Content.Context.InputService) as InputManager;
                if (_hardwareManager is not null)
                {
                    _hardwareHandler = new Handler(Looper.MainLooper!);
                    _hardwareListener = new HardwareListener(() => RefreshHardware(version));
                    _hardwareManager.RegisterInputDeviceListener(_hardwareListener, _hardwareHandler);
                }
                RefreshHardware(version);
            }
            catch (Exception error)
            {
                try { StopHardware(version); }
                finally { System.Diagnostics.Trace.TraceError(error.ToString()); }
            }
            return Task.CompletedTask;
        });
    }

    private HardwareKeyboardPresence ReadHardware()
    {
        try
        {
            if (_hardwareManager is not { } manager || manager.GetInputDeviceIds() is not { } ids)
                return HardwareKeyboardPresence.Unknown;
            var incomplete = false;
            foreach (var id in ids)
            {
                using var device = manager.GetInputDevice(id);
                if (device is null) { incomplete = true; continue; }
                // Volume buttons, gpio keys, remotes and game pads are not text keyboards.
                if (!device.IsVirtual && device.KeyboardType == InputKeyboardType.Alphabetic)
                    return HardwareKeyboardPresence.Present;
            }
            return incomplete ? HardwareKeyboardPresence.Unknown : HardwareKeyboardPresence.Absent;
        }
        catch { return HardwareKeyboardPresence.Unknown; }
    }

    private void RefreshHardware(long version)
    {
        if (!_hardwareRunning || _hardwareVersion != version) return;
        SetHardware(ReadHardware());
    }

    private void SetHardware(HardwareKeyboardPresence value)
    {
        if (_hardwareKeyboard == value) return;
        _hardwareKeyboard = value;
        if (HardwareKeyboardChanged is not { } handlers) return;
        foreach (EventHandler handler in handlers.GetInvocationList())
            try { handler(this, EventArgs.Empty); }
            catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }

    private void StopHardware(long version)
    {
        if (!_hardwareRunning || _hardwareVersion != version) return;
        _hardwareRunning = false; ++_hardwareVersion;
        var manager = _hardwareManager; var listener = _hardwareListener; var handler = _hardwareHandler;
        _hardwareManager = null; _hardwareListener = null; _hardwareHandler = null;
        try { if (listener is not null) manager?.UnregisterInputDeviceListener(listener); }
        finally
        {
            try { handler?.RemoveCallbacksAndMessages(null); }
            finally { listener?.Dispose(); handler?.Dispose(); SetHardware(HardwareKeyboardPresence.Unknown); }
        }
    }

    private sealed class HardwareListener(Action changed) : Java.Lang.Object, InputManager.IInputDeviceListener
    {
        public void OnInputDeviceAdded(int deviceId) => changed();
        public void OnInputDeviceChanged(int deviceId) => changed();
        public void OnInputDeviceRemoved(int deviceId) => changed();
    }
    private sealed class HardwareCleanup(KeyboardProvider owner, long version) : IDisposable
    {
        private KeyboardProvider? _owner = owner;
        public void Dispose() { var value = _owner; _owner = null; value?.StopHardware(version); }
    }
}
