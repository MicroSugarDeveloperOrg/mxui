using System.Reflection;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class Gtk4IndependentPlacementTests
{
    [TestMethod, DataRow(false), DataRow(true), TestCategory("GtkDisplay")]
    public void TheIndependentChildWindowCoversExactlyTheDrawingArea(bool titlebar)
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("This test measures Win32 child windows.");
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        using var window = Gtk.Window.New();
        using var host = new Gtk4RenderSurfaceHost();
        var outer = (Gtk.Overlay)host.PlatformView.View!;
        if (titlebar) window.SetTitlebar(Gtk.HeaderBar.New());
        window.SetChild(outer); window.SetDefaultSize(400, 300);
        try
        {
            window.Present();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => host.IsAvailable && outer.Child!.GetWidth() > 100));
            if (host.GetFeature<IRenderSurfaceIndependentCompositionFeature>() is null) Assert.Inconclusive("DirectComposition is unavailable.");
            var child = (NativeCompositionChildWindow)typeof(Gtk4RenderSurfaceHost).GetField("_independentWindow", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(host)!;
            Assert.IsTrue(GetWindowRect(child.Handle, out var placed));
            Assert.IsTrue(GetWindowRect(GetParent(child.Handle), out var surface));
            // The shadow is equally wide on both sides, and the area reaches the window's bottom edge.
            Assert.AreEqual(outer.Child!.GetWidth() * outer.GetScaleFactor(), placed.Right - placed.Left);
            Assert.AreEqual(placed.Left - surface.Left, surface.Right - placed.Right, $"child={placed}, surface={surface}");
            Assert.IsTrue(placed.Bottom <= surface.Bottom && placed.Top > surface.Top, $"child={placed}, surface={surface}");
        }
        finally { window.Destroy(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct NativeRect(int Left, int Top, int Right, int Bottom);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern nint GetParent(nint window);
}
