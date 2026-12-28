using MicroSugar.Mxui.iOS;
using UIKit;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class iOSDelegateTests
{
    [TestCleanup]
    public void Reset()
    {
        IOSContext.MainWindow = null; IOSContext.ShutdownCallbacks = null;
        IOSTrayNotifications.Background = null; IOSTrayNotifications.Foreground = null;
    }

    [TestMethod]
    public void BackgroundAndForegroundForwardWithoutShuttingDown()
    {
        using var host = new MxuiApplicationDelegate();
        var background = 0; var foreground = 0;
        IOSTrayNotifications.Background = () => background++;
        IOSTrayNotifications.Foreground = () => foreground++;
        IOSContext.ShutdownCallbacks = new() { OnStopped = () => Assert.Fail("Background is not shutdown") };
        Foundation.NSNotificationCenter.DefaultCenter.Post(UIApplication.DidEnterBackgroundNotification);
        Foundation.NSNotificationCenter.DefaultCenter.Post(UIApplication.WillEnterForegroundNotification);
        Assert.AreEqual(1, background); Assert.AreEqual(1, foreground);
        Assert.AreEqual(0, host.NativeBackground); Assert.AreEqual(0, host.NativeForeground);
    }

    [TestMethod]
    public void TerminationConsumesCallbacksOnceAndPreservesNewWindow()
    {
        using var host = new MxuiApplicationDelegate(); var app = new UIApplication();
        var old = new UIWindow(); host.Window = old; IOSContext.MainWindow = old;
        var replacement = new UIWindow(); var stopping = 0; var stopped = 0;
        IOSContext.ShutdownCallbacks = new()
        {
            OnStopping = () => { stopping++; IOSContext.MainWindow = replacement; throw new InvalidOperationException(); },
            OnStopped = () => stopped++
        };
        Assert.ThrowsExactly<InvalidOperationException>(() => host.WillTerminate(app));
        Assert.AreEqual(1, stopping); Assert.AreEqual(1, stopped);
        Assert.AreSame(replacement, IOSContext.MainWindow); Assert.IsNull(host.Window); Assert.IsNull(IOSContext.ShutdownCallbacks);
        host.WillTerminate(app); Assert.AreEqual(1, stopped); Assert.AreSame(replacement, IOSContext.MainWindow);
    }

    [TestMethod]
    public void DisposedDelegateReleasesSubscriptionsAndRejectsLateNotifications()
    {
        var host = new MxuiApplicationDelegate();
        var center = Foundation.NSNotificationCenter.DefaultCenter;
        var late = center.Observers.Values.ToArray(); Assert.AreEqual(2, late.Length);
        host.Dispose(); host.Dispose(); Assert.AreEqual(0, center.Observers.Count);
        IOSTrayNotifications.Background = () => Assert.Fail("Retired callback");
        foreach(var entry in late)entry.Callback(new());
    }
}
