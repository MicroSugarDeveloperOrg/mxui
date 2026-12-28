using MicroSugar.Mxui.Android;
using Android.Views;

namespace MicroSugar.Mxui.ContractTests;

// Exact framework sources, with an explicit native Activity dispatch double.
// JNI dispatch and physical keyboard behavior require Android runtime testing.
[TestClass, DoNotParallelize]
public class AndroidActivityTests
{
    [TestCleanup]
    public void Reset()
    {
        AndroidKeyNotifications.Dispatcher = null;
        AndroidKeyNotifications.BackDispatcher = null;
        FileDialogActivityResults.Handler = null; AndroidTrayNotifications.Handler = null;
        AndroidContext.CurrentActivity = null; AndroidContext.MainWindow = null; AndroidContext.ShutdownCallbacks = null;
    }

    [TestMethod]
    public void HandledKeyNeverReachesNativeDispatch()
    {
        var activity = new MxuiActivity();
        var key = new KeyEvent();
        AndroidKeyNotifications.Dispatcher = e => { Assert.AreSame(key, e); return true; };
        Assert.IsTrue(activity.DispatchKeyEvent(key));
        Assert.AreEqual(0, activity.NativeDispatchCount);
    }

    [TestMethod]
    public void UnhandledKeyReachesNativeDispatchOnceAndPreservesResult()
    {
        var activity = new MxuiActivity();
        var key = new KeyEvent();
        var order = new List<string>();
        AndroidKeyNotifications.Dispatcher = _ => { order.Add("mxui"); return false; };
        activity.NativeDispatch = e => { Assert.AreSame(key, e); order.Add("android"); return true; };
        Assert.IsTrue(activity.DispatchKeyEvent(key));
        CollectionAssert.AreEqual(new[] { "mxui", "android" }, order.ToArray());
        Assert.AreEqual(1, activity.NativeDispatchCount);
    }

    [TestMethod]
    public void NullAndUnregisteredKeysRetainNativeBehavior()
    {
        var activity = new MxuiActivity();
        Assert.IsFalse(activity.DispatchKeyEvent(new KeyEvent()));
        AndroidKeyNotifications.Dispatcher = _ => throw new InvalidOperationException("Must not receive null");
        activity.NativeDispatch = e => { Assert.IsNull(e); return true; };
        Assert.IsTrue(activity.DispatchKeyEvent(null));
        Assert.AreEqual(2, activity.NativeDispatchCount);
    }

    [TestMethod]
    public void DispatchDoesNotSwallowFrameworkFailuresOrCallNativeAfterFailure()
    {
        var activity = new MxuiActivity();
        AndroidKeyNotifications.Dispatcher = _ => throw new InvalidOperationException("failed");
        Assert.ThrowsExactly<InvalidOperationException>(() => activity.DispatchKeyEvent(new KeyEvent()));
        Assert.AreEqual(0, activity.NativeDispatchCount);
    }

