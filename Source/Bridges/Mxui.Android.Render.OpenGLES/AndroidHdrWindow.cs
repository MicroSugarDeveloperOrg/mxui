using global::Android.Content.PM;
using global::Android.Views;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;

namespace MicroSugar.Mxui.Android.Rendering.OpenGLES;

// Main-thread reference counting: several drawing views may share one Activity window.
[SupportedOSPlatform("android33.0")]
internal sealed class AndroidHdrWindow : IDisposable
{
    private static readonly ConditionalWeakTable<Window, AndroidHdrWindow> Windows = new();
    private readonly Window _window;
    private readonly ActivityColorMode _original;
    private int _references;
    private AndroidHdrWindow(Window window) { _window = window; _original = window.ColorMode; }
    internal static IDisposable Acquire()
    {
        Validate();
        var window = AndroidContext.CurrentActivity!.Window!;
        var owner = Windows.GetValue(window, static w => new(w));
        if (window.ColorMode != ActivityColorMode.Hdr)
        {
            try { window.ColorMode = ActivityColorMode.Hdr; if (window.ColorMode != ActivityColorMode.Hdr) throw new NotSupportedException("The Activity rejected HDR color mode."); }
            catch { if (owner._references == 0) Windows.Remove(window); throw; }
        }
        owner._references++;
        return new Scope(owner);
    }
    internal static void Validate(bool requireActive = false)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33)) throw new PlatformNotSupportedException("The explicit P010/HDR profile requires Android 13 / API 33.");
        var activity = AndroidContext.CurrentActivity ?? throw new InvalidOperationException("No current Mxui Activity.");
        if (requireActive && activity.Window?.ColorMode != ActivityColorMode.Hdr) throw new NotSupportedException("The Activity HDR color mode changed; explicit recovery is required.");
        using var display = activity.Display;
        using var capabilities = display?.GetHdrCapabilities();
        using var mode = OperatingSystem.IsAndroidVersionAtLeast(34) ? display?.GetMode() : null;
        var types = OperatingSystem.IsAndroidVersionAtLeast(34) ? mode?.GetSupportedHdrTypes()?.Select(t => (int)t) : capabilities?.GetSupportedHdrTypes()?.Select(t => (int)t);
        if (types?.Any(t => t is 2 or 3) != true)
            throw new NotSupportedException("The current Android display does not advertise HDR10 or HLG. SDR fallback is disabled.");
    }
    public void Dispose()
    {
        if (--_references != 0) return;
        if (_window.ColorMode == ActivityColorMode.Hdr) _window.ColorMode = _original;
        Windows.Remove(_window);
    }
    private sealed class Scope(AndroidHdrWindow owner) : IDisposable
    {
        private AndroidHdrWindow? _owner = owner;
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Dispose();
    }
}
