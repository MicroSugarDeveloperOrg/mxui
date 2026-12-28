using System.Reflection;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [TestMethod, DataRow(false), DataRow(true), TestCategory("GtkDisplay")]
    public void ActivityWatcherReleasesDestroyedWindowsAndCanStopTwice(bool stopFirst)
    {
        InitializeToolkit();
        var warnings = new List<string>();
        var log = GLib.Log.SetLogHandler("GLib-GObject", GLib.LogLevelFlags.Critical | GLib.LogLevelFlags.Warning,
            (_, _, message) => warnings.Add(message));
        var source = new ApplicationLifeCycle().ApplicationStateSource;
        // Use the bridge's owned reference, just like a real framework window.
        using var window = new Gtk.Window { Title = "Application activity lifetime" };
        var finalized = false;
        SignalWeakNotify finalizedCallback = (_, _) => finalized = true;
        var library = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgobject-2.0-0.dll" : "libgobject-2.0.so.0");
        var watchFinalization = Marshal.GetDelegateForFunctionPointer<SignalWeakRef>(NativeLibrary.GetExport(library, "g_object_weak_ref"));
        watchFinalization(window.Handle, finalizedCallback, 0);
        try
        {
            ShowWindow(window); Pump();
            source.StartWatching(); source.StartWatching(); Pump();
            if (stopFirst) { source.StopWatching(); source.StopWatching(); }
            window.Destroy(); window.Dispose();
            Pump(); GC.Collect(); GC.WaitForPendingFinalizers(); Pump();
            Assert.IsTrue(finalized, "The activity listener must release a destroyed window while still watching.");
            source.StopWatching(); source.StopWatching();
            Assert.AreEqual(0, warnings.Count, string.Join(Environment.NewLine, warnings));
        }
        finally
        {
            source.StopWatching(); window.Destroy(); window.Dispose();
            GLib.Log.RemoveLogHandler("GLib-GObject", log);
            GC.KeepAlive(finalizedCallback); NativeLibrary.Free(library);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SignalWeakNotify(nint data, nint target);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SignalWeakRef(nint target, SignalWeakNotify notify, nint data);
}
