using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class GtkCollectedViewTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void UnusedAndDetachedControlsReleaseTheirWidgets()
    {
        if (OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
            Assert.Inconclusive("No GTK display");
        try { Gtk.Application.Init(); }
        catch (DllNotFoundException e) { Assert.Inconclusive(e.Message); }
        var previous = MxuiApplication.SharedApplication;
        var library = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgobject-2.0-0.dll" : "libgobject-2.0.so.0");
        try
        {
            var add = NativeLibrary.GetExport(library, "g_object_weak_ref");
            var app = ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp()).UseRender().UseGTK().Build();
            app.ExitMode = AppExitMode.Never;
            var panel = new StackPanel();
            using var window = new Window { Content = panel };
            window.Show();
            var checks = new ViewLifetimeChecks(panel, view => Observe(add, view), () => { }, Console.WriteLine);
            foreach (var delay in checks.Run())
            {
                var timer = Stopwatch.StartNew();
                do
                {
                    for (int i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
                    Thread.Sleep(1);
                } while (timer.ElapsedMilliseconds < delay);
            }
        }
        finally
        {
            NativeLibrary.Free(library);
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    private sealed class State { internal volatile int ReleasedOn; }

    private static unsafe Func<bool> Observe(nint add, object view)
    {
        var widget = (MicroSugar.Mxui.GTK.Native.Gtk.Widget)view;
        var state = new State();
        var thread = Environment.CurrentManagedThreadId;
        ((delegate* unmanaged[Cdecl]<nint, delegate* unmanaged[Cdecl]<nint,nint,void>, nint, void>)add)
            (widget.Handle, &Released, GCHandle.ToIntPtr(GCHandle.Alloc(state)));
        return () => state.ReleasedOn != thread;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Released(nint data, nint widget)
    {
        var handle = GCHandle.FromIntPtr(data);
        ((State)handle.Target!).ReleasedOn = Environment.CurrentManagedThreadId;
        handle.Free();
    }
}