    [TestMethod]
    public void HandledBackConsumesItsMatchingUpAndRepeatsWithoutCancellingTwice()
    {
        var activity = new MxuiActivity(); var requests = 0;
        AndroidKeyNotifications.BackDispatcher = () => { requests++; return true; };
        Assert.IsTrue(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Down }));
        Assert.IsTrue(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Down, RepeatCount = 1 }));
        Assert.IsTrue(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Up }));
        Assert.AreEqual(1, requests); Assert.AreEqual(0, activity.NativeDispatchCount);
        Assert.IsFalse(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Up }));
    }

    [TestMethod]
    public void UnhandledBackPreservesNativeNavigationWithoutRaisingEscapeTwice()
    {
        var activity = new MxuiActivity(); var requests = 0;
        AndroidKeyNotifications.BackDispatcher = () => { requests++; return false; };
        activity.NativeDispatch = e =>
        {
#pragma warning disable CS0618 // Exercise the Activity's legacy native-back dispatch double.
            if (e?.Action == KeyEventActions.Up) activity.OnBackPressed();
#pragma warning restore CS0618
            return true;
        };
        Assert.IsTrue(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Down }));
        Assert.IsTrue(activity.DispatchKeyEvent(new() { KeyCode = Keycode.Back, Action = KeyEventActions.Up }));
        Assert.AreEqual(1, requests); Assert.AreEqual(1, activity.NativeBacks); Assert.AreEqual(2, activity.NativeDispatchCount);
    }

    [TestMethod]
    public void LegacyNativeBackCancelsFirstAndFallsThroughWhenNothingHandlesIt()
    {
        var activity = new MxuiActivity(); var composition = true; var keyboard = true;
        AndroidKeyNotifications.BackDispatcher = () =>
        {
            if (composition) { composition = false; return true; }
            if (keyboard) { keyboard = false; return true; }
            return false;
        };
#pragma warning disable CS0618 // Exact compatibility entry on Android before native Back callbacks.
        activity.OnBackPressed(); Assert.IsFalse(composition); Assert.IsTrue(keyboard); Assert.AreEqual(0, activity.NativeBacks);
        activity.OnBackPressed(); Assert.IsFalse(keyboard); Assert.AreEqual(0, activity.NativeBacks);
        activity.OnBackPressed(); Assert.AreEqual(1, activity.NativeBacks);
#pragma warning restore CS0618
    }

    [TestMethod, System.Runtime.Versioning.SupportedOSPlatform("android33.0")]
    public void PredictiveBackCallbackUsesTheSameCancellationAndNativeFallback()
    {
        var handled = true; var requests = 0; var defaults = 0;
        using var callback = new AndroidBackInvokedCallback(() => { requests++; return handled; }, () => defaults++);
        callback.OnBackInvoked(); Assert.AreEqual(1, requests); Assert.AreEqual(0, defaults);
        handled = false; callback.OnBackInvoked(); Assert.AreEqual(2, requests); Assert.AreEqual(1, defaults);
    }

    [TestMethod]
    public void FrameworkResultsAreConsumedAndOtherResultsReachApplicationHookOnce()
    {
        var activity = new Host();
        FileDialogActivityResults.Handler = code => code == 10;
        activity.Result(10); activity.Result(20);
        Assert.AreEqual(2, activity.NativeResults);
        CollectionAssert.AreEqual(new[] { 20 }, activity.Results.ToArray());
        AndroidTrayNotifications.Handler = code => code == 30;
        activity.OnRequestPermissionsResult(30, [], []); activity.OnRequestPermissionsResult(40, [], []);
        Assert.AreEqual(2, activity.NativePermissions);
        CollectionAssert.AreEqual(new[] { 40 }, activity.Permissions.ToArray());
    }

    [TestMethod]
    public void ActivityRegistersContextAndDestroysOnlyItsOwnWindow()
    {
        var first = new Host(); first.Create(); Assert.AreSame(first, AndroidContext.CurrentActivity);
        var second = new Host(); second.Create();
        var order = new List<string>();
        var window = new AndroidWindow(second) { ActivityClosed = () => order.Add("closed") };
        AndroidContext.MainWindow = window;
        AndroidContext.ShutdownCallbacks = new() { OnStopped = () => order.Add("stopped") };

        first.Destroy();
        Assert.AreSame(second, AndroidContext.CurrentActivity);
        Assert.AreSame(window, AndroidContext.MainWindow);
        Assert.AreEqual(0, order.Count);

        second.Destroy();
        second.Destroy();
        CollectionAssert.AreEqual(new[] { "closed", "stopped" }, order.ToArray());
        Assert.IsNull(AndroidContext.CurrentActivity);
        Assert.IsNull(AndroidContext.MainWindow);
        Assert.IsNull(AndroidContext.ShutdownCallbacks);
    }

    [TestMethod]
    public void FailingClosedCallbackStillShutsDownAndDestroysTheActivity()
    {
        var activity = new Host();
        activity.Create();
        AndroidContext.MainWindow = new(activity)
        {
            ActivityClosed = () => throw new InvalidOperationException("Window.Closed")
        };
        var stopped = 0;
        AndroidContext.ShutdownCallbacks = new() { OnStopped = () => stopped++ };

        Assert.ThrowsExactly<InvalidOperationException>(() => activity.Destroy());
        Assert.AreEqual(1, stopped);
        Assert.AreEqual(1, activity.NativeDestroyed);
        Assert.IsNull(AndroidContext.MainWindow);
        Assert.IsNull(AndroidContext.CurrentActivity);
    }

    [TestMethod]
    public void FailedStoppingStillStopsAndDestroysWithoutErasingReplacementWindow()
    {
        var activity = new Host(); activity.Create(); AndroidContext.MainWindow = new(activity);
        var replacement = new Host(); var replacementWindow = new AndroidWindow(replacement);
        var stopped = 0;
        AndroidContext.ShutdownCallbacks = new()
        {
            OnStopping = () => { replacement.Create(); AndroidContext.MainWindow = replacementWindow; throw new InvalidOperationException(); },
            OnStopped = () => stopped++
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => activity.Destroy());
        Assert.AreEqual(1, stopped); Assert.AreEqual(1, activity.NativeDestroyed);
        Assert.AreSame(replacement, AndroidContext.CurrentActivity); Assert.AreSame(replacementWindow, AndroidContext.MainWindow);
    }

    [TestMethod]
    public void HostResourcesReleaseAfterShutdownButBeforeNativeDestructionEvenOnFailure()
    {
        var activity = new Host(); activity.Create(); AndroidContext.MainWindow = new(activity);
        var order = new List<string>();
        AndroidContext.ShutdownCallbacks = new() { OnStopped = () => order.Add("stopped") };
        activity.Releasing = () =>
        {
            Assert.AreEqual(0, activity.NativeDestroyed); Assert.AreSame(activity, AndroidContext.CurrentActivity);
            order.Add("resources"); throw new InvalidOperationException();
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => activity.Destroy());
        CollectionAssert.AreEqual(new[] { "stopped", "resources" }, order.ToArray());
        Assert.AreEqual(1, activity.NativeDestroyed); Assert.IsNull(AndroidContext.CurrentActivity);
    }

    private sealed class Host : MxuiActivity
    {
        internal List<int> Results {get;} = new();
        internal List<int> Permissions {get;} = new();
        internal Action? Releasing;
        internal void Create() => OnCreate(null);
        internal void Destroy() => OnDestroy();
        internal void Result(int code) => OnActivityResult(code, global::Android.App.Result.Ok, null);
        protected override void OnUnhandledActivityResult(int code, global::Android.App.Result result, global::Android.Content.Intent? data) => Results.Add(code);
        protected override void OnUnhandledRequestPermissionsResult(int code, string[]? permissions, global::Android.Content.PM.Permission[]? results) => Permissions.Add(code);
        protected override void OnDestroying() => Releasing?.Invoke();
    }
}
