using System;
using System.Threading;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;
using Loop = MicroSugar.Mxui.GTK.Native.GLib.MainLoop;

internal static unsafe partial class Program
{
    private static void TransientWindowAndNestedLoop()
    {
        using var parent = new Window { Title = "owner" };
        using var child = new Window();
        Check(child.GetTransientFor() is null && !child.Modal, "default window state");
        child.SetTransientFor(parent);
        child.Modal = true;
        using (var first = child.GetTransientFor())
        using (var second = child.GetTransientFor())
        {
            Check(first?.Handle == parent.Handle && second?.Handle == parent.Handle &&
                first != second && child.Modal, "independent parent leases");
            first!.Dispose();
            child.SetTransientFor(null);
            Check(second!.Title == "owner", "lease survives detach");
        }
        child.Modal = false;
        parent.Title = "still alive";
        Check(parent.Title == "still alive" && !child.Modal && child.GetTransientFor() is null, "detach without destruction");

        using var outer = new Loop();
        using var inner = new Loop();
        bool nested = false, resumed = false, restarted = false;
        MainLoop.Idle(() =>
        {
            MainLoop.Idle(() =>
            {
                nested = outer.IsRunning && inner.IsRunning;
                inner.Quit();
                return false;
            });
            inner.Run();
            resumed = outer.IsRunning && !inner.IsRunning;
            outer.Quit();
            return false;
        });
        outer.Run();
        Check(nested && resumed && !outer.IsRunning, "nested default context");
        MainLoop.Idle(() =>
        {
            restarted = outer.IsRunning;
            var worker = new Thread(outer.Quit);
            worker.Start();
            worker.Join();
            return false;
        });
        outer.Run();
        Check(restarted && !outer.IsRunning, "restart and quit from worker");
        outer.Dispose();
        outer.Dispose();
        foreach (Action action in new Action[] { outer.Run, outer.Quit, () => _ = outer.IsRunning })
        {
            try { action(); }
            catch (ObjectDisposedException) { continue; }
            throw new InvalidOperationException("disposed loop accepted an operation");
        }
        Console.WriteLine("parent leases, detach, modal, nested context, restart, worker quit and disposal passed");
    }
}
