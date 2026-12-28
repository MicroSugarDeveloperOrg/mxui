namespace MicroSugar.Mxui.Android;

/// <summary>
/// Optional Android Activity base for Mxui context, input, results and shutdown.
/// Hosts with another Activity base can instead call
/// <see cref="AndroidKeyNotifications.OnDispatchKeyEvent"/> from their override.
/// </summary>
/// <remarks>
/// Application construction and rendering mode selection remain with the host.
/// Unhandled results have dedicated extension hooks; platform base callbacks are
/// always preserved. Destruction ends this Activity's Mxui window, not the process.
/// System theme notifications are registered independently by SystemThemeProvider.
/// </remarks>
public partial class MxuiActivity : global::Android.App.Activity
{
    /// <summary>Recommended manifest policy, usable by any Activity host. Language/theme notifications
    /// are handled by Application services; the manifest prevents Android from recreating the host first.</summary>
    public const global::Android.Content.PM.ConfigChanges DefaultConfigurationChanges =
        global::Android.Content.PM.ConfigChanges.UiMode | global::Android.Content.PM.ConfigChanges.Locale |
        global::Android.Content.PM.ConfigChanges.LayoutDirection | global::Android.Content.PM.ConfigChanges.ScreenLayout |
        global::Android.Content.PM.ConfigChanges.ScreenSize | global::Android.Content.PM.ConfigChanges.Orientation |
        global::Android.Content.PM.ConfigChanges.SmallestScreenSize | global::Android.Content.PM.ConfigChanges.Density;

    /// <inheritdoc />
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        AndroidContext.CurrentActivity = this;
        StartBackHandling();
    }

    /// <inheritdoc />
    /// <summary>Shows the window's NativeMenu as the options menu.</summary>
    public override bool OnCreateOptionsMenu(global::Android.Views.IMenu? menu) => true;

    /// <inheritdoc />
    public override bool OnPrepareOptionsMenu(global::Android.Views.IMenu? menu)
        => menu is not null && AndroidNativeMenu.Populate(menu);

    /// <inheritdoc />
    public override bool OnOptionsItemSelected(global::Android.Views.IMenuItem item)
        => AndroidNativeMenu.OnItemSelected(item) || base.OnOptionsItemSelected(item);

    protected override void OnResume()
    {
        base.OnResume();
        AndroidContext.CurrentActivity = this;
        AndroidTrayNotifications.OnActivityIntent(Intent);
    }

    protected override void OnNewIntent(global::Android.Content.Intent? intent)
    {
        base.OnNewIntent(intent);
        AndroidTrayNotifications.OnActivityIntent(intent);
    }

    /// <inheritdoc />
    public override bool DispatchKeyEvent(global::Android.Views.KeyEvent? e)
    {
        if (AndroidKeyNotifications.OnDispatchKeyEvent(e)) return true;
        var previous = _dispatchingBackKey;
        _dispatchingBackKey = e?.KeyCode == global::Android.Views.Keycode.Back;
        try { return base.DispatchKeyEvent(e); }
        finally { _dispatchingBackKey = previous; }
    }

    /// <inheritdoc />
    protected override void OnActivityResult(int requestCode, global::Android.App.Result resultCode, global::Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (!AndroidActivityRequests.OnActivityResult(this,requestCode,resultCode,data) && !FileDialogActivityResults.OnActivityResult(this, requestCode, resultCode, data))
            OnUnhandledActivityResult(requestCode, resultCode, data);
    }

    /// <summary>Application-owned results, after native dispatch and Mxui routing.</summary>
    protected virtual void OnUnhandledActivityResult(int requestCode, global::Android.App.Result resultCode, global::Android.Content.Intent? data) { }

    /// <inheritdoc />
    public override void OnRequestPermissionsResult(int requestCode, string[]? permissions, global::Android.Content.PM.Permission[]? grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions!, grantResults!);
        if (!AndroidActivityRequests.OnRequestPermissionsResult(this,requestCode,permissions,grantResults) && !AndroidTrayNotifications.OnRequestPermissionsResult(requestCode))
            OnUnhandledRequestPermissionsResult(requestCode, permissions, grantResults);
    }

    /// <summary>Application-owned permission results; Mxui consumes only its request.</summary>
    protected virtual void OnUnhandledRequestPermissionsResult(int requestCode, string[]? permissions, global::Android.Content.PM.Permission[]? grantResults) { }

    /// <summary>Release host-owned resources after Mxui shutdown and before native Activity destruction.</summary>
    protected virtual void OnDestroying() { }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        AndroidActivityRequests.OnActivityDestroyed(this);
        var window = AndroidContext.MainWindow;
        var ownsWindow = ReferenceEquals(window?.Activity, this);
        var callbacks = ownsWindow ? AndroidContext.ShutdownCallbacks : null;
        var closed = ownsWindow ? window!.ActivityClosed : null;
        if (ownsWindow)
        {
            window!.ActivityClosed = null;
            AndroidContext.ShutdownCallbacks = null;
        }
        try
        {
            try
            {
                // Activity destruction confirms closure of this specific framework window.
                closed?.Invoke();
            }
            finally
            {
                try { callbacks?.OnStopping?.Invoke(); }
                finally { callbacks?.OnStopped?.Invoke(); }
            }
        }
        finally
        {
            try { OnDestroying(); }
            finally
            {
                if (ownsWindow && ReferenceEquals(AndroidContext.MainWindow, window)) AndroidContext.MainWindow = null;
                if (ReferenceEquals(AndroidContext.CurrentActivity, this)) AndroidContext.CurrentActivity = null;
                try { StopBackHandling(); }
                finally { base.OnDestroy(); }
            }
        }
    }
}
