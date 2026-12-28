using Foundation;
using GameController;

namespace MicroSugar.Mxui.Platform;

/// <summary>GCKeyboard represents physical keyboards; UIKit/AppKit key events and
/// pointer devices are deliberately not used as evidence of keyboard presence.</summary>
internal sealed class AppleHardwareKeyboardSource(string initializationKey) : IHardwareKeyboardSource, IApplicationInitializationProvider
{
    private readonly List<NSObject> _observers = new();
    private IMxuiApplication? _application;
    private long _version;
    private bool _running;
    private volatile HardwareKeyboardPresence _current;
    public HardwareKeyboardPresence HardwareKeyboard => _current;
    public event EventHandler? HardwareKeyboardChanged;

    public IEnumerable<ApplicationInitialization> GetInitializations()
    {
        yield return new ApplicationInitialization(initializationKey, (context, token) =>
        {
            token.ThrowIfCancellationRequested();
            if (_running) throw new InvalidOperationException("The keyboard observer is already running.");
            _running = true; var version = ++_version; _application = context.Application;
            context.RegisterCleanup(new Cleanup(this, version));
            try
            {
                if (OperatingSystem.IsIOSVersionAtLeast(14) || OperatingSystem.IsMacOSVersionAtLeast(11))
                {
                    var center = NSNotificationCenter.DefaultCenter;
                    _observers.Add(center.AddObserver(GCKeyboard.DidConnectNotification, _ => Notify(version)));
                    _observers.Add(center.AddObserver(GCKeyboard.DidDisconnectNotification, _ => Notify(version)));
                }
                Refresh(version);
            }
            catch (Exception error)
            {
                try { Stop(version); }
                finally { System.Diagnostics.Trace.TraceError(error.ToString()); }
            }
            return Task.CompletedTask;
        });
    }

    private static HardwareKeyboardPresence Read()
    {
        try
        {
            if (OperatingSystem.IsIOSVersionAtLeast(14) || OperatingSystem.IsMacOSVersionAtLeast(11))
                return GCKeyboard.CoalescedKeyboard is null ? HardwareKeyboardPresence.Absent : HardwareKeyboardPresence.Present;
        }
        catch { }
        return HardwareKeyboardPresence.Unknown;
    }

    private void Notify(long version)
    {
        if (!_running || _version != version || _application is not { } application) return;
        try
        {
            if (application.Dispatcher.IsInvokeRequired) application.Dispatcher.Invoke(() => Refresh(version));
            else Refresh(version);
        }
        catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }

    private void Refresh(long version)
    {
        if (_running && _version == version) Publish(Read());
    }

    private void Publish(HardwareKeyboardPresence value)
    {
        if (_current == value) return;
        _current = value;
        if (HardwareKeyboardChanged is not { } handlers) return;
        foreach (EventHandler handler in handlers.GetInvocationList())
            try { handler(this, EventArgs.Empty); }
            catch (Exception error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
    }

    private void Stop(long version)
    {
        if (!_running || _version != version) return;
        _running = false; ++_version; _application = null;
        var observers = _observers.ToArray(); _observers.Clear(); var errors = new List<Exception>();
        foreach (var observer in observers)
        {
            try { NSNotificationCenter.DefaultCenter.RemoveObserver(observer); } catch (Exception error) { errors.Add(error); }
            try { observer.Dispose(); } catch (Exception error) { errors.Add(error); }
        }
        Publish(HardwareKeyboardPresence.Unknown);
        if (errors.Count > 0) throw new AggregateException(errors);
    }

    private sealed class Cleanup(AppleHardwareKeyboardSource owner, long version) : IDisposable
    {
        private AppleHardwareKeyboardSource? _owner = owner;
        public void Dispose() { var value = _owner; _owner = null; value?.Stop(version); }
    }
}
