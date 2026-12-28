using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.PlatformPreferences;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.WinUI.Platform.Tests;

[TestClass, DoNotParallelize]
public sealed class SystemThemeTests
{
    [TestMethod]
    public void ThemeReadsBeforeWindowsExistAndNativeBroadcastWatchReleasesAllHandles()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var actual = new WindowsSystemThemeProvider();
                Assert.IsTrue(actual.IsSupported); Assert.IsNotNull(actual.GetCurrentTheme());
                var preference = SystemTheme.Light;
                var provider = new WindowsSystemThemeProvider(() => preference);
                var changes = 0; provider.Changed += (_, e) => { changes++; Assert.AreEqual(preference, e.NewTheme); };
                for (var lease = 0; lease < 5; lease++)
                {
                    provider.StartWatching(); provider.StartWatching();
                    var watch = typeof(WindowsSystemThemeProvider).GetField("_watch", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(provider)!;
                    var hwnd = (nint)watch.GetType().GetField("_window", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(watch)!;
                    Assert.IsTrue(IsWindow(hwnd)); var before = changes;
                    SendMessageW(hwnd, 0x001a, 0, 0); Assert.AreEqual(before, changes);
                    preference = preference == SystemTheme.Light ? SystemTheme.Dark : SystemTheme.Light;
                    Assert.AreEqual(preference, provider.GetCurrentTheme(), "Reads do not wait for the next broadcast.");
                    SendMessageW(hwnd, 0x031a, 0, 0); Assert.AreEqual(before + 1, changes);
                    SendMessageW(hwnd, 0x001a, 0, 0); Assert.AreEqual(before + 1, changes);
                    provider.StopWatching(); provider.StopWatching(); Assert.IsFalse(IsWindow(hwnd));
                }
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window, uint message, nuint wParam, nint lParam);
}
