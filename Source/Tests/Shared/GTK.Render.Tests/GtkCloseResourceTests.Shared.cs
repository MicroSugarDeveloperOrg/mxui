using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;


public partial class GtkCloseResourceTests
{
    private static void Drain()
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 300)
        {
            for (var i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
            Thread.Sleep(1);
        }
    }
}
