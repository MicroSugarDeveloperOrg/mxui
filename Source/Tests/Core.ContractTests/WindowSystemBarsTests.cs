using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TopLevel.SystemBarColor / AutoSafeAreaPadding: a Window property (mapped by the Android and iOS
/// handlers) and an inherited attached setting on drawn content that the scene forwards to its window.</summary>
[TestClass]
public sealed class WindowSystemBarsTests
{
    [TestMethod]
    public void WindowDefaultsKeepThePlatformBarsAndSafeArea()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        IWindowSystemBars bars = window;
        Assert.IsNull(bars.SystemBarColor);
        Assert.IsTrue(bars.AutoSafeAreaPadding);
    }

    [TestMethod]
    public void ContentSettingsAreForwardedToTheHostingWindow()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window();
        using var scene = new DrawingScene(null) { Window = window };
        var page = new DrawingStack(); scene.Content = page;
        Assert.IsNull(window.SystemBarColor, "Unset content leaves the window alone.");
        DrawingWindow.SetSystemBarColor(page, new SolidColorBrush(Colors.Red));
        DrawingWindow.SetAutoSafeAreaPadding(page, false);
        Assert.AreEqual(Colors.Red, window.SystemBarColor);
        Assert.IsFalse(window.AutoSafeAreaPadding);
        var next = new DrawingStack(); DrawingWindow.SetSystemBarColor(next, new SolidColorBrush(Colors.Blue));
        scene.Content = next;
        Assert.AreEqual(Colors.Blue, window.SystemBarColor, "Replacing the page applies its setting.");
        DrawingWindow.SetSystemBarColor(page, new SolidColorBrush(Colors.Green));
        Assert.AreEqual(Colors.Blue, window.SystemBarColor, "A detached page no longer drives the window.");
        next.ClearValue(DrawingWindow.SystemBarColorProperty);
        Assert.IsNull(window.SystemBarColor, "Clearing the content's colour returns the window to the platform's.");
    }
}
