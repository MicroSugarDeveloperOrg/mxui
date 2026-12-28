using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.WinUI.Platform.Tests;

[TestClass, DoNotParallelize]
public sealed class SystemUiPreferencesTests
{
    [TestMethod]
    public void UnpackagedProviderStartsBeforeAnyXamlWindowAndReleasesEveryLease()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var provider = new SystemUiPreferencesProvider();
                var changed = 0;
                provider.Changed += (_, _) => changed++;
                for (var lease = 0; lease < 8; lease++)
                {
                    provider.StartWatching();
                    nint hwnd = 0;
                    try
                    {
                        provider.StartWatching();
                        var snapshot = provider.Refresh();
                        Assert.AreNotEqual(SystemContrastPreference.Unknown, snapshot.Contrast);
                        Assert.IsNotNull(snapshot.ForcedColors);
                        Assert.IsTrue(snapshot.TextScaleFactor > 0);
                        Assert.IsNotNull(snapshot.ReducedMotion);
                        Assert.AreEqual(provider.Capabilities, provider.NotificationCapabilities);
                        var watch = typeof(SystemUiPreferencesProvider).GetField("_contrastWatch", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(provider)!;
                        hwnd = (nint)watch.GetType().GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(watch)!;
                        Assert.IsTrue(IsWindow(hwnd));
                        var before = changed;
                        // Real broadcasts to the provider HWND; don't modify the user's OS settings.
                        SendMessageW(hwnd, 0x001a, 0, 0);
                        SendMessageW(hwnd, 0x031a, 0, 0);
                        Assert.AreEqual(before, changed, "Unchanged snapshots must be deduplicated.");
                    }
                    finally { provider.StopWatching(); provider.StopWatching(); }
                    Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, provider.Current);
                    Assert.IsFalse(IsWindow(hwnd), "Native preferences HWND leaked after stop.");
                    Assert.AreEqual(SystemUiPreferencesSnapshot.Unknown, provider.Refresh());
                }
                Assert.AreEqual(8, changed, "Each fresh lease should publish its initial snapshot exactly once.");
            }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)), "Native preference test timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [DllImport("user32.dll")] static extern nint SendMessageW(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsWindow(nint hwnd);
}
