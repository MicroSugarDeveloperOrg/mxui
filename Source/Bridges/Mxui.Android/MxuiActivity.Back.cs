using System.Runtime.Versioning;

namespace MicroSugar.Mxui.Android;

public partial class MxuiActivity
{
    private bool _dispatchingBackKey;
    private AndroidBackInvokedCallback? _backCallback;
    private void StartBackHandling()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) || _backCallback is not null) return;
        var callback = _backCallback = new(AndroidKeyNotifications.OnBackRequested, DefaultBack);
        try { OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(global::Android.Window.IOnBackInvokedDispatcher.PriorityDefault, callback); }
        catch { _backCallback = null; callback.Dispose(); throw; }
    }
    private void StopBackHandling()
    {
        var callback = _backCallback; _backCallback = null;
        if (callback is null) return;
        try { if (OperatingSystem.IsAndroidVersionAtLeast(33)) OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(callback); }
        finally { callback.Dispose(); }
    }
    // Keep the legacy entry for older Android/custom hosts. On API 33+ the native
    // dispatcher above is authoritative; no application MainActivity forwarding is needed.
    public override void OnBackPressed()
    {
        if (_dispatchingBackKey || !AndroidKeyNotifications.OnBackRequested()) DefaultBack();
    }
    private void DefaultBack()
    {
#pragma warning disable CA1422, CS0618 // Intentional native default fallback after an unhandled cancellation; no recursive dispatch.
        base.OnBackPressed();
#pragma warning restore CA1422, CS0618
    }
}

/// <summary>Native Back uses the same cancellation route as legacy Back. Falling
/// through preserves Activity navigation; predictive animation is not synthesized.</summary>
[SupportedOSPlatform("android33.0")]
internal sealed class AndroidBackInvokedCallback(Func<bool> cancel, Action fallback) : Java.Lang.Object,
    global::Android.Window.IOnBackInvokedCallback
{
    public void OnBackInvoked() { if (!cancel()) fallback(); }
}
