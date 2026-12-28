#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.GTK4.Rendering.OpenGL;
using SoftwareHost = MicroSugar.Mxui.GTK4.Rendering.Gtk4RenderSurfaceHost;
#else
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using SoftwareHost = MicroSugar.Mxui.GTK.Rendering.GtkRenderSurfaceHost;
#endif
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;
#if !MXUI_TEST_GTK4

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif


public partial class GtkGpuInteractionTests
{
    public TestContext TestContext { get; set; } = null!;

    static DrawingButton? FindButton(IDrawingElement? element)
    {
        for (var current = element; current is not null; current = current.VisualParent)
            if (current is DrawingButton button) return button;
        return null;
    }
    // The Buttons page starts with a row of type buttons; its first enabled "Default" is the target.
    static Point FindButtonPoint(DrawingScene scene)
    {
        for (var y = 4; y < Math.Min(450, scene.LayoutRect.Height); y += 4)
            for (var x = 4; x < scene.LayoutRect.Width; x += 8)
                if (FindButton(scene.HitTest(new Point(x, y))) is { Content: "Default", IsEnabled: true } button)
                {
                    // Use the center of the hit region, not its first border pixel:
                    // integer native coordinates may round across that border at high DPI.
                    var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
                    var center = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
                    Assert.AreSame(button, FindButton(scene.HitTest(center)), "The button center must hit the button itself.");
                    return center;
                }
        Assert.Fail("The visible Default button must have a scene hit region.");
        return default;
    }

    static partial void InitializeToolkit();
    static partial void ShowWindow(Gtk.Window window);
    static partial void HideWindow(Gtk.Window window);
    static partial void ClickNavigation(RenderSampleGalleryWindow shell, int index);
    static partial void NativePointerClick(IRenderSurfaceHost host, Gtk.Window window, Point point);
    private static partial long Snapshot(IRenderSurfaceHost host, Gtk.Window window);
    static partial void Pump();

    static void Settle()
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 500)
        {
            Pump();
            Thread.Sleep(1);
        }
    }

}
